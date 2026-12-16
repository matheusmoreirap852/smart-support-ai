using System.Security.Claims;
using SmartSupport.Api.Auth;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Api.Endpoints;

public static class JobOpportunityEndpoints
{
    public static void MapJobOpportunityEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/job-opportunities").WithTags("Job opportunities");

        group.MapPost("/", async (
            CreateJobOpportunityRequest request,
            ClaimsPrincipal user,
            CreateJobOpportunityHandler handler,
            CancellationToken ct) =>
        {
            var ownerId = OwnerId(user);
            if (ownerId is null)
                return Results.Forbid();
            if (!Enum.TryParse<WorkplaceType>(request.Workplace, true, out var workplace)
                || !Enum.IsDefined(workplace))
                return Results.Problem("Formato de trabalho inválido.", statusCode: StatusCodes.Status400BadRequest);

            var result = await handler.HandleAsync(ownerId,
                new CreateJobOpportunityCommand(
                    request.Company,
                    request.Role,
                    request.Description,
                    request.SourceUrl,
                    request.Location,
                    workplace),
                ct);

            return result.IsSuccess
                ? Results.Created($"/api/v1/job-opportunities/{result.Value!.Id}", result.Value)
                : result.Error.ToProblem();
        })
        .RequireAuthorization(Policies.JobsWrite)
        .WithSummary("Registra manualmente uma vaga para acompanhar.");

        group.MapGet("/", async (
            ClaimsPrincipal user,
            VacancyStatus? vacancyStatus,
            ApplicationStage? stage,
            int? page,
            int? pageSize,
            ListJobOpportunitiesHandler handler,
            CancellationToken ct) =>
        {
            var ownerId = OwnerId(user);
            return ownerId is null
                ? Results.Forbid()
                : Results.Ok(await handler.HandleAsync(ownerId, vacancyStatus, stage, page ?? 1, pageSize ?? 20, ct));
        })
        .RequireAuthorization(Policies.JobsRead)
        .WithSummary("Lista as vagas acompanhadas pelo usuário autenticado.");

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            GetJobOpportunityHandler handler,
            CancellationToken ct) =>
        {
            var ownerId = OwnerId(user);
            return ownerId is null
                ? Results.Forbid()
                : (await handler.HandleAsync(id, ownerId, ct)).ToHttp();
        })
        .RequireAuthorization(Policies.JobsRead)
        .WithSummary("Consulta uma vaga acompanhada pelo usuário autenticado.");

        group.MapPatch("/{id:guid}/application", async (
            Guid id,
            UpdateJobApplicationRequest request,
            ClaimsPrincipal user,
            UpdateJobApplicationHandler handler,
            CancellationToken ct) =>
        {
            var ownerId = OwnerId(user);
            if (ownerId is null)
                return Results.Forbid();
            if (!Enum.TryParse<ApplicationStage>(request.Stage, true, out var stage)
                || !Enum.IsDefined(stage))
                return Results.Problem("Etapa da candidatura inválida.", statusCode: StatusCodes.Status400BadRequest);

            return (await handler.HandleAsync(
                id,
                ownerId,
                new UpdateJobApplicationCommand(stage, request.ResumeVersion, request.Notes),
                ct)).ToHttp();
        })
        .RequireAuthorization(Policies.JobsWrite)
        .WithSummary("Atualiza a etapa da candidatura, a versão do currículo e as observações.");

        group.MapPatch("/{id:guid}/vacancy-status", async (
            Guid id,
            UpdateVacancyStatusRequest request,
            ClaimsPrincipal user,
            UpdateVacancyStatusHandler handler,
            CancellationToken ct) =>
        {
            var ownerId = OwnerId(user);
            if (ownerId is null)
                return Results.Forbid();
            if (!Enum.TryParse<VacancyStatus>(request.Status, true, out var status)
                || !Enum.IsDefined(status))
                return Results.Problem("Situação da vaga inválida.", statusCode: StatusCodes.Status400BadRequest);

            return (await handler.HandleAsync(id, ownerId, status, ct)).ToHttp();
        })
        .RequireAuthorization(Policies.JobsWrite)
        .WithSummary("Marca a vaga como aberta ou fechada.");
    }

    private static string? OwnerId(ClaimsPrincipal user) =>
        user.FindFirstValue("oid") ?? user.FindFirstValue("sub");

    public sealed record CreateJobOpportunityRequest(
        string Company,
        string Role,
        string Description,
        string? SourceUrl,
        string? Location,
        string Workplace);

    public sealed record UpdateJobApplicationRequest(string Stage, string? ResumeVersion, string? Notes);

    public sealed record UpdateVacancyStatusRequest(string Status);
}
