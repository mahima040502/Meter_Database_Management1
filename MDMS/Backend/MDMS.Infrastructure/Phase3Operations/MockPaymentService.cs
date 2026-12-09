using MDMS.Application.Phase2Contracts;
using MDMS.Application.Phase3Contracts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Phase3Operations;

public sealed class MockPaymentService(ApplicationDbContext db) : IMockPaymentService
{
    private static readonly HashSet<string> AllowedMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "UPI", "Card", "Net Banking"
    };

    public async Task<ServiceResult<PaymentTransactionDto>> ProcessMockPaymentAsync(
        CallerContext caller,
        int billId,
        MockPaymentRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.PaymentMethod) || !AllowedMethods.Contains(request.PaymentMethod.Trim()))
            return ServiceResult<PaymentTransactionDto>.BadRequest("PaymentMethod must be UPI, Card, or Net Banking.");

        var bill = await db.Bills
            .AsTracking()
            .Include(b => b.Customer)
            .FirstOrDefaultAsync(b => b.Id == billId, ct);

        if (bill is null)
            return ServiceResult<PaymentTransactionDto>.NotFound("Bill not found.");

        if (!HasBillAccess(caller, bill))
            return ServiceResult<PaymentTransactionDto>.Forbidden("You do not have permission to pay this bill.");

        if (string.Equals(bill.Status, "Paid", StringComparison.OrdinalIgnoreCase))
            return ServiceResult<PaymentTransactionDto>.Conflict("This bill has already been paid.");

        var succeeded = !request.SimulateFailure;
        var txStatus = succeeded ? "Succeeded" : "Failed";
        var refNumber = $"MOCK-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        var transaction = new PaymentTransaction
        {
            BillId = bill.Id,
            ReferenceNumber = refNumber,
            Amount = bill.Amount,
            PaymentMethod = request.PaymentMethod.Trim(),
            Status = txStatus,
            Timestamp = DateTime.UtcNow
        };

        db.PaymentTransactions.Add(transaction);

        if (succeeded)
        {
            bill.Status = "Paid";
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            bill.PaidOn = today < bill.Month ? bill.Month : today;
        }

        await db.SaveChangesAsync(ct);

        return ServiceResult<PaymentTransactionDto>.Ok(new PaymentTransactionDto(
            transaction.Id,
            transaction.BillId,
            transaction.ReferenceNumber,
            transaction.Amount,
            transaction.PaymentMethod,
            transaction.Status,
            transaction.Timestamp,
            bill.Status));
    }

    public async Task<ServiceResult<List<PaymentTransactionDto>>> GetPaymentsForBillAsync(
        CallerContext caller,
        int billId,
        CancellationToken ct = default)
    {
        var bill = await db.Bills
            .Include(b => b.Customer)
            .FirstOrDefaultAsync(b => b.Id == billId, ct);

        if (bill is null)
            return ServiceResult<List<PaymentTransactionDto>>.NotFound("Bill not found.");

        if (!HasBillAccess(caller, bill))
            return ServiceResult<List<PaymentTransactionDto>>.Forbidden("You do not have permission to view payments for this bill.");

        var items = await db.PaymentTransactions
            .Where(p => p.BillId == billId)
            .OrderByDescending(p => p.Timestamp)
            .Select(p => new PaymentTransactionDto(
                p.Id,
                p.BillId,
                p.ReferenceNumber,
                p.Amount,
                p.PaymentMethod,
                p.Status,
                p.Timestamp,
                bill.Status))
            .ToListAsync(ct);

        return ServiceResult<List<PaymentTransactionDto>>.Ok(items);
    }

    private static bool HasBillAccess(CallerContext caller, Bill bill) => caller.Role switch
    {
        MdmsRoles.EnterpriseAdmin => true,
        MdmsRoles.ZoneAdmin => caller.ZoneId.HasValue && bill.Customer.ZoneId == caller.ZoneId.Value,
        MdmsRoles.Customer => bill.CustomerId == caller.ProfileId,
        _ => false
    };
}
