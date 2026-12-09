namespace MDMS.Domain.Entities;

public sealed class BulkCommandRequest
{
    public int Id { get; set; }
    public string CommandType { get; set; } = string.Empty;
    public int RequestedByUserId { get; set; }
    public User RequestedByUser { get; set; } = null!;
    public int TotalMeters { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<MeterCommand> Commands { get; } = [];
}
