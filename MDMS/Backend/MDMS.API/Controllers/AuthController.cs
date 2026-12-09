using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MDMS.Application.Phase2Contracts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    UserManager<IdentityUser<int>> users,
    SignInManager<IdentityUser<int>> signIn,
    ApplicationDbContext db,
    IEmailDeliveryService emailService,
    IConfiguration config,
    ILogger<AuthController> logger) : ControllerBase
{
    public sealed record LoginRequest(string Email, string Password);
    public sealed record LoginResponse(string AccessToken, DateTime ExpiresAtUtc, string Name, string Email, string Role, int? ZoneId, int ProfileId);
    public sealed record ForgotRequest(string Email);
    public sealed record ResetRequest(string Email, string Token, string NewPassword);
    public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

    [AllowAnonymous, HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(request.Password))
            return Unauthorized(new { message = "Email and password are required." });

        var account = await users.FindByEmailAsync(email);
        if (account is null)
            return Unauthorized(new { message = "Invalid email or password." });

        var passwordCheck = await signIn.CheckPasswordSignInAsync(account, request.Password, lockoutOnFailure: true);
        if (passwordCheck.IsLockedOut)
            return Unauthorized(new { message = "Account is temporarily locked or deactivated." });
        if (!passwordCheck.Succeeded)
            return Unauthorized(new { message = "Invalid email or password." });

        var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(x => x.IdentityUserId == account.Id, ct);
        if (profile is null || !profile.IsActive)
            return Unauthorized(new { message = "This account is inactive or not provisioned." });

        if (profile.ZoneId is int assignedZone && !await db.Zones.AnyAsync(z => z.Id == assignedZone && z.IsActive, ct))
            return Unauthorized(new { message = "The assigned zone is inactive." });

        var roles = await users.GetRolesAsync(account);
        var role = roles.FirstOrDefault();
        if (role is null || !string.Equals(profile.Role, role, StringComparison.Ordinal))
            return StatusCode(403, new { message = "Account role configuration is invalid." });

        var jwt = config.GetSection("Jwt");
        var key = config["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
            return Problem("JWT signing key is not configured.", statusCode: 500);

        var issuer = string.IsNullOrWhiteSpace(jwt["Issuer"]) ? "MDMS.API" : jwt["Issuer"]!;
        var audience = string.IsNullOrWhiteSpace(jwt["Audience"]) ? "MDMS.Web" : jwt["Audience"]!;
        var expiry = DateTime.UtcNow.AddMinutes(int.TryParse(jwt["AccessTokenMinutes"], out var mins) ? Math.Clamp(mins, 5, 60) : 15);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, account.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("profile_id", profile.Id.ToString()),
            new(ClaimTypes.Role, role)
        };
        if (profile.ZoneId.HasValue)
            claims.Add(new Claim("zone_id", profile.ZoneId.Value.ToString()));

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        var token = new JwtSecurityToken(
            issuer,
            audience,
            claims,
            notBefore: DateTime.UtcNow,
            expires: expiry,
            signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));

        db.AuditLogs.Add(new AuditLog
        {
            UserId = profile.Id,
            Action = "Login",
            Resource = $"User/{profile.Id}",
            Status = "Success",
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        return Ok(new LoginResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiry,
            profile.Name,
            profile.Email,
            role,
            profile.ZoneId,
            profile.Id));
    }

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (int.TryParse(User.FindFirstValue("profile_id"), out var profileId) && profileId > 0)
        {
            db.AuditLogs.Add(new AuditLog
            {
                UserId = profileId,
                Action = "Logout",
                Resource = $"User/{profileId}",
                Status = "Success",
                Timestamp = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    [AllowAnonymous, HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotRequest request, CancellationToken ct)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        var smtpConfigured = emailService.IsConfigured;

        if (!string.IsNullOrWhiteSpace(email))
        {
            var account = await users.FindByEmailAsync(email);
            var profile = account is not null
                ? await db.Profiles.AsNoTracking().SingleOrDefaultAsync(x => x.IdentityUserId == account.Id, ct)
                : null;

            if (account is not null && account.EmailConfirmed && profile is { IsActive: true } && smtpConfigured)
            {
                var token = await users.GeneratePasswordResetTokenAsync(account);
                var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
                var frontend = (config["Frontend:BaseUrl"] ?? "http://localhost:5080").TrimEnd('/');
                var link = $"{frontend}/reset-password?email={Uri.EscapeDataString(account.Email!)}&token={Uri.EscapeDataString(encoded)}";
                var sent = await emailService.SendAsync(
                    account.Email!,
                    "MDMS password reset",
                    $"<p>Use this single-use link to reset your MDMS password. It expires in 2 hours.</p><p><a href=\"{link}\">Reset password</a></p>",
                    ct);
                if (!sent)
                    logger.LogWarning("Password reset email delivery failed via SMTP.");
            }
            else if (!smtpConfigured)
            {
                logger.LogWarning("Forgot password requested while SMTP is not configured.");
            }
        }

        // Prevent email enumeration while remaining honest about whether SMTP delivery is configured.
        return Ok(new
        {
            emailDeliveryConfigured = smtpConfigured,
            message = smtpConfigured
                ? "If the account exists and is active, password reset instructions have been sent."
                : "SMTP email delivery is not configured in this environment, so no reset email was sent. Configure Smtp User Secrets to enable email delivery."
        });
    }

    [AllowAnonymous, HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetRequest request, CancellationToken ct)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        var account = await users.FindByEmailAsync(email);
        if (account is null)
            return BadRequest(new { message = "Invalid or expired reset request." });

        var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(x => x.IdentityUserId == account.Id, ct);
        if (profile is null || !profile.IsActive)
            return BadRequest(new { message = "This account is inactive and cannot reset its password." });

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
        }
        catch
        {
            return BadRequest(new { message = "Invalid or expired reset request." });
        }

        var result = await users.ResetPasswordAsync(account, token, request.NewPassword);
        if (!result.Succeeded)
            return BadRequest(new { message = string.Join(" ", result.Errors.Select(x => x.Description)), errors = result.Errors.Select(x => x.Description) });

        db.AuditLogs.Add(new AuditLog
        {
            UserId = profile.Id,
            Action = "ResetPassword",
            Resource = $"User/{profile.Id}",
            Status = "Success",
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        return Ok(new { message = "Password updated successfully." });
    }

    [Authorize, HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue("profile_id"), out var id))
            return Unauthorized();

        var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (profile is null || !profile.IsActive || profile.IdentityUserId is not int identityId)
            return Unauthorized();

        var account = await users.FindByIdAsync(identityId.ToString());
        if (account is null)
            return Unauthorized();

        var result = await users.ChangePasswordAsync(account, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
            return BadRequest(new { message = string.Join(" ", result.Errors.Select(x => x.Description)), errors = result.Errors.Select(x => x.Description) });

        db.AuditLogs.Add(new AuditLog
        {
            UserId = profile.Id,
            Action = "ChangePassword",
            Resource = $"User/{profile.Id}",
            Status = "Success",
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        return Ok(new { message = "Password changed successfully." });
    }
}
