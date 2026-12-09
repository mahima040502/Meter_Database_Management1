using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.QueryParameters;

public class PageQuery : PreviewQuery
{
    // With the maximum page size this also keeps the SQL OFFSET within Int32.
    [Range(1, 1_000_000)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 20;

    [StringLength(40)]
    public string? Sort { get; set; }

    [StringLength(120)]
    public string? Search { get; set; }

    public bool Descending { get; set; }
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling((double)TotalCount / PageSize);
}
