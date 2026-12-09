using MDMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.PostgreSql;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<IdentityUser<int>, IdentityRole<int>, int>(options)
{
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<User> Profiles => Set<User>();
    public DbSet<Meter> Meters => Set<Meter>();
    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<BillDay> BillDays => Set<BillDay>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ZoneSettings> ZoneSettings => Set<ZoneSettings>();
    public DbSet<EnterpriseSettings> EnterpriseSettings => Set<EnterpriseSettings>();
    public DbSet<UserNotificationPreference> UserNotificationPreferences => Set<UserNotificationPreference>();
    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();
    public DbSet<UserInboxNotification> UserInboxNotifications => Set<UserInboxNotification>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<BulkCommandRequest> BulkCommandRequests => Set<BulkCommandRequest>();
    public DbSet<MeterCommand> MeterCommands => Set<MeterCommand>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(16, 3);
        builder.Properties<string>().HaveMaxLength(250);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        var zones = model.Entity<Zone>();
        zones.HasIndex(z => z.Name).IsUnique();
        // Reserve the low identifiers for the stable development links.
        zones.Property(z => z.Id).HasIdentityOptions(startValue: 10000);

        var users = model.Entity<User>();
        users.Property(u => u.Id).HasIdentityOptions(startValue: 10000);
        users.HasAlternateKey(u => new { u.Id, u.Role });
        users.HasIndex(u => u.Email).IsUnique();
        users.HasIndex(u => u.IdentityUserId).IsUnique();
        users.HasIndex(u => new { u.ZoneId, u.Role });
        users.HasIndex(u => u.ZoneId).IsUnique().HasFilter("\"Role\" = 'ZoneAdmin'");
        users.HasOne(u => u.Zone).WithMany(z => z.Users).HasForeignKey(u => u.ZoneId).OnDelete(DeleteBehavior.Restrict);
        users.HasOne<IdentityUser<int>>().WithOne().HasForeignKey<User>(u => u.IdentityUserId).OnDelete(DeleteBehavior.Restrict);
        users.ToTable("Users", t => t.HasCheckConstraint("CK_Users_RoleZone",
            "(\"Role\" = 'EnterpriseAdmin' AND \"ZoneId\" IS NULL) OR (\"Role\" IN ('ZoneAdmin', 'Customer') AND \"ZoneId\" IS NOT NULL)"));

        var meters = model.Entity<Meter>();
        meters.Property(m => m.Id).HasIdentityOptions(startValue: 10000);
        meters.HasIndex(m => m.Number).IsUnique();
        // The composite foreign key requires a customer, and the owner's zone is the meter's zone.
        meters.Property<string>("OwnerRole").IsRequired().HasDefaultValue("Customer");
        meters.HasOne(m => m.Owner).WithMany(u => u.Meters)
            .HasForeignKey(nameof(Meter.OwnerId), "OwnerRole").HasPrincipalKey(u => new { u.Id, u.Role })
            .OnDelete(DeleteBehavior.Restrict);
        meters.ToTable(t => t.HasCheckConstraint("CK_Meters_OwnerRole", "\"OwnerRole\" = 'Customer' AND \"OwnerRole\" IS NOT NULL"));

        var readings = model.Entity<MeterReading>();
        readings.HasIndex(r => new { r.MeterId, r.Interval, r.Timestamp }).IsUnique();
        readings.HasIndex(r => new { r.Interval, r.Timestamp });
        readings.ToTable(t => t.HasCheckConstraint("CK_MeterReadings_Interval",
            "\"Interval\" IN ('Hourly','Daily') AND \"Reading\" >= 0 AND \"Consumption\" >= 0"));

        var bills = model.Entity<Bill>();
        bills.Property(b => b.Amount).HasPrecision(14, 2);
        bills.HasIndex(b => new { b.CustomerId, b.Month }).IsUnique();
        bills.HasIndex(b => new { b.MeterId, b.BillingPeriod }).IsUnique().HasFilter("\"MeterId\" IS NOT NULL AND \"BillingPeriod\" IS NOT NULL");
        bills.HasOne(b => b.Meter).WithMany().HasForeignKey(b => b.MeterId).OnDelete(DeleteBehavior.Restrict);
        bills.Property<string>("CustomerRole").IsRequired().HasDefaultValue("Customer");
        bills.HasOne(b => b.Customer).WithMany().HasForeignKey(nameof(Bill.CustomerId), "CustomerRole")
            .HasPrincipalKey(u => new { u.Id, u.Role }).OnDelete(DeleteBehavior.Restrict);
        bills.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Bills_CustomerRole", "\"CustomerRole\" = 'Customer'");
            t.HasCheckConstraint("CK_Bills_Statement",
                "\"Amount\" >= 0 AND extract(day from \"Month\") = 1 AND \"DueDate\" >= \"Month\" AND ((\"Status\" = 'Paid' AND \"PaidOn\" >= \"Month\" AND \"PaidOn\" IS NOT NULL) OR (\"Status\" IN ('Pending', 'Overdue', 'Unpaid') AND \"PaidOn\" IS NULL))");
        });
        var days = model.Entity<BillDay>();
        days.Property(d => d.Cost).HasPrecision(14, 2);
        days.HasIndex(d => new { d.BillId, d.Date }).IsUnique();

        var alerts = model.Entity<Alert>();
        alerts.HasIndex(a => new { a.ZoneId, a.Timestamp });
        alerts.HasOne(a => a.Meter).WithMany().HasForeignKey(a => a.MeterId).OnDelete(DeleteBehavior.Restrict);
        alerts.ToTable(t => t.HasCheckConstraint("CK_Alerts_State",
            "\"Severity\" IN ('Info','Warning','Critical') AND \"Status\" IN ('Pending','Resolved','Active')"));
        var notifications = model.Entity<Notification>();
        notifications.HasIndex(n => new { n.CustomerId, n.Timestamp });
        notifications.Property<string>("CustomerRole").IsRequired().HasDefaultValue("Customer");
        notifications.HasOne(n => n.Customer).WithMany().HasForeignKey(nameof(Notification.CustomerId), "CustomerRole")
            .HasPrincipalKey(u => new { u.Id, u.Role }).OnDelete(DeleteBehavior.Restrict);
        notifications.ToTable(t => t.HasCheckConstraint("CK_Notifications_CustomerRole", "\"CustomerRole\" = 'Customer'"));

        var audit = model.Entity<AuditLog>();
        audit.HasIndex(l => l.Timestamp);
        audit.HasIndex(l => new { l.UserId, l.Timestamp });
        audit.HasOne(l => l.User).WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.Restrict);
        audit.ToTable(t => t.HasCheckConstraint("CK_AuditLogs_Status", "\"Status\" IN ('Success','Failure')"));

        var zoneSettings = model.Entity<ZoneSettings>();
        zoneSettings.HasKey(s => s.ZoneId);
        zoneSettings.HasOne<Zone>().WithOne().HasForeignKey<ZoneSettings>(s => s.ZoneId);
        var preferences = model.Entity<UserNotificationPreference>();
        preferences.HasKey(p => p.UserId);
        preferences.HasOne<User>().WithOne().HasForeignKey<UserNotificationPreference>(p => p.UserId);
        var enterpriseSettings = model.Entity<EnterpriseSettings>();
        enterpriseSettings.Property(s => s.Id).ValueGeneratedNever();
        enterpriseSettings.ToTable(t => t.HasCheckConstraint("CK_EnterpriseSettings_Singleton", "\"Id\" = 1"));

        var imports = model.Entity<ImportJob>();
        imports.HasIndex(j => new { j.ZoneId, j.CreatedAtUtc });
        imports.HasOne(j => j.ImportedByUser).WithMany().HasForeignKey(j => j.ImportedByUserId).OnDelete(DeleteBehavior.Restrict);

        var inbox = model.Entity<UserInboxNotification>();
        inbox.HasIndex(n => new { n.RecipientId, n.RecipientRole, n.IsRead, n.Timestamp });
        inbox.HasOne(n => n.Recipient).WithMany().HasForeignKey(n => n.RecipientId).OnDelete(DeleteBehavior.Cascade);

        var payments = model.Entity<PaymentTransaction>();
        payments.Property(p => p.Amount).HasPrecision(14, 2);
        payments.HasIndex(p => p.ReferenceNumber).IsUnique();
        payments.HasIndex(p => p.BillId);
        payments.HasOne(p => p.Bill).WithMany(b => b.PaymentTransactions).HasForeignKey(p => p.BillId).OnDelete(DeleteBehavior.Cascade);

        var bulkRequests = model.Entity<BulkCommandRequest>();
        bulkRequests.HasIndex(r => r.CreatedAt);
        bulkRequests.HasOne(r => r.RequestedByUser).WithMany().HasForeignKey(r => r.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);

        var meterCommands = model.Entity<MeterCommand>();
        meterCommands.Property(c => c.ResultPayload).HasMaxLength(2000);
        meterCommands.HasIndex(c => new { c.BulkCommandRequestId, c.MeterId });
        meterCommands.HasOne(c => c.BulkCommandRequest).WithMany(r => r.Commands).HasForeignKey(c => c.BulkCommandRequestId).OnDelete(DeleteBehavior.Cascade);
        meterCommands.HasOne(c => c.Meter).WithMany().HasForeignKey(c => c.MeterId).OnDelete(DeleteBehavior.Restrict);
    }
}
