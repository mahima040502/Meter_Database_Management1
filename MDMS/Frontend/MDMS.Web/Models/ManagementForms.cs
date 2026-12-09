using System.ComponentModel.DataAnnotations;

namespace MDMS.Web.Models;

public sealed record PagedDto<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)Math.Max(1, PageSize)));
}

public sealed record ZoneItemVm(
    int Id, string Name, string Location, string Pincode, string Description,
    bool IsActive, double? Latitude, double? Longitude, int? AdminId, string? AdminName,
    int CustomerCount, int MeterCount, int ActiveMeterCount);

public sealed record CustomerItemVm(
    int Id, string Name, string Email, string Phone, string Address, string Role,
    int? ZoneId, string? ZoneName, bool IsActive, DateOnly JoinedOn, int MeterCount);

public sealed record CustomerDetailVm(
    int Id, string Name, string Email, string Phone, string Address, string Role,
    int? ZoneId, string? ZoneName, bool IsActive, DateOnly JoinedOn,
    IReadOnlyList<MeterItemVm> Meters);

public sealed record MeterItemVm(
    int Id, string Number, int OwnerId, string OwnerName, string OwnerEmail,
    int? ZoneId, string? ZoneName, string Address, bool IsActive,
    DateOnly InstalledOn, string TariffCategory, decimal LastReading);

public sealed record ReadingItemVm(int Id, DateTime Timestamp, decimal ReadingKwh, decimal ConsumptionKwh, string Interval, string Source, string Notes);
public sealed record UsagePointVm(string Label, decimal? ConsumptionKwh);
public sealed record UsageSeriesVm(string Period, DateOnly From, DateOnly To, IReadOnlyList<UsagePointVm> Points);
public sealed record UsageComparisonVm(int MeterId, UsageSeriesVm Current, UsageSeriesVm Previous);

public sealed record UserItemVm(
    int Id, string Name, string Email, string Phone, string Address, string Role,
    int? ZoneId, string? ZoneName, bool IsActive, DateOnly JoinedOn, int MeterCount);

public sealed record ScopedBillItemVm(
    int Id, int CustomerId, string CustomerName, string CustomerEmail,
    int? ZoneId, string? ZoneName, DateOnly Month, decimal Amount, DateOnly DueDate, string Status, DateOnly? PaidOn);

public sealed record BillHeaderVm(int Id, int CustomerId, DateOnly Month, decimal Amount, DateOnly DueDate, string Status, DateOnly? PaidOn);
public sealed record BillDayItemVm(DateOnly Date, decimal Reading, decimal Consumption, decimal Cost);
public sealed record BillDetailsVm(BillHeaderVm Bill, IReadOnlyList<BillDayItemVm> Days);

public sealed record AlertItemVm(int Id, int ZoneId, string ZoneName, string Type, string Severity, string Status, string Message, DateTime Timestamp);
public sealed record InboxNotificationVm(int Id, string Type, string Message, DateTime Timestamp, bool IsRead);
public sealed record AuditLogItemVm(int Id, int UserId, string UserName, string Action, string Resource, string Status, DateTime Timestamp);

public sealed record ProfileItemVm(int Id, string Name, string Email, string Phone, string Address, string Role, int? ZoneId, string? ZoneName, bool IsActive, DateOnly JoinedOn);
public sealed record NotificationPreferenceVm(int UserId, bool EmailEnabled, bool SmsEnabled);
public sealed record ZoneSettingsVm(int ZoneId, decimal HighConsumptionKwh, decimal LowConsumptionKwh, int AbnormalFrequencyMinutes, int InactiveMeterHours, bool EmailEnabled, bool SmsEnabled);
public sealed record EnterpriseSettingsVm(int DataRetentionMonths, int AutoLogoutMinutes, int AuditRetentionMonths, string TimeZone, string Language, string Currency, bool EmailEnabled, bool SmsEnabled);

public sealed record BulkOutcomeVm(int Id, string Status);
public sealed record BulkDeactivateResultVm(int Requested, int Processed, IReadOnlyList<BulkOutcomeVm> Outcomes);

public sealed record CsvPreviewRowVm(int Row, string Col1, string Col2, string Col3, string Col4, string? Error);
public sealed record CsvRowErrorVm(int Row, string Error);
public sealed record CsvImportResultVm(
    bool Preview, int TotalRows, int ValidRows, int InvalidRows, int Imported, int Failed,
    bool ConfirmationRequired, string Policy, bool SetupEmailsSent, bool SmtpConfigured,
    IReadOnlyList<CsvPreviewRowVm> Rows, IReadOnlyList<CsvRowErrorVm> Errors, string? ErrorCsvBase64);

public sealed record CustomerCreatedResultVm(int Id, string Name, string Email, string Role, int? ZoneId, bool IsActive, bool SetupEmailSent, bool SmtpConfigured);

public sealed record ConsumptionReportVm(
    DateOnly From, DateOnly To, int? ZoneId, string? ZoneName, int? MeterId, string? MeterNumber,
    string Period, decimal TotalConsumption, IReadOnlyList<UsageDayVm> Daily, IReadOnlyList<UsagePointVm> Series);
public sealed record UsageDayVm(DateOnly Date, decimal ConsumptionKwh, int MetersReporting);

public sealed record EnterpriseZoneReportRowVm(int Id, string Name, int Customers, int ActiveMeters, decimal Consumption, decimal PreviousConsumption);
public sealed record UserStatusReportVm(int JoinedInYear, int Active, int Deactivated, IReadOnlyList<int> AvailableYears);
public sealed record EnterpriseReportVm(
    DateOnly From, DateOnly To, DateOnly PreviousFrom, DateOnly PreviousTo,
    int TotalCustomers, int ActiveUsers, int InactiveUsers, decimal TotalConsumption,
    IReadOnlyList<EnterpriseZoneReportRowVm> Zones, UserStatusReportVm UserStatus);

// Form models
public sealed class ZoneFormModel
{
    public int? Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Required, StringLength(100)] public string Location { get; set; } = "";
    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Enter a 6-digit pincode.")] public string Pincode { get; set; } = "";
    [StringLength(500)] public string Description { get; set; } = "";
    public bool IsActive { get; set; } = true;
    [Range(-90, 90)] public double? Latitude { get; set; }
    [Range(-180, 180)] public double? Longitude { get; set; }
    public int? AdminId { get; set; }
}

public sealed class CustomerFormModel
{
    public int? Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [StringLength(40)] public string Phone { get; set; } = "";
    [StringLength(250)] public string Address { get; set; } = "";
}

public sealed class MeterFormModel
{
    public int? Id { get; set; }
    [Required, StringLength(40)] public string Number { get; set; } = "";
    [Required, Range(1, int.MaxValue, ErrorMessage = "Select a customer.")] public int OwnerId { get; set; }
    [Required, StringLength(250)] public string Address { get; set; } = "";
    [Required] public DateOnly InstalledOn { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    [Required, StringLength(60)] public string TariffCategory { get; set; } = "Domestic";
    public bool IsActive { get; set; } = true;
}

public sealed class ZoneAdminFormModel
{
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [StringLength(40)] public string Phone { get; set; } = "";
    [StringLength(250)] public string Address { get; set; } = "";
    [Required, Range(1, int.MaxValue, ErrorMessage = "Select an active zone.")] public int ZoneId { get; set; }
}

public sealed class UserEditFormModel
{
    public int Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [StringLength(40)] public string Phone { get; set; } = "";
    [StringLength(250)] public string Address { get; set; } = "";
    [Required] public string Role { get; set; } = "";
    public int? ZoneId { get; set; }
}

public sealed class ProfileFormModel
{
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [StringLength(40)] public string Phone { get; set; } = "";
    [StringLength(250)] public string Address { get; set; } = "";
}

public sealed class ChangePasswordFormModel
{
    [Required] public string CurrentPassword { get; set; } = "";
    [Required, MinLength(8)] public string NewPassword { get; set; } = "";
    [Required, Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")] public string ConfirmPassword { get; set; } = "";
}

public sealed class ZoneSettingsFormModel
{
    public int ZoneId { get; set; }
    [Range(0.1, 100000)] public decimal HighConsumptionKwh { get; set; }
    [Range(0, 100000)] public decimal LowConsumptionKwh { get; set; }
    [Range(1, 1440)] public int AbnormalFrequencyMinutes { get; set; }
    [Range(1, 8760)] public int InactiveMeterHours { get; set; }
    public bool EmailEnabled { get; set; }
    public bool SmsEnabled { get; set; }
}

public sealed class EnterpriseSettingsFormModel
{
    [Range(1, 1200)] public int DataRetentionMonths { get; set; }
    [Range(5, 1440)] public int AutoLogoutMinutes { get; set; }
    [Range(1, 1200)] public int AuditRetentionMonths { get; set; }
    [Required, StringLength(100)] public string TimeZone { get; set; } = "Asia/Kolkata";
    [Required, StringLength(20)] public string Language { get; set; } = "en-IN";
    [Required, StringLength(10)] public string Currency { get; set; } = "INR";
    public bool EmailEnabled { get; set; }
    public bool SmsEnabled { get; set; }
}
