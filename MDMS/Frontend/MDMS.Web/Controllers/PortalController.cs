using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

/// <summary>Legacy route redirects kept for backwards compatibility; all role pages are served by ManagementController and AnalyticsController.</summary>
[Authorize]
public sealed class PortalController : Controller
{
    [HttpGet("/portal")]
    public IActionResult Index() => Redirect("/");
}
