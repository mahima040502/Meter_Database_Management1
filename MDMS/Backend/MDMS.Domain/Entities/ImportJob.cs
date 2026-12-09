namespace MDMS.Domain.Entities;

public sealed class ImportJob
{
    public int Id { get; set; }
    public int ImportedByUserId { get; set; }
    public User ImportedByUser { get; set; } = null!;
    public int? ZoneId { get; set; }
    public string ImportType { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public int TotalRows { get; set; }
    public int ValidRows { get; set; }
    public int InvalidRows { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
}
