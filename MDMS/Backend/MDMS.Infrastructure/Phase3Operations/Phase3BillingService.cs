using System.Globalization;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.Phase3Contracts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Phase3Operations;

public sealed class Phase3BillingService(
    ApplicationDbContext db,
    IOptions<BillingSettings> billingOptions) : IPhase3BillingService
{
    private readonly BillingSettings _settings = billingOptions.Value;

    public async Task<ServiceResult<Phase3BillDto>> GenerateBillAsync(
        CallerContext caller,
        GenerateBillRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.BillingPeriod) ||
            !DateOnly.TryParseExact(request.BillingPeriod.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthStart))
        {
            return ServiceResult<Phase3BillDto>.BadRequest("BillingPeriod must be in yyyy-MM format (e.g., 2026-11).");
        }

        var period = monthStart.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        var meter = await db.Meters
            .Include(m => m.Owner)
            .FirstOrDefaultAsync(m => m.Id == request.MeterId, ct);

        if (meter is null)
            return ServiceResult<Phase3BillDto>.NotFound("Meter not found.");

        if (!HasMeterAccess(caller, meter))
            return ServiceResult<Phase3BillDto>.Forbidden("You do not have permission to generate a bill for this meter.");

        var duplicateExists = await db.Bills.AnyAsync(
            b => (b.MeterId == meter.Id && b.BillingPeriod == period) ||
                 (b.CustomerId == meter.OwnerId && b.Month == monthStart),
            ct);

        if (duplicateExists)
            return ServiceResult<Phase3BillDto>.Conflict($"A bill already exists for meter {meter.Number} and period {period}.");

        var startUtc = DateTime.SpecifyKind(monthStart.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var endUtc = startUtc.AddMonths(1);

        var readings = await db.MeterReadings
            .Where(r => r.MeterId == meter.Id && r.Timestamp >= startUtc && r.Timestamp < endUtc)
            .OrderBy(r => r.Timestamp)
            .ToListAsync(ct);

        if (readings.Count == 0)
            return ServiceResult<Phase3BillDto>.BadRequest($"No meter readings found for meter {meter.Number} in period {period}.");

        var first = readings[0];
        var last = readings[^1];
        var openingReading = Math.Max(0m, first.Reading - first.Consumption);
        var closingReading = last.Reading;
        var consumption = Math.Max(0m, closingReading - openingReading);
        var tariff = _settings.FixedTariffPerKwh;
        var amount = Math.Round(consumption * tariff, 2, MidpointRounding.AwayFromZero);

        var bill = new Bill
        {
            CustomerId = meter.OwnerId,
            MeterId = meter.Id,
            BillingPeriod = period,
            Month = monthStart,
            DueDate = monthStart.AddMonths(1).AddDays(-1),
            OpeningReading = openingReading,
            ClosingReading = closingReading,
            Consumption = consumption,
            TariffPerKwh = tariff,
            Amount = amount,
            Status = "Unpaid",
            CreatedAt = DateTime.UtcNow
        };

        db.Bills.Add(bill);

        if (consumption > _settings.HighConsumptionThresholdKwh && meter.Owner.ZoneId.HasValue)
        {
            var alert = new Alert
            {
                ZoneId = meter.Owner.ZoneId.Value,
                MeterId = meter.Id,
                Consumption = consumption,
                Threshold = _settings.HighConsumptionThresholdKwh,
                BillingPeriod = period,
                Severity = "Warning",
                Status = "Active",
                Type = "HighConsumption",
                Message = $"High consumption detected for meter {meter.Number}: {consumption:F2} kWh exceeds threshold {_settings.HighConsumptionThresholdKwh:F2} kWh.",
                Timestamp = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow
            };
            db.Alerts.Add(alert);
        }

        await db.SaveChangesAsync(ct);

        return ServiceResult<Phase3BillDto>.Created(MapToDto(bill, meter.Number));
    }

    public async Task<ServiceResult<List<Phase3BillDto>>> GetBillsAsync(CallerContext caller, CancellationToken ct = default)
    {
        var query = db.Bills
            .Include(b => b.Meter)
            .Include(b => b.Customer)
            .AsQueryable();

        if (caller.Role == MdmsRoles.Customer)
        {
            query = query.Where(b => b.CustomerId == caller.ProfileId);
        }
        else if (caller.Role == MdmsRoles.ZoneAdmin)
        {
            if (!caller.ZoneId.HasValue)
                return ServiceResult<List<Phase3BillDto>>.Forbidden("Zone Admin has no assigned zone.");
            query = query.Where(b => b.Customer.ZoneId == caller.ZoneId.Value);
        }

        var bills = await query
            .OrderByDescending(b => b.CreatedAt)
            .ThenByDescending(b => b.Id)
            .ToListAsync(ct);

        var result = bills.Select(b => MapToDto(b, b.Meter?.Number ?? $"CUST-{b.CustomerId}")).ToList();
        return ServiceResult<List<Phase3BillDto>>.Ok(result);
    }

    private static bool HasMeterAccess(CallerContext caller, Meter meter) => caller.Role switch
    {
        MdmsRoles.EnterpriseAdmin => true,
        MdmsRoles.ZoneAdmin => caller.ZoneId.HasValue && meter.Owner.ZoneId == caller.ZoneId.Value,
        MdmsRoles.Customer => meter.OwnerId == caller.ProfileId,
        _ => false
    };

    private static Phase3BillDto MapToDto(Bill b, string meterNumber) => new(
        b.Id,
        b.MeterId,
        meterNumber,
        b.CustomerId,
        b.BillingPeriod ?? b.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
        b.OpeningReading ?? 0m,
        b.ClosingReading ?? 0m,
        b.Consumption ?? 0m,
        b.TariffPerKwh ?? 0m,
        b.Amount,
        b.Status,
        b.CreatedAt,
        b.PaidOn);
}
