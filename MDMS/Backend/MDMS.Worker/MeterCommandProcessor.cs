using System.Text.Json;
using MDMS.Application.Phase3Contracts;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Worker;

public sealed class MeterCommandProcessor(
    ApplicationDbContext db,
    ILogger<MeterCommandProcessor> logger)
{
    private const int MaxRetries = 2;

    public async Task ProcessAsync(MeterCommandMessage message, CancellationToken ct)
    {
        var command = await db.MeterCommands
            .AsTracking()
            .Include(c => c.Meter)
            .FirstOrDefaultAsync(c => c.Id == message.MeterCommandId, ct);

        if (command is null)
        {
            logger.LogWarning("MeterCommand {CommandId} not found in database; skipping.", message.MeterCommandId);
            return;
        }

        // Idempotency check: if already terminal, do not re-process.
        if (command.Status is "Succeeded" or "Failed")
        {
            logger.LogInformation("MeterCommand {CommandId} already in terminal state {Status}; skipping.", command.Id, command.Status);
            return;
        }

        command.Status = "Processing";
        command.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        for (int attempt = 0; attempt <= MaxRetries; attempt++)
        {
            try
            {
                string payload = command.CommandType switch
                {
                    "PingMeter" => await ExecutePingAsync(command.Meter.Number, ct),
                    "RequestLatestReading" => await ExecuteLatestReadingAsync(command.MeterId, command.Meter.Number, ct),
                    _ => throw new InvalidOperationException($"Unsupported command type: {command.CommandType}")
                };

                command.Status = "Succeeded";
                command.ResultPayload = payload;
                command.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);

                await UpdateBulkRequestStatusAsync(command.BulkCommandRequestId, ct);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                command.RetryCount = attempt + 1;
                command.UpdatedAt = DateTime.UtcNow;
                logger.LogWarning(ex, "Attempt {Attempt} failed for MeterCommand {CommandId}.", attempt + 1, command.Id);

                if (attempt == MaxRetries)
                {
                    command.Status = "Failed";
                    command.ResultPayload = JsonSerializer.Serialize(new { error = ex.Message });
                    await db.SaveChangesAsync(ct);
                    await UpdateBulkRequestStatusAsync(command.BulkCommandRequestId, ct);
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * (attempt + 1)), ct);
            }
        }
    }

    private static async Task<string> ExecutePingAsync(string meterNumber, CancellationToken ct)
    {
        await Task.Delay(50, ct);
        var latencyMs = Random.Shared.Next(18, 65);
        return $"Reachable - Meter {meterNumber} Latency {latencyMs}ms";
    }

    private async Task<string> ExecuteLatestReadingAsync(int meterId, string meterNumber, CancellationToken ct)
    {
        var latest = await db.MeterReadings
            .Where(r => r.MeterId == meterId)
            .OrderByDescending(r => r.Timestamp)
            .FirstOrDefaultAsync(ct);

        if (latest is null)
            return JsonSerializer.Serialize(new { meter = meterNumber, message = "No readings recorded yet." });

        return JsonSerializer.Serialize(new
        {
            meter = meterNumber,
            readingKwh = latest.Reading,
            consumptionKwh = latest.Consumption,
            interval = latest.Interval,
            timestampUtc = latest.Timestamp
        });
    }

    private async Task UpdateBulkRequestStatusAsync(int bulkRequestId, CancellationToken ct)
    {
        var bulk = await db.BulkCommandRequests
            .AsTracking()
            .Include(r => r.Commands)
            .FirstOrDefaultAsync(r => r.Id == bulkRequestId, ct);

        if (bulk is null || bulk.Commands.Count == 0)
            return;

        var total = bulk.Commands.Count;
        var succeeded = bulk.Commands.Count(c => c.Status == "Succeeded");
        var failed = bulk.Commands.Count(c => c.Status == "Failed");

        if (succeeded == total)
            bulk.Status = "Completed";
        else if (failed > 0 && succeeded + failed == total)
            bulk.Status = "PartiallyFailed";
        else if (bulk.Commands.Any(c => c.Status == "Processing"))
            bulk.Status = "Processing";

        await db.SaveChangesAsync(ct);
    }
}
