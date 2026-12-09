using MDMS.Application.Phase2Contracts;
using MDMS.Application.QueryParameters;
using MDMS.Application.MeterManagementContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;


// Legacy Phase 1 read-only endpoints preserved under /api/legacy for Enterprise Admin diagnostics.
[ApiController]
[Authorize(Roles = MdmsRoles.EnterpriseAdmin)]
[Route("api/legacy")]
public sealed class AlertsAndAuditController(IMeterManagementQueries queries) : ControllerBase
{
    [HttpGet("alerts")]
    public Task<PagedResult<AlertDto>> GetAlerts([FromQuery] AlertPageQuery query, CancellationToken ct) =>
        queries.GetAlertsAsync(query, ct);

    [HttpGet("notifications")]
    public Task<PagedResult<NotificationDto>> GetNotifications([FromQuery] NotificationPageQuery query, CancellationToken ct) =>
        queries.GetNotificationsAsync(query, ct);

    [HttpGet("audit-logs")]
    public Task<PagedResult<AuditLogDto>> GetAuditLogs([FromQuery] AuditPageQuery query, CancellationToken ct) =>
        queries.GetAuditLogsAsync(query, ct);
}
