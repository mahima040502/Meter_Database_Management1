using MDMS.Application.Phase2Contracts;
using MDMS.Application.Phase3Contracts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Phase3Operations;
using MDMS.Infrastructure.PostgreSql;
using MDMS.Worker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MDMS.Tests;

public sealed class Phase3Tests
{
    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }

    private static async Task<(User Customer, Meter Meter)> SeedCustomerAndMeterAsync(ApplicationDbContext db, decimal opening, decimal closing)
    {
        var zone = new Zone { Id = 1, Name = "North" };
        var customer = new User
        {
            Id = 10,
            Name = "Test Customer",
            Email = "cust@test.local",
            Role = MdmsRoles.Customer,
            ZoneId = 1
        };
        var meter = new Meter
        {
            Id = 100,
            Number = "MTR-1001",
            OwnerId = 10,
            Owner = customer,
            Address = "123 Main St",
            IsActive = true,
            InstalledOn = new DateOnly(2025, 1, 1)
        };
        db.Zones.Add(zone);
        db.Profiles.Add(customer);
        db.Meters.Add(meter);
        db.MeterReadings.AddRange(
            new MeterReading
            {
                MeterId = 100,
                Timestamp = new DateTime(2026, 11, 1, 1, 0, 0, DateTimeKind.Utc),
                Reading = opening + 10m,
                Consumption = 10m,
                Interval = "Daily",
                Source = "Seed"
            },
            new MeterReading
            {
                MeterId = 100,
                Timestamp = new DateTime(2026, 11, 28, 1, 0, 0, DateTimeKind.Utc),
                Reading = closing,
                Consumption = closing - (opening + 10m),
                Interval = "Daily",
                Source = "Seed"
            });
        await db.SaveChangesAsync();
        return (customer, meter);
    }

    [Fact]
    public async Task GenerateBill_CalculatesFixedTariff_AndPreventsDuplicates()
    {
        await using var db = CreateDb();
        await SeedCustomerAndMeterAsync(db, 1250m, 1400m);

        var settings = Options.Create(new BillingSettings { FixedTariffPerKwh = 5.0m, HighConsumptionThresholdKwh = 200.0m });
        var svc = new Phase3BillingService(db, settings);
        var caller = new CallerContext(10, MdmsRoles.Customer, 1);

        var first = await svc.GenerateBillAsync(caller, new GenerateBillRequest(100, "2026-11"));
        Assert.True(first.Succeeded);
        Assert.Equal(150m, first.Value!.Consumption);
        Assert.Equal(750m, first.Value.Amount);
        Assert.Equal("Unpaid", first.Value.Status);

        var duplicate = await svc.GenerateBillAsync(caller, new GenerateBillRequest(100, "2026-11"));
        Assert.False(duplicate.Succeeded);
        Assert.Equal(409, duplicate.StatusCode);
    }

    [Fact]
    public async Task HighConsumptionAlert_CreatedOnlyWhenAboveThreshold()
    {
        await using var db = CreateDb();
        await SeedCustomerAndMeterAsync(db, 1000m, 1200m); // 200 kWh == threshold (no alert)

        var settings = Options.Create(new BillingSettings { FixedTariffPerKwh = 5.0m, HighConsumptionThresholdKwh = 200.0m });
        var svc = new Phase3BillingService(db, settings);
        var caller = new CallerContext(10, MdmsRoles.Customer, 1);

        var res1 = await svc.GenerateBillAsync(caller, new GenerateBillRequest(100, "2026-11"));
        Assert.True(res1.Succeeded);
        Assert.Empty(db.Alerts);

        // Now test > threshold (260 kWh)
        db.MeterReadings.Add(new MeterReading
        {
            MeterId = 100,
            Timestamp = new DateTime(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc),
            Reading = 1460m,
            Consumption = 260m,
            Interval = "Daily",
            Source = "Seed"
        });
        await db.SaveChangesAsync();

        var res2 = await svc.GenerateBillAsync(caller, new GenerateBillRequest(100, "2026-12"));
        Assert.True(res2.Succeeded);
        Assert.Single(db.Alerts);
        Assert.Equal("Active", db.Alerts.Single().Status);
        Assert.Equal(260m, db.Alerts.Single().Consumption);
    }

    [Fact]
    public async Task MockPayment_FailureKeepsUnpaid_SuccessMarksPaid()
    {
        await using var db = CreateDb();
        await SeedCustomerAndMeterAsync(db, 1000m, 1100m);
        var settings = Options.Create(new BillingSettings { FixedTariffPerKwh = 5.0m, HighConsumptionThresholdKwh = 200.0m });
        var billing = new Phase3BillingService(db, settings);
        var payments = new MockPaymentService(db);
        var caller = new CallerContext(10, MdmsRoles.Customer, 1);

        var bill = (await billing.GenerateBillAsync(caller, new GenerateBillRequest(100, "2026-11"))).Value!;

        var fail = await payments.ProcessMockPaymentAsync(caller, bill.Id, new MockPaymentRequest("UPI", SimulateFailure: true));
        Assert.True(fail.Succeeded);
        Assert.Equal("Failed", fail.Value!.Status);
        Assert.Equal("Unpaid", fail.Value.BillStatus);

        var ok = await payments.ProcessMockPaymentAsync(caller, bill.Id, new MockPaymentRequest("Card", SimulateFailure: false));
        Assert.True(ok.Succeeded);
        Assert.Equal("Succeeded", ok.Value!.Status);
        Assert.Equal("Paid", ok.Value.BillStatus);

        var secondPay = await payments.ProcessMockPaymentAsync(caller, bill.Id, new MockPaymentRequest("UPI", SimulateFailure: false));
        Assert.False(secondPay.Succeeded);
        Assert.Equal(409, secondPay.StatusCode);
    }

    [Fact]
    public async Task BulkCommand_AndWorkerIdempotency_Works()
    {
        await using var db = CreateDb();
        await SeedCustomerAndMeterAsync(db, 1000m, 1100m);
        var publisher = new FakePublisher();
        var bulkSvc = new BulkCommandService(db, publisher);
        var admin = new CallerContext(1, MdmsRoles.EnterpriseAdmin, null);

        var created = await bulkSvc.CreateBulkCommandAsync(admin, new BulkCommandCreateRequest("PingMeter", [100]));
        Assert.True(created.Succeeded);
        Assert.Single(publisher.Published);
        Assert.Equal("Queued", created.Value!.Status);

        var processor = new MeterCommandProcessor(db, NullLogger<MeterCommandProcessor>.Instance);
        await processor.ProcessAsync(publisher.Published[0], CancellationToken.None);

        var cmd = await db.MeterCommands.FirstAsync();
        Assert.Equal("Succeeded", cmd.Status);
        Assert.Contains("Reachable", cmd.ResultPayload);
        var firstPayload = cmd.ResultPayload;

        // Re-delivering the same message must be idempotent
        await processor.ProcessAsync(publisher.Published[0], CancellationToken.None);
        var cmdAfter = await db.MeterCommands.FirstAsync();
        Assert.Equal(firstPayload, cmdAfter.ResultPayload);
    }

    private sealed class FakePublisher : IRabbitMqCommandPublisher
    {
        public List<MeterCommandMessage> Published { get; } = [];
        public Task PublishAsync(MeterCommandMessage message, CancellationToken ct = default)
        {
            Published.Add(message);
            return Task.CompletedTask;
        }
    }
}
