using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Jobs;

/// <summary>Persistência do acompanhamento de vagas. Toda consulta é filtrada pelo dono (usuário do Entra ID).</summary>
public interface IJobTrackerRepository
{
    Task<IReadOnlyList<Resume>> ListResumesAsync(string ownerId, CancellationToken ct);
    Task<Resume?> GetResumeAsync(string ownerId, Guid id, CancellationToken ct);
    Task AddResumeAsync(Resume resume, CancellationToken ct);
    void RemoveResume(Resume resume);
    Task<bool> ResumeInUseAsync(string ownerId, Guid id, CancellationToken ct);

    Task<JobOpportunity?> GetJobAsync(string ownerId, Guid id, CancellationToken ct);
    Task<JobOpportunity?> FindJobAsync(string ownerId, JobSource source, string externalId, CancellationToken ct);
    Task<IReadOnlyCollection<string>> SavedExternalIdsAsync(string ownerId, JobSource source, IReadOnlyCollection<string> externalIds, CancellationToken ct);
    Task AddJobAsync(JobOpportunity job, CancellationToken ct);

    Task<IReadOnlyList<JobApplication>> ListApplicationsAsync(string ownerId, ApplicationStatus? status, CancellationToken ct);
    Task<JobApplication?> GetApplicationAsync(string ownerId, Guid id, CancellationToken ct);
    Task<JobApplication?> FindApplicationByJobAsync(string ownerId, Guid jobId, CancellationToken ct);
    Task AddApplicationAsync(JobApplication application, CancellationToken ct);
    void RemoveApplication(JobApplication application);

    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>Fonte externa de vagas (Adzuna, Remotive, Arbeitnow...).</summary>
public interface IJobSearchProvider
{
    JobSource Source { get; }
    bool IsConfigured { get; }
    Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct);
}

/// <summary>Compara um currículo com a descrição de uma vaga e sugere melhorias.</summary>
public interface IResumeAnalyzer
{
    Task<ResumeAnalysis> AnalyzeAsync(string resume, string jobTitle, string jobDescription, CancellationToken ct);
}

public enum JobSearchSort
{
    Recent,
    Salary,
    Relevance
}

/// <summary>
/// Busca de vagas. Os filtros são enviados às fontes que os suportam e aplicados de novo sobre o resultado
/// unificado, já que cada fonte entende só uma parte deles.
/// </summary>
public sealed record JobSearchQuery(
    string Keywords,
    string? Location,
    bool RemoteOnly,
    int Page = 1,
    Workplace? Workplace = null,
    Seniority? Seniority = null,
    ContractType? Contract = null,
    decimal? MinSalary = null,
    int? PostedWithinDays = null,
    IReadOnlyCollection<JobSource>? Sources = null,
    JobSearchSort Sort = JobSearchSort.Recent,
    string? ClientIp = null,
    string? UserAgent = null,
    bool IncludeInternational = false)
{
    /// <summary>Modalidade efetiva: "só remotas" equivale a Workplace = Remote.</summary>
    public Workplace? EffectiveWorkplace => RemoteOnly ? Domain.Jobs.Workplace.Remote : Workplace;
}

public sealed record JobSearchResult(
    JobSource Source,
    string ExternalId,
    string Title,
    string Company,
    string? Location,
    bool IsRemote,
    string? Salary,
    string Url,
    string Description,
    DateTimeOffset? PublishedAt,
    Workplace Workplace = Workplace.Unknown,
    Seniority? Seniority = null,
    ContractType? Contract = null,
    decimal? SalaryMin = null,
    IReadOnlyList<string>? Tags = null);

public sealed record ResumeAnalysis(
    int MatchScore,
    string Summary,
    IReadOnlyList<string> Strengths,
    IReadOnlyList<string> MissingKeywords,
    IReadOnlyList<string> Suggestions,
    string Mode);
