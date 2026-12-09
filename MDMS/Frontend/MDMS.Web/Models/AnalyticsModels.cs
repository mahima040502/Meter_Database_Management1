namespace MDMS.Web.Models;

public class DashboardVm
{
    public string Role { get; set; } = "Enterprise Admin";
    public string Scope { get; set; } = "Organisation overview";
    public string Greeting { get; set; } = "Welcome";
    public string UpdatedAt { get; set; } = "Just now";
    public string Period { get; set; } = "week";
    public string[] MetricLabels { get; set; } = [];
    public string[] MetricValues { get; set; } = [];
    public string[] MetricHints { get; set; } = [];
    public string[] ChartLabels { get; set; } = [];
    public decimal[] ChartValues { get; set; } = [];
    public string[] ZoneLabels { get; set; } = [];
    public decimal[] ZoneValues { get; set; } = [];
    public string[] SecondaryLabels { get; set; } = ["Paid", "Pending", "Overdue"];
    public decimal[] SecondaryValues { get; set; } = [0, 0, 0];
    public decimal[] SecondaryPercentages { get; set; } = [0, 0, 0];
    public int TotalBills { get; set; }
    public List<AlertVm> Alerts { get; set; } = [];
    public bool IsDemoData { get; set; }
    public string? Error { get; set; }
}

public class AlertVm
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Zone { get; set; } = "";
    public string Severity { get; set; } = "Warning";
    public string Time { get; set; } = "";
    public bool IsRead { get; set; }
    public string Type { get; set; } = "Alert";
}
