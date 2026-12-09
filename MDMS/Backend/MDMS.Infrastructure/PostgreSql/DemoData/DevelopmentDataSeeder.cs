using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.PostgreSql.DemoData;

public static class DevelopmentDataSeeder
{
    private static readonly (string Name, string Location, string Pincode, string Admin)[] Zones =
    [
        ("North Delhi", "Civil Lines", "110054", "Meera Anand"),
        ("South Delhi", "Saket", "110017", "Kabir Shah"),
        ("East Delhi", "Preet Vihar", "110092", "Anjali Rao"),
        ("West Delhi", "Janakpuri", "110058", "Rohan Batra")
    ];

    private static readonly string[] FirstNames =
        ["Asha", "Arjun", "Diya", "Dev", "Isha", "Kabir", "Leela", "Manav", "Naina", "Om", "Priya", "Ravi"];
    private static readonly string[] Surnames = ["Kapoor", "Menon", "Jain", "Sethi"];

    /// <summary>Installs one coherent snapshot into an empty MDMS database after its migrations are applied.</summary>
    public static async Task<bool> SeedAsync(ApplicationDbContext db, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // PostgreSQL releases this transaction-scoped lock on commit, rollback or loss of connection.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(624079191)", ct);
        if (await db.Zones.AnyAsync(ct) || await db.Profiles.AnyAsync(ct))
            return false;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var statementMonth = new DateOnly(today.Year, today.Month, 1);
        AddOrganisation(db, statementMonth);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        for (int zoneId = 1; zoneId <= Zones.Length; zoneId++)
        {
            for (int number = 1; number <= FirstNames.Length; number++)
            {
                AddCustomerHistory(db, zoneId, number, statementMonth, today);
                await db.SaveChangesAsync(ct);
                // Keep only one customer's history in EF's tracker at a time.
                db.ChangeTracker.Clear();
            }
            AddZoneActivity(db, zoneId, today);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private static void AddOrganisation(ApplicationDbContext db, DateOnly month)
    {
        AddUser(db, new User
        {
            Id = 1, Name = "Sana Iyer", Email = "sana.iyer@example.test", Phone = "011-5550-0001",
            Address = "Delhi operations office", Role = "EnterpriseAdmin", IsActive = true, JoinedOn = month.AddYears(-4)
        });
        db.EnterpriseSettings.Add(new EnterpriseSettings
        {
            Id = 1, DataRetentionMonths = 36, AutoLogoutMinutes = 30, AuditRetentionMonths = 60,
            TimeZone = "Asia/Kolkata", Language = "en-IN", Currency = "INR", EmailEnabled = true, SmsEnabled = false
        });
        for (int zoneId = 1; zoneId <= Zones.Length; zoneId++)
        {
            var area = Zones[zoneId - 1];
            db.Zones.Add(new Zone
            {
                Id = zoneId, Name = area.Name, Location = area.Location, Pincode = area.Pincode,
                Description = $"Residential and mixed-use connections served by the {area.Location} office.",
                IsActive = true
            });
            AddUser(db, new User
            {
                Id = 10 + zoneId, ZoneId = zoneId, Name = area.Admin, Email = $"zone{zoneId}.admin@example.test",
                Phone = $"011-5551-000{zoneId}", Address = $"{area.Location} zone office", Role = "ZoneAdmin",
                IsActive = true, JoinedOn = month.AddYears(-3)
            });
            db.ZoneSettings.Add(new ZoneSettings
            {
                ZoneId = zoneId, HighConsumptionKwh = 25 + zoneId, LowConsumptionKwh = 1.5m,
                AbnormalFrequencyMinutes = 15, InactiveMeterHours = 48, EmailEnabled = true, SmsEnabled = zoneId == 1
            });
        }
    }

    private static void AddUser(ApplicationDbContext db, User user)
    {
        db.Profiles.Add(user);
        db.UserNotificationPreferences.Add(new UserNotificationPreference
        {
            UserId = user.Id, EmailEnabled = true, SmsEnabled = user.Id % 3 == 0
        });
    }

    private static void AddCustomerHistory(ApplicationDbContext db, int zoneId, int number, DateOnly month, DateOnly today)
    {
        var joined = month.AddMonths(-(12 + number + (zoneId % 2)));
        var customer = new User
        {
            Id = 100 * zoneId + number, ZoneId = zoneId,
            Name = $"{FirstNames[number - 1]} {Surnames[zoneId - 1]}",
            Email = $"{FirstNames[number - 1].ToLowerInvariant()}.{Surnames[zoneId - 1].ToLowerInvariant()}@example.test",
            Phone = $"011-555{zoneId}-{number:D4}", Address = $"{8 + number}, Block {zoneId}, {Zones[zoneId - 1].Location}",
            Role = "Customer", IsActive = number != 12, JoinedOn = joined
        };
        AddUser(db, customer);

        var meters = new List<Meter> { CreateMeter(customer, zoneId, number, false) };
        if (number == 1 || number == 7)
            meters.Add(CreateMeter(customer, zoneId, number, true));
        db.Meters.AddRange(meters);
        Bill? statement = null;
        for (var date = joined; date < today; date = date.AddDays(1))
        {
            decimal consumption = 0;
            decimal reading = 0;
            decimal dailyCost = 0;
            foreach (var meter in meters)
            {
                var sample = MeterReadingSeedGenerator.AddDay(db, meter, zoneId, date, date >= today.AddDays(-2));
                consumption += sample.Kwh;
                reading += meter.LastReading;
                dailyCost += sample.Cost;
            }
            // The issue month follows the service month, so the current statement always has complete daily lines.
            if (date >= month)
                continue;
            if (date.Day == 1)
            {
                statement = CreateStatement(customer, date.AddMonths(1), month, number);
                db.Bills.Add(statement);
            }
            statement!.Days.Add(new BillDay { Date = date, Reading = reading, Consumption = consumption, Cost = dailyCost });
            statement.Amount += dailyCost;
        }
        AddNotifications(db, customer, month, today);
    }

    private static Meter CreateMeter(User customer, int zoneId, int number, bool second)
    {
        int id = zoneId * 1000 + number + (second ? 50 : 0);
        return new Meter
        {
            Id = id, Number = $"DL-{id:D6}", OwnerId = customer.Id, Address = customer.Address + (second ? ", annex" : ""),
            InstalledOn = customer.JoinedOn, TariffCategory = second ? "Small commercial" : "Domestic",
            IsActive = customer.IsActive, LastReading = 0
        };
    }

    private static Bill CreateStatement(User customer, DateOnly issued, DateOnly latest, int number)
    {
        string status = issued == latest ? "Pending" : issued == latest.AddMonths(-1) ? "Overdue" : "Paid";
        return new Bill
        {
            CustomerId = customer.Id, Month = issued, Status = status,
            DueDate = issued.AddMonths(1).AddDays(-1),
            PaidOn = status == "Paid" ? issued.AddDays(5 + number % 12) : null
        };
    }

    private static void AddNotifications(ApplicationDbContext db, User customer, DateOnly month, DateOnly today)
    {
        var latest = today.AddDays(-1);
        var previousPaid = month.AddMonths(-2).AddDays(5 + customer.Id % 100 % 12);
        Add("BillGenerated", "Your new monthly statement is available.", month, false);
        Add("PaymentDueSoon", "Your previous statement is approaching its due date.", month.AddDays(-4), true);
        Add("PaymentReceived", "Your payment was recorded for the earlier statement.", previousPaid, true);
        Add("HighConsumption", "One of your recent daily readings was higher than your usual usage.", latest.AddDays(-3), false);
        Add("Maintenance", "Scheduled maintenance was announced for your local supply area.", latest.AddDays(-7), true);

        void Add(string type, string message, DateOnly date, bool read)
        {
            db.Notifications.Add(new Notification
            {
                CustomerId = customer.Id, Type = type, Message = message, IsRead = read,
                Timestamp = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
            });
        }
    }

    private static void AddZoneActivity(ApplicationDbContext db, int zoneId, DateOnly today)
    {
        string[] types = ["Consumption spike", "Meter inactive", "Reading frequency"];
        string[] severity = ["Warning", "Critical", "Info"];
        for (int index = 0; index < 6; index++)
        {
            string type = types[index % types.Length];
            db.Alerts.Add(new Alert
            {
                ZoneId = zoneId, Type = type, Severity = severity[index % severity.Length],
                Status = index < 4 ? "Pending" : "Resolved",
                Message = $"{type} flagged on DL-{zoneId * 1000 + index + 1:D6} in {Zones[zoneId - 1].Location}.",
                Timestamp = today.AddDays(-1 - index).ToDateTime(new TimeOnly(11, zoneId * 5), DateTimeKind.Utc)
            });
        }
        for (int index = 0; index < 10; index++)
        {
            bool report = index % 3 == 0;
            db.AuditLogs.Add(new AuditLog
            {
                UserId = report ? 1 : 10 + zoneId, Action = report ? "Viewed zone report" : "Viewed meter details",
                Resource = report ? $"Zone/{zoneId}" : $"Meter/{zoneId * 1000 + index + 1}",
                Status = index == 7 ? "Failure" : "Success",
                Timestamp = today.AddDays(-1 - index).ToDateTime(new TimeOnly(9, zoneId * 10), DateTimeKind.Utc)
            });
        }
    }
}
