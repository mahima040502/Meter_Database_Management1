using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Application.QueryParameters;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.UsageAnalyticsQueries;

public sealed partial class AnalyticsQueries(ApplicationDbContext db) : IAnalyticsQueries
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private IQueryable<Meter> Meters(ReadScope scope)
    {
        IQueryable<Meter> meters = db.Meters.AsNoTracking();
        if (scope.ZoneId is int zone) meters = meters.Where(m => m.Owner.ZoneId == zone);
        if (scope.CustomerId is int customer) meters = meters.Where(m => m.OwnerId == customer);
        return meters;
    }

    private IQueryable<MeterReading> Readings(IQueryable<Meter> meters) =>
        db.MeterReadings.AsNoTracking().Where(r => meters.Any(m => m.Id == r.MeterId));

    private static async Task<DateOnly> LatestDayAsync(IQueryable<MeterReading> readings, CancellationToken ct)
    {
        DateTime? latest = await readings.MaxAsync(r => (DateTime?)r.Timestamp, ct);
        return latest.HasValue ? DateOnly.FromDateTime(latest.Value) : Today;
    }

    private sealed record Aggregate(DateTime Date, int Hour, decimal Kwh);

    // A daily snapshot and its hourly intervals describe the same energy. Select one resolution per chart.
    private static async Task<UsageSeriesDto> SeriesAsync(IQueryable<MeterReading> readings, UsageWindow window, CancellationToken ct)
    {
        string interval = window.IsHourly ? "Hourly" : "Daily";
        var readingsInWindow = readings.Where(r => r.Interval == interval && r.Timestamp >= window.StartUtc &&
            r.Timestamp < window.EndExclusiveUtc);
        var aggregates = window.IsHourly
            ? await readingsInWindow.GroupBy(r => new { r.Timestamp.Date, r.Timestamp.Hour })
                .Select(g => new Aggregate(g.Key.Date, g.Key.Hour, g.Sum(r => r.Consumption))).ToListAsync(ct)
            : await readingsInWindow.GroupBy(r => r.Timestamp.Date)
                .Select(g => new Aggregate(g.Key, 0, g.Sum(r => r.Consumption))).ToListAsync(ct);
        var values = aggregates.GroupBy(a => window.Slot(a.Date, a.Hour))
            .ToDictionary(g => g.Key, g => g.Sum(a => a.Kwh));
        return window.Series(values);
    }

    public async Task<PagedResult<ReadingDto>?> ReadingsAsync(int meterId, ReadScope scope, ReadingListQuery query, CancellationToken ct)
    {
        UsageWindow.ValidateDates(query.From, query.To);
        string interval = (query.Interval ?? "daily").ToLowerInvariant() switch
        {
            "daily" => "Daily",
            "hourly" => "Hourly",
            _ => throw new QueryValidationException("interval must be daily or hourly.")
        };
        var meters = Meters(scope).Where(m => m.Id == meterId);
        var rows = Readings(meters).Where(r => r.Interval == interval);
        if (query.From is DateOnly from)
            rows = rows.Where(r => r.Timestamp >= UsageWindow.Midnight(from));
        if (query.To is DateOnly to)
            rows = rows.Where(r => r.Timestamp < UsageWindow.Midnight(to.AddDays(1)));
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string search = query.Search.Trim().ToLowerInvariant();
            rows = rows.Where(r => r.Source.ToLower().Contains(search) || r.Notes.ToLower().Contains(search));
        }
        var ordered = ((query.Sort ?? "timestamp").ToLowerInvariant(), query.Descending) switch
        {
            ("timestamp", true) => rows.OrderByDescending(r => r.Timestamp),
            ("timestamp", false) => rows.OrderBy(r => r.Timestamp),
            ("consumption", true) => rows.OrderByDescending(r => r.Consumption),
            ("consumption", false) => rows.OrderBy(r => r.Consumption),
            ("reading", true) => rows.OrderByDescending(r => r.Reading),
            ("reading", false) => rows.OrderBy(r => r.Reading),
            _ => throw new QueryValidationException("sort must be timestamp, consumption or reading.")
        };
        if (!await meters.AnyAsync(ct)) return null;
        return await ordered.ThenBy(r => r.Id)
            .Select(r => new ReadingDto(r.Id, r.Timestamp, r.Reading, r.Consumption, r.Interval, r.Source, r.Notes))
            .ToPageAsync(query, ct);
    }

    public async Task<UsageComparisonDto?> MeterUsageAsync(int meterId, ReadScope scope, MeterUsageQuery query, CancellationToken ct)
    {
        string period = UsageWindow.ParsePeriod(query.Period, "week", "day", "week", "month");
        UsageWindow.ValidateDate(query.AsOf);
        var meters = Meters(scope).Where(m => m.Id == meterId);
        if (!await meters.AnyAsync(ct)) return null;
        var readings = Readings(meters);
        DateOnly anchor = query.AsOf ?? query.To ?? await LatestDayAsync(readings, ct);
        var (current, previous) = UsageWindow.Compare(period, anchor, query);
        return new(meterId, await SeriesAsync(readings, current, ct), await SeriesAsync(readings, previous, ct));
    }
}
