using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.QueryParameters;

// The MVC role switcher selects a view of synthetic data in Phase 1.
public class PreviewQuery
{
    public string? Scope { get; set; }

    [Range(1, int.MaxValue)]
    public int? ZoneId { get; set; }

    [Range(1, int.MaxValue)]
    public int? CustomerId { get; set; }

    public ReadScope Resolve(string defaultScope = "enterprise")
    {
        var scope = (Scope ?? defaultScope).Trim().ToLowerInvariant();
        return scope switch
        {
            "enterprise" => new(scope, ZoneId, CustomerId),
            "zone" => new(scope, ZoneId ?? 1, CustomerId),
            "end-user" when ZoneId is null => new(scope, null, CustomerId ?? 101),
            "end-user" => throw new QueryValidationException("An end-user preview accepts customerId only."),
            _ => throw new QueryValidationException("scope must be enterprise, zone or end-user.")
        };
    }

    public ReadScope ResolveFixed(string roleScope)
    {
        var scope = Resolve(roleScope);
        if (scope.Name != roleScope)
            throw new QueryValidationException($"This endpoint uses the {roleScope} preview.");
        if (roleScope == "zone" && CustomerId.HasValue)
            throw new QueryValidationException("A zone-wide preview accepts zoneId only.");
        if (roleScope == "enterprise" && (ZoneId.HasValue || CustomerId.HasValue))
            throw new QueryValidationException("An enterprise-wide preview covers all zones.");
        return scope;
    }
}

public sealed record ReadScope(string Name, int? ZoneId, int? CustomerId);

public sealed class QueryValidationException(string message) : Exception(message);
