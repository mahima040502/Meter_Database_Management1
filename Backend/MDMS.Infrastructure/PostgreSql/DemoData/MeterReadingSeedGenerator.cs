using MDMS.Domain.Entities;

namespace MDMS.Infrastructure.PostgreSql.DemoData;

internal static class MeterReadingSeedGenerator
{
    // Paired consumption and cost examples from the fictional seed statements.
    private static readonly (decimal Kwh, decimal Cost)[] DailySamples =
    [
        (5.38m, 34.30m), (7.16m, 45.75m), (8.92m, 55.68m), (6.48m, 40.20m),
        (10.72m, 67.38m), (9.14m, 56.42m), (11.34m, 70.10m), (6.96m, 43.80m),
        (12.22m, 77.15m), (8.68m, 54.12m), (10.48m, 65.04m), (7.90m, 49.82m)
    ];

    private static readonly int[] HourWeights =
        [2, 2, 2, 2, 2, 3, 5, 7, 6, 4, 3, 3, 4, 4, 3, 3, 4, 5, 7, 8, 8, 6, 4, 3];
    private static readonly int WeightTotal = HourWeights.Sum();

    internal static (decimal Kwh, decimal Cost) AddDay(ApplicationDbContext db, Meter meter, int zoneId, DateOnly date, bool hourly)
    {
        var sample = DailySamples[(meter.Id + date.DayNumber + date.Month) % DailySamples.Length];
        // Vary the seeded profiles by zone and season so the comparison charts have distinct series.
        decimal load = 1 + (zoneId - 1) * 0.07m + (date.Month is >= 4 and <= 8 ? 0.20m : 0m);
        decimal kwh = decimal.Round(sample.Kwh * load, 3);
        decimal cost = decimal.Round(sample.Cost * load, 2);
        if (hourly)
        {
            decimal allocated = 0;
            for (int hour = 0; hour < 24; hour++)
            {
                decimal increment = hour == 23 ? kwh - allocated : decimal.Round(kwh * HourWeights[hour] / WeightTotal, 3);
                allocated += increment;
                Add("Hourly", hour, meter.LastReading + allocated, increment);
            }
        }
        meter.LastReading += kwh;
        Add("Daily", 23, meter.LastReading, kwh);
        return (kwh, cost);

        void Add(string interval, int hour, decimal reading, decimal consumption)
        {
            db.MeterReadings.Add(new MeterReading
            {
                MeterId = meter.Id, Interval = interval, Timestamp = date.ToDateTime(new TimeOnly(hour, 59), DateTimeKind.Utc),
                Reading = reading, Consumption = consumption, Source = "Meter archive",
                Notes = interval == "Hourly" ? "Hourly interval" : "Daily closing register"
            });
        }
    }
}
