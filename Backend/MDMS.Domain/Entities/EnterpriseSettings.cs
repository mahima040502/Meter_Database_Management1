namespace MDMS.Domain.Entities;

public sealed class EnterpriseSettings
{
    public int Id { get; set; }
    public int DataRetentionMonths { get; set; }
    public int AutoLogoutMinutes { get; set; }
    public int AuditRetentionMonths { get; set; }
    public string TimeZone { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public bool EmailEnabled { get; set; }
    public bool SmsEnabled { get; set; }
}
