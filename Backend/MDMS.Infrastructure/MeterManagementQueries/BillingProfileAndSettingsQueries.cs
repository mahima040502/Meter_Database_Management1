using System.Linq.Expressions;
using MDMS.Application.QueryParameters;
using MDMS.Application.MeterManagementContracts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.MeterManagementQueries;

public sealed partial class MeterManagementQueries
{
    private static readonly Expression<Func<Bill, BillDto>> BillRow = b =>
        new BillDto(b.Id, b.CustomerId, b.Month, b.Amount, b.DueDate, b.Status, b.PaidOn);

    private IQueryable<Bill> CustomerBills(PreviewQuery query)
    {
        var scope = query.ResolveFixed("end-user");
        return db.Bills.AsNoTracking().Where(b => b.CustomerId == scope.CustomerId);
    }

    public Task<PagedResult<BillDto>> GetBillsAsync(BillPageQuery query, CancellationToken ct)
    {
        var bills = CustomerBills(query);
        var status = Allowed(query.Status, "status", "Paid", "Pending", "Overdue");
        if (status != null)
            bills = bills.Where(b => b.Status == status);
        if (SearchTerm(query) is string term)
        {
            int.TryParse(term, out int id);
            bills = bills.Where(b => b.Id == id || b.Status.ToLower().Contains(term));
        }
        var ordered = Allowed(query.Sort, "sort", "month", "amount", "dueDate", "status", "id") switch
        {
            "amount" => Order(bills, b => b.Amount, query.Descending),
            "dueDate" => Order(bills, b => b.DueDate, query.Descending),
            "status" => Order(bills, b => b.Status, query.Descending),
            "id" => Order(bills, b => b.Id, query.Descending),
            _ => Order(bills, b => b.Month, query.Descending)
        };
        return ordered.ThenBy(b => b.Id).Select(BillRow).ToPageAsync(query, ct);
    }

    public async Task<BillDetailsDto?> GetBillAsync(int id, PreviewQuery query, CancellationToken ct)
    {
        var bill = await CustomerBills(query).Where(b => b.Id == id).Select(BillRow).SingleOrDefaultAsync(ct);
        if (bill == null)
            return null;
        var days = await db.BillDays.AsNoTracking().Where(d => d.BillId == id).OrderBy(d => d.Date)
            .Select(d => new BillDayDto(d.Date, d.Reading, d.Consumption, d.Cost)).ToListAsync(ct);
        return new BillDetailsDto(bill, days);
    }

    public Task<ZoneSettingsDto?> GetZoneSettingsAsync(PreviewQuery query, CancellationToken ct)
    {
        var scope = query.ResolveFixed("zone");
        return db.ZoneSettings.AsNoTracking().Where(s => s.ZoneId == scope.ZoneId)
            .Select(s => new ZoneSettingsDto(s.ZoneId, s.HighConsumptionKwh, s.LowConsumptionKwh,
                s.AbnormalFrequencyMinutes, s.InactiveMeterHours, s.EmailEnabled, s.SmsEnabled)).SingleOrDefaultAsync(ct);
    }

    public Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(PreviewQuery query, CancellationToken ct)
    {
        var scope = query.ResolveFixed("enterprise");
        RequireEnterpriseWide(scope);
        return db.EnterpriseSettings.AsNoTracking()
            .Select(s => new EnterpriseSettingsDto(s.DataRetentionMonths, s.AutoLogoutMinutes, s.AuditRetentionMonths,
                s.TimeZone, s.Language, s.Currency, s.EmailEnabled, s.SmsEnabled)).SingleOrDefaultAsync(ct);
    }

    public async Task<ProfileDto?> GetProfileAsync(PreviewQuery query, CancellationToken ct)
    {
        var scope = query.Resolve("end-user");
        var users = UsersInScope(scope);
        switch (scope.Name)
        {
            case "enterprise":
                RequireEnterpriseWide(scope);
                users = users.Where(u => u.Role == "EnterpriseAdmin");
                break;
            case "zone":
                RejectCustomerFilter(scope);
                users = users.Where(u => u.Role == "ZoneAdmin");
                break;
            default:
                users = users.Where(u => u.Role == "Customer");
                break;
        }

        return await (from u in users
                      join p in db.UserNotificationPreferences on u.Id equals p.UserId
                      orderby u.Id
                      select new ProfileDto(
                          new UserDto(u.Id, u.Name, u.Email, u.Phone, u.Role, u.ZoneId,
                              u.Zone == null ? null : u.Zone.Name, u.IsActive, u.JoinedOn, u.Meters.Count),
                          p.EmailEnabled, p.SmsEnabled)).FirstOrDefaultAsync(ct);
    }

    private static void RequireEnterpriseWide(ReadScope scope)
    {
        if (scope.CustomerId.HasValue || scope.ZoneId.HasValue)
            throw new QueryValidationException("This enterprise resource does not accept zoneId or customerId.");
    }
}
