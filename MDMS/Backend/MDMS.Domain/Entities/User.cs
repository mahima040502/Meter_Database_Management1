namespace MDMS.Domain.Entities;

public sealed class User
{
    public int Id { get; set; }
    public int? IdentityUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public int? ZoneId { get; set; }
    public Zone? Zone { get; set; }
    public bool IsActive { get; set; }
    public DateOnly JoinedOn { get; set; }
    public List<Meter> Meters { get; } = [];
}
