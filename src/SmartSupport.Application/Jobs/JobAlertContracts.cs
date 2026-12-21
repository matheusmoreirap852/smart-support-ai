using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Jobs;

/// <summary>Persistência das rotinas de busca e das vagas que elas encontraram.</summary>
public interface IJobAlertRepository
{
    Task<IReadOnlyList<JobAlert>> ListAlertsAsync(string ownerId, CancellationToken ct);
    Task<JobAlert?> GetAlertAsync(string ownerId, Guid id, CancellationToken ct);
    /// <summary>Rotinas ligadas (de todos os usuários) que não rodaram desde <paramref name="since"/>.</summary>
    Task<IReadOnlyList<JobAlert>> ListDueAlertsAsync(DateTimeOffset since, CancellationToken ct);
    Task AddAlertAsync(JobAlert alert, CancellationToken ct);
    Task RemoveAlertAsync(JobAlert alert, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, int>> CountNewByAlertAsync(string ownerId, CancellationToken ct);
    Task<IReadOnlyList<JobAlertMatch>> ListMatchesAsync(string ownerId, AlertMatchStatus? status, Guid? alertId, int limit, CancellationToken ct);
    Task<JobAlertMatch?> GetMatchAsync(string ownerId, Guid id, CancellationToken ct);
    Task<IReadOnlyCollection<string>> ExistingKeysAsync(string ownerId, IReadOnlyCollection<string> keys, CancellationToken ct);
    Task AddMatchesAsync(IEnumerable<JobAlertMatch> matches, CancellationToken ct);
    Task<int> MarkAllSeenAsync(string ownerId, CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>Horário em que as rotinas rodam sozinhas (seção "JobAlerts" da configuração).</summary>
public sealed class JobAlertOptions
{
    public const string Section = "JobAlerts";

    public bool Enabled { get; set; } = true;
    /// <summary>Hora local em que as rotinas rodam (padrão 8h).</summary>
    public int Hour { get; set; } = 8;
    public string TimeZone { get; set; } = "America/Sao_Paulo";
    /// <summary>De quanto em quanto tempo a API confere se há rotina pendente.</summary>
    public int CheckIntervalMinutes { get; set; } = 30;
    /// <summary>Máximo de vagas novas guardadas por execução de uma rotina.</summary>
    public int MaxNewPerRun { get; set; } = 60;
    /// <summary>Páginas a mais (além da primeira) que cada rotina lê nas fontes de <c>ExtraPageSources</c>.</summary>
    public int ExtraPages { get; set; } = 1;
    /// <summary>
    /// Fontes que recebem as páginas extras. Só o Jooble por padrão: tem 100 chamadas por dia.
    /// A Adzuna (25 chamadas no total no plano de teste) e o JSearch (200 por mês) ficam de fora.
    /// </summary>
    public string[] ExtraPageSources { get; set; } = ["Jooble"];
}

public sealed record JobAlertRequest(
    string? Name,
    string Keywords,
    string? Location,
    Workplace? Workplace,
    Seniority? Seniority,
    ContractType? Contract,
    decimal? MinSalary,
    IReadOnlyList<JobSource>? Sources,
    bool Enabled = true);

public sealed record JobAlertDto(
    Guid Id,
    string Name,
    string Keywords,
    string? Location,
    Workplace? Workplace,
    Seniority? Seniority,
    ContractType? Contract,
    decimal? MinSalary,
    IReadOnlyList<JobSource> Sources,
    bool Enabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastRunAt,
    int LastRunNew,
    string? LastRunError,
    int NewCount,
    DateTimeOffset? NextRunAt)
{
    public static JobAlertDto From(JobAlert a, int newCount, DateTimeOffset? nextRunAt) =>
        new(a.Id, a.Name, a.Keywords, a.Location, a.Workplace, a.Seniority, a.Contract, a.MinSalary, a.SourceList,
            a.Enabled, a.CreatedAt, a.LastRunAt, a.LastRunNew, a.LastRunError, newCount, nextRunAt);
}

public sealed record JobAlertMatchDto(
    Guid Id,
    Guid AlertId,
    JobSource Source,
    string ExternalId,
    string Title,
    string Company,
    string? Location,
    bool IsRemote,
    Workplace Workplace,
    Seniority? Seniority,
    ContractType? Contract,
    string? Salary,
    string Url,
    string Description,
    DateTimeOffset? PublishedAt,
    DateTimeOffset FoundAt,
    AlertMatchStatus Status)
{
    public static JobAlertMatchDto From(JobAlertMatch m) =>
        new(m.Id, m.AlertId, m.Source, m.ExternalId, m.Title, m.Company, m.Location, m.IsRemote, m.Workplace,
            m.Seniority, m.Contract, m.Salary, m.Url, m.Description, m.PublishedAt, m.FoundAt, m.Status);
}

public sealed record JobAlertRunDto(Guid AlertId, int NewMatches, int Found, string? Error);

public sealed record MatchStatusRequest(AlertMatchStatus Status);
