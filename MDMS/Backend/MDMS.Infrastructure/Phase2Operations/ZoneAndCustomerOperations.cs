using System.Text.RegularExpressions;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.QueryParameters;
using MDMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Phase2Operations;

public sealed partial class Phase2ManagementService
{
    public async Task<ServiceResult<PagedResult<ZoneListItemDto>>> GetZonesAsync(
        CallerContext caller, string? search, string? status, int page, int pageSize, string sortBy, bool descending, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<PagedResult<ZoneListItemDto>>.Forbidden();

        var q = db.Zones.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(z => z.Name.ToLower().Contains(term) || z.Location.ToLower().Contains(term) || z.Pincode.Contains(term));
        }
        if (string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
            q = q.Where(z => z.IsActive);
        else if (string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase))
            q = q.Where(z => !z.IsActive);

        var total = await q.CountAsync(ct);
        IOrderedQueryable<Zone> ordered = ((sortBy ?? "name").ToLowerInvariant(), descending) switch
        {
            ("id", false) => q.OrderBy(z => z.Id),
            ("id", true) => q.OrderByDescending(z => z.Id),
            ("location", false) => q.OrderBy(z => z.Location),
            ("location", true) => q.OrderByDescending(z => z.Location),
            ("status", false) => q.OrderBy(z => z.IsActive),
            ("status", true) => q.OrderByDescending(z => z.IsActive),
            (_, true) => q.OrderByDescending(z => z.Name),
            _ => q.OrderBy(z => z.Name)
        };

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var items = await ordered.ThenBy(z => z.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(z => new ZoneListItemDto(
                z.Id,
                z.Name,
                z.Location,
                z.Pincode,
                z.Description,
                z.IsActive,
                z.Latitude,
                z.Longitude,
                z.Users.Where(u => u.Role == MdmsRoles.ZoneAdmin).Select(u => (int?)u.Id).FirstOrDefault(),
                z.Users.Where(u => u.Role == MdmsRoles.ZoneAdmin).Select(u => u.Name).FirstOrDefault(),
                z.Users.Count(u => u.Role == MdmsRoles.Customer),
                z.Users.SelectMany(u => u.Meters).Count(),
                z.Users.SelectMany(u => u.Meters).Count(m => m.IsActive)))
            .ToListAsync(ct);

        return ServiceResult<PagedResult<ZoneListItemDto>>.Ok(new PagedResult<ZoneListItemDto>(items, safePage, safeSize, total));
    }

    public async Task<ServiceResult<ZoneListItemDto>> GetZoneAsync(CallerContext caller, int id, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<ZoneListItemDto>.Forbidden();

        var item = await db.Zones.AsNoTracking()
            .Where(z => z.Id == id)
            .Select(z => new ZoneListItemDto(
                z.Id,
                z.Name,
                z.Location,
                z.Pincode,
                z.Description,
                z.IsActive,
                z.Latitude,
                z.Longitude,
                z.Users.Where(u => u.Role == MdmsRoles.ZoneAdmin).Select(u => (int?)u.Id).FirstOrDefault(),
                z.Users.Where(u => u.Role == MdmsRoles.ZoneAdmin).Select(u => u.Name).FirstOrDefault(),
                z.Users.Count(u => u.Role == MdmsRoles.Customer),
                z.Users.SelectMany(u => u.Meters).Count(),
                z.Users.SelectMany(u => u.Meters).Count(m => m.IsActive)))
            .SingleOrDefaultAsync(ct);

        return item is null ? ServiceResult<ZoneListItemDto>.NotFound() : ServiceResult<ZoneListItemDto>.Ok(item);
    }

    public async Task<ServiceResult<ZoneListItemDto>> CreateZoneAsync(CallerContext caller, ZoneInput input, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<ZoneListItemDto>.Forbidden();

        var name = input.Name?.Trim() ?? string.Empty;
        var location = input.Location?.Trim() ?? string.Empty;
        var pincode = input.Pincode?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(location))
            return ServiceResult<ZoneListItemDto>.BadRequest("Zone name and location are required.");
        if (!Regex.IsMatch(pincode, @"^\d{6}$"))
            return ServiceResult<ZoneListItemDto>.BadRequest("Pincode must be a 6-digit number.");
        if (await db.Zones.AnyAsync(z => z.Name.ToLower() == name.ToLower(), ct))
            return ServiceResult<ZoneListItemDto>.Conflict("A zone with this name already exists.");

        User? admin = null;
        if (input.AdminId.HasValue)
        {
            admin = await db.Profiles.AsTracking().SingleOrDefaultAsync(u => u.Id == input.AdminId && u.Role == MdmsRoles.ZoneAdmin && u.ZoneId == null, ct);
            if (admin is null)
                return ServiceResult<ZoneListItemDto>.BadRequest("Select an unassigned Zone Admin profile.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var zone = new Zone
        {
            Name = name,
            Location = location,
            Pincode = pincode,
            Description = input.Description?.Trim() ?? string.Empty,
            IsActive = input.IsActive,
            Latitude = input.Latitude,
            Longitude = input.Longitude
        };
        db.Zones.Add(zone);
        await db.SaveChangesAsync(ct);

        db.ZoneSettings.Add(new ZoneSettings
        {
            ZoneId = zone.Id,
            HighConsumptionKwh = 25m,
            LowConsumptionKwh = 1.5m,
            AbnormalFrequencyMinutes = 15,
            InactiveMeterHours = 48,
            EmailEnabled = true,
            SmsEnabled = false
        });

        if (admin is not null)
            admin.ZoneId = zone.Id;

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Create", $"Zone/{zone.Id}", ct: ct);
        await tx.CommitAsync(ct);

        return ServiceResult<ZoneListItemDto>.Created(new ZoneListItemDto(
            zone.Id, zone.Name, zone.Location, zone.Pincode, zone.Description, zone.IsActive,
            zone.Latitude, zone.Longitude, admin?.Id, admin?.Name, 0, 0, 0));
    }

    public async Task<ServiceResult<bool>> UpdateZoneAsync(CallerContext caller, int id, ZoneInput input, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<bool>.Forbidden();

        var zone = await db.Zones.AsTracking().SingleOrDefaultAsync(z => z.Id == id, ct);
        if (zone is null)
            return ServiceResult<bool>.NotFound();

        var name = input.Name?.Trim() ?? string.Empty;
        var location = input.Location?.Trim() ?? string.Empty;
        var pincode = input.Pincode?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(location))
            return ServiceResult<bool>.BadRequest("Zone name and location are required.");
        if (!Regex.IsMatch(pincode, @"^\d{6}$"))
            return ServiceResult<bool>.BadRequest("Pincode must be a 6-digit number.");
        if (await db.Zones.AnyAsync(z => z.Id != id && z.Name.ToLower() == name.ToLower(), ct))
            return ServiceResult<bool>.Conflict("Another zone with this name already exists.");

        if (!input.IsActive)
        {
            var activeMeters = await db.Meters.CountAsync(m => m.Owner.ZoneId == id && m.IsActive, ct);
            if (activeMeters > 0)
                return ServiceResult<bool>.Conflict($"Cannot deactivate zone while {activeMeters} active meter(s) remain assigned.");
        }

        if (input.AdminId.HasValue)
        {
            var candidate = await db.Profiles.AsTracking().SingleOrDefaultAsync(u => u.Id == input.AdminId.Value && u.Role == MdmsRoles.ZoneAdmin, ct);
            if (candidate is null)
                return ServiceResult<bool>.BadRequest("Selected administrator must have the ZoneAdmin role.");
            if (candidate.ZoneId.HasValue && candidate.ZoneId != id)
                return ServiceResult<bool>.Conflict("Selected Zone Admin is already assigned to another zone.");

            var currentAdmin = await db.Profiles.AsTracking().SingleOrDefaultAsync(u => u.ZoneId == id && u.Role == MdmsRoles.ZoneAdmin, ct);
            if (currentAdmin is not null && currentAdmin.Id != candidate.Id)
            {
                // Users table check constraint requires ZoneAdmin to have ZoneId IS NOT NULL, so reject replacing an active ZoneAdmin silently.
                return ServiceResult<bool>.Conflict($"Zone is currently assigned to {currentAdmin.Name}. Reassign that administrator in User Management first.");
            }
            candidate.ZoneId = id;
        }

        zone.Name = name;
        zone.Location = location;
        zone.Pincode = pincode;
        zone.Description = input.Description?.Trim() ?? string.Empty;
        zone.IsActive = input.IsActive;
        zone.Latitude = input.Latitude;
        zone.Longitude = input.Longitude;

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Update", $"Zone/{id}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<bool>> SetZoneStatusAsync(CallerContext caller, int id, bool isActive, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<bool>.Forbidden();

        var zone = await db.Zones.AsTracking().SingleOrDefaultAsync(z => z.Id == id, ct);
        if (zone is null)
            return ServiceResult<bool>.NotFound();

        if (!isActive)
        {
            var activeMeterCount = await db.Meters.CountAsync(m => m.Owner.ZoneId == id && m.IsActive, ct);
            if (activeMeterCount > 0)
                return ServiceResult<bool>.Conflict($"Deactivate or reassign {activeMeterCount} active meter(s) before deactivating this zone.");
        }

        zone.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, isActive ? "Activate" : "Deactivate", $"Zone/{id}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<PagedResult<CustomerListItemDto>>> GetCustomersAsync(
        CallerContext caller, string? search, string? status, int? zoneId, int page, int pageSize, string sortBy, bool descending, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<PagedResult<CustomerListItemDto>>.Forbidden();
        if (caller.IsZoneAdmin && caller.ZoneId is null)
            return ServiceResult<PagedResult<CustomerListItemDto>>.Forbidden();

        var q = BuildCustomerQuery(caller, search, status, zoneId);
        var total = await q.CountAsync(ct);
        IOrderedQueryable<User> ordered = ((sortBy ?? "name").ToLowerInvariant(), descending) switch
        {
            ("id", false) => q.OrderBy(u => u.Id),
            ("id", true) => q.OrderByDescending(u => u.Id),
            ("email", false) => q.OrderBy(u => u.Email),
            ("email", true) => q.OrderByDescending(u => u.Email),
            ("status", false) => q.OrderBy(u => u.IsActive),
            ("status", true) => q.OrderByDescending(u => u.IsActive),
            ("joinedon", false) => q.OrderBy(u => u.JoinedOn),
            ("joinedon", true) => q.OrderByDescending(u => u.JoinedOn),
            (_, true) => q.OrderByDescending(u => u.Name),
            _ => q.OrderBy(u => u.Name)
        };

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var items = await ordered.ThenBy(u => u.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(u => new CustomerListItemDto(
                u.Id, u.Name, u.Email, u.Phone, u.Address, u.Role, u.ZoneId,
                u.Zone == null ? null : u.Zone.Name, u.IsActive, u.JoinedOn, u.Meters.Count))
            .ToListAsync(ct);

        return ServiceResult<PagedResult<CustomerListItemDto>>.Ok(new PagedResult<CustomerListItemDto>(items, safePage, safeSize, total));
    }

    private IQueryable<User> BuildCustomerQuery(CallerContext caller, string? search, string? status, int? zoneId)
    {
        var q = ScopedCustomers(caller);
        if (caller.IsEnterprise && zoneId.HasValue)
            q = q.Where(u => u.ZoneId == zoneId.Value);
        if (string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
            q = q.Where(u => u.IsActive);
        else if (string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase))
            q = q.Where(u => !u.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(u => u.Name.ToLower().Contains(term) || u.Email.ToLower().Contains(term) || u.Phone.Contains(term));
        }
        return q;
    }

    public async Task<ServiceResult<CustomerDetailViewDto>> GetCustomerAsync(CallerContext caller, int id, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<CustomerDetailViewDto>.Forbidden();

        var customer = await db.Profiles.AsNoTracking()
            .Include(u => u.Zone)
            .SingleOrDefaultAsync(u => u.Id == id && u.Role == MdmsRoles.Customer, ct);
        if (customer is null)
            return ServiceResult<CustomerDetailViewDto>.NotFound();
        if (!caller.IsEnterprise && customer.ZoneId != caller.ZoneId)
            return ServiceResult<CustomerDetailViewDto>.Forbidden();

        var meters = await db.Meters.AsNoTracking()
            .Where(m => m.OwnerId == id)
            .OrderBy(m => m.Number)
            .Select(m => new MeterListItemDto(
                m.Id, m.Number, m.OwnerId, customer.Name, customer.Email, customer.ZoneId,
                customer.Zone == null ? null : customer.Zone.Name, m.Address, m.IsActive, m.InstalledOn, m.TariffCategory, m.LastReading))
            .ToListAsync(ct);

        return ServiceResult<CustomerDetailViewDto>.Ok(new CustomerDetailViewDto(
            customer.Id, customer.Name, customer.Email, customer.Phone, customer.Address, customer.Role,
            customer.ZoneId, customer.Zone?.Name, customer.IsActive, customer.JoinedOn, meters));
    }

    public async Task<ServiceResult<CustomerCreatedDto>> CreateCustomerAsync(CallerContext caller, CustomerInput input, CancellationToken ct)
    {
        if (!caller.IsZoneAdmin || caller.ZoneId is null)
            return ServiceResult<CustomerCreatedDto>.Forbidden("Only Zone Admins can create customers in their assigned zone.");
        if (input.ZoneId.HasValue && input.ZoneId.Value != caller.ZoneId.Value)
            return ServiceResult<CustomerCreatedDto>.Forbidden("Zone Admin cannot create customers in another zone.");

        var name = input.Name?.Trim() ?? string.Empty;
        var email = input.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            return ServiceResult<CustomerCreatedDto>.BadRequest("Name and a valid email address are required.");
        if (await db.Profiles.AnyAsync(u => u.Email.ToLower() == email, ct) || await identity.FindByEmailAsync(email) is not null)
            return ServiceResult<CustomerCreatedDto>.Conflict("An account with this email already exists.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var account = new IdentityUser<int>
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            LockoutEnabled = true
        };
        var created = await identity.CreateAsync(account, GenerateInitialPassword());
        if (!created.Succeeded)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<CustomerCreatedDto>.BadRequest("Could not create Identity account.", created.Errors.Select(e => e.Description).ToList());
        }

        var roleResult = await identity.AddToRoleAsync(account, MdmsRoles.Customer);
        if (!roleResult.Succeeded)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<CustomerCreatedDto>.BadRequest("Could not assign Customer role.", roleResult.Errors.Select(e => e.Description).ToList());
        }

        var profile = new User
        {
            IdentityUserId = account.Id,
            Name = name,
            Email = email,
            Phone = input.Phone?.Trim() ?? string.Empty,
            Address = input.Address?.Trim() ?? string.Empty,
            Role = MdmsRoles.Customer,
            ZoneId = caller.ZoneId.Value,
            IsActive = true,
            JoinedOn = DateOnly.FromDateTime(DateTime.UtcNow)
        };
        db.Profiles.Add(profile);
        await db.SaveChangesAsync(ct);

        db.UserNotificationPreferences.Add(new UserNotificationPreference
        {
            UserId = profile.Id,
            EmailEnabled = true,
            SmsEnabled = false
        });
        db.UserInboxNotifications.Add(new UserInboxNotification
        {
            RecipientId = profile.Id,
            RecipientRole = MdmsRoles.Customer,
            Type = "AccountProvisioned",
            Message = "Welcome to MDMS. Your customer account has been provisioned in your assigned zone.",
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        await AuditAsync(caller, "Create", $"Customer/{profile.Id}", ct: ct);
        await tx.CommitAsync(ct);

        var setupSent = await SendAccountSetupAsync(account, ct);
        return ServiceResult<CustomerCreatedDto>.Created(new CustomerCreatedDto(
            profile.Id, profile.Name, profile.Email, profile.Role, profile.ZoneId, profile.IsActive, setupSent, emailService.IsConfigured));
    }

    public async Task<ServiceResult<bool>> UpdateCustomerAsync(CallerContext caller, int id, CustomerInput input, CancellationToken ct)
    {
        if (!caller.IsZoneAdmin || caller.ZoneId is null)
            return ServiceResult<bool>.Forbidden();
        if (input.ZoneId.HasValue && input.ZoneId.Value != caller.ZoneId.Value)
            return ServiceResult<bool>.Forbidden("Zone Admin cannot transfer a customer to another zone.");

        var customer = await db.Profiles.AsTracking().SingleOrDefaultAsync(u => u.Id == id && u.Role == MdmsRoles.Customer, ct);
        if (customer is null)
            return ServiceResult<bool>.NotFound();
        if (customer.ZoneId != caller.ZoneId)
            return ServiceResult<bool>.Forbidden();

        var name = input.Name?.Trim() ?? string.Empty;
        var email = input.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            return ServiceResult<bool>.BadRequest("Name and a valid email address are required.");
        if (await db.Profiles.AnyAsync(u => u.Id != id && u.Email.ToLower() == email, ct))
            return ServiceResult<bool>.Conflict("Another account already uses this email.");

        customer.Name = name;
        customer.Email = email;
        customer.Phone = input.Phone?.Trim() ?? string.Empty;
        customer.Address = input.Address?.Trim() ?? string.Empty;

        if (customer.IdentityUserId is int identityId)
        {
            var account = await identity.FindByIdAsync(identityId.ToString());
            if (account is not null && !string.Equals(account.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                account.Email = email;
                account.UserName = email;
                account.NormalizedEmail = identity.NormalizeEmail(email);
                account.NormalizedUserName = identity.NormalizeName(email);
                var updated = await identity.UpdateAsync(account);
                if (!updated.Succeeded)
                    return ServiceResult<bool>.BadRequest("Could not update login email.", updated.Errors.Select(e => e.Description).ToList());
            }
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Update", $"Customer/{id}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<bool>> SetCustomerStatusAsync(CallerContext caller, int id, bool isActive, CancellationToken ct)
    {
        if (!caller.IsZoneAdmin || caller.ZoneId is null)
            return ServiceResult<bool>.Forbidden();

        var customer = await db.Profiles.AsTracking().SingleOrDefaultAsync(u => u.Id == id && u.Role == MdmsRoles.Customer, ct);
        if (customer is null)
            return ServiceResult<bool>.NotFound();
        if (customer.ZoneId != caller.ZoneId)
            return ServiceResult<bool>.Forbidden();

        customer.IsActive = isActive;
        if (customer.IdentityUserId is int identityId)
        {
            var account = await identity.FindByIdAsync(identityId.ToString());
            if (account is not null)
            {
                account.LockoutEnd = isActive ? null : DateTimeOffset.MaxValue;
                await identity.UpdateAsync(account);
            }
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, isActive ? "Activate" : "Deactivate", $"Customer/{id}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<FileDownloadDto>> ExportCustomersCsvAsync(
        CallerContext caller, string? search, string? status, int? zoneId, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<FileDownloadDto>.Forbidden();

        var rows = await BuildCustomerQuery(caller, search, status, zoneId)
            .Include(u => u.Zone)
            .OrderBy(u => u.Name)
            .Select(u => new[]
            {
                u.Id.ToString(),
                u.Name,
                u.Email,
                u.Phone,
                u.Zone != null ? u.Zone.Name : "",
                u.IsActive ? "Active" : "Inactive",
                u.JoinedOn.ToString("yyyy-MM-dd"),
                u.Address
            })
            .ToListAsync(ct);

        var bytes = BuildCsvBytes("CustomerId,Name,Email,Phone,Zone,Status,JoinedOn,Address", rows);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "text/csv", "mdms-customers.csv"));
    }
}
