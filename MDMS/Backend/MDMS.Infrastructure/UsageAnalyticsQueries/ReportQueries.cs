using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Application.QueryParameters;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.UsageAnalyticsQueries;

public sealed partial class AnalyticsQueries
{
    public async Task<ZoneReportDto?> ZoneReportAsync(ReadScope scope, ZoneReportQuery query, CancellationToken ct)
    {
        UsageWindow.ValidateDates(query.From, query.To);
        int zoneId = scope.ZoneId!.Value;
        if (!await db.Zones.AnyAsync(z => z.Id == zoneId, ct)) return null;
        var meters = Meters(scope);
        if (query.MeterId is int meterId)
        {
            meters = meters.Where(m => m.Id == meterId);
            if (!await meters.AnyAsync(ct)) return null;
        }
        var daily = Readings(meters).Where(r => r.Interval == "Daily");
        var (from, to) = UsageWindow.DateRange(query.From, query.To, query.To ?? await LatestDayAsync(daily, ct));
        var days = await daily.Where(r => r.Timestamp >= UsageWindow.Midnight(from) &&
                r.Timestamp < UsageWindow.Midnight(to.AddDays(1)))
            .GroupBy(r => r.Timestamp.Date).OrderBy(g => g.Key)
            .Select(g => new UsageDayDto(DateOnly.FromDateTime(g.Key), g.Sum(r => r.Consumption),
                g.Select(r => r.MeterId).Distinct().Count())).ToListAsync(ct);
        return new(zoneId, query.MeterId, from, to, days.Sum(d => d.ConsumptionKwh), days);
    }

    public async Task<EnterpriseReportDto> EnterpriseReportAsync(ReportQuery query, CancellationToken ct)
    {
        UsageWindow.ValidateDates(query.From, query.To);
        var daily = db.MeterReadings.AsNoTracking().Where(r => r.Interval == "Daily");
        var (from, to) = UsageWindow.DateRange(query.From, query.To, query.To ?? await LatestDayAsync(daily, ct));
        int days = to.DayNumber - from.DayNumber + 1;
        DateOnly previousFrom = from.AddDays(-days);
        var totals = await daily.Where(r => r.Timestamp >= UsageWindow.Midnight(previousFrom) &&
                r.Timestamp < UsageWindow.Midnight(to.AddDays(1)))
            .GroupBy(r => new { r.Meter.Owner.ZoneId, Current = r.Timestamp >= UsageWindow.Midnight(from) })
            .Select(g => new { ZoneId = g.Key.ZoneId!.Value, g.Key.Current, Kwh = g.Sum(r => r.Consumption) })
            .ToDictionaryAsync(row => (row.ZoneId, row.Current), row => row.Kwh, ct);
        var zones = await db.Zones.AsNoTracking().OrderBy(z => z.Name).Select(z => new { z.Id, z.Name }).ToListAsync(ct);
        var comparisons = zones.Select(z => new ZoneComparisonDto(z.Id, z.Name,
            totals.TryGetValue((z.Id, true), out decimal current) ? current : null,
            totals.TryGetValue((z.Id, false), out decimal previous) ? previous : null)).ToList();
        return new(from, to, previousFrom, from.AddDays(-1), comparisons);
    }

    public async Task<UserStatusReportDto> UserStatusAsync(int? year, CancellationToken ct)
    {
        var years = await db.Profiles.Select(u => u.JoinedOn.Year).Distinct().OrderByDescending(y => y).ToListAsync(ct);
        int selected = year ?? years.FirstOrDefault(Today.Year);
        if (selected is < 1900 or > 9998) throw new QueryValidationException("year must fall between 1900 and 9998.");
        var from = new DateOnly(selected, 1, 1);
        var counts = await db.Profiles.Where(u => u.JoinedOn >= from && u.JoinedOn < from.AddYears(1))
            .GroupBy(u => u.IsActive).Select(g => new { Active = g.Key, Count = g.Count() })
            .ToDictionaryAsync(row => row.Active, row => row.Count, ct);
        return new(selected, counts.GetValueOrDefault(true), counts.GetValueOrDefault(false), years);
    }
}
