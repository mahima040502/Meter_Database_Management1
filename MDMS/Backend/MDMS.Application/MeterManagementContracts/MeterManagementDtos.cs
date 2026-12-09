namespace MDMS.Application.MeterManagementContracts;

public sealed record ZoneDto(
    int Id, string Name, string Location, string Pincode, string Description, bool IsActive,
    int? AdminId, string? AdminName, int MeterCount, int CustomerCount);

public sealed record UserDto(
    int Id, string Name, string Email, string Phone, string Role, int? ZoneId, string? ZoneName,
    bool IsActive, DateOnly JoinedOn, int MeterCount);

public sealed record CustomerDetailsDto(UserDto Customer, string Address, IReadOnlyList<MeterDto> Meters);

public sealed record MeterDto(
    int Id, string Number, int OwnerId, string OwnerName, int ZoneId, string ZoneName, string Address,
    bool IsActive, DateOnly InstalledOn, string TariffCategory, decimal LastReading);

public sealed record BillDto(
    int Id, int CustomerId, DateOnly Month, decimal Amount, DateOnly DueDate, string Status, DateOnly? PaidOn);

public sealed record BillDayDto(DateOnly Date, decimal Reading, decimal Consumption, decimal Cost);

public sealed record BillDetailsDto(BillDto Bill, IReadOnlyList<BillDayDto> Days);

public sealed record AlertDto(
    int Id, int ZoneId, string ZoneName, string Type, string Severity, string Status, string Message, DateTime Timestamp);

public sealed record NotificationDto(
    int Id, int CustomerId, string Type, string Message, DateTime Timestamp, bool IsRead);

public sealed record AuditLogDto(
    int Id, int UserId, string UserName, string Action, string Resource, string Status, DateTime Timestamp);

public sealed record ZoneSettingsDto(
    int ZoneId, decimal HighConsumptionKwh, decimal LowConsumptionKwh,
    int AbnormalFrequencyMinutes, int InactiveMeterHours, bool EmailEnabled, bool SmsEnabled);

public sealed record EnterpriseSettingsDto(
    int DataRetentionMonths, int AutoLogoutMinutes, int AuditRetentionMonths,
    string TimeZone, string Language, string Currency, bool EmailEnabled, bool SmsEnabled);

public sealed record ProfileDto(UserDto User, bool EmailEnabled, bool SmsEnabled);
