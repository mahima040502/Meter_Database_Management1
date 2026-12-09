using MDMS.Application.Phase2Contracts;
using MDMS.Application.Phase3Contracts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Phase3Operations;

public sealed class BulkCommandService(
    ApplicationDbContext db,
    IRabbitMqCommandPublisher publisher) : IBulkCommandService
{
    private static readonly HashSet<string> AllowedCommands = new(StringComparer.Ordinal)
    {
        "PingMeter", "RequestLatestReading"
    };

    public async Task<ServiceResult<BulkCommandRequestDto>> CreateBulkCommandAsync(
        CallerContext caller,
        BulkCommandCreateRequest request,
        CancellationToken ct = default)
    {
        if (caller.Role != MdmsRoles.EnterpriseAdmin && caller.Role != MdmsRoles.ZoneAdmin)
            return ServiceResult<BulkCommandRequestDto>.Forbidden("Only Enterprise Admins and Zone Admins can submit bulk meter commands.");

        if (string.IsNullOrWhiteSpace(request.CommandType) || !AllowedCommands.Contains(request.CommandType.Trim()))
            return ServiceResult<BulkCommandRequestDto>.BadRequest("CommandType must be PingMeter or RequestLatestReading.");

        var distinctIds = request.MeterIds?.Distinct().ToList() ?? [];
        if (distinctIds.Count == 0)
            return ServiceResult<BulkCommandRequestDto>.BadRequest("Select at least one meter.");

        var meters = await db.Meters
            .Include(m => m.Owner)
            .Where(m => distinctIds.Contains(m.Id))
            .ToListAsync(ct);

        if (meters.Count != distinctIds.Count)
            return ServiceResult<BulkCommandRequestDto>.NotFound("One or more selected meters were not found.");

        if (caller.Role == MdmsRoles.ZoneAdmin)
        {
            if (!caller.ZoneId.HasValue || meters.Any(m => m.Owner.ZoneId != caller.ZoneId.Value))
                return ServiceResult<BulkCommandRequestDto>.Forbidden("Zone Admins can only submit bulk commands for meters in their assigned zone.");
        }

        var commandType = request.CommandType.Trim();
        var bulkRequest = new BulkCommandRequest
        {
            CommandType = commandType,
            RequestedByUserId = caller.ProfileId,
            TotalMeters = meters.Count,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow
        };

        foreach (var meter in meters)
        {
            bulkRequest.Commands.Add(new MeterCommand
            {
                MeterId = meter.Id,
                CommandType = commandType,
                Status = "Pending",
                RetryCount = 0,
                UpdatedAt = DateTime.UtcNow
            });
        }

        db.BulkCommandRequests.Add(bulkRequest);
        await db.SaveChangesAsync(ct);

        foreach (var cmd in bulkRequest.Commands)
        {
            await publisher.PublishAsync(new MeterCommandMessage(cmd.Id, bulkRequest.Id, cmd.MeterId, cmd.CommandType), ct);
            cmd.Status = "Queued";
            cmd.UpdatedAt = DateTime.UtcNow;
        }

        bulkRequest.Status = "Queued";
        await db.SaveChangesAsync(ct);

        return ServiceResult<BulkCommandRequestDto>.Created(MapToDto(bulkRequest, bulkRequest.Commands));
    }

    public async Task<ServiceResult<BulkCommandRequestDto>> GetBulkCommandAsync(
        CallerContext caller,
        int requestId,
        CancellationToken ct = default)
    {
        if (caller.Role != MdmsRoles.EnterpriseAdmin && caller.Role != MdmsRoles.ZoneAdmin)
            return ServiceResult<BulkCommandRequestDto>.Forbidden("Forbidden.");

        var bulkRequest = await db.BulkCommandRequests
            .Include(r => r.Commands)
            .ThenInclude(c => c.Meter)
            .ThenInclude(m => m.Owner)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);

        if (bulkRequest is null)
            return ServiceResult<BulkCommandRequestDto>.NotFound("Bulk command request not found.");

        if (caller.Role == MdmsRoles.ZoneAdmin &&
            (!caller.ZoneId.HasValue || bulkRequest.Commands.Any(c => c.Meter.Owner.ZoneId != caller.ZoneId.Value)))
        {
            return ServiceResult<BulkCommandRequestDto>.Forbidden("Forbidden.");
        }

        return ServiceResult<BulkCommandRequestDto>.Ok(MapToDto(bulkRequest, bulkRequest.Commands));
    }

    public async Task<ServiceResult<List<MeterCommandDto>>> GetBulkCommandItemsAsync(
        CallerContext caller,
        int requestId,
        CancellationToken ct = default)
    {
        if (caller.Role != MdmsRoles.EnterpriseAdmin && caller.Role != MdmsRoles.ZoneAdmin)
            return ServiceResult<List<MeterCommandDto>>.Forbidden("Forbidden.");

        var bulkRequest = await db.BulkCommandRequests
            .Include(r => r.Commands)
            .ThenInclude(c => c.Meter)
            .ThenInclude(m => m.Owner)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);

        if (bulkRequest is null)
            return ServiceResult<List<MeterCommandDto>>.NotFound("Bulk command request not found.");

        if (caller.Role == MdmsRoles.ZoneAdmin &&
            (!caller.ZoneId.HasValue || bulkRequest.Commands.Any(c => c.Meter.Owner.ZoneId != caller.ZoneId.Value)))
        {
            return ServiceResult<List<MeterCommandDto>>.Forbidden("Forbidden.");
        }

        var items = bulkRequest.Commands
            .OrderBy(c => c.Id)
            .Select(c => new MeterCommandDto(
                c.Id,
                c.BulkCommandRequestId,
                c.MeterId,
                c.Meter.Number,
                c.CommandType,
                c.Status,
                c.ResultPayload,
                c.RetryCount,
                c.UpdatedAt))
            .ToList();

        return ServiceResult<List<MeterCommandDto>>.Ok(items);
    }

    private static BulkCommandRequestDto MapToDto(BulkCommandRequest r, ICollection<MeterCommand> commands)
    {
        var pending = commands.Count(c => c.Status == "Pending");
        var queued = commands.Count(c => c.Status == "Queued");
        var processing = commands.Count(c => c.Status == "Processing");
        var succeeded = commands.Count(c => c.Status == "Succeeded");
        var failed = commands.Count(c => c.Status == "Failed");

        var derivedStatus = r.Status;
        if (commands.Count > 0)
        {
            if (succeeded == commands.Count) derivedStatus = "Completed";
            else if (failed > 0 && succeeded + failed == commands.Count) derivedStatus = "PartiallyFailed";
            else if (processing > 0) derivedStatus = "Processing";
            else if (queued > 0) derivedStatus = "Queued";
        }

        return new BulkCommandRequestDto(
            r.Id,
            r.CommandType,
            r.RequestedByUserId,
            r.TotalMeters,
            derivedStatus,
            r.CreatedAt,
            pending,
            queued,
            processing,
            succeeded,
            failed);
    }
}
