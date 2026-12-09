using MDMS.Application.MeterManagementContracts;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.QueryParameters;
using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Phase2Operations;

public sealed partial class Phase2ManagementService
{
    public async Task<ServiceResult<IReadOnlyList<InboxNotificationDto>>> GetNotificationsAsync(CallerContext caller, bool unreadOnly, CancellationToken ct)
    {
        var inboxQuery = db.UserInboxNotifications.AsNoTracking()
            .Where(n => n.RecipientId == caller.ProfileId && n.RecipientRole == caller.Role);
        if (unreadOnly)
            inboxQuery = inboxQuery.Where(n => !n.IsRead);

        var own = await inboxQuery
            .OrderByDescending(n => n.Timestamp)
            .Take(100)
            .Select(n => new InboxNotificationDto(n.Id, n.Type, n.Message, n.Timestamp, n.IsRead))
            .ToListAsync(ct);

        if (!caller.IsCustomer)
            return ServiceResult<IReadOnlyList<InboxNotificationDto>>.Ok(own);

        var legacyQuery = db.Notifications.AsNoTracking().Where(n => n.CustomerId == caller.ProfileId);
        if (unreadOnly)
            legacyQuery = legacyQuery.Where(n => !n.IsRead);

        var legacy = await legacyQuery
            .OrderByDescending(n => n.Timestamp)
            .Take(100)
            .Select(n => new InboxNotificationDto(-n.Id, n.Type, n.Message, n.Timestamp, n.IsRead))
            .ToListAsync(ct);

        return ServiceResult<IReadOnlyList<InboxNotificationDto>>.Ok(
            own.Concat(legacy).OrderByDescending(n => n.Timestamp).ToList());
    }

    public async Task<ServiceResult<int>> GetUnreadNotificationCountAsync(CallerContext caller, CancellationToken ct)
    {
        var count = await db.UserInboxNotifications.AsNoTracking()
            .CountAsync(n => n.RecipientId == caller.ProfileId && n.RecipientRole == caller.Role && !n.IsRead, ct);
        if (caller.IsCustomer)
            count += await db.Notifications.AsNoTracking().CountAsync(n => n.CustomerId == caller.ProfileId && !n.IsRead, ct);

        return ServiceResult<int>.Ok(count);
    }

    public async Task<ServiceResult<bool>> MarkNotificationReadAsync(CallerContext caller, int id, CancellationToken ct)
    {
        if (id < 0)
        {
            if (!caller.IsCustomer)
                return ServiceResult<bool>.Forbidden();
            var legacy = await db.Notifications.AsTracking().SingleOrDefaultAsync(x => x.Id == -id && x.CustomerId == caller.ProfileId, ct);
            if (legacy is null)
                return ServiceResult<bool>.NotFound();
            legacy.IsRead = true;
        }
        else
        {
            var inbox = await db.UserInboxNotifications.AsTracking()
                .SingleOrDefaultAsync(x => x.Id == id && x.RecipientId == caller.ProfileId && x.RecipientRole == caller.Role, ct);
            if (inbox is null)
                return ServiceResult<bool>.NotFound();
            inbox.IsRead = true;
        }

        await db.SaveChangesAsync(ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<bool>> MarkAllNotificationsReadAsync(CallerContext caller, CancellationToken ct)
    {
        var inbox = await db.UserInboxNotifications.AsTracking()
            .Where(x => x.RecipientId == caller.ProfileId && x.RecipientRole == caller.Role && !x.IsRead)
            .ToListAsync(ct);
        foreach (var item in inbox)
            item.IsRead = true;

        if (caller.IsCustomer)
        {
            var legacy = await db.Notifications.AsTracking()
                .Where(x => x.CustomerId == caller.ProfileId && !x.IsRead)
                .ToListAsync(ct);
            foreach (var item in legacy)
                item.IsRead = true;
        }

        await db.SaveChangesAsync(ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<ProfileViewDto>> GetProfileAsync(CallerContext caller, CancellationToken ct)
    {
        var item = await db.Profiles.AsNoTracking()
            .Where(u => u.Id == caller.ProfileId)
            .Select(u => new ProfileViewDto(
                u.Id, u.Name, u.Email, u.Phone, u.Address, u.Role, u.ZoneId,
                u.Zone != null ? u.Zone.Name : null, u.IsActive, u.JoinedOn))
            .SingleOrDefaultAsync(ct);

        return item is null ? ServiceResult<ProfileViewDto>.NotFound() : ServiceResult<ProfileViewDto>.Ok(item);
    }

    public async Task<ServiceResult<bool>> UpdateProfileAsync(CallerContext caller, ProfileUpdateInput input, CancellationToken ct)
    {
        var user = await db.Profiles.AsTracking().SingleOrDefaultAsync(u => u.Id == caller.ProfileId, ct);
        if (user is null)
            return ServiceResult<bool>.NotFound();
        if (string.IsNullOrWhiteSpace(input.Name))
            return ServiceResult<bool>.BadRequest("Name is required.");

        user.Name = input.Name.Trim();
        user.Phone = input.Phone?.Trim() ?? string.Empty;
        user.Address = input.Address?.Trim() ?? string.Empty;

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Update", $"Profile/{user.Id}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<NotificationPreferenceDto>> GetPreferencesAsync(CallerContext caller, CancellationToken ct)
    {
        var pref = await db.UserNotificationPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == caller.ProfileId, ct);
        return ServiceResult<NotificationPreferenceDto>.Ok(pref is null
            ? new NotificationPreferenceDto(caller.ProfileId, true, false)
            : new NotificationPreferenceDto(pref.UserId, pref.EmailEnabled, pref.SmsEnabled));
    }

    public async Task<ServiceResult<bool>> UpdatePreferencesAsync(CallerContext caller, NotificationPreferenceInput input, CancellationToken ct)
    {
        var pref = await db.UserNotificationPreferences.AsTracking().SingleOrDefaultAsync(x => x.UserId == caller.ProfileId, ct);
        if (pref is null)
        {
            pref = new UserNotificationPreference { UserId = caller.ProfileId };
            db.UserNotificationPreferences.Add(pref);
        }

        pref.EmailEnabled = input.EmailEnabled;
        pref.SmsEnabled = input.SmsEnabled;
        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Update", $"Preferences/{caller.ProfileId}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<ZoneSettingsDto>> GetZoneSettingsAsync(CallerContext caller, CancellationToken ct)
    {
        if (!caller.IsZoneAdmin || caller.ZoneId is null)
            return ServiceResult<ZoneSettingsDto>.Forbidden();

        var item = await db.ZoneSettings.AsNoTracking()
            .Where(s => s.ZoneId == caller.ZoneId.Value)
            .Select(s => new ZoneSettingsDto(s.ZoneId, s.HighConsumptionKwh, s.LowConsumptionKwh, s.AbnormalFrequencyMinutes, s.InactiveMeterHours, s.EmailEnabled, s.SmsEnabled))
            .SingleOrDefaultAsync(ct);

        return item is null ? ServiceResult<ZoneSettingsDto>.NotFound() : ServiceResult<ZoneSettingsDto>.Ok(item);
    }

    public async Task<ServiceResult<bool>> UpdateZoneSettingsAsync(CallerContext caller, ZoneSettingsInput input, CancellationToken ct)
    {
        if (!caller.IsZoneAdmin || caller.ZoneId is null)
            return ServiceResult<bool>.Forbidden();
        if (input.ZoneId != 0 && input.ZoneId != caller.ZoneId.Value)
            return ServiceResult<bool>.Forbidden("Zone Admin can update only their assigned zone settings.");
        if (input.HighConsumptionKwh <= 0 || input.LowConsumptionKwh < 0 || input.LowConsumptionKwh >= input.HighConsumptionKwh)
            return ServiceResult<bool>.BadRequest("Low consumption threshold must be non-negative and lower than high consumption threshold.");
        if (input.AbnormalFrequencyMinutes < 1 || input.InactiveMeterHours < 1)
            return ServiceResult<bool>.BadRequest("Frequency and inactive meter hours must be positive.");

        var current = await db.ZoneSettings.AsTracking().SingleOrDefaultAsync(x => x.ZoneId == caller.ZoneId.Value, ct);
        if (current is null)
        {
            db.ZoneSettings.Add(new ZoneSettings
            {
                ZoneId = caller.ZoneId.Value,
                HighConsumptionKwh = input.HighConsumptionKwh,
                LowConsumptionKwh = input.LowConsumptionKwh,
                AbnormalFrequencyMinutes = input.AbnormalFrequencyMinutes,
                InactiveMeterHours = input.InactiveMeterHours,
                EmailEnabled = input.EmailEnabled,
                SmsEnabled = input.SmsEnabled
            });
        }
        else
        {
            current.HighConsumptionKwh = input.HighConsumptionKwh;
            current.LowConsumptionKwh = input.LowConsumptionKwh;
            current.AbnormalFrequencyMinutes = input.AbnormalFrequencyMinutes;
            current.InactiveMeterHours = input.InactiveMeterHours;
            current.EmailEnabled = input.EmailEnabled;
            current.SmsEnabled = input.SmsEnabled;
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Update", $"ZoneSettings/{caller.ZoneId.Value}", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<EnterpriseSettingsDto>> GetEnterpriseSettingsAsync(CallerContext caller, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<EnterpriseSettingsDto>.Forbidden();

        var item = await db.EnterpriseSettings.AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => new EnterpriseSettingsDto(s.DataRetentionMonths, s.AutoLogoutMinutes, s.AuditRetentionMonths, s.TimeZone, s.Language, s.Currency, s.EmailEnabled, s.SmsEnabled))
            .SingleOrDefaultAsync(ct);

        return item is null ? ServiceResult<EnterpriseSettingsDto>.NotFound() : ServiceResult<EnterpriseSettingsDto>.Ok(item);
    }

    public async Task<ServiceResult<bool>> UpdateEnterpriseSettingsAsync(CallerContext caller, EnterpriseSettingsInput input, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<bool>.Forbidden();
        if (input.DataRetentionMonths < 1 || input.AutoLogoutMinutes < 5 || input.AuditRetentionMonths < 1)
            return ServiceResult<bool>.BadRequest("Retention months (>=1) and auto-logout minutes (>=5) must be valid.");
        if (string.IsNullOrWhiteSpace(input.TimeZone) || string.IsNullOrWhiteSpace(input.Language) || string.IsNullOrWhiteSpace(input.Currency))
            return ServiceResult<bool>.BadRequest("TimeZone, Language, and Currency are required.");

        var current = await db.EnterpriseSettings.AsTracking().SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (current is null)
        {
            db.EnterpriseSettings.Add(new EnterpriseSettings
            {
                Id = 1,
                DataRetentionMonths = input.DataRetentionMonths,
                AutoLogoutMinutes = input.AutoLogoutMinutes,
                AuditRetentionMonths = input.AuditRetentionMonths,
                TimeZone = input.TimeZone.Trim(),
                Language = input.Language.Trim(),
                Currency = input.Currency.Trim(),
                EmailEnabled = input.EmailEnabled,
                SmsEnabled = input.SmsEnabled
            });
        }
        else
        {
            current.DataRetentionMonths = input.DataRetentionMonths;
            current.AutoLogoutMinutes = input.AutoLogoutMinutes;
            current.AuditRetentionMonths = input.AuditRetentionMonths;
            current.TimeZone = input.TimeZone.Trim();
            current.Language = input.Language.Trim();
            current.Currency = input.Currency.Trim();
            current.EmailEnabled = input.EmailEnabled;
            current.SmsEnabled = input.SmsEnabled;
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync(caller, "Update", "EnterpriseSettings/1", ct: ct);
        return ServiceResult<bool>.NoContent();
    }

    public async Task<ServiceResult<IReadOnlyList<MapZoneSummaryDto>>> GetMapZonesAsync(CallerContext caller, CancellationToken ct)
    {
        if (!caller.IsEnterprise && !caller.IsZoneAdmin)
            return ServiceResult<IReadOnlyList<MapZoneSummaryDto>>.Forbidden();

        var latestDay = await db.MeterReadings.AsNoTracking()
            .Where(r => r.Interval == "Daily")
            .MaxAsync(r => (DateTime?)r.Timestamp, ct);
        var anchor = latestDay ?? DateTime.UtcNow;
        var monthStart = new DateTime(anchor.Year, anchor.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var monthEnd = monthStart.AddMonths(1);

        var zones = db.Zones.AsNoTracking().Where(z => z.Latitude != null && z.Longitude != null);
        if (caller.IsZoneAdmin)
            zones = zones.Where(z => z.Id == caller.ZoneId);

        var data = await zones
            .OrderBy(z => z.Name)
            .Select(z => new MapZoneSummaryDto(
                z.Id,
                z.Name,
                z.Location,
                z.IsActive,
                z.Latitude,
                z.Longitude,
                db.Profiles.Count(u => u.ZoneId == z.Id && u.Role == MdmsRoles.Customer),
                db.Meters.Count(m => m.Owner.ZoneId == z.Id && m.IsActive),
                db.MeterReadings.Where(r => r.Interval == "Daily" && r.Meter.Owner.ZoneId == z.Id && r.Timestamp >= monthStart && r.Timestamp < monthEnd)
                    .Sum(r => (decimal?)r.Consumption) ?? 0m,
                db.Alerts.Count(a => a.ZoneId == z.Id && a.Severity == "Critical" && a.Status == "Pending")))
            .ToListAsync(ct);

        return ServiceResult<IReadOnlyList<MapZoneSummaryDto>>.Ok(data);
    }

    public async Task<ServiceResult<EnterpriseDashboardResponseDto>> GetEnterpriseDashboardAsync(CallerContext caller, string? period, CancellationToken ct)
    {
        if (!caller.IsEnterprise)
            return ServiceResult<EnterpriseDashboardResponseDto>.Forbidden();

        var normalizedPeriod = UsageWindow.ParsePeriod(period, "week", "day", "week", "month", "year");
        var summary = await analytics.EnterpriseAsync(ct);
        var series = await analytics.EnterpriseSeriesAsync(normalizedPeriod, null, ct);
        var billStatuses = await db.Bills.AsNoTracking()
            .GroupBy(b => b.Status)
            .Select(g => new BillStatusCountDto(g.Key, g.Count()))
            .ToListAsync(ct);
        var activeUsers = await db.Profiles.AsNoTracking().CountAsync(u => u.IsActive, ct);
        var inactiveUsers = await db.Profiles.AsNoTracking().CountAsync(u => !u.IsActive, ct);

        return ServiceResult<EnterpriseDashboardResponseDto>.Ok(new EnterpriseDashboardResponseDto(
            summary.TotalZones,
            summary.TotalMeters,
            summary.CriticalAlerts,
            activeUsers,
            inactiveUsers,
            normalizedPeriod,
            billStatuses,
            summary.ConsumptionByZone,
            new DashboardSeriesDto(series.Points.Select(p => new DashboardPointDto(p.Label, p.ConsumptionKwh ?? 0m)).ToList()),
            summary.RecentCriticalAlerts));
    }

    public async Task<ServiceResult<ZoneDashboardResponseDto>> GetZoneDashboardAsync(CallerContext caller, string? period, CancellationToken ct)
    {
        if (!caller.IsZoneAdmin || caller.ZoneId is null)
            return ServiceResult<ZoneDashboardResponseDto>.Forbidden();

        var normalizedPeriod = UsageWindow.ParsePeriod(period, "week", "day", "week", "month", "year");
        var summary = await analytics.ZoneAsync(new ReadScope("zone", caller.ZoneId, null), new ChartQuery { Period = normalizedPeriod }, ct);
        if (summary is null)
            return ServiceResult<ZoneDashboardResponseDto>.NotFound();

        var billStatuses = await db.Bills.AsNoTracking()
            .Where(b => b.Customer.ZoneId == caller.ZoneId)
            .GroupBy(b => b.Status)
            .Select(g => new BillStatusCountDto(g.Key, g.Count()))
            .ToListAsync(ct);

        var recentAlerts = await db.Alerts.AsNoTracking()
            .Include(a => a.Zone)
            .Where(a => a.ZoneId == caller.ZoneId)
            .OrderByDescending(a => a.Timestamp)
            .Take(5)
            .Select(a => new AlertDto(a.Id, a.ZoneId, a.Zone.Name, a.Type, a.Severity, a.Status, a.Message, a.Timestamp))
            .ToListAsync(ct);

        return ServiceResult<ZoneDashboardResponseDto>.Ok(new ZoneDashboardResponseDto(
            summary.ZoneId,
            summary.ZoneName,
            summary.ActiveMeters,
            summary.PendingAlerts,
            summary.MonthToDateAverageDailyMeterKwh ?? 0m,
            summary.PriorMonthAverageDailyMeterKwh ?? 0m,
            normalizedPeriod,
            billStatuses,
            new DashboardSeriesDto(summary.Consumption.Points.Select(p => new DashboardPointDto(p.Label, p.ConsumptionKwh ?? 0m)).ToList()),
            recentAlerts));
    }

    public async Task<ServiceResult<EndUserDashboardResponseDto>> GetEndUserDashboardAsync(CallerContext caller, string? period, CancellationToken ct)
    {
        if (!caller.IsCustomer)
            return ServiceResult<EndUserDashboardResponseDto>.Forbidden();

        var normalizedPeriod = UsageWindow.ParsePeriod(period, "week", "day", "week", "month", "year");
        var summary = await analytics.EndUserAsync(new ReadScope("end-user", null, caller.ProfileId), new ChartQuery { Period = normalizedPeriod }, ct);
        if (summary is null)
            return ServiceResult<EndUserDashboardResponseDto>.NotFound();

        var billStatuses = await db.Bills.AsNoTracking()
            .Where(b => b.CustomerId == caller.ProfileId)
            .GroupBy(b => b.Status)
            .Select(g => new BillStatusCountDto(g.Key, g.Count()))
            .ToListAsync(ct);

        var notificationsResult = await GetNotificationsAsync(caller, unreadOnly: false, ct);
        var recentNotifications = (notificationsResult.Value ?? []).Take(5).ToList();

        return ServiceResult<EndUserDashboardResponseDto>.Ok(new EndUserDashboardResponseDto(
            summary.CustomerId,
            summary.CustomerName,
            summary.ZoneName,
            summary.SourceMeterNumber,
            summary.CurrentMonthConsumptionKwh ?? 0m,
            summary.CurrentBill,
            summary.OutstandingBalance,
            summary.LastPayment,
            normalizedPeriod,
            billStatuses,
            new DashboardSeriesDto(summary.Consumption.Points.Select(p => new DashboardPointDto(p.Label, p.ConsumptionKwh ?? 0m)).ToList()),
            recentNotifications));
    }
}
