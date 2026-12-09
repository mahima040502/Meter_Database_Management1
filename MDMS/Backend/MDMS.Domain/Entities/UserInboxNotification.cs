namespace MDMS.Domain.Entities;

public sealed class UserInboxNotification
{
    public int Id { get; set; }
    public int RecipientId { get; set; }
    public string RecipientRole { get; set; } = string.Empty;
    public User Recipient { get; set; } = null!;
    public string Type { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public bool IsRead { get; set; }
}
