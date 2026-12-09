using System.Security.Claims;
using MDMS.Web.Models;
using MDMS.Web.Services.ApiClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize]
public sealed class AnalyticsController(
    DashboardApiClient dashboardApi,
    ManagementApiClient api,
    IConfiguration config) : Controller
{
    private string CurrentRoleKey() => User.FindFirstValue(ClaimTypes.Role) switch
    {
        "Customer" => "end-user",
        "ZoneAdmin" => "zone",
        _ => "enterprise"
    };

    [HttpGet("/user/dashboard")]
    [Authorize(Roles = "Customer")]
    public Task<IActionResult> UserDashboard([FromQuery] string period = "week", CancellationToken ct = default) =>
        RenderDashboardAsync("end-user", period, ct);

    [HttpGet("/zone/dashboard")]
    [Authorize(Roles = "ZoneAdmin")]
    public Task<IActionResult> ZoneDashboard([FromQuery] string period = "week", CancellationToken ct = default) =>
        RenderDashboardAsync("zone", period, ct);

    [HttpGet("/enterprise/dashboard")]
    [Authorize(Roles = "EnterpriseAdmin")]
    public Task<IActionResult> EnterpriseDashboard([FromQuery] string period = "week", CancellationToken ct = default) =>
        RenderDashboardAsync("enterprise", period, ct);

    [HttpGet("/Analytics/Dashboard")]
    public Task<IActionResult> Dashboard([FromQuery] string period = "week", CancellationToken ct = default) =>
        RenderDashboardAsync(CurrentRoleKey(), period, ct);

    private async Task<IActionResult> RenderDashboardAsync(string roleKey, string period, CancellationToken ct)
    {
        ViewBag.RoleKey = roleKey;
        ViewBag.Active = "Dashboard";
        ViewBag.GoogleMapsApiKey = config["Maps:GoogleApiKey"] ?? string.Empty;
        var vm = await dashboardApi.GetDashboardAsync(roleKey, period, ct);
        return View("Dashboard", vm);
    }

    [HttpGet("/analytics/series")]
    public async Task<IActionResult> Series([FromQuery] string period = "week", CancellationToken ct = default)
    {
        var (json, error, statusCode) = await dashboardApi.GetSeriesJsonAsync(CurrentRoleKey(), period, ct);
        if (error is not null)
            return StatusCode(statusCode, new { message = error });
        return Content(json ?? "{}", "application/json");
    }

    [Authorize(Roles = "ZoneAdmin")]
    [HttpGet("/zone/reports")]
    public Task<IActionResult> ZoneReports(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? meterId, [FromQuery] string period = "week", CancellationToken ct = default) =>
        RenderReportsAsync("zone", from, to, meterId, null, period, ct);

    [Authorize(Roles = "EnterpriseAdmin")]
    [HttpGet("/enterprise/reports")]
    public Task<IActionResult> EnterpriseReports(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? meterId, [FromQuery] int? zoneId, [FromQuery] string period = "week", CancellationToken ct = default) =>
        RenderReportsAsync("enterprise", from, to, meterId, zoneId, period, ct);

    [Authorize(Roles = "EnterpriseAdmin,ZoneAdmin")]
    [HttpGet("/Analytics/Reports")]
    public Task<IActionResult> Reports(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? meterId, [FromQuery] int? zoneId, [FromQuery] string period = "week", CancellationToken ct = default) =>
        RenderReportsAsync(CurrentRoleKey(), from, to, meterId, zoneId, period, ct);

    private async Task<IActionResult> RenderReportsAsync(
        string roleKey, DateOnly? from, DateOnly? to, int? meterId, int? zoneId, string period, CancellationToken ct)
    {
        var safePeriod = period is "day" or "week" or "month" or "year" ? period : "week";
        ViewBag.RoleKey = roleKey;
        ViewBag.Active = "Reports & Analytics";
        ViewBag.GoogleMapsApiKey = config["Maps:GoogleApiKey"] ?? string.Empty;

        var qs = new List<string> { $"period={Uri.EscapeDataString(safePeriod)}" };
        if (from.HasValue) qs.Add($"from={from.Value:yyyy-MM-dd}");
        if (to.HasValue) qs.Add($"to={to.Value:yyyy-MM-dd}");
        if (meterId.HasValue) qs.Add($"meterId={meterId.Value}");
        if (roleKey == "enterprise" && zoneId.HasValue) qs.Add($"zoneId={zoneId.Value}");

        var consumptionRes = await api.GetAsync<ConsumptionReportVm>($"api/reports/consumption?{string.Join("&", qs)}", ct);
        var metersRes = await api.GetAsync<PagedDto<MeterItemVm>>($"api/meters?page=1&pageSize=100{(roleKey == "enterprise" && zoneId.HasValue ? $"&zoneId={zoneId.Value}" : "")}", ct);

        EnterpriseReportVm? enterpriseReport = null;
        IReadOnlyList<ZoneItemVm> zones = [];
        if (roleKey == "enterprise")
        {
            var entQs = new List<string>();
            if (from.HasValue) entQs.Add($"from={from.Value:yyyy-MM-dd}");
            if (to.HasValue) entQs.Add($"to={to.Value:yyyy-MM-dd}");
            var entUrl = entQs.Count > 0 ? $"api/reports/enterprise?{string.Join("&", entQs)}" : "api/reports/enterprise";
            enterpriseReport = (await api.GetAsync<EnterpriseReportVm>(entUrl, ct)).Data;
            zones = (await api.GetAsync<PagedDto<ZoneItemVm>>("api/zones?page=1&pageSize=100", ct)).Data?.Items ?? [];
        }

        ViewBag.ConsumptionReport = consumptionRes.Data;
        ViewBag.EnterpriseReport = enterpriseReport;
        ViewBag.Meters = metersRes.Data?.Items ?? [];
        ViewBag.Zones = zones;
        ViewBag.SelectedFrom = from ?? consumptionRes.Data?.From;
        ViewBag.SelectedTo = to ?? consumptionRes.Data?.To;
        ViewBag.SelectedMeterId = meterId;
        ViewBag.SelectedZoneId = zoneId;
        ViewBag.SelectedPeriod = safePeriod;
        ViewBag.Error = consumptionRes.Error;

        return View("Reports");
    }

    [Authorize(Roles = "EnterpriseAdmin,ZoneAdmin")]
    [HttpGet("/analytics/reports/download")]
    public async Task<IActionResult> DownloadReport(
        [FromQuery] string kind, [FromQuery] string format,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? meterId, [FromQuery] int? zoneId, [FromQuery] string period = "week", CancellationToken ct = default)
    {
        var roleKey = CurrentRoleKey();
        var qs = new List<string>();
        if (from.HasValue) qs.Add($"from={from.Value:yyyy-MM-dd}");
        if (to.HasValue) qs.Add($"to={to.Value:yyyy-MM-dd}");

        string endpoint;
        if (string.Equals(kind, "enterprise", StringComparison.OrdinalIgnoreCase))
        {
            if (roleKey != "enterprise") return Forbid();
            endpoint = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase)
                ? "api/reports/enterprise/pdf"
                : "api/reports/enterprise/csv";
        }
        else
        {
            if (meterId.HasValue) qs.Add($"meterId={meterId.Value}");
            if (roleKey == "enterprise" && zoneId.HasValue) qs.Add($"zoneId={zoneId.Value}");
            qs.Add($"period={Uri.EscapeDataString(period)}");
            endpoint = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase)
                ? "api/reports/consumption/pdf"
                : "api/reports/consumption/csv";
        }

        var url = qs.Count > 0 ? $"{endpoint}?{string.Join("&", qs)}" : endpoint;
        var file = await api.DownloadAsync(url, ct);
        if (file.Content is null)
        {
            TempData["Error"] = file.Error ?? "Could not generate report.";
            return Redirect(roleKey == "enterprise" ? "/enterprise/reports" : "/zone/reports");
        }
        return File(file.Content, file.ContentType ?? "application/octet-stream", file.FileName ?? "report");
    }

    [AllowAnonymous]
    public IActionResult Error() => View("Error");
}
