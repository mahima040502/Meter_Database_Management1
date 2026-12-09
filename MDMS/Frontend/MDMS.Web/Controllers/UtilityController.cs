using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class UtilityController : Controller
{
    [Route("/utility/not-found")]
    public IActionResult NotFoundPage() { Response.StatusCode = 404; return View("NotFound"); }
}
