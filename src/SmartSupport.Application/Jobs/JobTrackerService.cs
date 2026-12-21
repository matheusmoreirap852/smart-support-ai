using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartSupport.Domain.Common;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Jobs;

/// <summary>Casos de uso do acompanhamento de candidaturas. Cada operação recebe o dono (usuário autenticado).</summary>
public sealed class JobTrackerService(
    IJobTrackerRepository repository,
    IEnumerable<IJobSearchProvider> searchProviders,
    IResumeAnalyzer analyzer,
    TimeProvider clock,
    ILogger<JobTrackerService> logger)
{
    public const int StaleAfterDays = 10;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ----------------------------------------------------------------- currículos

    public async Task<IReadOnlyList<ResumeDto>> ListResumesAsync(string ownerId, CancellationToken ct) =>
        (await repository.ListResumesAsync(ownerId, ct)).Select(ResumeDto.From).ToList();

    public async Task<Result<ResumeDto>> CreateResumeAsync(string ownerId, ResumeRequest request, CancellationToken ct)
    {
        var created = Resume.Create(ownerId, request.Name, request.Content, request.FileUrl);
        if (!created.IsSuccess) return created.Error;

        await repository.AddResumeAsync(created.Value!, ct);
        await repository.SaveChangesAsync(ct);
        return ResumeDto.From(created.Value!);
    }

    public async Task<Result<ResumeDto>> UpdateResumeAsync(string ownerId, Guid id, ResumeRequest request, CancellationToken ct)
    {
        var resume = await repository.GetResumeAsync(ownerId, id, ct);
        if (resume is null) return Error.NotFound("Currículo");

        var updated = resume.Update(request.Name, request.Content, request.FileUrl);
        if (!updated.IsSuccess) return updated.Error;

        await repository.SaveChangesAsync(ct);
        return ResumeDto.From(resume);
    }

    public async Task<Result<bool>> DeleteResumeAsync(string ownerId, Guid id, CancellationToken ct)
    {
        var resume = await repository.GetResumeAsync(ownerId, id, ct);
        if (resume is null) return Error.NotFound("Currículo");
        if (await repository.ResumeInUseAsync(ownerId, id, ct))
            return Error.Validation("Este currículo está ligado a candidaturas. Troque o currículo delas antes de excluir.");

        repository.RemoveResume(resume);
        await repository.SaveChangesAsync(ct);
        return true;
    }

    // ----------------------------------------------------------------- busca

    public async Task<Result<JobSearchResponse>> SearchAsync(string ownerId, JobSearchQuery query, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query.Keywords))
            return Error.Validation("Informe o que você procura (ex.: desenvolvedor .NET).");

        var providers = searchProviders
            .Where(p => query.Sources is { Count: > 0 }
                ? query.Sources.Contains(p.Source)
                // Sem fontes escolhidas: Arbeitnow (Europa) só entra quando pedem vagas do exterior.
                : query.IncludeInternational || p.Source != JobSource.Arbeitnow)
            .ToList();
        var tasks = providers.Select(async p =>
        {
            if (!p.IsConfigured) return (p.Source, Configured: false, Items: (IReadOnlyList<JobSearchResult>)[], Error: (string?)null);
            try
            {
                return (p.Source, Configured: true, Items: await p.SearchAsync(query, ct), Error: null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha ao buscar vagas em {Source}.", p.Source);
                return (p.Source, Configured: true, Items: [], Error: "A fonte não respondeu agora. Tente de novo em instantes.");
            }
        });
        var outcomes = await Task.WhenAll(tasks);

        // Classifica (modalidade, senioridade, contrato), aplica os filtros e remove repetidas entre fontes.
        var filtered = outcomes
            .Select(o => (o.Source, o.Configured, o.Error,
                Items: o.Items.Select(JobClassifier.Enrich).Where(j => Matches(j, query, clock.GetUtcNow())).ToList()))
            .ToList();

        var seen = new HashSet<string>();
        var results = new List<JobSearchResultDto>();
        foreach (var group in filtered.Where(o => o.Items.Count > 0))
        {
            var ids = group.Items.Select(i => i.ExternalId).ToList();
            var saved = await repository.SavedExternalIdsAsync(ownerId, group.Source, ids, ct);
            foreach (var item in group.Items)
            {
                if (!seen.Add(DedupeKey(item))) continue;
                Guid? savedId = null;
                if (saved.Contains(item.ExternalId))
                    savedId = (await repository.FindJobAsync(ownerId, item.Source, item.ExternalId, ct))?.Id;
                results.Add(new JobSearchResultDto(item, savedId));
            }
        }

        IEnumerable<JobSearchResultDto> ordered = query.Sort switch
        {
            JobSearchSort.Salary => results.OrderByDescending(r => r.Job.SalaryMin ?? -1).ThenByDescending(r => r.Job.PublishedAt),
            JobSearchSort.Relevance => results,
            _ => results.OrderByDescending(r => r.Job.PublishedAt ?? DateTimeOffset.MinValue)
        };
        var sources = filtered.Select(o => new JobSourceStatus(o.Source, o.Configured, o.Items.Count, o.Error)).ToList();
        return new JobSearchResponse(ordered.ToList(), sources);
    }

    /// <summary>Fontes disponíveis e se cada uma está configurada (para a tela mostrar o que falta).</summary>
    public IReadOnlyList<JobSourceInfo> Sources() =>
        searchProviders.Select(p => new JobSourceInfo(p.Source, p.IsConfigured)).ToList();

    /// <summary>
    /// Filtros sobre o resultado unificado. Modalidade, senioridade e contrato exigem a informação na vaga;
    /// salário e data só excluem quando a vaga informa o valor (vaga sem salário continua aparecendo).
    /// </summary>
    public static bool Matches(JobSearchResult job, JobSearchQuery query, DateTimeOffset now)
    {
        if (!query.IncludeInternational && !JobClassifier.AcceptsBrazil(job)) return false;
        if (query.EffectiveWorkplace is { } workplace && job.Workplace != workplace) return false;
        if (query.Seniority is { } seniority && job.Seniority != seniority) return false;
        if (query.Contract is { } contract && job.Contract != contract) return false;
        if (query.MinSalary is { } min && job.SalaryMin is { } salary && salary < min) return false;
        if (query.PostedWithinDays is { } days && job.PublishedAt is { } published && published < now.AddDays(-days)) return false;
        return true;
    }

    public static string DedupeKey(JobSearchResult job) =>
        $"{JobClassifier.Normalize(job.Title).Trim()}|{JobClassifier.Normalize(job.Company).Trim()}";

    // ----------------------------------------------------------------- candidaturas

    public async Task<IReadOnlyList<ApplicationSummaryDto>> ListApplicationsAsync(string ownerId, ApplicationStatus? status, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return (await repository.ListApplicationsAsync(ownerId, status, ct)).Select(a => ToSummary(a, now)).ToList();
    }

    public async Task<Result<ApplicationDetailDto>> GetApplicationAsync(string ownerId, Guid id, CancellationToken ct)
    {
        var application = await repository.GetApplicationAsync(ownerId, id, ct);
        return application is null ? Error.NotFound("Candidatura") : ToDetail(application);
    }

    public async Task<Result<ApplicationDetailDto>> CreateApplicationAsync(string ownerId, CreateApplicationRequest request, CancellationToken ct)
    {
        if (request.Job is null) return Error.Validation("Informe os dados da vaga.");
        if (request.ResumeId is { } resumeId && await repository.GetResumeAsync(ownerId, resumeId, ct) is null)
            return Error.NotFound("Currículo");

        JobOpportunity? job = null;
        if (request.Job.Source != JobSource.Manual && !string.IsNullOrWhiteSpace(request.Job.ExternalId))
            job = await repository.FindJobAsync(ownerId, request.Job.Source, request.Job.ExternalId.Trim(), ct);

        if (job is not null && await repository.FindApplicationByJobAsync(ownerId, job.Id, ct) is { } existing)
            return Error.Validation($"Você já registrou esta vaga (status atual: {existing.Status}).");

        if (job is null)
        {
            var input = request.Job;
            var created = JobOpportunity.Create(ownerId, input.Title, input.Company, input.Location, input.IsRemote,
                input.Salary, input.Url, input.Description, input.Source, input.ExternalId, input.PublishedAt);
            if (!created.IsSuccess) return created.Error;
            job = created.Value!;
            await repository.AddJobAsync(job, ct);
        }

        var application = JobApplication.Create(ownerId, job, request.Status, request.ResumeId, request.AppliedAt, request.Notes);
        await repository.AddApplicationAsync(application, ct);
        await repository.SaveChangesAsync(ct);

        return await ReloadAsync(ownerId, application.Id, ct);
    }

    public async Task<Result<ApplicationDetailDto>> UpdateApplicationAsync(string ownerId, Guid id, UpdateApplicationRequest request, CancellationToken ct)
    {
        var application = await repository.GetApplicationAsync(ownerId, id, ct);
        if (application is null) return Error.NotFound("Candidatura");
        if (request.ResumeId is { } resumeId && await repository.GetResumeAsync(ownerId, resumeId, ct) is null)
            return Error.NotFound("Currículo");

        application.Update(request.ResumeId, request.AppliedAt, request.NextStep, request.NextStepAt, request.Notes);
        await repository.SaveChangesAsync(ct);
        return await ReloadAsync(ownerId, id, ct);
    }

    public async Task<Result<ApplicationDetailDto>> ChangeStatusAsync(string ownerId, Guid id, ChangeStatusRequest request, CancellationToken ct)
    {
        var application = await repository.GetApplicationAsync(ownerId, id, ct);
        if (application is null) return Error.NotFound("Candidatura");

        application.ChangeStatus(request.Status, request.Note);
        await repository.SaveChangesAsync(ct);
        return ToDetail(application);
    }

    public async Task<Result<ApplicationDetailDto>> AddNoteAsync(string ownerId, Guid id, AddNoteRequest request, CancellationToken ct)
    {
        var application = await repository.GetApplicationAsync(ownerId, id, ct);
        if (application is null) return Error.NotFound("Candidatura");

        var added = application.AddNote(request.Note);
        if (!added.IsSuccess) return added.Error;
        await repository.SaveChangesAsync(ct);
        return ToDetail(application);
    }

    public async Task<Result<bool>> DeleteApplicationAsync(string ownerId, Guid id, CancellationToken ct)
    {
        var application = await repository.GetApplicationAsync(ownerId, id, ct);
        if (application is null) return Error.NotFound("Candidatura");

        repository.RemoveApplication(application);
        await repository.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Compara o currículo enviado (ou outro escolhido) com a descrição da vaga e guarda as sugestões.</summary>
    public async Task<Result<ApplicationDetailDto>> AnalyzeAsync(string ownerId, Guid id, Guid? resumeId, CancellationToken ct)
    {
        var application = await repository.GetApplicationAsync(ownerId, id, ct);
        if (application is null) return Error.NotFound("Candidatura");

        var resume = resumeId is { } rid ? await repository.GetResumeAsync(ownerId, rid, ct) : application.Resume;
        if (resume is null)
            return Error.Validation("Escolha qual currículo foi enviado (ou cadastre um) antes de analisar.");

        var job = application.Job!;
        if (string.IsNullOrWhiteSpace(job.Description))
            return Error.Validation("A vaga não tem descrição. Cole a descrição da vaga para que a análise faça sentido.");

        var analysis = await analyzer.AnalyzeAsync(resume.Content, job.Title, job.Description, ct);
        application.RecordAnalysis(analysis.MatchScore, JsonSerializer.Serialize(analysis, Json));
        await repository.SaveChangesAsync(ct);
        return ToDetail(application);
    }

    // ----------------------------------------------------------------- painel

    public async Task<DashboardDto> DashboardAsync(string ownerId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var applications = await repository.ListApplicationsAsync(ownerId, null, ct);
        var resumes = await repository.ListResumesAsync(ownerId, ct);

        var byStatus = Enum.GetValues<ApplicationStatus>().ToDictionary(s => s, s => applications.Count(a => a.Status == s));
        var sent = applications.Where(a => a.Status != ApplicationStatus.Saved).ToList();
        var responded = sent.Count(a => a.Status is not (ApplicationStatus.Applied or ApplicationStatus.AwaitingResponse)
                                        && a.Status != ApplicationStatus.Withdrawn
                                        || a.Events.Any(e => e.ToStatus is ApplicationStatus.InProcess or ApplicationStatus.Interview));
        var interviewed = sent.Count(a => a.Status is ApplicationStatus.Interview or ApplicationStatus.Offer
                                          || a.Events.Any(e => e.ToStatus == ApplicationStatus.Interview));
        var scores = applications.Where(a => a.MatchScore.HasValue).Select(a => a.MatchScore!.Value).ToList();

        double? responseRate = sent.Count == 0 ? null : Math.Round((double)responded / sent.Count, 2);
        double? interviewRate = sent.Count == 0 ? null : Math.Round((double)interviewed / sent.Count, 2);
        double? avgScore = scores.Count == 0 ? null : Math.Round(scores.Average(), 0);

        var stale = applications.Where(a => a.IsStale(now, StaleAfterDays)).OrderBy(a => a.UpdatedAt).Select(a => ToSummary(a, now)).ToList();
        var upcoming = applications
            .Where(a => a.NextStepAt is { } at && at >= now.AddDays(-1) && !a.Status.IsClosed())
            .OrderBy(a => a.NextStepAt)
            .Take(10)
            .Select(a => ToSummary(a, now))
            .ToList();

        var last7 = sent.Count(a => a.AppliedAt >= now.AddDays(-7));
        var last30 = sent.Count(a => a.AppliedAt >= now.AddDays(-30));

        var tips = BuildTips(applications, sent, resumes.Count, responseRate, interviewed, last7, avgScore, stale.Count);

        return new DashboardDto(applications.Count, byStatus, last7, last30, responseRate, interviewRate, avgScore, stale, upcoming, tips);
    }

    public static IReadOnlyList<string> BuildTips(IReadOnlyList<JobApplication> all, IReadOnlyList<JobApplication> sent,
        int resumeCount, double? responseRate, int interviewed, int appliedLast7Days, double? avgScore, int staleCount)
    {
        var tips = new List<string>();

        if (resumeCount == 0)
            tips.Add("Cadastre o texto do seu currículo em \"Meus currículos\". Sem ele não dá para analisar a aderência às vagas.");
        else if (sent.Count > 0 && sent.Count(a => a.ResumeId is null) * 2 >= sent.Count)
            tips.Add("Mais da metade das candidaturas não diz qual currículo foi enviado. Registrar isso mostra qual versão funciona melhor.");

        if (all.Count == 0)
        {
            tips.Add("Comece buscando vagas ou registre as candidaturas que você já fez, com o status atual de cada uma.");
            return tips;
        }

        if (appliedLast7Days < 5)
            tips.Add($"Você enviou {appliedLast7Days} candidatura(s) nos últimos 7 dias. Uma meta de 5 a 10 por semana, bem escolhidas, mantém o funil andando.");

        if (staleCount > 0)
            tips.Add($"{staleCount} candidatura(s) estão sem retorno há mais de {StaleAfterDays} dias. Vale mandar uma mensagem curta de acompanhamento ao recrutador.");

        if (sent.Count >= 8 && responseRate < 0.15)
            tips.Add("A taxa de resposta está abaixo de 15%. Revise o resumo do topo do currículo e adapte as palavras-chave a cada vaga (use o botão Analisar).");

        if (avgScore is < 60)
            tips.Add($"A aderência média dos currículos às vagas é {avgScore}%. Inclua as palavras-chave que faltam quando você realmente tem a experiência.");

        var rejectedAfterInterview = all.Count(a => a.Status == ApplicationStatus.Rejected
                                                    && a.Events.Any(e => e.ToStatus == ApplicationStatus.Interview));
        if (interviewed > 0 && rejectedAfterInterview >= 2)
            tips.Add("Você está chegando às entrevistas, mas não avançando. Anote o que foi perguntado em cada uma e treine respostas no formato situação, ação e resultado.");

        var resumesUsed = sent.Where(a => a.ResumeId is not null).Select(a => a.ResumeId).Distinct().Count();
        if (sent.Count >= 10 && resumesUsed == 1 && responseRate < 0.2)
            tips.Add("Você usa sempre a mesma versão do currículo. Teste uma segunda versão focada no tipo de vaga que mais te interessa.");

        if (tips.Count == 0)
            tips.Add("Bom ritmo. Continue registrando cada retorno para acompanhar o que está funcionando.");
        return tips;
    }

    // ----------------------------------------------------------------- mapeamento

    private async Task<Result<ApplicationDetailDto>> ReloadAsync(string ownerId, Guid id, CancellationToken ct)
    {
        var application = await repository.GetApplicationAsync(ownerId, id, ct);
        return application is null ? Error.NotFound("Candidatura") : ToDetail(application);
    }

    private ApplicationSummaryDto ToSummary(JobApplication a, DateTimeOffset now) =>
        new(a.Id, JobDto.From(a.Job!), a.Status, a.ResumeId, a.Resume?.Name, a.AppliedAt, a.NextStep, a.NextStepAt,
            a.MatchScore, a.CreatedAt, a.UpdatedAt, a.IsStale(now, StaleAfterDays));

    private static ApplicationDetailDto ToDetail(JobApplication a) =>
        new(a.Id, JobDto.From(a.Job!), a.Status, a.Resume is null ? null : ResumeDto.From(a.Resume), a.AppliedAt,
            a.NextStep, a.NextStepAt, a.Notes, a.MatchScore, ParseAnalysis(a.AnalysisJson), a.AnalyzedAt, a.CreatedAt,
            a.UpdatedAt,
            a.Events.OrderByDescending(e => e.OccurredAt)
                .Select(e => new ApplicationEventDto(e.Id, e.Type, e.FromStatus, e.ToStatus, e.Note, e.OccurredAt))
                .ToList());

    private static ResumeAnalysis? ParseAnalysis(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<ResumeAnalysis>(json, Json); }
        catch (JsonException) { return null; }
    }
}
