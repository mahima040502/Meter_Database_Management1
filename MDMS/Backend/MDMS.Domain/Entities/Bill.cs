namespace MDMS.Domain.Entities;

public sealed class Bill
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string CustomerRole { get; private set; } = "Customer";
    public User Customer { get; set; } = null!;
    public DateOnly Month { get; set; }
    public decimal Amount { get; set; }
    public DateOnly DueDate { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateOnly? PaidOn { get; set; }
    public int? MeterId { get; set; }
    public Meter? Meter { get; set; }
    public string? BillingPeriod { get; set; }
    public decimal? OpeningReading { get; set; }
    public decimal? ClosingReading { get; set; }
    public decimal? Consumption { get; set; }
    public decimal? TariffPerKwh { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<BillDay> Days { get; } = [];
    public List<PaymentTransaction> PaymentTransactions { get; } = [];
}
