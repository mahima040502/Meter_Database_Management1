using System.ComponentModel.DataAnnotations;
using MDMS.Application.QueryParameters;

namespace MDMS.Application.MeterManagementContracts;

public class StatusPageQuery : PageQuery
{
    public string? Status { get; set; }
}

public sealed class UserPageQuery : StatusPageQuery
{
    public string? Role { get; set; }
}

public sealed class BillPageQuery : StatusPageQuery
{
    public BillPageQuery() => Descending = true;
}

public sealed class AlertPageQuery : StatusPageQuery
{
    public AlertPageQuery() => Descending = true;
    public string? Severity { get; set; }
}

public sealed class NotificationPageQuery : PageQuery
{
    public NotificationPageQuery() => Descending = true;
    public bool? IsRead { get; set; }
}

public sealed class AuditPageQuery : StatusPageQuery, IValidatableObject
{
    public AuditPageQuery() => Descending = true;

    [Range(1, int.MaxValue)]
    public int? UserId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From > To)
            yield return new ValidationResult("From must be on or before To.", [nameof(From), nameof(To)]);
    }
}

public interface IMeterManagementQueries
{
    Task<PagedResult<ZoneDto>> GetZonesAsync(StatusPageQuery query, CancellationToken ct);
    Task<ZoneDto?> GetZoneAsync(int id, PreviewQuery query, CancellationToken ct);
    Task<PagedResult<UserDto>> GetCustomersAsync(StatusPageQuery query, CancellationToken ct);
    Task<CustomerDetailsDto?> GetCustomerAsync(int id, PreviewQuery query, CancellationToken ct);
    Task<PagedResult<UserDto>> GetUsersAsync(UserPageQuery query, CancellationToken ct);
    Task<PagedResult<MeterDto>> GetMetersAsync(StatusPageQuery query, CancellationToken ct);
    Task<MeterDto?> GetMeterAsync(int id, PreviewQuery query, CancellationToken ct);
    Task<PagedResult<BillDto>> GetBillsAsync(BillPageQuery query, CancellationToken ct);
    Task<BillDetailsDto?> GetBillAsync(int id, PreviewQuery query, CancellationToken ct);
    Task<PagedResult<AlertDto>> GetAlertsAsync(AlertPageQuery query, CancellationToken ct);
    Task<PagedResult<NotificationDto>> GetNotificationsAsync(NotificationPageQuery query, CancellationToken ct);
    Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(AuditPageQuery query, CancellationToken ct);
    Task<ZoneSettingsDto?> GetZoneSettingsAsync(PreviewQuery query, CancellationToken ct);
    Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(PreviewQuery query, CancellationToken ct);
    Task<ProfileDto?> GetProfileAsync(PreviewQuery query, CancellationToken ct);
}
