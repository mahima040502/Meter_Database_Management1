namespace MDMS.Domain.Entities;

public sealed class Notification
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string CustomerRole { get; private set; } = "Customer";
    public User Customer { get; set; } = null!;
    public string Type { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public bool IsRead { get; set; }
}
