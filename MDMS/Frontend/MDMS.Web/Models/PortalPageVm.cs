namespace MDMS.Web.Models;

public sealed class PortalPageVm
{
    public string Title { get; init; } = "MDMS";
    public string RoleKey { get; init; } = "enterprise";
    public string Active { get; init; } = "";
    public string Endpoint { get; init; } = "";
    public string? JsonData { get; init; }
    public string? Error { get; init; }
    public bool IsAvailable => Error is null && JsonData is not null;
}
