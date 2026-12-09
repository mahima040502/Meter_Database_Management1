using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MDMS.Infrastructure.Phase2Operations;

public sealed partial class Phase2ManagementService(
    ApplicationDbContext db,
    UserManager<IdentityUser<int>> identity,
    IAnalyticsQueries analytics,
    IEmailDeliveryService emailService,
    IConfiguration config) : IPhase2ManagementService
{
    private IQueryable<User> ScopedCustomers(CallerContext caller) =>
        db.Profiles.AsNoTracking().Where(x => x.Role == MdmsRoles.Customer && (caller.IsEnterprise || x.ZoneId == caller.ZoneId));

    private static string CsvCell(string? value)
    {
        value ??= string.Empty;
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0]))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static byte[] BuildCsvBytes(string header, IEnumerable<string[]> rows)
    {
        var sb = new StringBuilder(header).Append("\r\n");
        foreach (var row in rows)
            sb.AppendLine(string.Join(",", row.Select(CsvCell)));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private async Task AuditAsync(CallerContext caller, string action, string resource, string status = "Success", CancellationToken ct = default)
    {
        if (caller.ProfileId <= 0)
            return;

        var now = DateTime.UtcNow;
        db.AuditLogs.Add(new AuditLog
        {
            UserId = caller.ProfileId,
            Action = action,
            Resource = resource,
            Status = status,
            Timestamp = now
        });

        db.UserInboxNotifications.Add(new UserInboxNotification
        {
            RecipientId = caller.ProfileId,
            RecipientRole = caller.Role,
            Type = "ActionCompleted",
            Message = $"{action}: {resource}",
            Timestamp = now
        });

        if (caller.IsZoneAdmin)
        {
            var enterpriseIds = await db.Profiles.AsNoTracking()
                .Where(u => u.Role == MdmsRoles.EnterpriseAdmin && u.IsActive)
                .Select(u => u.Id)
                .ToListAsync(ct);

            foreach (var recipientId in enterpriseIds)
            {
                db.UserInboxNotifications.Add(new UserInboxNotification
                {
                    RecipientId = recipientId,
                    RecipientRole = MdmsRoles.EnterpriseAdmin,
                    Type = "ZoneActivity",
                    Message = $"{action}: {resource}",
                    Timestamp = now
                });
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<bool> SendAccountSetupAsync(IdentityUser<int> account, CancellationToken ct)
    {
        if (!emailService.IsConfigured || string.IsNullOrWhiteSpace(account.Email))
            return false;

        var token = await identity.GeneratePasswordResetTokenAsync(account);
        var encoded = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(token));
        var frontend = (config["Frontend:BaseUrl"] ?? "http://localhost:5080").TrimEnd('/');
        var url = $"{frontend}/reset-password?email={Uri.EscapeDataString(account.Email)}&token={Uri.EscapeDataString(encoded)}";
        return await emailService.SendAsync(
            account.Email,
            "Set up your MDMS account",
            $"<p>Your MDMS account has been provisioned. Set your password using this single-use link:</p><p><a href=\"{url}\">Set password</a></p>",
            ct);
    }

    private string GenerateInitialPassword()
    {
        var env = config["ASPNETCORE_ENVIRONMENT"] ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        return string.Equals(env, "Development", StringComparison.OrdinalIgnoreCase)
            ? config["Development:SeedPassword"] ?? "ChangeMe!2026"
            : Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)) + "aA1!";
    }
}
