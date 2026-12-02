using Microsoft.AspNetCore.Mvc;
namespace MDMS.Web.Controllers;
public class AccountController : Controller
{
    [HttpGet("/login")] public IActionResult Login() => View();
    [HttpPost("/login")] public IActionResult Login(string email, string password, bool rememberMe)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        { ViewBag.Error = "Please enter both email and password."; return View(); }
        // Phase 1: UI prototype only. No credential verification or session is created.
        return RedirectToAction("Dashboard", "Analytics", new { role = "enterprise" });
    }
    [HttpGet("/forgot-password")] public IActionResult ForgotPassword() => View();
    [HttpPost("/forgot-password")] public IActionResult ForgotPassword(string email)
    { if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) { ViewBag.Error = "Enter a valid email address."; return View(); } return RedirectToAction(nameof(CheckEmail)); }
    [HttpGet("/check-email")] public IActionResult CheckEmail() => View();
    [HttpGet("/reset-password/{token?}")] public IActionResult ResetPassword() => View();
    [HttpPost("/reset-password/{token?}")] public IActionResult ResetPassword(string password, string confirmPassword)
    { if (string.IsNullOrWhiteSpace(password) || password.Length < 8) { ViewBag.Error = "Password must contain at least 8 characters."; return View(); } if (password != confirmPassword) { ViewBag.Error = "Passwords do not match."; return View(); } return RedirectToAction(nameof(PasswordUpdated)); }
    [HttpGet("/password-updated")] public IActionResult PasswordUpdated() => View();
    [HttpGet("/access-denied")] public IActionResult AccessDenied() => View();
    [HttpGet("/maintenance")] public IActionResult Maintenance() => View();
}
