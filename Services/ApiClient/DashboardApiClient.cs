using System.Net.Http.Json;
using MDMS.Web.Models;
namespace MDMS.Web.Services.ApiClient;
public sealed class DashboardApiClient(HttpClient http, ILogger<DashboardApiClient> logger)
{
    public async Task<DashboardVm> GetDashboardAsync(string role, CancellationToken ct = default)
    {
        var endpoint = role switch {
            "end-user" => "api/dashboard/end-user",
            "zone" => "api/dashboard/zone",
            _ => "api/dashboard/enterprise"
        };
        try
        {
            var data = await http.GetFromJsonAsync<DashboardVm>(endpoint, ct);
            if (data is not null) return data;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogWarning("Dashboard API unavailable; showing clearly labelled preview data. {Message}", ex.Message);
        }
        return DemoData.ForRole(role);
    }
    public async Task<List<AlertVm>> GetAlertsAsync(string role, CancellationToken ct = default)
    {
        try
        {
            var data = await http.GetFromJsonAsync<List<AlertVm>>("api/alerts", ct);
            if (data is not null) return data;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogWarning("Alerts API unavailable; showing preview data. {Message}", ex.Message);
        }
        return DemoData.ForRole(role).Alerts;
    }
}
internal static class DemoData
{
    public static DashboardVm ForRole(string role)
    {
        var enterprise = role == "enterprise";
        var zone = role == "zone";
        var vm = new DashboardVm {
            Role = enterprise ? "Enterprise Admin" : zone ? "Zone Admin" : "End-user",
            Scope = enterprise ? "Organisation overview" : zone ? "North Zone overview" : "Personal consumption",
            Greeting = "Good morning",
            UpdatedAt = DateTime.Now.ToString("dd MMM yyyy, hh:mm tt"),
            IsDemoData = true,
            MetricLabels = enterprise
                ? ["Total zones","Total meters","Critical alerts","Active consumers"]
                : zone ? ["Customers in zone","Meters in zone","Consumption this month","Open alerts"]
                : ["Current consumption","This month’s bill","Outstanding balance","Last payment"],
            MetricValues = enterprise ? ["04","1,284","08","2,416"] : zone ? ["624","318","84,290 kWh","12"] : ["4.8 kWh","₹ 2,450","₹ 1,200","₹ 1,850"],
            MetricHints = enterprise ? ["Across the organisation","All connected zones","Needs attention","Across all zones"]
                : zone ? ["Registered customers","Assigned to this zone","Compared with last month","3 critical · 9 warning"]
                : ["Today so far","Due 15 Dec 2026","Due amount","Paid on 08 Nov 2026"],
            ChartLabels = enterprise ? ["North","South","East","West"] : zone ? ["Mon","Tue","Wed","Thu","Fri","Sat","Sun"] : ["Mon","Tue","Wed","Thu","Fri","Sat","Sun"],
            ChartValues = enterprise ? [18200,14500,12800,9700] : zone ? [920,1120,980,1380,1260,840,760] : [5.2m,4.8m,6.1m,5.5m,4.2m,3.8m,4.8m],
            SecondaryLabels = ["Paid","Pending","Overdue"],
            SecondaryValues = [68,22,10],
            Alerts = [
                new(){Title="Unusually high consumption",Description="Consumption is 28% above the normal daily average.",Zone="North Zone",Severity="Critical",Time="10 min ago",Type="Consumption"},
                new(){Title="Payment due soon",Description="A monthly bill is due within the next 3 days.",Zone="South Zone",Severity="Warning",Time="42 min ago",Type="Billing"},
                new(){Title="Meter communication restored",Description="The meter is reporting readings again.",Zone="East Zone",Severity="Info",Time="2 hours ago",Type="Meter"},
                new(){Title="Scheduled maintenance",Description="Maintenance notice for the local distribution area.",Zone="West Zone",Severity="Warning",Time="Yesterday",Type="Maintenance"}
            ]
        };
        return vm;
    }
}
