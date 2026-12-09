using System.Security.Claims;
using MDMS.Web.Services.ApiClient;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class AccountController(AuthApiClient authApi) : Controller
{
    [AllowAnonymous, HttpGet("/")]
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(RoleDashboardPath(User.FindFirstValue(ClaimTypes.Role)));
        return Redirect("/login");
    }

    [AllowAnonymous, HttpGet("/login")]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(RoleDashboardPath(User.FindFirstValue(ClaimTypes.Role)));
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [AllowAnonymous, ValidateAntiForgeryToken, HttpPost("/login")]
    public async Task<IActionResult> Login(string email, string password, bool rememberMe, string? returnUrl, CancellationToken ct)
    {
        ViewBag.ReturnUrl = returnUrl;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            ViewBag.Error = "Please enter both email and password.";
            return View();
        }

        var (result, error) = await authApi.LoginAsync(email.Trim(), password, ct);
        if (result is null)
        {
            ViewBag.Error = error ?? "Sign in failed.";
            return View();
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, result.ProfileId.ToString()),
            new(ClaimTypes.Name, result.Name),
            new(ClaimTypes.Email, result.Email),
            new(ClaimTypes.Role, result.Role),
            new("profile_id", result.ProfileId.ToString()),
            new("mdms_access_token", result.AccessToken)
        };
        if (result.ZoneId.HasValue)
            claims.Add(new Claim("zone_id", result.ZoneId.Value.ToString()));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = result.ExpiresAtUtc,
                AllowRefresh = true
            });

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        return Redirect(RoleDashboardPath(result.Role));
    }

    [Authorize, ValidateAntiForgeryToken, HttpPost("/logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await authApi.LogoutAsync(ct);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/login");
    }

    [AllowAnonymous, HttpGet("/forgot-password")]
    public IActionResult ForgotPassword() => View();

    [AllowAnonymous, ValidateAntiForgeryToken, HttpPost("/forgot-password")]
    public async Task<IActionResult> ForgotPassword(string email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            ViewBag.Error = "Enter a valid email address.";
            return View();
        }

        var (result, error) = await authApi.ForgotAsync(email.Trim(), ct);
        if (error is not null)
        {
            ViewBag.Error = error;
            return View();
        }

        TempData["ForgotStatus"] = result?.Message ?? "Password reset request processed.";
        TempData["SmtpConfigured"] = result?.EmailDeliveryConfigured ?? false;
        return RedirectToAction(nameof(CheckEmail));
    }

    [AllowAnonymous, HttpGet("/check-email")]
    public IActionResult CheckEmail()
    {
        ViewBag.StatusMessage = TempData["ForgotStatus"] as string
            ?? "If an active account matches the email address provided, reset instructions have been processed.";
        ViewBag.SmtpConfigured = TempData["SmtpConfigured"] is true;
        return View();
    }

    [AllowAnonymous, HttpGet("/reset-password")]
    public IActionResult ResetPassword(string? email, string? token)
    {
        ViewBag.Email = email ?? string.Empty;
        ViewBag.Token = token ?? string.Empty;
        return View();
    }

    [AllowAnonymous, ValidateAntiForgeryToken, HttpPost("/reset-password")]
    public async Task<IActionResult> ResetPassword(string email, string token, string password, string confirmPassword, CancellationToken ct)
    {
        ViewBag.Email = email;
        ViewBag.Token = token;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            ViewBag.Error = "Email and reset token are required.";
            return View();
        }
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        {
            ViewBag.Error = "Password must contain at least 8 characters.";
            return View();
        }
        if (password != confirmPassword)
        {
            ViewBag.Error = "Passwords do not match.";
            return View();
        }

        var error = await authApi.ResetAsync(email.Trim(), token.Trim(), password, ct);
        if (error is not null)
        {
            ViewBag.Error = error;
            return View();
        }

        return RedirectToAction(nameof(PasswordUpdated));
    }

    [AllowAnonymous, HttpGet("/password-updated")]
    public IActionResult PasswordUpdated() => View();

    [AllowAnonymous, HttpGet("/access-denied")]
    public IActionResult AccessDenied() => View();

    [AllowAnonymous, HttpGet("/maintenance")]
    public IActionResult Maintenance() => View();

    private static string RoleDashboardPath(string? role) => role switch
    {
        "Customer" => "/user/dashboard",
        "ZoneAdmin" => "/zone/dashboard",
        _ => "/enterprise/dashboard"
    };
}
