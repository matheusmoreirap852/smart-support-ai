using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartSupport.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class JobAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "job_alerts",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Workplace = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Seniority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Contract = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    min_salary = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    Sources = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_run_new = table.Column<int>(type: "integer", nullable: false),
                    last_run_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_alerts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "job_alert_matches",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    alert_id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    external_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    dedupe_key = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Company = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_remote = table.Column<bool>(type: "boolean", nullable: false),
                    Workplace = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Seniority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Contract = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Salary = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    found_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_alert_matches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_job_alert_matches_job_alerts_alert_id",
                        column: x => x.alert_id,
                        principalSchema: "app",
                        principalTable: "job_alerts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_job_alert_matches_alert_id",
                schema: "app",
                table: "job_alert_matches",
                column: "alert_id");

            migrationBuilder.CreateIndex(
                name: "IX_job_alert_matches_owner_id_dedupe_key",
                schema: "app",
                table: "job_alert_matches",
                columns: new[] { "owner_id", "dedupe_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_alert_matches_owner_id_Status_found_at",
                schema: "app",
                table: "job_alert_matches",
                columns: new[] { "owner_id", "Status", "found_at" });

            migrationBuilder.CreateIndex(
                name: "IX_job_alerts_Enabled_last_run_at",
                schema: "app",
                table: "job_alerts",
                columns: new[] { "Enabled", "last_run_at" });

            migrationBuilder.CreateIndex(
                name: "IX_job_alerts_owner_id",
                schema: "app",
                table: "job_alerts",
                column: "owner_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "job_alert_matches",
                schema: "app");

            migrationBuilder.DropTable(
                name: "job_alerts",
                schema: "app");
        }
    }
}
