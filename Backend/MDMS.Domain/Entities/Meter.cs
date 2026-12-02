namespace MDMS.Domain.Entities;

public sealed class Meter
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public int OwnerId { get; set; }
    public string OwnerRole { get; private set; } = "Customer";
    public User Owner { get; set; } = null!;
    public string Address { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateOnly InstalledOn { get; set; }
    public string TariffCategory { get; set; } = string.Empty;
    public decimal LastReading { get; set; }
    public List<MeterReading> Readings { get; } = [];
}
