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
            .RequireAuthorization(Policies.Jobs);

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
        group.MapGet("/search", async ([AsParameters] SearchParameters p, HttpContext http, ClaimsPrincipal user,
                    JobTrackerService svc, CancellationToken ct) =>
            {
                var sources = (p.Sources ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => Enum.TryParse<JobSource>(x, true, out var source) ? source : (JobSource?)null)
                    .OfType<JobSource>()
                    .ToList();
                var query = new JobSearchQuery(p.Q ?? string.Empty, p.Location, p.Remote ?? false, p.Page ?? 1,
                    p.Workplace, p.Seniority, p.Contract, p.MinSalary, p.Days, sources, p.Sort ?? JobSearchSort.Recent,
                    ClientIp(http), http.Request.Headers.UserAgent.ToString(), p.International ?? false);
                return (await svc.SearchAsync(Owner(user), query, ct)).ToHttp();
            })
            .WithSummary("Busca vagas em todas as fontes configuradas, com filtros de modalidade, senioridade, contrato, salário, data e fonte.");

        group.MapGet("/sources", (JobTrackerService svc) => Results.Ok(svc.Sources()))
            .WithSummary("Fontes de vagas e se cada uma está configurada.");

        // rotinas (buscas salvas que rodam todo dia) e vagas novas encontradas por elas
        group.MapGet("/alerts", async (ClaimsPrincipal user, JobAlertService svc, CancellationToken ct) =>
                Results.Ok(await svc.ListAsync(Owner(user), ct)))
            .WithSummary("Lista suas rotinas de busca, com a quantidade de vagas novas e a próxima execução.");

        group.MapPost("/alerts", async (JobAlertRequest body, ClaimsPrincipal user, JobAlertService svc, CancellationToken ct) =>
            {
                var result = await svc.CreateAsync(Owner(user), body, ct);
                return result.IsSuccess ? Results.Created($"/api/v1/jobs/alerts/{result.Value!.Id}", result.Value) : result.Error.ToProblem();
            })
            .WithSummary("Cria uma rotina: uma busca salva que roda sozinha todo dia.");

        group.MapPost("/alerts/presets", async (ClaimsPrincipal user, JobAlertService svc, CancellationToken ct) =>
                Results.Ok(await svc.CreatePresetsAsync(Owner(user), ct)))
            .WithSummary("Cria as rotinas sugeridas (.NET e Angular) que você ainda não tem.");

        group.MapPut("/alerts/{id:guid}", async (Guid id, JobAlertRequest body, ClaimsPrincipal user, JobAlertService svc, CancellationToken ct) =>
                (await svc.UpdateAsync(Owner(user), id, body, ct)).ToHttp())
            .WithSummary("Altera uma rotina (filtros, nome, ligada ou desligada).");

        group.MapDelete("/alerts/{id:guid}", async (Guid id, ClaimsPrincipal user, JobAlertService svc, CancellationToken ct) =>
            {
                var result = await svc.DeleteAsync(Owner(user), id, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error.ToProblem();
            })
            .WithSummary("Exclui uma rotina e as vagas que ela encontrou.");

        group.MapPost("/alerts/{id:guid}/run", async (Guid id, ClaimsPrincipal user, JobAlertService svc, CancellationToken ct) =>
                (await svc.RunNowAsync(Owner(user), id, ct)).ToHttp())
            .WithSummary("Roda a rotina agora e guarda as vagas que ainda não tinham aparecido.");

        group.MapGet("/alerts/matches", async (AlertMatchStatus? status, Guid? alertId, ClaimsPrincipal user, JobAlertService svc,
                    CancellationToken ct) =>
                Results.Ok(await svc.ListMatchesAsync(Owner(user), status, alertId, ct)))
            .WithSummary("Vagas encontradas pelas rotinas (sem status: todas menos as descartadas).");

        group.MapPost("/alerts/matches/{id:guid}/status", async (Guid id, MatchStatusRequest body, ClaimsPrincipal user,
                    JobAlertService svc, CancellationToken ct) =>
                (await svc.SetMatchStatusAsync(Owner(user), id, body.Status, ct)).ToHttp())
            .WithSummary("Marca uma vaga encontrada como vista, salva ou descartada.");

        group.MapPost("/alerts/matches/seen", async (ClaimsPrincipal user, JobAlertService svc, CancellationToken ct) =>
                Results.Ok(new { updated = await svc.MarkAllSeenAsync(Owner(user), ct) }))
            .WithSummary("Marca todas as vagas novas como vistas.");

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

    /// <summary>Filtros da busca. sources: lista separada por vírgula (ex.: GitHub,Jooble).</summary>
    public sealed record SearchParameters(
        string? Q, string? Location, bool? Remote, int? Page, Workplace? Workplace, Seniority? Seniority,
        ContractType? Contract, decimal? MinSalary, int? Days, string? Sources, JobSearchSort? Sort, bool? International);

    // O Container App fica atrás de um proxy: o IP do usuário vem no X-Forwarded-For (o Careerjet exige).
    private static string? ClientIp(HttpContext http) =>
        http.Request.Headers["X-Forwarded-For"].ToString().Split(',', StringSplitOptions.TrimEntries).FirstOrDefault(x => x.Length > 0)
        ?? http.Connection.RemoteIpAddress?.ToString();

    // A política Jobs já garante que o usuário tem oid/sub.
    private static string Owner(ClaimsPrincipal user) => CurrentUser.OwnerId(user)!;
}
