using MDMS.Application.QueryParameters;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.PostgreSql;

public static class QueryPaginationExtensions
{
    public static async Task<PagedResult<T>> ToPageAsync<T>(
        this IQueryable<T> orderedQuery, PageQuery page, CancellationToken ct)
    {
        var total = await orderedQuery.CountAsync(ct);
        var offset = (page.Page - 1) * page.PageSize;
        var items = offset >= total
            ? new List<T>()
            : await orderedQuery.Skip(offset).Take(page.PageSize).ToListAsync(ct);
        return new(items, page.Page, page.PageSize, total);
    }
}
