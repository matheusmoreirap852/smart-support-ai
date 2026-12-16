using System.Security.Claims;
using SmartSupport.Api.Auth;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Api.Endpoints;

/// <summary>
/// Acompanhamento da busca de emprego: currículos, busca de vagas, candidaturas e painel.
/// Todos os dados são do usuário autenticado (claim oid/sub do token do Entra ID).
/// </summary>
public static class JobEndpoints
{
    public static void MapJobEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/jobs")
            .WithTags("Vagas")
            .RequireAuthorization(Policies.JobsAccess);

        // currículos
        group.MapGet("/resumes", async (ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                Results.Ok(await svc.ListResumesAsync(Owner(user), ct)))
            .WithSummary("Lista as versões do seu currículo.");

        group.MapPost("/resumes", async (ResumeRequest body, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
            {
                var result = await svc.CreateResumeAsync(Owner(user), body, ct);
                return result.IsSuccess ? Results.Created($"/api/v1/jobs/resumes/{result.Value!.Id}", result.Value) : result.Error.ToProblem();
            })
            .WithSummary("Cadastra uma versão do currículo (texto usado na análise e link opcional para o arquivo).");

        group.MapPut("/resumes/{id:guid}", async (Guid id, ResumeRequest body, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                (await svc.UpdateResumeAsync(Owner(user), id, body, ct)).ToHttp())
            .WithSummary("Atualiza um currículo.");

        group.MapDelete("/resumes/{id:guid}", async (Guid id, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
            {
                var result = await svc.DeleteResumeAsync(Owner(user), id, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error.ToProblem();
            })
            .WithSummary("Exclui um currículo que não esteja ligado a candidaturas.");

        // busca
        group.MapGet("/search", async (string q, string? location, bool? remote, int? page, ClaimsPrincipal user,
                    JobTrackerService svc, CancellationToken ct) =>
                (await svc.SearchAsync(Owner(user), new JobSearchQuery(q, location, remote ?? false, page ?? 1), ct)).ToHttp())
            .WithSummary("Busca vagas na Adzuna (Brasil, com chave), Remotive e Arbeitnow e marca as que você já salvou.");

        // candidaturas
        group.MapGet("/applications", async (ApplicationStatus? status, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                Results.Ok(await svc.ListApplicationsAsync(Owner(user), status, ct)))
            .WithSummary("Lista suas candidaturas, com filtro opcional por status.");

        group.MapPost("/applications", async (CreateApplicationRequest body, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
            {
                var result = await svc.CreateApplicationAsync(Owner(user), body, ct);
                return result.IsSuccess ? Results.Created($"/api/v1/jobs/applications/{result.Value!.Id}", result.Value) : result.Error.ToProblem();
            })
            .WithSummary("Registra uma vaga (da busca ou manual) com o status da candidatura.");

        group.MapGet("/applications/{id:guid}", async (Guid id, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                (await svc.GetApplicationAsync(Owner(user), id, ct)).ToHttp())
            .WithSummary("Detalhe da candidatura com histórico e última análise.");

        group.MapPut("/applications/{id:guid}", async (Guid id, UpdateApplicationRequest body, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                (await svc.UpdateApplicationAsync(Owner(user), id, body, ct)).ToHttp())
            .WithSummary("Atualiza currículo enviado, data, próximo passo e anotações.");

        group.MapPost("/applications/{id:guid}/status", async (Guid id, ChangeStatusRequest body, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                (await svc.ChangeStatusAsync(Owner(user), id, body, ct)).ToHttp())
            .WithSummary("Muda o status e registra no histórico.");

        group.MapPost("/applications/{id:guid}/notes", async (Guid id, AddNoteRequest body, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                (await svc.AddNoteAsync(Owner(user), id, body, ct)).ToHttp())
            .WithSummary("Adiciona uma anotação ao histórico (ex.: o que perguntaram na entrevista).");

        group.MapPost("/applications/{id:guid}/analyze", async (Guid id, Guid? resumeId, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                (await svc.AnalyzeAsync(Owner(user), id, resumeId, ct)).ToHttp())
            .WithSummary("Compara o currículo com a vaga (Azure OpenAI ou palavras-chave) e sugere melhorias.");

        group.MapDelete("/applications/{id:guid}", async (Guid id, ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
            {
                var result = await svc.DeleteApplicationAsync(Owner(user), id, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error.ToProblem();
            })
            .WithSummary("Remove a candidatura e o histórico dela.");

        // painel
        group.MapGet("/dashboard", async (ClaimsPrincipal user, JobTrackerService svc, CancellationToken ct) =>
                Results.Ok(await svc.DashboardAsync(Owner(user), ct)))
            .WithSummary("Totais por status, taxa de resposta, candidaturas paradas, próximos passos e dicas.");
    }

    // A política JobsAccess já garante que o usuário tem oid/sub.
    private static string Owner(ClaimsPrincipal user) => CurrentUser.OwnerId(user)!;
}
