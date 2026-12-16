using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartSupport.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJobOpportunities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "job_opportunities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Company = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Role = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    SourceUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Location = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Workplace = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    VacancyStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ApplicationStage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ResumeVersion = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_opportunities", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_job_opportunities_OwnerId_CreatedAt",
                table: "job_opportunities",
                columns: new[] { "OwnerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_job_opportunities_OwnerId_VacancyStatus_ApplicationStage",
                table: "job_opportunities",
                columns: new[] { "OwnerId", "VacancyStatus", "ApplicationStage" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "job_opportunities");
        }
    }
}
