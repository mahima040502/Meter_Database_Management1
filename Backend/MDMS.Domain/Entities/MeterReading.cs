namespace MDMS.Domain.Entities;

public sealed class MeterReading
{
    public int Id { get; set; }
    public int MeterId { get; set; }
    public Meter Meter { get; set; } = null!;
    public DateTime Timestamp { get; set; }
    public decimal Reading { get; set; }
    public decimal Consumption { get; set; }
    public string Interval { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
}
