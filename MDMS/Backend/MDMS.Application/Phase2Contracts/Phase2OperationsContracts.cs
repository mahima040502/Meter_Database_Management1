using MDMS.Application.MeterManagementContracts;
using MDMS.Application.QueryParameters;
using MDMS.Application.UsageAnalyticsContracts;

namespace MDMS.Application.Phase2Contracts;

public static class MdmsRoles
{
    public const string EnterpriseAdmin = "EnterpriseAdmin";
    public const string ZoneAdmin = "ZoneAdmin";
    public const string Customer = "Customer";
}

public sealed record CallerContext(int ProfileId, string Role, int? ZoneId)
{
    public bool IsEnterprise => string.Equals(Role, MdmsRoles.EnterpriseAdmin, StringComparison.Ordinal);
    public bool IsZoneAdmin => string.Equals(Role, MdmsRoles.ZoneAdmin, StringComparison.Ordinal);
    public bool IsCustomer => string.Equals(Role, MdmsRoles.Customer, StringComparison.Ordinal);
}

public sealed record ServiceResult<T>(
    bool Succeeded,
    int StatusCode,
    T? Value = default,
    string? ErrorMessage = null,
    IReadOnlyList<string>? Errors = null)
{
    public static ServiceResult<T> Ok(T value) => new(true, 200, value);
    public static ServiceResult<T> Created(T value) => new(true, 201, value);
    public static ServiceResult<T> NoContent() => new(true, 204);
    public static ServiceResult<T> BadRequest(string message, IReadOnlyList<string>? errors = null) => new(false, 400, default, message, errors);
    public static ServiceResult<T> Unauthorized(string message = "Unauthorized.") => new(false, 401, default, message);
    public static ServiceResult<T> Forbidden(string message = "You are not authorised for this resource.") => new(false, 403, default, message);
    public static ServiceResult<T> NotFound(string message = "Record not found.") => new(false, 404, default, message);
    public static ServiceResult<T> Conflict(string message) => new(false, 409, default, message);
}

public sealed record ZoneInput(
    string Name,
    string Location,
    string Pincode,
    string Description,
    bool IsActive,
    double? Latitude,
    double? Longitude,
    int? AdminId);

public sealed record ZoneListItemDto(
    int Id,
    string Name,
    string Location,
    string Pincode,
    string Description,
    bool IsActive,
    double? Latitude,
    double? Longitude,
    int? AdminId,
    string? AdminName,
    int CustomerCount,
    int MeterCount,
    int ActiveMeterCount);

public sealed record CustomerInput(string Name, string Email, string Phone, string Address, int? ZoneId);

public sealed record CustomerListItemDto(
    int Id,
    string Name,
    string Email,
    string Phone,
    string Address,
    string Role,
    int? ZoneId,
    string? ZoneName,
    bool IsActive,
    DateOnly JoinedOn,
    int MeterCount);

public sealed record CustomerDetailViewDto(
    int Id,
    string Name,
    string Email,
    string Phone,
    string Address,
    string Role,
    int? ZoneId,
    string? ZoneName,
    bool IsActive,
    DateOnly JoinedOn,
    IReadOnlyList<MeterListItemDto> Meters);

public sealed record CustomerCreatedDto(
    int Id,
    string Name,
    string Email,
    string Role,
    int? ZoneId,
    bool IsActive,
    bool SetupEmailSent,
    bool SmtpConfigured);

public sealed record MeterInput(
    string Number,
    int OwnerId,
    string Address,
    DateOnly InstalledOn,
    string TariffCategory,
    bool IsActive);

public sealed record MeterListItemDto(
    int Id,
    string Number,
    int OwnerId,
    string OwnerName,
    string OwnerEmail,
    int? ZoneId,
    string? ZoneName,
    string Address,
    bool IsActive,
    DateOnly InstalledOn,
    string TariffCategory,
    decimal LastReading);

public sealed record UserListItemDto(
    int Id,
    string Name,
    string Email,
    string Phone,
    string Address,
    string Role,
    int? ZoneId,
    string? ZoneName,
    bool IsActive,
    DateOnly JoinedOn,
    int MeterCount);

public sealed record ZoneAdminInput(string Name, string Email, string Phone, string Address, int ZoneId);
public sealed record UserUpdateInput(string Name, string Phone, string Address, string Role, int? ZoneId);
public sealed record StatusInput(bool IsActive);
public sealed record BulkStatusInput(int[] Ids, bool Confirm);
public sealed record BulkOutcomeDto(int Id, string Status);
public sealed record BulkDeactivateResultDto(int Requested, int Processed, IReadOnlyList<BulkOutcomeDto> Outcomes);

public sealed record CsvPreviewRowDto(int Row, string Col1, string Col2, string Col3, string Col4, string? Error);
public sealed record CsvRowErrorDto(int Row, string Error);
public sealed record CsvImportResultDto(
    bool Preview,
    int TotalRows,
    int ValidRows,
    int InvalidRows,
    int Imported,
    int Failed,
    bool ConfirmationRequired,
    string Policy,
    bool SetupEmailsSent,
    bool SmtpConfigured,
    IReadOnlyList<CsvPreviewRowDto> Rows,
    IReadOnlyList<CsvRowErrorDto> Errors,
    string? ErrorCsvBase64);

public sealed record ProfileViewDto(
    int Id,
    string Name,
    string Email,
    string Phone,
    string Address,
    string Role,
    int? ZoneId,
    string? ZoneName,
    bool IsActive,
    DateOnly JoinedOn);

public sealed record ProfileUpdateInput(string Name, string Phone, string Address);
public sealed record NotificationPreferenceDto(int UserId, bool EmailEnabled, bool SmsEnabled);
public sealed record NotificationPreferenceInput(bool EmailEnabled, bool SmsEnabled);

public sealed record ZoneSettingsInput(
    int ZoneId,
    decimal HighConsumptionKwh,
    decimal LowConsumptionKwh,
    int AbnormalFrequencyMinutes,
    int InactiveMeterHours,
    bool EmailEnabled,
    bool SmsEnabled);

public sealed record EnterpriseSettingsInput(
    int DataRetentionMonths,
    int AutoLogoutMinutes,
    int AuditRetentionMonths,
    string TimeZone,
    string Language,
    string Currency,
    bool EmailEnabled,
    bool SmsEnabled);

public sealed record InboxNotificationDto(int Id, string Type, string Message, DateTime Timestamp, bool IsRead);

public sealed record MapZoneSummaryDto(
    int Id,
    string Name,
    string Location,
    bool IsActive,
    double? Latitude,
    double? Longitude,
    int Customers,
    int ActiveMeters,
    decimal MonthlyConsumption,
    int CriticalAlerts);

public sealed record FileDownloadDto(byte[] Content, string ContentType, string FileName);

public sealed record ScopedBillDto(
    int Id,
    int CustomerId,
    string CustomerName,
    string CustomerEmail,
    int? ZoneId,
    string? ZoneName,
    DateOnly Month,
    decimal Amount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn);

public sealed record ConsumptionReportResponseDto(
    DateOnly From,
    DateOnly To,
    int? ZoneId,
    string? ZoneName,
    int? MeterId,
    string? MeterNumber,
    string Period,
    decimal TotalConsumption,
    IReadOnlyList<UsageDayDto> Daily,
    IReadOnlyList<UsagePointDto> Series);

public sealed record EnterpriseZoneReportRowDto(
    int Id,
    string Name,
    int Customers,
    int ActiveMeters,
    decimal Consumption,
    decimal PreviousConsumption);

public sealed record EnterpriseReportResponseDto(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    int TotalCustomers,
    int ActiveUsers,
    int InactiveUsers,
    decimal TotalConsumption,
    IReadOnlyList<EnterpriseZoneReportRowDto> Zones,
    UserStatusReportDto UserStatus);

public sealed record BillStatusCountDto(string Status, int Count);
public sealed record DashboardPointDto(string Label, decimal ConsumptionKwh);
public sealed record DashboardSeriesDto(IReadOnlyList<DashboardPointDto> Points);

public sealed record EnterpriseDashboardResponseDto(
    int TotalZones,
    int TotalMeters,
    int CriticalAlerts,
    int ActiveUsers,
    int InactiveUsers,
    string Period,
    IReadOnlyList<BillStatusCountDto> BillStatuses,
    IReadOnlyList<ZoneAverageDto> ConsumptionByZone,
    DashboardSeriesDto Consumption,
    IReadOnlyList<CriticalAlertDto> RecentCriticalAlerts);

public sealed record ZoneDashboardResponseDto(
    int ZoneId,
    string ZoneName,
    int ActiveMeters,
    int PendingAlerts,
    decimal MonthToDateAverageDailyMeterKwh,
    decimal PriorMonthAverageDailyMeterKwh,
    string Period,
    IReadOnlyList<BillStatusCountDto> BillStatuses,
    DashboardSeriesDto Consumption,
    IReadOnlyList<AlertDto> RecentAlerts);

public sealed record EndUserDashboardResponseDto(
    int CustomerId,
    string CustomerName,
    string ZoneName,
    string? SourceMeterNumber,
    decimal CurrentMonthConsumptionKwh,
    BillCardDto? CurrentBill,
    decimal OutstandingBalance,
    PaymentCardDto? LastPayment,
    string Period,
    IReadOnlyList<BillStatusCountDto> BillStatuses,
    DashboardSeriesDto Consumption,
    IReadOnlyList<InboxNotificationDto> RecentNotifications);

public interface IEmailDeliveryService
{
    bool IsConfigured { get; }
    Task<bool> SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default);
}

public interface IPhase2ManagementService
{
    Task<ServiceResult<PagedResult<ZoneListItemDto>>> GetZonesAsync(CallerContext caller, string? search, string? status, int page, int pageSize, string sortBy, bool descending, CancellationToken ct);
    Task<ServiceResult<ZoneListItemDto>> GetZoneAsync(CallerContext caller, int id, CancellationToken ct);
    Task<ServiceResult<ZoneListItemDto>> CreateZoneAsync(CallerContext caller, ZoneInput input, CancellationToken ct);
    Task<ServiceResult<bool>> UpdateZoneAsync(CallerContext caller, int id, ZoneInput input, CancellationToken ct);
    Task<ServiceResult<bool>> SetZoneStatusAsync(CallerContext caller, int id, bool isActive, CancellationToken ct);

    Task<ServiceResult<PagedResult<CustomerListItemDto>>> GetCustomersAsync(CallerContext caller, string? search, string? status, int? zoneId, int page, int pageSize, string sortBy, bool descending, CancellationToken ct);
    Task<ServiceResult<CustomerDetailViewDto>> GetCustomerAsync(CallerContext caller, int id, CancellationToken ct);
    Task<ServiceResult<CustomerCreatedDto>> CreateCustomerAsync(CallerContext caller, CustomerInput input, CancellationToken ct);
    Task<ServiceResult<bool>> UpdateCustomerAsync(CallerContext caller, int id, CustomerInput input, CancellationToken ct);
    Task<ServiceResult<bool>> SetCustomerStatusAsync(CallerContext caller, int id, bool isActive, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> ExportCustomersCsvAsync(CallerContext caller, string? search, string? status, int? zoneId, CancellationToken ct);

    Task<ServiceResult<PagedResult<MeterListItemDto>>> GetMetersAsync(CallerContext caller, string? search, string? status, int? zoneId, int page, int pageSize, string sortBy, bool descending, CancellationToken ct);
    Task<ServiceResult<MeterListItemDto>> GetMeterAsync(CallerContext caller, int id, CancellationToken ct);
    Task<ServiceResult<MeterListItemDto>> CreateMeterAsync(CallerContext caller, MeterInput input, CancellationToken ct);
    Task<ServiceResult<bool>> UpdateMeterAsync(CallerContext caller, int id, MeterInput input, CancellationToken ct);
    Task<ServiceResult<bool>> SetMeterStatusAsync(CallerContext caller, int id, bool isActive, CancellationToken ct);
    Task<ServiceResult<BulkDeactivateResultDto>> BulkDeactivateMetersAsync(CallerContext caller, BulkStatusInput input, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> ExportMetersCsvAsync(CallerContext caller, string? search, string? status, int? zoneId, CancellationToken ct);
    Task<ServiceResult<PagedResult<ReadingDto>>> GetMeterReadingsAsync(CallerContext caller, int meterId, ReadingListQuery query, CancellationToken ct);
    Task<ServiceResult<UsageComparisonDto>> GetMeterUsageAsync(CallerContext caller, int meterId, MeterUsageQuery query, CancellationToken ct);

    Task<ServiceResult<PagedResult<UserListItemDto>>> GetUsersAsync(CallerContext caller, string? search, string? role, int? zoneId, string? status, int page, int pageSize, string sortBy, bool descending, CancellationToken ct);
    Task<ServiceResult<UserListItemDto>> GetUserAsync(CallerContext caller, int id, CancellationToken ct);
    Task<ServiceResult<CustomerCreatedDto>> CreateZoneAdminAsync(CallerContext caller, ZoneAdminInput input, CancellationToken ct);
    Task<ServiceResult<bool>> UpdateUserAsync(CallerContext caller, int id, UserUpdateInput input, CancellationToken ct);
    Task<ServiceResult<bool>> SetUserStatusAsync(CallerContext caller, int id, bool isActive, CancellationToken ct);

    Task<ServiceResult<CsvImportResultDto>> ImportCustomersCsvAsync(CallerContext caller, Stream fileStream, string fileName, bool confirm, CancellationToken ct);
    Task<ServiceResult<CsvImportResultDto>> ImportMetersCsvAsync(CallerContext caller, Stream fileStream, string fileName, bool confirm, CancellationToken ct);

    Task<ServiceResult<IReadOnlyList<MeterListItemDto>>> GetMyMetersAsync(CallerContext caller, CancellationToken ct);
    Task<ServiceResult<PagedResult<BillDto>>> GetMyBillsAsync(CallerContext caller, string? search, string? status, string? month, int page, int pageSize, string sortBy, bool descending, CancellationToken ct);
    Task<ServiceResult<BillDetailsDto>> GetMyBillAsync(CallerContext caller, int id, CancellationToken ct);
    Task<ServiceResult<PagedResult<ScopedBillDto>>> GetBillsAsync(CallerContext caller, string? search, string? status, string? month, int? zoneId, int? customerId, int page, int pageSize, string sortBy, bool descending, CancellationToken ct);
    Task<ServiceResult<BillDetailsDto>> GetBillAsync(CallerContext caller, int id, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> GetBillPdfAsync(CallerContext caller, int id, CancellationToken ct);

    Task<ServiceResult<PagedResult<AlertDto>>> GetAlertsAsync(CallerContext caller, string? search, string? severity, string? status, int? zoneId, int page, int pageSize, string sortBy, bool descending, CancellationToken ct);
    Task<ServiceResult<PagedResult<AuditLogDto>>> GetAuditLogsAsync(CallerContext caller, string? search, int? userId, string? actionFilter, string? resource, string? status, DateOnly? from, DateOnly? to, int page, int pageSize, string sortBy, bool descending, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> ExportAuditLogsCsvAsync(CallerContext caller, string? search, int? userId, string? actionFilter, string? resource, string? status, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> ExportAuditLogsPdfAsync(CallerContext caller, string? search, int? userId, string? actionFilter, string? resource, string? status, DateOnly? from, DateOnly? to, CancellationToken ct);

    Task<ServiceResult<IReadOnlyList<InboxNotificationDto>>> GetNotificationsAsync(CallerContext caller, bool unreadOnly, CancellationToken ct);
    Task<ServiceResult<int>> GetUnreadNotificationCountAsync(CallerContext caller, CancellationToken ct);
    Task<ServiceResult<bool>> MarkNotificationReadAsync(CallerContext caller, int id, CancellationToken ct);
    Task<ServiceResult<bool>> MarkAllNotificationsReadAsync(CallerContext caller, CancellationToken ct);

    Task<ServiceResult<ProfileViewDto>> GetProfileAsync(CallerContext caller, CancellationToken ct);
    Task<ServiceResult<bool>> UpdateProfileAsync(CallerContext caller, ProfileUpdateInput input, CancellationToken ct);
    Task<ServiceResult<NotificationPreferenceDto>> GetPreferencesAsync(CallerContext caller, CancellationToken ct);
    Task<ServiceResult<bool>> UpdatePreferencesAsync(CallerContext caller, NotificationPreferenceInput input, CancellationToken ct);
    Task<ServiceResult<ZoneSettingsDto>> GetZoneSettingsAsync(CallerContext caller, CancellationToken ct);
    Task<ServiceResult<bool>> UpdateZoneSettingsAsync(CallerContext caller, ZoneSettingsInput input, CancellationToken ct);
    Task<ServiceResult<EnterpriseSettingsDto>> GetEnterpriseSettingsAsync(CallerContext caller, CancellationToken ct);
    Task<ServiceResult<bool>> UpdateEnterpriseSettingsAsync(CallerContext caller, EnterpriseSettingsInput input, CancellationToken ct);

    Task<ServiceResult<IReadOnlyList<MapZoneSummaryDto>>> GetMapZonesAsync(CallerContext caller, CancellationToken ct);
    Task<ServiceResult<EnterpriseDashboardResponseDto>> GetEnterpriseDashboardAsync(CallerContext caller, string? period, CancellationToken ct);
    Task<ServiceResult<ZoneDashboardResponseDto>> GetZoneDashboardAsync(CallerContext caller, string? period, CancellationToken ct);
    Task<ServiceResult<EndUserDashboardResponseDto>> GetEndUserDashboardAsync(CallerContext caller, string? period, CancellationToken ct);

    Task<ServiceResult<ConsumptionReportResponseDto>> GetConsumptionReportAsync(CallerContext caller, DateOnly? from, DateOnly? to, int? meterId, int? zoneId, string? period, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> ExportConsumptionCsvAsync(CallerContext caller, DateOnly? from, DateOnly? to, int? meterId, int? zoneId, string? period, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> ExportConsumptionPdfAsync(CallerContext caller, DateOnly? from, DateOnly? to, int? meterId, int? zoneId, string? period, CancellationToken ct);
    Task<ServiceResult<EnterpriseReportResponseDto>> GetEnterpriseReportAsync(CallerContext caller, DateOnly? from, DateOnly? to, int? year, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> ExportEnterpriseReportCsvAsync(CallerContext caller, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<ServiceResult<FileDownloadDto>> ExportEnterpriseReportPdfAsync(CallerContext caller, DateOnly? from, DateOnly? to, CancellationToken ct);
}
