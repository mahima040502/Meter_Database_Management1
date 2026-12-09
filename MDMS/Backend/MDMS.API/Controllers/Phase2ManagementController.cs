using System.Security.Claims;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.UsageAnalyticsContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class Phase2ManagementController(IPhase2ManagementService service) : ControllerBase
{
    private CallerContext Caller()
    {
        int profileId = int.TryParse(User.FindFirstValue("profile_id"), out var id) ? id : 0;
        int? zoneId = int.TryParse(User.FindFirstValue("zone_id"), out var zid) ? zid : null;
        string role = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
        return new CallerContext(profileId, role, zoneId);
    }

    private IActionResult ToActionResult<T>(ServiceResult<T> result, Func<T, string>? createdLocation = null)
    {
        if (result.Succeeded)
        {
            return result.StatusCode switch
            {
                201 when createdLocation is not null => Created(createdLocation(result.Value!), result.Value),
                204 => NoContent(),
                _ => Ok(result.Value)
            };
        }

        return result.StatusCode switch
        {
            401 => Unauthorized(new { message = result.ErrorMessage ?? "Unauthorized." }),
            403 => StatusCode(403, new { message = result.ErrorMessage ?? "Forbidden." }),
            404 => NotFound(new { message = result.ErrorMessage ?? "Record not found." }),
            409 => Conflict(new { message = result.ErrorMessage ?? "Conflict." }),
            _ => BadRequest(new { message = result.ErrorMessage ?? "Validation failed.", errors = result.Errors })
        };
    }

    private IActionResult ToFileResult(ServiceResult<FileDownloadDto> result)
    {
        if (!result.Succeeded)
            return ToActionResult(result);
        var file = result.Value!;
        return File(file.Content, file.ContentType, file.FileName);
    }

    // --- Zones ---
    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("zones")]
    public async Task<IActionResult> Zones(
        [FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string sortBy = "name", [FromQuery] bool descending = false, CancellationToken ct = default) =>
        ToActionResult(await service.GetZonesAsync(Caller(), search, status, page, pageSize, sortBy, descending, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("zones/{id:int}")]
    public async Task<IActionResult> ZoneDetails(int id, CancellationToken ct) =>
        ToActionResult(await service.GetZoneAsync(Caller(), id, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpPost("zones")]
    public async Task<IActionResult> CreateZone(ZoneInput input, CancellationToken ct) =>
        ToActionResult(await service.CreateZoneAsync(Caller(), input, ct), z => $"/api/zones/{z.Id}");

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpPut("zones/{id:int}")]
    public async Task<IActionResult> UpdateZone(int id, ZoneInput input, CancellationToken ct) =>
        ToActionResult(await service.UpdateZoneAsync(Caller(), id, input, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpPatch("zones/{id:int}/status")]
    public async Task<IActionResult> ZoneStatus(int id, StatusInput input, CancellationToken ct) =>
        ToActionResult(await service.SetZoneStatusAsync(Caller(), id, input.IsActive, ct));

    // --- Customers ---
    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("customers")]
    public async Task<IActionResult> Customers(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] int? zoneId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string sortBy = "name", [FromQuery] bool descending = false, CancellationToken ct = default) =>
        ToActionResult(await service.GetCustomersAsync(Caller(), search, status, zoneId, page, pageSize, sortBy, descending, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("customers/{id:int}")]
    public async Task<IActionResult> CustomerDetails(int id, CancellationToken ct) =>
        ToActionResult(await service.GetCustomerAsync(Caller(), id, ct));

    [Authorize(Roles = MdmsRoles.ZoneAdmin), HttpPost("customers")]
    public async Task<IActionResult> CreateCustomer(CustomerInput input, CancellationToken ct) =>
        ToActionResult(await service.CreateCustomerAsync(Caller(), input, ct), c => $"/api/customers/{c.Id}");

    [Authorize(Roles = MdmsRoles.ZoneAdmin), HttpPut("customers/{id:int}")]
    public async Task<IActionResult> UpdateCustomer(int id, CustomerInput input, CancellationToken ct) =>
        ToActionResult(await service.UpdateCustomerAsync(Caller(), id, input, ct));

    [Authorize(Roles = MdmsRoles.ZoneAdmin), HttpPatch("customers/{id:int}/status")]
    public async Task<IActionResult> CustomerStatus(int id, StatusInput input, CancellationToken ct) =>
        ToActionResult(await service.SetCustomerStatusAsync(Caller(), id, input.IsActive, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("exports/customers")]
    public async Task<IActionResult> ExportCustomers([FromQuery] string? search, [FromQuery] string? status, [FromQuery] int? zoneId, CancellationToken ct) =>
        ToFileResult(await service.ExportCustomersCsvAsync(Caller(), search, status, zoneId, ct));

    // --- Meters ---
    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("meters")]
    public async Task<IActionResult> Meters(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] int? zoneId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string sortBy = "number", [FromQuery] bool descending = false, CancellationToken ct = default) =>
        ToActionResult(await service.GetMetersAsync(Caller(), search, status, zoneId, page, pageSize, sortBy, descending, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("meters/{id:int}")]
    public async Task<IActionResult> MeterDetails(int id, CancellationToken ct) =>
        ToActionResult(await service.GetMeterAsync(Caller(), id, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpPost("meters")]
    public async Task<IActionResult> CreateMeter(MeterInput input, CancellationToken ct) =>
        ToActionResult(await service.CreateMeterAsync(Caller(), input, ct), m => $"/api/meters/{m.Id}");

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpPut("meters/{id:int}")]
    public async Task<IActionResult> UpdateMeter(int id, MeterInput input, CancellationToken ct) =>
        ToActionResult(await service.UpdateMeterAsync(Caller(), id, input, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpPatch("meters/{id:int}/status")]
    public async Task<IActionResult> MeterStatus(int id, StatusInput input, CancellationToken ct) =>
        ToActionResult(await service.SetMeterStatusAsync(Caller(), id, input.IsActive, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpPost("meters/bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateMeters(BulkStatusInput input, CancellationToken ct) =>
        ToActionResult(await service.BulkDeactivateMetersAsync(Caller(), input, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("exports/meters")]
    public async Task<IActionResult> ExportMeters([FromQuery] string? search, [FromQuery] string? status, [FromQuery] int? zoneId, CancellationToken ct) =>
        ToFileResult(await service.ExportMetersCsvAsync(Caller(), search, status, zoneId, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin + "," + MdmsRoles.Customer), HttpGet("meters/{id:int}/readings")]
    public async Task<IActionResult> MeterReadings(
        int id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? interval,
        [FromQuery] string? search, [FromQuery] string? sort, [FromQuery] bool descending = true,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        ToActionResult(await service.GetMeterReadingsAsync(Caller(), id, new ReadingListQuery
        {
            From = from, To = to, Interval = interval, Search = search, Sort = sort,
            Descending = descending, Page = page, PageSize = pageSize
        }, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin + "," + MdmsRoles.Customer), HttpGet("meters/{id:int}/usage")]
    public async Task<IActionResult> MeterUsage(
        int id, [FromQuery] string? period, [FromQuery] DateOnly? asOf,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default) =>
        ToActionResult(await service.GetMeterUsageAsync(Caller(), id, new MeterUsageQuery
        {
            Period = period, AsOf = asOf, From = from, To = to
        }, ct));

    // --- Users ---
    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("users")]
    public async Task<IActionResult> Users(
        [FromQuery] string? search, [FromQuery] string? role, [FromQuery] int? zoneId, [FromQuery] string? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string sortBy = "name", [FromQuery] bool descending = false, CancellationToken ct = default) =>
        ToActionResult(await service.GetUsersAsync(Caller(), search, role, zoneId, status, page, pageSize, sortBy, descending, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("users/{id:int}")]
    public async Task<IActionResult> UserDetails(int id, CancellationToken ct) =>
        ToActionResult(await service.GetUserAsync(Caller(), id, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpPost("users/zone-admins")]
    public async Task<IActionResult> CreateZoneAdmin(ZoneAdminInput input, CancellationToken ct) =>
        ToActionResult(await service.CreateZoneAdminAsync(Caller(), input, ct), u => $"/api/users/{u.Id}");

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpPut("users/{id:int}")]
    public async Task<IActionResult> UpdateUser(int id, UserUpdateInput input, CancellationToken ct) =>
        ToActionResult(await service.UpdateUserAsync(Caller(), id, input, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpPatch("users/{id:int}/status")]
    public async Task<IActionResult> UserStatus(int id, StatusInput input, CancellationToken ct) =>
        ToActionResult(await service.SetUserStatusAsync(Caller(), id, input.IsActive, ct));

    // --- CSV Imports ---
    [Authorize(Roles = MdmsRoles.ZoneAdmin)]
    [Consumes("multipart/form-data")]
    [HttpPost("imports/customers")]
    [RequestSizeLimit(5_000_000)]
    public async Task<IActionResult> ImportCustomers(IFormFile file, [FromQuery] bool confirm = false, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Upload a CSV file." });
        await using var stream = file.OpenReadStream();
        return ToActionResult(await service.ImportCustomersCsvAsync(Caller(), stream, file.FileName, confirm, ct));
    }

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin)]
    [Consumes("multipart/form-data")]
    [HttpPost("imports/meters")]
    [RequestSizeLimit(5_000_000)]
    public async Task<IActionResult> ImportMeters(IFormFile file, [FromQuery] bool confirm = false, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Upload a CSV file." });
        await using var stream = file.OpenReadStream();
        return ToActionResult(await service.ImportMetersCsvAsync(Caller(), stream, file.FileName, confirm, ct));
    }

    // --- Customer Self-Service ---
    [Authorize(Roles = MdmsRoles.Customer), HttpGet("me/meters")]
    public async Task<IActionResult> MyMeters(CancellationToken ct) =>
        ToActionResult(await service.GetMyMetersAsync(Caller(), ct));

    [Authorize(Roles = MdmsRoles.Customer), HttpGet("me/bills")]
    public async Task<IActionResult> MyBills(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? month,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string sortBy = "month", [FromQuery] bool descending = true, CancellationToken ct = default) =>
        ToActionResult(await service.GetMyBillsAsync(Caller(), search, status, month, page, pageSize, sortBy, descending, ct));

    [Authorize(Roles = MdmsRoles.Customer), HttpGet("me/bills/{id:int}")]
    public async Task<IActionResult> MyBill(int id, CancellationToken ct) =>
        ToActionResult(await service.GetMyBillAsync(Caller(), id, ct));

    [Authorize(Roles = MdmsRoles.Customer + "," + MdmsRoles.ZoneAdmin + "," + MdmsRoles.EnterpriseAdmin), HttpGet("bills")]
    public async Task<IActionResult> Bills(
        [FromQuery] string? search, [FromQuery] string? status, [FromQuery] string? month,
        [FromQuery] int? zoneId, [FromQuery] int? customerId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string sortBy = "month", [FromQuery] bool descending = true, CancellationToken ct = default) =>
        ToActionResult(await service.GetBillsAsync(Caller(), search, status, month, zoneId, customerId, page, pageSize, sortBy, descending, ct));

    [Authorize(Roles = MdmsRoles.Customer + "," + MdmsRoles.ZoneAdmin + "," + MdmsRoles.EnterpriseAdmin), HttpGet("bills/{id:int}")]
    public async Task<IActionResult> Bill(int id, CancellationToken ct) =>
        ToActionResult(await service.GetBillAsync(Caller(), id, ct));

    [Authorize(Roles = MdmsRoles.Customer + "," + MdmsRoles.ZoneAdmin + "," + MdmsRoles.EnterpriseAdmin), HttpGet("bills/{id:int}/pdf")]
    public async Task<IActionResult> BillPdf(int id, CancellationToken ct) =>
        ToFileResult(await service.GetBillPdfAsync(Caller(), id, ct));

    // --- Alerts & Audit Logs ---
    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("alerts")]
    public async Task<IActionResult> Alerts(
        [FromQuery] string? search, [FromQuery] string? severity, [FromQuery] string? status, [FromQuery] int? zoneId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string sortBy = "timestamp", [FromQuery] bool descending = true, CancellationToken ct = default) =>
        ToActionResult(await service.GetAlertsAsync(Caller(), search, severity, status, zoneId, page, pageSize, sortBy, descending, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("audit-logs")]
    public async Task<IActionResult> AuditLogs(
        [FromQuery] string? search, [FromQuery] int? userId, [FromQuery] string? actionFilter,
        [FromQuery] string? resource, [FromQuery] string? status, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] string sortBy = "timestamp", [FromQuery] bool descending = true, CancellationToken ct = default) =>
        ToActionResult(await service.GetAuditLogsAsync(Caller(), search, userId, actionFilter, resource, status, from, to, page, pageSize, sortBy, descending, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("reports/audit-logs")]
    public async Task<IActionResult> ExportAuditLogsCsv(
        [FromQuery] string? search, [FromQuery] int? userId, [FromQuery] string? actionFilter,
        [FromQuery] string? resource, [FromQuery] string? status, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default) =>
        ToFileResult(await service.ExportAuditLogsCsvAsync(Caller(), search, userId, actionFilter, resource, status, from, to, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("reports/audit-logs/pdf")]
    public async Task<IActionResult> ExportAuditLogsPdf(
        [FromQuery] string? search, [FromQuery] int? userId, [FromQuery] string? actionFilter,
        [FromQuery] string? resource, [FromQuery] string? status, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default) =>
        ToFileResult(await service.ExportAuditLogsPdfAsync(Caller(), search, userId, actionFilter, resource, status, from, to, ct));

    // --- Notifications ---
    [HttpGet("notifications")]
    public async Task<IActionResult> Notifications([FromQuery] bool unreadOnly = false, CancellationToken ct = default) =>
        ToActionResult(await service.GetNotificationsAsync(Caller(), unreadOnly, ct));

    [HttpGet("notifications/unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken ct) =>
        Ok(new { count = (await service.GetUnreadNotificationCountAsync(Caller(), ct)).Value });

    [HttpPatch("notifications/{id:int}/read")]
    public async Task<IActionResult> ReadNotification(int id, CancellationToken ct) =>
        ToActionResult(await service.MarkNotificationReadAsync(Caller(), id, ct));

    [HttpPost("notifications/read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken ct) =>
        ToActionResult(await service.MarkAllNotificationsReadAsync(Caller(), ct));

    // --- Profile & Settings ---
    [HttpGet("settings/profile")]
    public async Task<IActionResult> Profile(CancellationToken ct) =>
        ToActionResult(await service.GetProfileAsync(Caller(), ct));

    [HttpPut("settings/profile")]
    public async Task<IActionResult> UpdateProfile(ProfileUpdateInput input, CancellationToken ct) =>
        ToActionResult(await service.UpdateProfileAsync(Caller(), input, ct));

    [HttpGet("settings/preferences")]
    public async Task<IActionResult> GetPreferences(CancellationToken ct) =>
        ToActionResult(await service.GetPreferencesAsync(Caller(), ct));

    [HttpPut("settings/preferences")]
    public async Task<IActionResult> PutPreferences(NotificationPreferenceInput input, CancellationToken ct) =>
        ToActionResult(await service.UpdatePreferencesAsync(Caller(), input, ct));

    [Authorize(Roles = MdmsRoles.ZoneAdmin), HttpGet("settings/zone")]
    public async Task<IActionResult> GetZoneSettings(CancellationToken ct) =>
        ToActionResult(await service.GetZoneSettingsAsync(Caller(), ct));

    [Authorize(Roles = MdmsRoles.ZoneAdmin), HttpPut("settings/zone")]
    public async Task<IActionResult> PutZoneSettings(ZoneSettingsInput input, CancellationToken ct) =>
        ToActionResult(await service.UpdateZoneSettingsAsync(Caller(), input, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("settings/enterprise")]
    public async Task<IActionResult> EnterpriseSettings(CancellationToken ct) =>
        ToActionResult(await service.GetEnterpriseSettingsAsync(Caller(), ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpPut("settings/enterprise")]
    public async Task<IActionResult> PutEnterpriseSettings(EnterpriseSettingsInput input, CancellationToken ct) =>
        ToActionResult(await service.UpdateEnterpriseSettingsAsync(Caller(), input, ct));

    // --- Map & Dashboards ---
    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("map/zones")]
    public async Task<IActionResult> MapZones(CancellationToken ct) =>
        ToActionResult(await service.GetMapZonesAsync(Caller(), ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("dashboard/enterprise")]
    public async Task<IActionResult> EnterpriseDashboard([FromQuery] string? period = "week", CancellationToken ct = default) =>
        ToActionResult(await service.GetEnterpriseDashboardAsync(Caller(), period, ct));

    [Authorize(Roles = MdmsRoles.ZoneAdmin), HttpGet("dashboard/zone")]
    public async Task<IActionResult> ZoneDashboard([FromQuery] string? period = "week", CancellationToken ct = default) =>
        ToActionResult(await service.GetZoneDashboardAsync(Caller(), period, ct));

    [Authorize(Roles = MdmsRoles.Customer), HttpGet("dashboard/end-user")]
    public async Task<IActionResult> CustomerDashboard([FromQuery] string? period = "week", CancellationToken ct = default) =>
        ToActionResult(await service.GetEndUserDashboardAsync(Caller(), period, ct));

    // --- Reports ---
    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("reports/consumption")]
    public async Task<IActionResult> ConsumptionReport(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? meterId, [FromQuery] int? zoneId,
        [FromQuery] string? period = "week", CancellationToken ct = default) =>
        ToActionResult(await service.GetConsumptionReportAsync(Caller(), from, to, meterId, zoneId, period, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("reports/consumption/csv")]
    public async Task<IActionResult> ConsumptionCsv(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? meterId, [FromQuery] int? zoneId, [FromQuery] string? period = "week", CancellationToken ct = default) =>
        ToFileResult(await service.ExportConsumptionCsvAsync(Caller(), from, to, meterId, zoneId, period, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin + "," + MdmsRoles.ZoneAdmin), HttpGet("reports/consumption/pdf")]
    public async Task<IActionResult> ConsumptionPdf(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? meterId, [FromQuery] int? zoneId, [FromQuery] string? period = "week", CancellationToken ct = default) =>
        ToFileResult(await service.ExportConsumptionPdfAsync(Caller(), from, to, meterId, zoneId, period, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("reports/enterprise")]
    public async Task<IActionResult> EnterpriseReport(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] int? year, CancellationToken ct = default) =>
        ToActionResult(await service.GetEnterpriseReportAsync(Caller(), from, to, year, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("reports/enterprise/csv")]
    public async Task<IActionResult> EnterpriseReportCsv([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default) =>
        ToFileResult(await service.ExportEnterpriseReportCsvAsync(Caller(), from, to, ct));

    [Authorize(Roles = MdmsRoles.EnterpriseAdmin), HttpGet("reports/enterprise/pdf")]
    public async Task<IActionResult> EnterpriseReportPdf([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default) =>
        ToFileResult(await service.ExportEnterpriseReportPdfAsync(Caller(), from, to, ct));
}
