using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Application.QueryParameters;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.UsageAnalyticsQueries;

public sealed partial class AnalyticsQueries
{
    public async Task<EndUserDashboardDto?> EndUserAsync(ReadScope scope, ChartQuery query, CancellationToken ct)
    {
        string period = UsageWindow.ParsePeriod(query.Period, "week", "day", "week", "month", "year");
        UsageWindow.ValidateDate(query.AsOf);
        var customer = await db.Profiles.AsNoTracking().Where(u => u.Id == scope.CustomerId && u.Role == "Customer")
            .Select(u => new { u.Id, u.Name, ZoneId = u.ZoneId!.Value, ZoneName = u.Zone!.Name }).SingleOrDefaultAsync(ct);
        if (customer == null) return null;

        var readings = Readings(Meters(scope));
        var source = await readings.Where(r => r.Interval == "Daily")
            .OrderByDescending(r => r.Timestamp).ThenBy(r => r.MeterId)
            .Select(r => new { r.Timestamp, r.Meter.Number }).FirstOrDefaultAsync(ct);
        DateOnly today = Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        DateOnly anchor = query.AsOf ?? (source == null ? today : DateOnly.FromDateTime(source.Timestamp));
        var series = await SeriesAsync(readings, UsageWindow.Create(period, anchor), ct);
        // SQL SUM returns zero for an empty decimal sequence. An empty meter period has unknown consumption.
        decimal? consumption = await readings
            .Where(r => r.Interval == "Daily" && r.Timestamp >= UsageWindow.Midnight(month)
                && r.Timestamp < UsageWindow.Midnight(today.AddDays(1)))
            .GroupBy(r => 1).Select(g => (decimal?)g.Sum(r => r.Consumption)).SingleOrDefaultAsync(ct);
        var bills = db.Bills.AsNoTracking().Where(b => b.CustomerId == customer.Id);
        var currentBill = await bills.Where(b => b.Month == month)
            .Select(b => new BillCardDto(b.Id, b.Month, b.Amount, b.DueDate, b.Status)).SingleOrDefaultAsync(ct);
        var balance = await bills.Where(b => b.Status == "Overdue" || b.Status == "Pending").SumAsync(b => b.Amount, ct);
        var payment = await bills.Where(b => b.Status == "Paid" && b.PaidOn != null)
            .OrderByDescending(b => b.PaidOn).ThenByDescending(b => b.Id)
            .Select(b => new PaymentCardDto(b.Id, b.Amount, b.PaidOn)).FirstOrDefaultAsync(ct);
        return new(customer.Id, customer.Name, customer.ZoneId, customer.ZoneName, today,
            source?.Number, source?.Timestamp, consumption, currentBill, balance, payment, series);
    }

    public async Task<ZoneDashboardDto?> ZoneAsync(ReadScope scope, ChartQuery query, CancellationToken ct)
    {
        string period = UsageWindow.ParsePeriod(query.Period, "week", "day", "week", "month", "year");
        UsageWindow.ValidateDate(query.AsOf);
        var zone = await db.Zones.AsNoTracking().Where(z => z.Id == scope.ZoneId)
            .Select(z => new { z.Id, z.Name }).SingleOrDefaultAsync(ct);
        if (zone == null) return null;

        var meters = Meters(scope);
        int active = await meters.CountAsync(m => m.IsActive, ct);
        int pending = await db.Alerts.CountAsync(a => a.ZoneId == zone.Id && a.Status == "Pending", ct);
        var readings = Readings(meters).Where(r => r.Interval == "Daily");
        DateOnly today = Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        DateTime start = UsageWindow.Midnight(month);
        DateTime end = UsageWindow.Midnight(today.AddDays(1));
        decimal? currentAverage = await readings.Where(r => r.Timestamp >= start && r.Timestamp < end)
            .AverageAsync(r => (decimal?)r.Consumption, ct);
        decimal? previousAverage = await readings.Where(r => r.Timestamp >= start.AddMonths(-1) && r.Timestamp < start)
            .AverageAsync(r => (decimal?)r.Consumption, ct);
        var window = UsageWindow.Create(period, query.AsOf ?? await LatestDayAsync(readings, ct));
        return new(zone.Id, zone.Name, active, pending, month, currentAverage, previousAverage, await SeriesAsync(readings, window, ct));
    }

    public async Task<EnterpriseDashboardDto> EnterpriseAsync(CancellationToken ct)
    {
        var daily = db.MeterReadings.AsNoTracking().Where(r => r.Interval == "Daily");
        DateOnly to = await LatestDayAsync(daily, ct);
        DateOnly from = to.AddDays(-29);
        var recentReadings = daily.Where(r => r.Timestamp >= UsageWindow.Midnight(from) &&
            r.Timestamp < UsageWindow.Midnight(to.AddDays(1)));
        var zones = await db.Zones.AsNoTracking().OrderBy(z => z.Name)
            .Select(z => new ZoneAverageDto(z.Id, z.Name, recentReadings.Where(r => r.Meter.Owner.ZoneId == z.Id)
                .Average(r => (decimal?)r.Consumption))).ToListAsync(ct);
        var critical = db.Alerts.AsNoTracking().Where(a => a.Severity == "Critical");
        int criticalCount = await critical.CountAsync(ct);
        var recentAlerts = await critical.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id)
            .Take(5).Select(a => new CriticalAlertDto(a.Id, a.ZoneId, a.Zone.Name, a.Message, a.Timestamp)).ToListAsync(ct);
        return new(zones.Count, await db.Meters.CountAsync(ct), criticalCount, from, to, zones, recentAlerts);
    }

    public async Task<UsageSeriesDto> EnterpriseSeriesAsync(string period, DateOnly? asOf, CancellationToken ct)
    {
        string normalized = UsageWindow.ParsePeriod(period, "week", "day", "week", "month", "year");
        UsageWindow.ValidateDate(asOf);
        var readings = db.MeterReadings.AsNoTracking();
        var daily = readings.Where(r => r.Interval == "Daily");
        DateOnly anchor = asOf ?? await LatestDayAsync(daily, ct);
        return await SeriesAsync(readings, UsageWindow.Create(normalized, anchor), ct);
    }
}
