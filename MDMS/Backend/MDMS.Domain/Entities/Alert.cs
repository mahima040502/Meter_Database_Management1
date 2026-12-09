namespace MDMS.Domain.Entities;

public sealed class Alert
{
    public int Id { get; set; }
    public int ZoneId { get; set; }
    public Zone Zone { get; set; } = null!;
    public string Severity { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public int? MeterId { get; set; }
    public Meter? Meter { get; set; }
    public decimal? Consumption { get; set; }
    public decimal? Threshold { get; set; }
    public string? BillingPeriod { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
