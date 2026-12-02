using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.PostgreSql;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<User> Users => Set<User>();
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

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(16, 3);
        builder.Properties<string>().HaveMaxLength(250);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        var zones = model.Entity<Zone>();
        zones.HasIndex(z => z.Name).IsUnique();
        // Reserve the low identifiers for the stable development links.
        zones.Property(z => z.Id).HasIdentityOptions(startValue: 10000);

        var users = model.Entity<User>();
        users.Property(u => u.Id).HasIdentityOptions(startValue: 10000);
        users.HasAlternateKey(u => new { u.Id, u.Role });
        users.HasIndex(u => u.Email).IsUnique();
        users.HasIndex(u => new { u.ZoneId, u.Role });
        users.HasIndex(u => u.ZoneId).IsUnique().HasFilter("\"Role\" = 'ZoneAdmin'");
        users.HasOne(u => u.Zone).WithMany(z => z.Users).HasForeignKey(u => u.ZoneId).OnDelete(DeleteBehavior.Restrict);
        users.ToTable(t => t.HasCheckConstraint("CK_Users_RoleZone",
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
        bills.Property<string>("CustomerRole").IsRequired().HasDefaultValue("Customer");
        bills.HasOne(b => b.Customer).WithMany().HasForeignKey(nameof(Bill.CustomerId), "CustomerRole")
            .HasPrincipalKey(u => new { u.Id, u.Role }).OnDelete(DeleteBehavior.Restrict);
        bills.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Bills_CustomerRole", "\"CustomerRole\" = 'Customer'");
            t.HasCheckConstraint("CK_Bills_Statement",
                "\"Amount\" >= 0 AND extract(day from \"Month\") = 1 AND \"DueDate\" >= \"Month\" AND ((\"Status\" = 'Paid' AND \"PaidOn\" >= \"Month\" AND \"PaidOn\" IS NOT NULL) OR (\"Status\" IN ('Pending', 'Overdue') AND \"PaidOn\" IS NULL))");
        });
        var days = model.Entity<BillDay>();
        days.Property(d => d.Cost).HasPrecision(14, 2);
        days.HasIndex(d => new { d.BillId, d.Date }).IsUnique();

        var alerts = model.Entity<Alert>();
        alerts.HasIndex(a => new { a.ZoneId, a.Timestamp });
        alerts.ToTable(t => t.HasCheckConstraint("CK_Alerts_State",
            "\"Severity\" IN ('Info','Warning','Critical') AND \"Status\" IN ('Pending','Resolved')"));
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
    }
}
