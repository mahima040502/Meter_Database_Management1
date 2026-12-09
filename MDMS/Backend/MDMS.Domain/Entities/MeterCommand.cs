namespace MDMS.Domain.Entities;

public sealed class MeterCommand
{
    public int Id { get; set; }
    public int BulkCommandRequestId { get; set; }
    public BulkCommandRequest BulkCommandRequest { get; set; } = null!;
    public int MeterId { get; set; }
    public Meter Meter { get; set; } = null!;
    public string CommandType { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public string? ResultPayload { get; set; }
    public int RetryCount { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
