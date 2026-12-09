using System.ComponentModel.DataAnnotations;
using MDMS.Application.QueryParameters;

namespace MDMS.Application.UsageAnalyticsContracts;

public sealed record UsagePointDto(string Label, decimal? ConsumptionKwh);
public sealed record UsageSeriesDto(string Period, DateOnly From, DateOnly To, IReadOnlyList<UsagePointDto> Points);
public sealed record UsageComparisonDto(int MeterId, UsageSeriesDto Current, UsageSeriesDto Previous);
public sealed record ReadingDto(int Id, DateTime Timestamp, decimal ReadingKwh, decimal ConsumptionKwh,
    string Interval, string Source, string Notes);
public sealed record BillCardDto(int Id, DateOnly Month, decimal Amount, DateOnly DueDate, string Status);
public sealed record PaymentCardDto(int BillId, decimal Amount, DateOnly? PaidOn);
public sealed record EndUserDashboardDto(int CustomerId, string CustomerName, int ZoneId, string ZoneName,
    DateOnly TodayUtc, string? SourceMeterNumber, DateTime? LastSyncedAtUtc, decimal? CurrentMonthConsumptionKwh,
    BillCardDto? CurrentBill, decimal OutstandingBalance, PaymentCardDto? LastPayment, UsageSeriesDto Consumption);
public sealed record ZoneDashboardDto(int ZoneId, string ZoneName, int ActiveMeters, int PendingAlerts,
    DateOnly Month, decimal? MonthToDateAverageDailyMeterKwh, decimal? PriorMonthAverageDailyMeterKwh,
    UsageSeriesDto Consumption);
public sealed record CriticalAlertDto(int Id, int ZoneId, string ZoneName, string Message, DateTime Timestamp);
public sealed record ZoneAverageDto(int ZoneId, string ZoneName, decimal? AverageDailyMeterKwh);
public sealed record EnterpriseDashboardDto(int TotalZones, int TotalMeters, int CriticalAlerts,
    DateOnly From, DateOnly To, IReadOnlyList<ZoneAverageDto> ConsumptionByZone,
    IReadOnlyList<CriticalAlertDto> RecentCriticalAlerts);
public sealed record UsageDayDto(DateOnly Date, decimal ConsumptionKwh, int MetersReporting);
public sealed record ZoneReportDto(int ZoneId, int? MeterId, DateOnly From, DateOnly To,
    decimal TotalConsumptionKwh, IReadOnlyList<UsageDayDto> Days);
public sealed record ZoneComparisonDto(int ZoneId, string ZoneName, decimal? CurrentKwh, decimal? PreviousKwh);
public sealed record EnterpriseReportDto(DateOnly From, DateOnly To, DateOnly PreviousFrom, DateOnly PreviousTo,
    IReadOnlyList<ZoneComparisonDto> Zones);
public sealed record UserStatusReportDto(int JoinedInYear, int Active, int Deactivated, IReadOnlyList<int> AvailableYears);

public sealed class ReadingListQuery : PageQuery
{
    public ReadingListQuery() => Descending = true;
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Interval { get; set; }
}

public class ChartQuery : PreviewQuery
{
    public string? Period { get; set; }
    public DateOnly? AsOf { get; set; }
}

public sealed class MeterUsageQuery : ChartQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public class ReportQuery : PreviewQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public sealed class ZoneReportQuery : ReportQuery
{
    [Range(1, int.MaxValue)]
    public int? MeterId { get; set; }
}

public interface IAnalyticsQueries
{
    Task<EndUserDashboardDto?> EndUserAsync(ReadScope scope, ChartQuery query, CancellationToken ct);
    Task<ZoneDashboardDto?> ZoneAsync(ReadScope scope, ChartQuery query, CancellationToken ct);
    Task<EnterpriseDashboardDto> EnterpriseAsync(CancellationToken ct);
    Task<UsageSeriesDto> EnterpriseSeriesAsync(string period, DateOnly? asOf, CancellationToken ct);
    Task<PagedResult<ReadingDto>?> ReadingsAsync(int meterId, ReadScope scope, ReadingListQuery query, CancellationToken ct);
    Task<UsageComparisonDto?> MeterUsageAsync(int meterId, ReadScope scope, MeterUsageQuery query, CancellationToken ct);
    Task<ZoneReportDto?> ZoneReportAsync(ReadScope scope, ZoneReportQuery query, CancellationToken ct);
    Task<EnterpriseReportDto> EnterpriseReportAsync(ReportQuery query, CancellationToken ct);
    Task<UserStatusReportDto> UserStatusAsync(int? year, CancellationToken ct);
}
