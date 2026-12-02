namespace MDMS.Domain.Entities;

public sealed class ZoneSettings
{
    public int ZoneId { get; set; }
    public decimal HighConsumptionKwh { get; set; }
    public decimal LowConsumptionKwh { get; set; }
    public int AbnormalFrequencyMinutes { get; set; }
    public int InactiveMeterHours { get; set; }
    public bool EmailEnabled { get; set; }
    public bool SmsEnabled { get; set; }
}
