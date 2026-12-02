using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MDMS.Infrastructure.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EnterpriseSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    DataRetentionMonths = table.Column<int>(type: "integer", nullable: false),
                    AutoLogoutMinutes = table.Column<int>(type: "integer", nullable: false),
                    AuditRetentionMonths = table.Column<int>(type: "integer", nullable: false),
                    TimeZone = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Language = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Currency = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    EmailEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    SmsEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnterpriseSettings", x => x.Id);
                    table.CheckConstraint("CK_EnterpriseSettings_Singleton", "\"Id\" = 1");
                });

            migrationBuilder.CreateTable(
                name: "Zones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'10000', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Location = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Pincode = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Description = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zones", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Alerts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ZoneId = table.Column<int>(type: "integer", nullable: false),
                    Severity = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Status = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Type = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Message = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alerts", x => x.Id);
                    table.CheckConstraint("CK_Alerts_State", "\"Severity\" IN ('Info','Warning','Critical') AND \"Status\" IN ('Pending','Resolved')");
                    table.ForeignKey(
                        name: "FK_Alerts_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'10000', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Email = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Phone = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Address = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Role = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    ZoneId = table.Column<int>(type: "integer", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    JoinedOn = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                    table.UniqueConstraint("AK_Users_Id_Role", x => new { x.Id, x.Role });
                    table.CheckConstraint("CK_Users_RoleZone", "(\"Role\" = 'EnterpriseAdmin' AND \"ZoneId\" IS NULL) OR (\"Role\" IN ('ZoneAdmin', 'Customer') AND \"ZoneId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Users_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ZoneSettings",
                columns: table => new
                {
                    ZoneId = table.Column<int>(type: "integer", nullable: false),
                    HighConsumptionKwh = table.Column<decimal>(type: "numeric(16,3)", precision: 16, scale: 3, nullable: false),
                    LowConsumptionKwh = table.Column<decimal>(type: "numeric(16,3)", precision: 16, scale: 3, nullable: false),
                    AbnormalFrequencyMinutes = table.Column<int>(type: "integer", nullable: false),
                    InactiveMeterHours = table.Column<int>(type: "integer", nullable: false),
                    EmailEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    SmsEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZoneSettings", x => x.ZoneId);
                    table.ForeignKey(
                        name: "FK_ZoneSettings_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Action = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Resource = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Status = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditLogs", x => x.Id);
                    table.CheckConstraint("CK_AuditLogs_Status", "\"Status\" IN ('Success','Failure')");
                    table.ForeignKey(
                        name: "FK_AuditLogs_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Bills",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CustomerId = table.Column<int>(type: "integer", nullable: false),
                    CustomerRole = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false, defaultValue: "Customer"),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bills", x => x.Id);
                    table.CheckConstraint("CK_Bills_CustomerRole", "\"CustomerRole\" = 'Customer'");
                    table.CheckConstraint("CK_Bills_Statement", "\"Amount\" >= 0 AND extract(day from \"Month\") = 1 AND \"DueDate\" >= \"Month\" AND ((\"Status\" = 'Paid' AND \"PaidOn\" >= \"Month\" AND \"PaidOn\" IS NOT NULL) OR (\"Status\" IN ('Pending', 'Overdue') AND \"PaidOn\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_Bills_Users_CustomerId_CustomerRole",
                        columns: x => new { x.CustomerId, x.CustomerRole },
                        principalTable: "Users",
                        principalColumns: new[] { "Id", "Role" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Meters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'10000', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    OwnerId = table.Column<int>(type: "integer", nullable: false),
                    OwnerRole = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false, defaultValue: "Customer"),
                    Address = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    InstalledOn = table.Column<DateOnly>(type: "date", nullable: false),
                    TariffCategory = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    LastReading = table.Column<decimal>(type: "numeric(16,3)", precision: 16, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Meters", x => x.Id);
                    table.CheckConstraint("CK_Meters_OwnerRole", "\"OwnerRole\" = 'Customer' AND \"OwnerRole\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_Meters_Users_OwnerId_OwnerRole",
                        columns: x => new { x.OwnerId, x.OwnerRole },
                        principalTable: "Users",
                        principalColumns: new[] { "Id", "Role" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CustomerId = table.Column<int>(type: "integer", nullable: false),
                    CustomerRole = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false, defaultValue: "Customer"),
                    Type = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Message = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsRead = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                    table.CheckConstraint("CK_Notifications_CustomerRole", "\"CustomerRole\" = 'Customer'");
                    table.ForeignKey(
                        name: "FK_Notifications_Users_CustomerId_CustomerRole",
                        columns: x => new { x.CustomerId, x.CustomerRole },
                        principalTable: "Users",
                        principalColumns: new[] { "Id", "Role" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserNotificationPreferences",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    EmailEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    SmsEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserNotificationPreferences", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_UserNotificationPreferences_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BillDays",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reading = table.Column<decimal>(type: "numeric(16,3)", precision: 16, scale: 3, nullable: false),
                    Consumption = table.Column<decimal>(type: "numeric(16,3)", precision: 16, scale: 3, nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillDays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BillDays_Bills_BillId",
                        column: x => x.BillId,
                        principalTable: "Bills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MeterReadings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MeterId = table.Column<int>(type: "integer", nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reading = table.Column<decimal>(type: "numeric(16,3)", precision: 16, scale: 3, nullable: false),
                    Consumption = table.Column<decimal>(type: "numeric(16,3)", precision: 16, scale: 3, nullable: false),
                    Interval = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Source = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Notes = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterReadings", x => x.Id);
                    table.CheckConstraint("CK_MeterReadings_Interval", "\"Interval\" IN ('Hourly','Daily') AND \"Reading\" >= 0 AND \"Consumption\" >= 0");
                    table.ForeignKey(
                        name: "FK_MeterReadings_Meters_MeterId",
                        column: x => x.MeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_ZoneId_Timestamp",
                table: "Alerts",
                columns: new[] { "ZoneId", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Timestamp",
                table: "AuditLogs",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_UserId_Timestamp",
                table: "AuditLogs",
                columns: new[] { "UserId", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_BillDays_BillId_Date",
                table: "BillDays",
                columns: new[] { "BillId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bills_CustomerId_CustomerRole",
                table: "Bills",
                columns: new[] { "CustomerId", "CustomerRole" });

            migrationBuilder.CreateIndex(
                name: "IX_Bills_CustomerId_Month",
                table: "Bills",
                columns: new[] { "CustomerId", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_Interval_Timestamp",
                table: "MeterReadings",
                columns: new[] { "Interval", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_MeterId_Interval_Timestamp",
                table: "MeterReadings",
                columns: new[] { "MeterId", "Interval", "Timestamp" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Meters_Number",
                table: "Meters",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Meters_OwnerId_OwnerRole",
                table: "Meters",
                columns: new[] { "OwnerId", "OwnerRole" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_CustomerId_CustomerRole",
                table: "Notifications",
                columns: new[] { "CustomerId", "CustomerRole" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_CustomerId_Timestamp",
                table: "Notifications",
                columns: new[] { "CustomerId", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_ZoneId",
                table: "Users",
                column: "ZoneId",
                unique: true,
                filter: "\"Role\" = 'ZoneAdmin'");

            migrationBuilder.CreateIndex(
                name: "IX_Users_ZoneId_Role",
                table: "Users",
                columns: new[] { "ZoneId", "Role" });

            migrationBuilder.CreateIndex(
                name: "IX_Zones_Name",
                table: "Zones",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Alerts");

            migrationBuilder.DropTable(
                name: "AuditLogs");

            migrationBuilder.DropTable(
                name: "BillDays");

            migrationBuilder.DropTable(
                name: "EnterpriseSettings");

            migrationBuilder.DropTable(
                name: "MeterReadings");

            migrationBuilder.DropTable(
                name: "Notifications");

            migrationBuilder.DropTable(
                name: "UserNotificationPreferences");

            migrationBuilder.DropTable(
                name: "ZoneSettings");

            migrationBuilder.DropTable(
                name: "Bills");

            migrationBuilder.DropTable(
                name: "Meters");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropTable(
                name: "Zones");
        }
    }
}
