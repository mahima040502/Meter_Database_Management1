namespace MDMS.Domain.Entities;

public sealed class UserNotificationPreference
{
    public int UserId { get; set; }
    public bool EmailEnabled { get; set; }
    public bool SmsEnabled { get; set; }
}
