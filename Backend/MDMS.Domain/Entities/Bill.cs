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
    public List<BillDay> Days { get; } = [];
}
