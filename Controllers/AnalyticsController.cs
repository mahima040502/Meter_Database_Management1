using Microsoft.AspNetCore.Mvc;
using MDMS.Web.Services.ApiClient;
namespace MDMS.Web.Controllers;
public class AnalyticsController(DashboardApiClient api) : Controller
{
    private static string Normalize(string? role) => role?.ToLowerInvariant() switch {
        "end-user" or "user" => "end-user", "zone" or "zone-admin" => "zone", _ => "enterprise"
    };
    public async Task<IActionResult> Dashboard(string? role, CancellationToken ct)
    {
        var current = Normalize(role ?? Request.Query["role"]);
        ViewBag.RoleKey = current;
        ViewBag.Active = "Dashboard";
        return View(await api.GetDashboardAsync(current, ct));
    }
    public async Task<IActionResult> Alerts(string? role, string filter = "all", CancellationToken ct = default)
    {
        var current = Normalize(role ?? Request.Query["role"]);
        var alerts = await api.GetAlertsAsync(current, ct);
        ViewBag.RoleKey = current; ViewBag.Active = "Alerts"; ViewBag.Filter = filter;
        if (filter == "unread") alerts = alerts.Where(a => !a.IsRead).ToList();
        return View(alerts);
    }
    public IActionResult Reports(string? role)
    {
        ViewBag.RoleKey = Normalize(role); ViewBag.Active = "Reports";
        return View();
    }
    public IActionResult Error() => View("Error");
}
