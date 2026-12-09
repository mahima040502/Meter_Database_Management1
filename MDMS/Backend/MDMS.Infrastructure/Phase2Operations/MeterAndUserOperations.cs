using MDMS.Application.Phase2Contracts;
using MDMS.Application.QueryParameters;
using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Phase2Operations;

public sealed partial class Phase2ManagementService
{
    private IQueryable<Meter> BuildMeterQuery(CallerContext caller, string? search, string? status, int? zoneId)
    {
        var q = db.Meters.AsNoTracking().Include(m => m.Owner).ThenInclude(o => o.Zone)
            .Where(m => caller.IsEnterprise || m.Owner.ZoneId == caller.ZoneId);
        if (caller.IsEnterprise && zoneId.HasValue)
            q = q.Where(m => m.Owner.ZoneId == zoneId.Value);
        if (string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
            q = q.Where(m => m.IsActive);
        else if (string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase))
            q = q.Where(m => !m.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(m => m.Number.ToLower().Contains(term) || m.Owner.Name.ToLower().Contains(term) || m.Address.ToLower().Contains(term));
        }
        return q;
    }

    public async Task<ServiceResult<PagedResult<MeterListItemDto>>> GetMetersAsync(
        CallerContext caller, string? search, string? status, int? zoneId, int page, int pageSize, string sortBy, bool descending, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<PagedResult<MeterListItemDto>>.Forbidden();
        if (caller.IsZoneAdmin && caller.ZoneId is null)
            return ServiceResult<PagedResult<MeterListItemDto>>.Forbidden();

        var q = BuildMeterQuery(caller, search, status, zoneId);
        var total = await q.CountAsync(ct);
        IOrderedQueryable<Meter> ordered = ((sortBy ?? "number").ToLowerInvariant(), descending) switch
        {
            ("id", false) => q.OrderBy(m => m.Id),
            ("id", true) => q.OrderByDescending(m => m.Id),
            ("owner", false) => q.OrderBy(m => m.Owner.Name),
            ("owner", true) => q.OrderByDescending(m => m.Owner.Name),
            ("status", false) => q.OrderBy(m => m.IsActive),
            ("status", true) => q.OrderByDescending(m => m.IsActive),
            ("installedon", false) => q.OrderBy(m => m.InstalledOn),
            ("installedon", true) => q.OrderByDescending(m => m.InstalledOn),
            ("lastreading", false) => q.OrderBy(m => m.LastReading),
            ("lastreading", true) => q.OrderByDescending(m => m.LastReading),
            (_, true) => q.OrderByDescending(m => m.Number),
            _ => q.OrderBy(m => m.Number)
        };

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var items = await ordered.ThenBy(m => m.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(m => new MeterListItemDto(
                m.Id, m.Number, m.OwnerId, m.Owner.Name, m.Owner.Email, m.Owner.ZoneId,
                m.Owner.Zone != null ? m.Owner.Zone.Name : null, m.Address, m.IsActive, m.InstalledOn, m.TariffCategory, m.LastReading))
            .ToListAsync(ct);

        return ServiceResult<PagedResult<MeterListItemDto>>.Ok(new PagedResult<MeterListItemDto>(items, safePage, safeSize, total));
    }

    public async Task<ServiceResult<MeterListItemDto>> GetMeterAsync(CallerContext caller, int id, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<MeterListItemDto>.Forbidden();

        var m = await db.Meters.AsNoTracking().Include(x => x.Owner).ThenInclude(o => o.Zone)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (m is null)
            return ServiceResult<MeterListItemDto>.NotFound();
        if (!caller.IsEnterprise && m.Owner.ZoneId != caller.ZoneId)
            return ServiceResult<MeterListItemDto>.Forbidden();

        return ServiceResult<MeterListItemDto>.Ok(new MeterListItemDto(
            m.Id, m.Number, m.OwnerId, m.Owner.Name, m.Owner.Email, m.Owner.ZoneId,
            m.Owner.Zone?.Name, m.Address, m.IsActive, m.InstalledOn, m.TariffCategory, m.LastReading));
    }

    public async Task<ServiceResult<MeterListItemDto>> CreateMeterAsync(CallerContext caller, MeterInput input, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<MeterListItemDto>.Forbidden();

        var number = input.Number?.Trim() ?? string.Empty;
        var address = input.Address?.Trim() ?? string.Empty;
        var tariff = input.TariffCategory?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(tariff))
            return ServiceResult<MeterListItemDto>.BadRequest("Meter number, address, and tariff category are required.");

        var owner = await db.Profiles.Include(u => u.Zone).SingleOrDefaultAsync(u => u.Id == input.OwnerId && u.Role == MdmsRoles.Customer, ct);
        if (owner is null)
            return ServiceResult<MeterListItemDto>.BadRequest("Customer not found.");
        if (!caller.IsEnterprise && owner.ZoneId != caller.ZoneId)
            return ServiceResult<MeterListItemDto>.Forbidden("You can only assign meters to customers in your assigned zone.");
        if (await db.Meters.AnyAsync(m => m.Number.ToLower() == number.ToLower(), ct))
            return ServiceResult<MeterListItemDto>.Conflict("Meter number already exists.");

        var meter = new Meter
        {
            Number = number,
            OwnerId = owner.Id,
            Address = address,
            InstalledOn = input.InstalledOn,
            TariffCategory = tariff,
            IsActive = input.IsActive
        };
        db.Meters.Add(meter);
        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Create", $"Meter/{meter.Id}", ct: ct);

        return ServiceResult<MeterListItemDto>.Created(new MeterListItemDto(
            meter.Id, meter.Number, meter.OwnerId, owner.Name, owner.Email, owner.ZoneId,
            owner.Zone?.Name, meter.Address, meter.IsActive, meter.InstalledOn, meter.TariffCategory, meter.LastReading));
    }

    public async Task<ServiceResult<bool>> UpdateMeterAsync(CallerContext caller, int id, MeterInput input, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<bool>.Forbidden();

        var meter = await db.Meters.AsTracking().Include(m => m.Owner).SingleOrDefaultAsync(m => m.Id == id, ct);
        if (meter is null)
            return ServiceResult<bool>.NotFound();
        if (!caller.IsEnterprise && meter.Owner.ZoneId != caller.ZoneId)
            return ServiceResult<bool>.Forbidden();

        var number = input.Number?.Trim() ?? string.Empty;
        var address = input.Address?.Trim() ?? string.Empty;
        var tariff = input.TariffCategory?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(tariff))
            return ServiceResult<bool>.BadRequest("Meter number, address, and tariff category are required.");

        var owner = await db.Profiles.SingleOrDefaultAsync(u => u.Id == input.OwnerId && u.Role == MdmsRoles.Customer, ct);
        if (owner is null)
            return ServiceResult<bool>.BadRequest("Owner must be a valid customer.");
        if (!caller.IsEnterprise && owner.ZoneId != caller.ZoneId)
            return ServiceResult<bool>.Forbidden("Owner must belong to your assigned zone.");
        if (await db.Meters.AnyAsync(m => m.Id != id && m.Number.ToLower() == number.ToLower(), ct))
            return ServiceResult<bool>.Conflict("Another meter already uses this meter number.");

        meter.Number = number;
        meter.OwnerId = owner.Id;
        meter.Address = address;
        meter.InstalledOn = input.InstalledOn;
        meter.TariffCategory = tariff;
        meter.IsActive = input.IsActive;

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Update", $"Meter/{id}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<bool>> SetMeterStatusAsync(CallerContext caller, int id, bool isActive, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<bool>.Forbidden();

        var meter = await db.Meters.AsTracking().Include(m => m.Owner).SingleOrDefaultAsync(m => m.Id == id, ct);
        if (meter is null)
            return ServiceResult<bool>.NotFound();
        if (!caller.IsEnterprise && meter.Owner.ZoneId != caller.ZoneId)
            return ServiceResult<bool>.Forbidden();

        meter.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, isActive ? "Activate" : "Deactivate", $"Meter/{id}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<BulkDeactivateResultDto>> BulkDeactivateMetersAsync(CallerContext caller, BulkStatusInput input, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<BulkDeactivateResultDto>.Forbidden();
        if (!input.Confirm)
            return ServiceResult<BulkDeactivateResultDto>.BadRequest("Explicit confirmation is required.");

        var ids = (input.Ids ?? []).Distinct().ToArray();
        if (ids.Length == 0 || ids.Length > 500)
            return ServiceResult<BulkDeactivateResultDto>.BadRequest("Select between 1 and 500 meters.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var items = await db.Meters.AsTracking().Include(m => m.Owner)
            .Where(m => ids.Contains(m.Id) && (caller.IsEnterprise || m.Owner.ZoneId == caller.ZoneId))
            .ToListAsync(ct);

        var outcomes = new List<BulkOutcomeDto>(ids.Length);
        int processed = 0;
        foreach (var id in ids)
        {
            var meter = items.SingleOrDefault(x => x.Id == id);
            if (meter is null)
            {
                outcomes.Add(new BulkOutcomeDto(id, "forbidden_or_not_found"));
            }
            else if (!meter.IsActive)
            {
                outcomes.Add(new BulkOutcomeDto(id, "already_inactive"));
            }
            else
            {
                meter.IsActive = false;
                processed++;
                outcomes.Add(new BulkOutcomeDto(id, "deactivated"));
            }
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Bulk deactivate", $"Meters/{processed}", ct: ct);
        await tx.CommitAsync(ct);

        return ServiceResult<BulkDeactivateResultDto>.Ok(new BulkDeactivateResultDto(ids.Length, processed, outcomes));
    }

    public async Task<ServiceResult<FileDownloadDto>> ExportMetersCsvAsync(
        CallerContext caller, string? search, string? status, int? zoneId, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<FileDownloadDto>.Forbidden();

        var rows = await BuildMeterQuery(caller, search, status, zoneId)
            .OrderBy(m => m.Number)
            .Select(m => new[]
            {
                m.Number,
                m.Owner.Name,
                m.Owner.Email,
                m.Owner.ZoneId.ToString()!,
                m.Owner.Zone != null ? m.Owner.Zone.Name : "",
                m.TariffCategory,
                m.InstalledOn.ToString("yyyy-MM-dd"),
                m.IsActive ? "Active" : "Inactive",
                m.LastReading.ToString("0.###"),
                m.Address
            })
            .ToListAsync(ct);

        var bytes = BuildCsvBytes("MeterNumber,Customer,Email,ZoneId,ZoneName,TariffCategory,InstalledOn,Status,LastReading,Address", rows);
        return ServiceResult<FileDownloadDto>.Ok(new FileDownloadDto(bytes, "text/csv", "mdms-meters.csv"));
    }

    private async Task<ServiceResult<ReadScope>> AuthorizeMeterScopeAsync(CallerContext caller, int meterId, CancellationToken ct)
    {
        var meter = await db.Meters.AsNoTracking().Include(m => m.Owner).SingleOrDefaultAsync(m => m.Id == meterId, ct);
        if (meter is null)
            return ServiceResult<ReadScope>.NotFound();

        if (caller.IsCustomer)
        {
            if (meter.OwnerId != caller.ProfileId)
                return ServiceResult<ReadScope>.Forbidden();
            return ServiceResult<ReadScope>.Ok(new ReadScope("end-user", null, caller.ProfileId));
        }

        if (caller.IsZoneAdmin)
        {
            if (caller.ZoneId is null || meter.Owner.ZoneId != caller.ZoneId)
                return ServiceResult<ReadScope>.Forbidden();
            return ServiceResult<ReadScope>.Ok(new ReadScope("zone", caller.ZoneId, null));
        }

        return ServiceResult<ReadScope>.Ok(new ReadScope("enterprise", null, null));
    }

    public async Task<ServiceResult<PagedResult<ReadingDto>>> GetMeterReadingsAsync(
        CallerContext caller, int meterId, ReadingListQuery query, CancellationToken ct)
    {
        var scopeResult = await AuthorizeMeterScopeAsync(caller, meterId, ct);
        if (!scopeResult.Succeeded)
            return ServiceResult<PagedResult<ReadingDto>>.Forbidden(scopeResult.ErrorMessage ?? "Forbidden.") with { StatusCode = scopeResult.StatusCode };

        var data = await analytics.ReadingsAsync(meterId, scopeResult.Value!, query, ct);
        return data is null ? ServiceResult<PagedResult<ReadingDto>>.NotFound() : ServiceResult<PagedResult<ReadingDto>>.Ok(data);
    }

    public async Task<ServiceResult<UsageComparisonDto>> GetMeterUsageAsync(
        CallerContext caller, int meterId, MeterUsageQuery query, CancellationToken ct)
    {
        var scopeResult = await AuthorizeMeterScopeAsync(caller, meterId, ct);
        if (!scopeResult.Succeeded)
            return ServiceResult<UsageComparisonDto>.Forbidden(scopeResult.ErrorMessage ?? "Forbidden.") with { StatusCode = scopeResult.StatusCode };

        var data = await analytics.MeterUsageAsync(meterId, scopeResult.Value!, query, ct);
        return data is null ? ServiceResult<UsageComparisonDto>.NotFound() : ServiceResult<UsageComparisonDto>.Ok(data);
    }

    public async Task<ServiceResult<PagedResult<UserListItemDto>>> GetUsersAsync(
        CallerContext caller, string? search, string? role, int? zoneId, string? status, int page, int pageSize, string sortBy, bool descending, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<PagedResult<UserListItemDto>>.Forbidden();

        var q = db.Profiles.AsNoTracking().Include(u => u.Zone).AsQueryable();
        if (!string.IsNullOrWhiteSpace(role))
        {
            if (string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
                q = q.Where(u => u.Role == MdmsRoles.EnterpriseAdmin || u.Role == MdmsRoles.ZoneAdmin);
            else
                q = q.Where(u => u.Role == role);
        }
        if (zoneId.HasValue)
            q = q.Where(u => u.ZoneId == zoneId.Value);
        if (string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
            q = q.Where(u => u.IsActive);
        else if (string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase))
            q = q.Where(u => !u.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(u => u.Name.ToLower().Contains(term) || u.Email.ToLower().Contains(term) || u.Role.ToLower().Contains(term));
        }

        var total = await q.CountAsync(ct);
        IOrderedQueryable<User> ordered = ((sortBy ?? "name").ToLowerInvariant(), descending) switch
        {
            ("id", false) => q.OrderBy(u => u.Id),
            ("id", true) => q.OrderByDescending(u => u.Id),
            ("email", false) => q.OrderBy(u => u.Email),
            ("email", true) => q.OrderByDescending(u => u.Email),
            ("role", false) => q.OrderBy(u => u.Role),
            ("role", true) => q.OrderByDescending(u => u.Role),
            ("status", false) => q.OrderBy(u => u.IsActive),
            ("status", true) => q.OrderByDescending(u => u.IsActive),
            (_, true) => q.OrderByDescending(u => u.Name),
            _ => q.OrderBy(u => u.Name)
        };

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var items = await ordered.ThenBy(u => u.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(u => new UserListItemDto(
                u.Id, u.Name, u.Email, u.Phone, u.Address, u.Role, u.ZoneId,
                u.Zone != null ? u.Zone.Name : null, u.IsActive, u.JoinedOn, u.Meters.Count))
            .ToListAsync(ct);

        return ServiceResult<PagedResult<UserListItemDto>>.Ok(new PagedResult<UserListItemDto>(items, safePage, safeSize, total));
    }

    public async Task<ServiceResult<UserListItemDto>> GetUserAsync(CallerContext caller, int id, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<UserListItemDto>.Forbidden();

        var item = await db.Profiles.AsNoTracking().Include(u => u.Zone)
            .Where(u => u.Id == id)
            .Select(u => new UserListItemDto(
                u.Id, u.Name, u.Email, u.Phone, u.Address, u.Role, u.ZoneId,
                u.Zone != null ? u.Zone.Name : null, u.IsActive, u.JoinedOn, u.Meters.Count))
            .SingleOrDefaultAsync(ct);

        return item is null ? ServiceResult<UserListItemDto>.NotFound() : ServiceResult<UserListItemDto>.Ok(item);
    }

    public async Task<ServiceResult<CustomerCreatedDto>> CreateZoneAdminAsync(CallerContext caller, ZoneAdminInput input, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<CustomerCreatedDto>.Forbidden();

        var name = input.Name?.Trim() ?? string.Empty;
        var email = input.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            return ServiceResult<CustomerCreatedDto>.BadRequest("Name and a valid email address are required.");
        if (!await db.Zones.AnyAsync(z => z.Id == input.ZoneId && z.IsActive, ct))
            return ServiceResult<CustomerCreatedDto>.BadRequest("Select an active zone.");
        if (await db.Profiles.AnyAsync(u => u.Email.ToLower() == email, ct) || await identity.FindByEmailAsync(email) is not null)
            return ServiceResult<CustomerCreatedDto>.Conflict("An account with this email already exists.");
        if (await db.Profiles.AnyAsync(u => u.ZoneId == input.ZoneId && u.Role == MdmsRoles.ZoneAdmin, ct))
            return ServiceResult<CustomerCreatedDto>.Conflict("This zone already has an assigned Zone Admin.");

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

        var roleResult = await identity.AddToRoleAsync(account, MdmsRoles.ZoneAdmin);
        if (!roleResult.Succeeded)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<CustomerCreatedDto>.BadRequest("Could not assign ZoneAdmin role.", roleResult.Errors.Select(e => e.Description).ToList());
        }

        var profile = new User
        {
            IdentityUserId = account.Id,
            Name = name,
            Email = email,
            Phone = input.Phone?.Trim() ?? string.Empty,
            Address = input.Address?.Trim() ?? string.Empty,
            Role = MdmsRoles.ZoneAdmin,
            ZoneId = input.ZoneId,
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
        await db.SaveChangesAsync(ct);

        await AuditAsync(caller, "Create", $"ZoneAdmin/{profile.Id}", ct: ct);
        await tx.CommitAsync(ct);

        var setupSent = await SendAccountSetupAsync(account, ct);
        return ServiceResult<CustomerCreatedDto>.Created(new CustomerCreatedDto(
            profile.Id, profile.Name, profile.Email, profile.Role, profile.ZoneId, profile.IsActive, setupSent, emailService.IsConfigured));
    }

    public async Task<ServiceResult<bool>> UpdateUserAsync(CallerContext caller, int id, UserUpdateInput input, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<bool>.Forbidden();

        var user = await db.Profiles.AsTracking().SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return ServiceResult<bool>.NotFound();

        var name = input.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
            return ServiceResult<bool>.BadRequest("Name is required.");

        var requestedRole = string.IsNullOrWhiteSpace(input.Role) ? user.Role : input.Role.Trim();
        if (requestedRole is not (MdmsRoles.EnterpriseAdmin or MdmsRoles.ZoneAdmin or MdmsRoles.Customer))
            return ServiceResult<bool>.BadRequest("Role must be EnterpriseAdmin, ZoneAdmin, or Customer.");

        if (user.Id == caller.ProfileId && requestedRole != user.Role)
            return ServiceResult<bool>.BadRequest("You cannot change your own role.");

        if (user.Role == MdmsRoles.Customer && requestedRole != MdmsRoles.Customer)
            return ServiceResult<bool>.BadRequest("Customer accounts cannot be reassigned to administrator roles.");
        if (user.Role != MdmsRoles.Customer && requestedRole == MdmsRoles.Customer)
            return ServiceResult<bool>.BadRequest("Customer accounts must be provisioned by a Zone Admin.");

        int? nextZoneId = user.ZoneId;
        if (requestedRole == MdmsRoles.EnterpriseAdmin)
        {
            nextZoneId = null;
        }
        else if (requestedRole == MdmsRoles.ZoneAdmin)
        {
            if (!input.ZoneId.HasValue || !await db.Zones.AnyAsync(z => z.Id == input.ZoneId.Value && z.IsActive, ct))
                return ServiceResult<bool>.BadRequest("ZoneAdmin role requires an active assigned ZoneId.");
            if (await db.Profiles.AnyAsync(u => u.Id != id && u.ZoneId == input.ZoneId.Value && u.Role == MdmsRoles.ZoneAdmin, ct))
                return ServiceResult<bool>.Conflict("The target zone already has an assigned Zone Admin.");
            nextZoneId = input.ZoneId.Value;
        }
        else if (requestedRole == MdmsRoles.Customer)
        {
            if (input.ZoneId.HasValue && input.ZoneId != user.ZoneId)
                return ServiceResult<bool>.BadRequest("Customer zone cannot be changed here.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var roleChanged = !string.Equals(user.Role, requestedRole, StringComparison.Ordinal);
        user.Name = name;
        user.Phone = input.Phone?.Trim() ?? string.Empty;
        user.Address = input.Address?.Trim() ?? string.Empty;
        user.Role = requestedRole;
        user.ZoneId = nextZoneId;

        if (roleChanged && user.IdentityUserId is int identityId)
        {
            var account = await identity.FindByIdAsync(identityId.ToString());
            if (account is not null)
            {
                var currentRoles = await identity.GetRolesAsync(account);
                if (currentRoles.Count > 0)
                    await identity.RemoveFromRolesAsync(account, currentRoles);
                var addRole = await identity.AddToRoleAsync(account, requestedRole);
                if (!addRole.Succeeded)
                {
                    await tx.RollbackAsync(ct);
                    return ServiceResult<bool>.BadRequest("Could not update Identity role.", addRole.Errors.Select(e => e.Description).ToList());
                }
            }
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Update", $"User/{id}", ct: ct);
        await tx.CommitAsync(ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<bool>> SetUserStatusAsync(CallerContext caller, int id, bool isActive, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<bool>.Forbidden();

        var user = await db.Profiles.AsTracking().SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return ServiceResult<bool>.NotFound();
        if (user.Id == caller.ProfileId && !isActive)
            return ServiceResult<bool>.BadRequest("You cannot deactivate your own account.");

        user.IsActive = isActive;
        if (user.IdentityUserId is int identityId)
        {
            var account = await identity.FindByIdAsync(identityId.ToString());
            if (account is not null)
            {
                account.LockoutEnd = isActive ? null : DateTimeOffset.MaxValue;
                await identity.UpdateAsync(account);
            }
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, isActive ? "Activate" : "Deactivate", $"User/{id}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }
}
