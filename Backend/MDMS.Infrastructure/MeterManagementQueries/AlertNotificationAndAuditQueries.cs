using MDMS.Application.QueryParameters;
using MDMS.Application.MeterManagementContracts;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.MeterManagementQueries;

public sealed partial class MeterManagementQueries
{
    public Task<PagedResult<AlertDto>> GetAlertsAsync(AlertPageQuery query, CancellationToken ct)
    {
        var scope = query.Resolve();
        RequireOrganizationScope(scope);
        RejectCustomerFilter(scope);
        var alerts = db.Alerts.AsNoTracking();
        if (scope.ZoneId.HasValue)
            alerts = alerts.Where(a => a.ZoneId == scope.ZoneId);
        var severity = Allowed(query.Severity, "severity", "Info", "Warning", "Critical");
        if (severity != null)
            alerts = alerts.Where(a => a.Severity == severity);
        var status = Allowed(query.Status, "status", "Pending", "Resolved");
        if (status != null)
            alerts = alerts.Where(a => a.Status == status);
        if (SearchTerm(query) is string term)
            alerts = alerts.Where(a => a.Message.ToLower().Contains(term) || a.Type.ToLower().Contains(term));
        var ordered = Allowed(query.Sort, "sort", "timestamp", "id", "severity", "status") switch
        {
            "id" => Order(alerts, a => a.Id, query.Descending),
            "severity" => Order(alerts, a => a.Severity == "Critical" ? 3 : a.Severity == "Warning" ? 2 : 1, query.Descending),
            "status" => Order(alerts, a => a.Status, query.Descending),
            _ => Order(alerts, a => a.Timestamp, query.Descending)
        };
        return ordered.ThenBy(a => a.Id).Select(a =>
            new AlertDto(a.Id, a.ZoneId, a.Zone.Name, a.Type, a.Severity, a.Status, a.Message, a.Timestamp))
            .ToPageAsync(query, ct);
    }

    public Task<PagedResult<NotificationDto>> GetNotificationsAsync(NotificationPageQuery query, CancellationToken ct)
    {
        var scope = query.ResolveFixed("end-user");
        var notifications = db.Notifications.AsNoTracking().Where(n => n.CustomerId == scope.CustomerId);
        if (query.IsRead is bool isRead)
            notifications = notifications.Where(n => n.IsRead == isRead);
        if (SearchTerm(query) is string term)
            notifications = notifications.Where(n => n.Type.ToLower().Contains(term) || n.Message.ToLower().Contains(term));
        var ordered = Allowed(query.Sort, "sort", "timestamp", "id", "type") switch
        {
            "id" => Order(notifications, n => n.Id, query.Descending),
            "type" => Order(notifications, n => n.Type, query.Descending),
            _ => Order(notifications, n => n.Timestamp, query.Descending)
        };
        return ordered.ThenBy(n => n.Id).Select(n =>
            new NotificationDto(n.Id, n.CustomerId, n.Type, n.Message, n.Timestamp, n.IsRead))
            .ToPageAsync(query, ct);
    }

    public Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(AuditPageQuery query, CancellationToken ct)
    {
        var scope = query.ResolveFixed("enterprise");
        RequireEnterpriseWide(scope);
        var logs = db.AuditLogs.AsNoTracking();
        if (query.UserId.HasValue)
            logs = logs.Where(l => l.UserId == query.UserId);
        var status = Allowed(query.Status, "status", "Success", "Failure");
        if (status != null)
            logs = logs.Where(l => l.Status == status);
        if (query.From is DateOnly from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            logs = logs.Where(l => l.Timestamp >= start);
        }
        if (query.To is DateOnly to && to < DateOnly.MaxValue)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            logs = logs.Where(l => l.Timestamp < end);
        }
        if (SearchTerm(query) is string term)
            logs = logs.Where(l => l.Action.ToLower().Contains(term) || l.Resource.ToLower().Contains(term)
                || l.User.Name.ToLower().Contains(term));
        var ordered = Allowed(query.Sort, "sort", "timestamp", "id", "user", "status") switch
        {
            "id" => Order(logs, l => l.Id, query.Descending),
            "user" => Order(logs, l => l.User.Name, query.Descending),
            "status" => Order(logs, l => l.Status, query.Descending),
            _ => Order(logs, l => l.Timestamp, query.Descending)
        };
        return ordered.ThenBy(l => l.Id).Select(l =>
            new AuditLogDto(l.Id, l.UserId, l.User.Name, l.Action, l.Resource, l.Status, l.Timestamp))
            .ToPageAsync(query, ct);
    }
}
