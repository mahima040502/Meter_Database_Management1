using System.Globalization;
using MDMS.Application.QueryParameters;

namespace MDMS.Application.UsageAnalyticsContracts;

public sealed record UsageWindow(string Period, DateOnly From, DateOnly To)
{
    private int Days => To.DayNumber - From.DayNumber + 1;
    public DateTime StartUtc => Midnight(From);
    public DateTime EndExclusiveUtc => Midnight(To.AddDays(1));
    public bool IsHourly => Period == "day";

    public static DateTime Midnight(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    public static void ValidateDate(DateOnly? date)
    {
        if (date is { Year: < 1900 or > 9998 })
            throw new QueryValidationException("Dates must fall between 1900 and 9998.");
    }

    public static void ValidateDates(DateOnly? from, DateOnly? to)
    {
        ValidateDate(from);
        ValidateDate(to);
        if (from > to)
            throw new QueryValidationException("from must be on or before to.");
    }

    public static string ParsePeriod(string? value, string fallback, params string[] allowed)
    {
        string period = (value ?? fallback).ToLowerInvariant();
        return allowed.Contains(period) ? period
            : throw new QueryValidationException($"period must be one of {string.Join(", ", allowed)}.");
    }

    public static UsageWindow Create(string period, DateOnly anchor)
    {
        DateOnly firstOfMonth = new(anchor.Year, anchor.Month, 1);
        return period switch
        {
            "day" => new(period, anchor, anchor),
            "week" => new(period, anchor.AddDays(-6), anchor),
            "month" => new(period, firstOfMonth, firstOfMonth.AddMonths(1).AddDays(-1)),
            "year" => new(period, firstOfMonth.AddMonths(-11), firstOfMonth.AddMonths(1).AddDays(-1)),
            _ => throw new ArgumentOutOfRangeException(nameof(period))
        };
    }

    public static (DateOnly From, DateOnly To) DateRange(DateOnly? from, DateOnly? to, DateOnly latest)
    {
        ValidateDates(from, to);
        DateOnly end = to ?? latest;
        DateOnly start = from ?? end.AddDays(-29);
        if (end < start || end.DayNumber - start.DayNumber >= 366)
            throw new QueryValidationException("Choose a date range of 1 to 366 days.");
        return (start, end);
    }

    public static (UsageWindow Current, UsageWindow Previous) Compare(string period, DateOnly anchor, MeterUsageQuery query)
    {
        if (query.From.HasValue || query.To.HasValue)
        {
            if (query.AsOf.HasValue || !query.From.HasValue || !query.To.HasValue)
                throw new QueryValidationException("Supply both from and to, or use asOf to choose a standard period.");
            var (from, to) = DateRange(query.From, query.To, anchor);
            var current = new UsageWindow(period, from, to);
            if (current.IsHourly && current.Days > 7)
                throw new QueryValidationException("Hourly charts support up to seven days.");
            return (current, new(period, from.AddDays(-current.Days), from.AddDays(-1)));
        }
        var window = Create(period, anchor);
        return (window, Create(period, window.From.AddDays(-1)));
    }

    public int Slot(DateTime utcDate, int hour)
    {
        int day = DateOnly.FromDateTime(utcDate).DayNumber - From.DayNumber;
        return Period switch
        {
            "day" => day * 24 + hour,
            "week" => day,
            "month" => day / 7,
            _ => (utcDate.Year - From.Year) * 12 + utcDate.Month - From.Month
        };
    }

    public UsageSeriesDto Series(IReadOnlyDictionary<int, decimal> values)
    {
        int count = Period switch
        {
            "day" => Days * 24,
            "week" => Days,
            "month" => Days == DateTime.DaysInMonth(From.Year, From.Month) && From.Day == 1
                ? 5 : (Days + 6) / 7,
            _ => 12
        };
        var points = new List<UsagePointDto>(count);
        for (int i = 0; i < count; i++)
        {
            string label = Period switch
            {
                "day" when Days == 1 => $"{i:D2}:00",
                "day" => StartUtc.AddHours(i).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                "week" => From.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "month" => $"Week {i + 1}",
                _ => From.AddMonths(i).ToString("yyyy-MM", CultureInfo.InvariantCulture)
            };
            points.Add(new(label, values.TryGetValue(i, out decimal value) ? value : null));
        }
        return new(Period, From, To, points);
    }
}
