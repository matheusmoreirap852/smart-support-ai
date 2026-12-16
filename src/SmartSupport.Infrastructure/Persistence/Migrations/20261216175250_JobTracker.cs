using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartSupport.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class JobTracker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "app");

            migrationBuilder.RenameTable(
                name: "tickets",
                newName: "tickets",
                newSchema: "app");

            migrationBuilder.CreateTable(
                name: "job_opportunities",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Company = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_remote = table.Column<bool>(type: "boolean", nullable: false),
                    Salary = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    external_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_opportunities", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "resumes",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    file_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resumes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "job_applications",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    job_opportunity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    resume_id = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    next_step = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    next_step_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    match_score = table.Column<int>(type: "integer", nullable: true),
                    analysis_json = table.Column<string>(type: "text", nullable: true),
                    analyzed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_applications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_job_applications_job_opportunities_job_opportunity_id",
                        column: x => x.job_opportunity_id,
                        principalSchema: "app",
                        principalTable: "job_opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_job_applications_resumes_resume_id",
                        column: x => x.resume_id,
                        principalSchema: "app",
                        principalTable: "resumes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "job_application_events",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    from_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    to_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_application_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_job_application_events_job_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "app",
                        principalTable: "job_applications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_job_application_events_application_id_occurred_at",
                schema: "app",
                table: "job_application_events",
                columns: new[] { "application_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_job_applications_job_opportunity_id",
                schema: "app",
                table: "job_applications",
                column: "job_opportunity_id");

            migrationBuilder.CreateIndex(
                name: "IX_job_applications_owner_id_job_opportunity_id",
                schema: "app",
                table: "job_applications",
                columns: new[] { "owner_id", "job_opportunity_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_applications_owner_id_Status",
                schema: "app",
                table: "job_applications",
                columns: new[] { "owner_id", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_job_applications_resume_id",
                schema: "app",
                table: "job_applications",
                column: "resume_id");

            migrationBuilder.CreateIndex(
                name: "IX_job_opportunities_owner_id_Source_external_id",
                schema: "app",
                table: "job_opportunities",
                columns: new[] { "owner_id", "Source", "external_id" },
                unique: true,
                filter: "external_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_resumes_owner_id",
                schema: "app",
                table: "resumes",
                column: "owner_id");

            // Dados do módulo anterior (public.job_opportunities, migration AddJobOpportunities):
            // cada vaga vira uma vaga + uma candidatura no novo modelo, preservando o Id da vaga.
            migrationBuilder.Sql("""
                INSERT INTO app.job_opportunities
                    ("Id", owner_id, "Title", "Company", "Location", is_remote, "Salary", "Url", "Description", "Source", external_id, published_at, created_at)
                SELECT "Id", "OwnerId", "Role", "Company",
                       CASE WHEN "Workplace" = 'Hybrid' THEN concat_ws(' ', "Location", '(híbrido)') ELSE "Location" END,
                       "Workplace" = 'Remote', NULL, "SourceUrl", "Description", 'Manual', NULL, NULL, "CreatedAt"
                FROM public.job_opportunities;

                INSERT INTO app.job_applications
                    ("Id", owner_id, job_opportunity_id, resume_id, "Status", applied_at, next_step, next_step_at, "Notes",
                     match_score, analysis_json, analyzed_at, created_at, updated_at, "Version")
                SELECT gen_random_uuid(), j."OwnerId", j."Id", NULL, m.status,
                       CASE WHEN m.status = 'Saved' THEN NULL ELSE j."CreatedAt" END,
                       NULL, NULL,
                       NULLIF(concat_ws(E'\n', 'Currículo enviado: ' || j."ResumeVersion", j."Notes"), ''),
                       NULL, NULL, NULL, j."CreatedAt", COALESCE(j."UpdatedAt", j."CreatedAt"), 0
                FROM public.job_opportunities j
                CROSS JOIN LATERAL (SELECT CASE
                    WHEN j."ApplicationStage" IN ('Interested', 'Preparing') AND j."VacancyStatus" = 'Closed' THEN 'Withdrawn'
                    WHEN j."ApplicationStage" IN ('Interested', 'Preparing') THEN 'Saved'
                    ELSE j."ApplicationStage" END AS status) m;

                INSERT INTO app.job_application_events ("Id", application_id, "Type", from_status, to_status, "Note", occurred_at)
                SELECT gen_random_uuid(), a."Id", 'Created', NULL, a."Status", 'Importada do cadastro anterior de vagas.', a.created_at
                FROM app.job_applications a
                JOIN public.job_opportunities j ON j."Id" = a.job_opportunity_id;
                """);

            migrationBuilder.DropTable(
                name: "job_opportunities");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "job_application_events",
                schema: "app");

            migrationBuilder.DropTable(
                name: "job_applications",
                schema: "app");

            migrationBuilder.DropTable(
                name: "job_opportunities",
                schema: "app");

            migrationBuilder.DropTable(
                name: "resumes",
                schema: "app");

            migrationBuilder.RenameTable(
                name: "tickets",
                schema: "app",
                newName: "tickets",
                newSchema: "public");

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
    }
}
