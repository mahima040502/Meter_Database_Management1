using System.Net;
using System.Text.Json;
using MDMS.Web.Models;

namespace MDMS.Web.Services.ApiClient;

public sealed class DashboardApiClient(HttpClient http, ILogger<DashboardApiClient> logger)
{
    public async Task<DashboardVm> GetDashboardAsync(string role, string period = "week", CancellationToken ct = default)
    {
        var safePeriod = period is "day" or "week" or "month" or "year" ? period : "week";
        var endpoint = role switch
        {
            "end-user" => $"api/dashboard/end-user?period={safePeriod}",
            "zone" => $"api/dashboard/zone?period={safePeriod}",
            _ => $"api/dashboard/enterprise?period={safePeriod}"
        };

        try
        {
            using var response = await http.GetAsync(endpoint, ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new DashboardVm
                {
                    Role = role == "end-user" ? "End-user" : role == "zone" ? "Zone Admin" : "Enterprise Admin",
                    Scope = "Access restricted",
                    Period = safePeriod,
                    Error = response.StatusCode == HttpStatusCode.Unauthorized
                        ? "Session expired or unauthorized. Sign in again to load live dashboard data."
                        : "You do not have permission for this dashboard.",
                    UpdatedAt = DateTime.Now.ToString("dd MMM yyyy, hh:mm tt")
                };
            }
            response.EnsureSuccessStatusCode();
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return MapDashboard(document.RootElement, role, safePeriod);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Dashboard API unavailable for {Role}.", role);
            return new DashboardVm
            {
                Role = role == "end-user" ? "End-user" : role == "zone" ? "Zone Admin" : "Enterprise Admin",
                Scope = "Backend API unavailable",
                Period = safePeriod,
                Error = "Unable to load live dashboard metrics from MDMS.API. Verify the API is running and refresh.",
                UpdatedAt = DateTime.Now.ToString("dd MMM yyyy, hh:mm tt")
            };
        }
    }

    public async Task<(string? Json, string? Error, int StatusCode)> GetSeriesJsonAsync(string role, string period, CancellationToken ct = default)
    {
        var safePeriod = period is "day" or "week" or "month" or "year" ? period : "week";
        var endpoint = role switch
        {
            "end-user" => $"api/dashboard/end-user?period={safePeriod}",
            "zone" => $"api/dashboard/zone?period={safePeriod}",
            _ => $"api/dashboard/enterprise?period={safePeriod}"
        };

        try
        {
            using var response = await http.GetAsync(endpoint, ct);
            if (!response.IsSuccessStatusCode)
                return (null, $"Failed to load {safePeriod} series.", (int)response.StatusCode);

            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var consumption = Get(document.RootElement, "consumption");
            var points = Get(consumption, "points");
            var labels = new List<string>();
            var values = new List<decimal>();
            if (points.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in points.EnumerateArray())
                {
                    labels.Add(Read(p, "label") ?? "");
                    values.Add(ReadDecimal(p, "consumptionKwh") ?? 0m);
                }
            }
            return (JsonSerializer.Serialize(new { period = safePeriod, labels, values }), null, 200);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (null, "Backend API is unavailable.", 502);
        }
    }

    private static DashboardVm MapDashboard(JsonElement root, string role, string period)
    {
        var vm = new DashboardVm
        {
            IsDemoData = false,
            Period = period,
            UpdatedAt = DateTime.Now.ToString("dd MMM yyyy, hh:mm tt")
        };

        var statuses = ReadBillStatuses(root);
        vm.SecondaryLabels = statuses.Labels;
        vm.SecondaryValues = statuses.Counts;
        vm.SecondaryPercentages = statuses.Percentages;
        vm.TotalBills = statuses.Total;

        var series = Get(root, "consumption");
        vm.ChartLabels = ReadArray(series, "points", "label");
        vm.ChartValues = ReadDecimalArray(series, "points", "consumptionKwh");

        if (role == "end-user")
        {
            var customer = Read(root, "customerName") ?? "Customer";
            var zone = Read(root, "zoneName") ?? "Assigned zone";
            vm.Role = customer;
            vm.Scope = zone;
            vm.MetricLabels = ["Current consumption", "This month’s bill", "Outstanding balance", "Last payment"];
            vm.MetricValues = [
                Format(ReadDecimal(root, "currentMonthConsumptionKwh"), " kWh"),
                Format(ReadDecimal(root, "currentBill", "amount"), "₹ "),
                Format(ReadDecimal(root, "outstandingBalance"), "₹ "),
                Format(ReadDecimal(root, "lastPayment", "amount"), "₹ ")
            ];
            vm.MetricHints = ["Month to date", "Current seeded bill", "Outstanding amount", "Most recent payment"];

            var recentNotifs = Get(root, "recentNotifications");
            if (recentNotifs.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in recentNotifs.EnumerateArray())
                {
                    vm.Alerts.Add(new AlertVm
                    {
                        Title = Read(item, "type") ?? "Notification",
                        Description = Read(item, "message") ?? "",
                        Severity = ReadBool(item, "isRead") ? "Info" : "Warning",
                        Time = FormatUtc(Read(item, "timestamp")),
                        IsRead = ReadBool(item, "isRead"),
                        Type = Read(item, "type") ?? "Notification"
                    });
                }
            }
        }
        else if (role == "zone")
        {
            vm.Role = "Zone Admin";
            vm.Scope = Read(root, "zoneName") ?? "Zone overview";
            vm.MetricLabels = ["Active meters", "Avg daily usage", "Prior month avg", "Pending alerts"];
            vm.MetricValues = [
                Read(root, "activeMeters") ?? "0",
                Format(ReadDecimal(root, "monthToDateAverageDailyMeterKwh"), " kWh"),
                Format(ReadDecimal(root, "priorMonthAverageDailyMeterKwh"), " kWh"),
                Read(root, "pendingAlerts") ?? "0"
            ];
            vm.MetricHints = ["In assigned zone", "Month to date", "Previous month", "Awaiting review"];

            var recentAlerts = Get(root, "recentAlerts");
            if (recentAlerts.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in recentAlerts.EnumerateArray())
                {
                    vm.Alerts.Add(new AlertVm
                    {
                        Title = Read(item, "type") ?? "Alert",
                        Description = Read(item, "message") ?? "",
                        Zone = Read(item, "zoneName") ?? vm.Scope,
                        Severity = Read(item, "severity") ?? "Info",
                        Time = FormatUtc(Read(item, "timestamp")),
                        Type = Read(item, "type") ?? "Alert"
                    });
                }
            }
        }
        else
        {
            vm.Role = "Enterprise Admin";
            vm.Scope = "Organisation overview";
            vm.MetricLabels = ["Total zones", "Total meters", "Critical alerts", "Active / Inactive users"];
            var activeUsers = Read(root, "activeUsers") ?? "0";
            var inactiveUsers = Read(root, "inactiveUsers") ?? "0";
            vm.MetricValues = [
                Read(root, "totalZones") ?? "0",
                Read(root, "totalMeters") ?? "0",
                Read(root, "criticalAlerts") ?? "0",
                $"{activeUsers} / {inactiveUsers}"
            ];
            vm.MetricHints = ["Across the organisation", "All zones", "Needs attention", "User accounts"];

            var zones = Get(root, "consumptionByZone");
            if (zones.ValueKind == JsonValueKind.Array)
            {
                vm.ZoneLabels = zones.EnumerateArray().Select(x => Read(x, "zoneName") ?? "").ToArray();
                vm.ZoneValues = zones.EnumerateArray().Select(x => ReadDecimal(x, "averageDailyMeterKwh") ?? 0m).ToArray();
            }

            var recentAlerts = Get(root, "recentCriticalAlerts");
            if (recentAlerts.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in recentAlerts.EnumerateArray())
                {
                    vm.Alerts.Add(new AlertVm
                    {
                        Title = Read(item, "zoneName") ?? "Zone",
                        Description = Read(item, "message") ?? "",
                        Zone = Read(item, "zoneName") ?? "",
                        Severity = "Critical",
                        Time = FormatUtc(Read(item, "timestamp")),
                        Type = "Critical"
                    });
                }
            }
        }
        return vm;
    }

    private static (string[] Labels, decimal[] Counts, decimal[] Percentages, int Total) ReadBillStatuses(JsonElement root)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["Paid"] = 0,
            ["Pending"] = 0,
            ["Overdue"] = 0
        };
        var arr = Get(root, "billStatuses");
        if (arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var status = Read(item, "status");
                var count = (int)(ReadDecimal(item, "count") ?? 0);
                if (!string.IsNullOrWhiteSpace(status) && map.ContainsKey(status))
                    map[status] = count;
            }
        }
        var total = map.Values.Sum();
        decimal Pct(int c) => total == 0 ? 0m : Math.Round(c * 100m / total, 1);
        return (
            ["Paid", "Pending", "Overdue"],
            [map["Paid"], map["Pending"], map["Overdue"]],
            [Pct(map["Paid"]), Pct(map["Pending"]), Pct(map["Overdue"])],
            total
        );
    }

    private static JsonElement Get(JsonElement e, string property) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out var value) ? value : default;
    private static string? Read(JsonElement e, string property) { var v = Get(e, property); return v.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? null : v.ToString(); }
    private static decimal? ReadDecimal(JsonElement e, string property, string? child = null)
    {
        e = child is not null ? Get(Get(e, property), child) : Get(e, property);
        if (e.ValueKind == JsonValueKind.Number && e.TryGetDecimal(out var n)) return n;
        return null;
    }
    private static bool ReadBool(JsonElement e, string property) => Get(e, property).ValueKind == JsonValueKind.True;
    private static string[] ReadArray(JsonElement e, string array, string property) { var a = Get(e, array); return a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => Read(x, property) ?? "").ToArray() : []; }
    private static decimal[] ReadDecimalArray(JsonElement e, string array, string property) { var a = Get(e, array); return a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => ReadDecimal(x, property) ?? 0).ToArray() : []; }
    private static string Format(decimal? value, string suffix) => value is null ? "—" : suffix.StartsWith("₹") ? suffix + value.Value.ToString("N2") : value.Value.ToString("N2") + suffix;
    private static string FormatUtc(string? raw) => DateTime.TryParse(raw, out var dt) ? dt.ToUniversalTime().ToString("dd MMM, HH:mm") + " UTC" : raw ?? "";
}
