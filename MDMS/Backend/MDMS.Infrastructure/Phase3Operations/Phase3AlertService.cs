using MDMS.Application.Phase2Contracts;
using MDMS.Application.Phase3Contracts;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Phase3Operations;

public sealed class Phase3AlertService(ApplicationDbContext db) : IPhase3AlertService
{
    public async Task<ServiceResult<List<HighConsumptionAlertDto>>> GetAlertsAsync(CallerContext caller, CancellationToken ct = default)
    {
        var query = db.Alerts
            .Include(a => a.Meter)
            .AsQueryable();

        if (caller.Role == MdmsRoles.Customer)
        {
            query = query.Where(a => a.Meter != null && a.Meter.OwnerId == caller.ProfileId);
        }
        else if (caller.Role == MdmsRoles.ZoneAdmin)
        {
            if (!caller.ZoneId.HasValue)
                return ServiceResult<List<HighConsumptionAlertDto>>.Forbidden("Zone Admin has no assigned zone.");
            query = query.Where(a => a.ZoneId == caller.ZoneId.Value);
        }

        var alerts = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Select(a => new HighConsumptionAlertDto(
                a.Id,
                a.MeterId,
                a.Meter != null ? a.Meter.Number : $"ZONE-{a.ZoneId}",
                a.ZoneId,
                a.Consumption,
                a.Threshold,
                a.BillingPeriod,
                a.Message,
                a.Status,
                a.CreatedAt))
            .ToListAsync(ct);

        return ServiceResult<List<HighConsumptionAlertDto>>.Ok(alerts);
    }
}
