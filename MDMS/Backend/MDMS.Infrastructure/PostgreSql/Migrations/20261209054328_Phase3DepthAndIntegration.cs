using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MDMS.Infrastructure.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Phase3DepthAndIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Bills_Statement",
                table: "Bills");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Alerts_State",
                table: "Alerts");

            migrationBuilder.AddColumn<string>(
                name: "BillingPeriod",
                table: "Bills",
                type: "character varying(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingReading",
                table: "Bills",
                type: "numeric(16,3)",
                precision: 16,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Consumption",
                table: "Bills",
                type: "numeric(16,3)",
                precision: 16,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Bills",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "MeterId",
                table: "Bills",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OpeningReading",
                table: "Bills",
                type: "numeric(16,3)",
                precision: 16,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TariffPerKwh",
                table: "Bills",
                type: "numeric(16,3)",
                precision: 16,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingPeriod",
                table: "Alerts",
                type: "character varying(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Consumption",
                table: "Alerts",
                type: "numeric(16,3)",
                precision: 16,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Alerts",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "MeterId",
                table: "Alerts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Threshold",
                table: "Alerts",
                type: "numeric(16,3)",
                precision: 16,
                scale: 3,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BulkCommandRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CommandType = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    RequestedByUserId = table.Column<int>(type: "integer", nullable: false),
                    TotalMeters = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BulkCommandRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BulkCommandRequests_Users_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillId = table.Column<int>(type: "integer", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Status = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentTransactions_Bills_BillId",
                        column: x => x.BillId,
                        principalTable: "Bills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MeterCommands",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BulkCommandRequestId = table.Column<int>(type: "integer", nullable: false),
                    MeterId = table.Column<int>(type: "integer", nullable: false),
                    CommandType = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Status = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    ResultPayload = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RetryCount = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterCommands", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeterCommands_BulkCommandRequests_BulkCommandRequestId",
                        column: x => x.BulkCommandRequestId,
                        principalTable: "BulkCommandRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MeterCommands_Meters_MeterId",
                        column: x => x.MeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Bills_MeterId_BillingPeriod",
                table: "Bills",
                columns: new[] { "MeterId", "BillingPeriod" },
                unique: true,
                filter: "\"MeterId\" IS NOT NULL AND \"BillingPeriod\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bills_Statement",
                table: "Bills",
                sql: "\"Amount\" >= 0 AND extract(day from \"Month\") = 1 AND \"DueDate\" >= \"Month\" AND ((\"Status\" = 'Paid' AND \"PaidOn\" >= \"Month\" AND \"PaidOn\" IS NOT NULL) OR (\"Status\" IN ('Pending', 'Overdue', 'Unpaid') AND \"PaidOn\" IS NULL))");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_MeterId",
                table: "Alerts",
                column: "MeterId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Alerts_State",
                table: "Alerts",
                sql: "\"Severity\" IN ('Info','Warning','Critical') AND \"Status\" IN ('Pending','Resolved','Active')");

            migrationBuilder.CreateIndex(
                name: "IX_BulkCommandRequests_CreatedAt",
                table: "BulkCommandRequests",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_BulkCommandRequests_RequestedByUserId",
                table: "BulkCommandRequests",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_MeterCommands_BulkCommandRequestId_MeterId",
                table: "MeterCommands",
                columns: new[] { "BulkCommandRequestId", "MeterId" });

            migrationBuilder.CreateIndex(
                name: "IX_MeterCommands_MeterId",
                table: "MeterCommands",
                column: "MeterId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_BillId",
                table: "PaymentTransactions",
                column: "BillId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_ReferenceNumber",
                table: "PaymentTransactions",
                column: "ReferenceNumber",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_Meters_MeterId",
                table: "Alerts",
                column: "MeterId",
                principalTable: "Meters",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Bills_Meters_MeterId",
                table: "Bills",
                column: "MeterId",
                principalTable: "Meters",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_Meters_MeterId",
                table: "Alerts");

            migrationBuilder.DropForeignKey(
                name: "FK_Bills_Meters_MeterId",
                table: "Bills");

            migrationBuilder.DropTable(
                name: "MeterCommands");

            migrationBuilder.DropTable(
                name: "PaymentTransactions");

            migrationBuilder.DropTable(
                name: "BulkCommandRequests");

            migrationBuilder.DropIndex(
                name: "IX_Bills_MeterId_BillingPeriod",
                table: "Bills");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bills_Statement",
                table: "Bills");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_MeterId",
                table: "Alerts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Alerts_State",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "BillingPeriod",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "ClosingReading",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "Consumption",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "MeterId",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "OpeningReading",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "TariffPerKwh",
                table: "Bills");

            migrationBuilder.DropColumn(
                name: "BillingPeriod",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Consumption",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "MeterId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Threshold",
                table: "Alerts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bills_Statement",
                table: "Bills",
                sql: "\"Amount\" >= 0 AND extract(day from \"Month\") = 1 AND \"DueDate\" >= \"Month\" AND ((\"Status\" = 'Paid' AND \"PaidOn\" >= \"Month\" AND \"PaidOn\" IS NOT NULL) OR (\"Status\" IN ('Pending', 'Overdue') AND \"PaidOn\" IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Alerts_State",
                table: "Alerts",
                sql: "\"Severity\" IN ('Info','Warning','Critical') AND \"Status\" IN ('Pending','Resolved')");
        }
    }
}
