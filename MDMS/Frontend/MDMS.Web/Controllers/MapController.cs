using MDMS.Web.Services.ApiClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Roles = "EnterpriseAdmin,ZoneAdmin")]
public sealed class MapController(ManagementApiClient api) : Controller
{
    [HttpGet("/map/zones")]
    public async Task<IActionResult> Zones(CancellationToken ct)
    {
        var (json, error, statusCode) = await api.GetRawJsonAsync("api/map/zones", ct);
        if (error is not null)
            return StatusCode(statusCode, new { message = error });
        return Content(json ?? "[]", "application/json");
    }
}
