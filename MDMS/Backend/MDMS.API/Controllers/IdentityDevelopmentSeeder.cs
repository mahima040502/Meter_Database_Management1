using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.API.Controllers;

public static class IdentityDevelopmentSeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<int>>>();

        foreach (var role in new[] { "EnterpriseAdmin", "ZoneAdmin", "Customer" })
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole<int>(role));
        }

        var password = configuration["Development:SeedPassword"] ?? "ChangeMe!2026";
        var coordinates = new Dictionary<string, (double Lat, double Lon)>
        {
            ["North Delhi"] = (28.6800, 77.2200),
            ["South Delhi"] = (28.5200, 77.2100),
            ["East Delhi"] = (28.6400, 77.2900),
            ["West Delhi"] = (28.6200, 77.0800)
        };

        var zones = await db.Zones.AsTracking().ToListAsync();
        foreach (var zone in zones)
        {
            if (coordinates.TryGetValue(zone.Name, out var point) && (zone.Latitude is null || zone.Longitude is null))
            {
                zone.Latitude = point.Lat;
                zone.Longitude = point.Lon;
            }
        }
        await db.SaveChangesAsync();

        var profiles = await db.Profiles.AsTracking().OrderBy(p => p.Id).ToListAsync();
        foreach (var profile in profiles)
        {
            var account = await users.FindByEmailAsync(profile.Email);
            if (account is null)
            {
                account = new IdentityUser<int>
                {
                    UserName = profile.Email,
                    Email = profile.Email,
                    EmailConfirmed = true,
                    LockoutEnabled = true
                };
                var result = await users.CreateAsync(account, password);
                if (!result.Succeeded)
                    throw new InvalidOperationException($"Could not provision development account {profile.Email}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
            }

            profile.IdentityUserId = account.Id;

            var existingRoles = await users.GetRolesAsync(account);
            foreach (var oldRole in existingRoles.Where(r => r != profile.Role))
                await users.RemoveFromRoleAsync(account, oldRole);
            if (!await users.IsInRoleAsync(account, profile.Role))
                await users.AddToRoleAsync(account, profile.Role);

            account.LockoutEnd = profile.IsActive ? null : DateTimeOffset.MaxValue;
            await users.UpdateAsync(account);
        }
        await db.SaveChangesAsync();

        if (!await db.UserInboxNotifications.AnyAsync())
        {
            var now = DateTime.UtcNow;
            var enterpriseAdmins = profiles.Where(p => p.Role == "EnterpriseAdmin" && p.IsActive).ToList();
            foreach (var admin in enterpriseAdmins)
            {
                db.UserInboxNotifications.AddRange(
                    new UserInboxNotification
                    {
                        RecipientId = admin.Id,
                        RecipientRole = "EnterpriseAdmin",
                        Type = "SystemStatus",
                        Message = "Organisation-wide Phase 2 access controls and audit logging are active.",
                        Timestamp = now.AddHours(-2),
                        IsRead = false
                    },
                    new UserInboxNotification
                    {
                        RecipientId = admin.Id,
                        RecipientRole = "EnterpriseAdmin",
                        Type = "ZoneSummary",
                        Message = "Monthly consumption and critical alert summaries are ready across all 4 zones.",
                        Timestamp = now.AddDays(-1),
                        IsRead = true
                    });
            }

            var zoneAdmins = profiles.Where(p => p.Role == "ZoneAdmin" && p.IsActive).ToList();
            foreach (var zAdmin in zoneAdmins)
            {
                var zoneName = zones.FirstOrDefault(z => z.Id == zAdmin.ZoneId)?.Name ?? $"Zone {zAdmin.ZoneId}";
                db.UserInboxNotifications.AddRange(
                    new UserInboxNotification
                    {
                        RecipientId = zAdmin.Id,
                        RecipientRole = "ZoneAdmin",
                        Type = "ZoneOperations",
                        Message = $"{zoneName}: Pending meter alerts require operational review.",
                        Timestamp = now.AddHours(-3),
                        IsRead = false
                    },
                    new UserInboxNotification
                    {
                        RecipientId = zAdmin.Id,
                        RecipientRole = "ZoneAdmin",
                        Type = "ZoneThreshold",
                        Message = $"{zoneName}: Alert threshold preferences loaded for Phase 2 operations.",
                        Timestamp = now.AddDays(-1),
                        IsRead = true
                    });
            }

            await db.SaveChangesAsync();
        }
    }
}
