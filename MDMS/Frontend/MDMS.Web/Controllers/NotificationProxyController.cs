using MDMS.Web.Services.ApiClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize]
public sealed class NotificationProxyController(ManagementApiClient api) : Controller
{
    [HttpGet("/notifications/unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken ct)
    {
        var (json, error, _) = await api.GetRawJsonAsync("api/notifications/unread-count", ct);
        if (error is not null)
            return Ok(new { count = 0 });
        return Content(json ?? "{\"count\":0}", "application/json");
    }

    [HttpGet("/notifications/recent")]
    public async Task<IActionResult> Recent(CancellationToken ct)
    {
        var (json, error, statusCode) = await api.GetRawJsonAsync("api/notifications?unreadOnly=false", ct);
        if (error is not null)
            return StatusCode(statusCode, new { message = error });
        return Content(json ?? "[]", "application/json");
    }

    [HttpPost("/notifications/{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct)
    {
        var error = await api.PatchEmptyAsync($"api/notifications/{id}/read", ct);
        return error is null ? Ok(new { ok = true }) : BadRequest(new { message = error });
    }

    [HttpPost("/notifications/read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        var error = await api.PostEmptyAsync("api/notifications/read-all", ct);
        return error is null ? Ok(new { ok = true }) : BadRequest(new { message = error });
    }
}
