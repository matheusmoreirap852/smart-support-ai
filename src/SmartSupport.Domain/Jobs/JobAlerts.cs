using SmartSupport.Domain.Common;

namespace SmartSupport.Domain.Jobs;

/// <summary>Situação de uma vaga encontrada por uma rotina.</summary>
public enum AlertMatchStatus
{
    New,
    Seen,
    Saved,
    Dismissed
}

/// <summary>
/// Rotina (busca salva) que roda sozinha todo dia e guarda as vagas que ainda não tinham aparecido.
/// </summary>
public sealed class JobAlert : Entity
{
    public const int MaxNameLength = 120;
    public const int MaxKeywordsLength = 200;

    private JobAlert() { }

    public string OwnerId { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Keywords { get; private set; } = string.Empty;
    public string? Location { get; private set; }
    public Workplace? Workplace { get; private set; }
    public Seniority? Seniority { get; private set; }
    public ContractType? Contract { get; private set; }
    public decimal? MinSalary { get; private set; }
    /// <summary>Fontes separadas por vírgula; vazio = todas as configuradas.</summary>
    public string? Sources { get; private set; }
    public bool Enabled { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? LastRunAt { get; private set; }
    public int LastRunNew { get; private set; }
    public string? LastRunError { get; private set; }

    public IReadOnlyList<JobSource> SourceList =>
        (Sources ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Enum.TryParse<JobSource>(s, true, out var source) ? source : (JobSource?)null)
            .OfType<JobSource>()
            .Distinct()
            .ToList();

    public static Result<JobAlert> Create(string ownerId, string name, string keywords, string? location,
        Workplace? workplace, Seniority? seniority, ContractType? contract, decimal? minSalary,
        IEnumerable<JobSource>? sources, bool enabled, DateTimeOffset now)
    {
        var alert = new JobAlert { OwnerId = ownerId, CreatedAt = now };
        var applied = alert.Apply(name, keywords, location, workplace, seniority, contract, minSalary, sources, enabled);
        return applied.IsSuccess ? alert : applied.Error;
    }

    public Result<bool> Update(string name, string keywords, string? location, Workplace? workplace,
        Seniority? seniority, ContractType? contract, decimal? minSalary, IEnumerable<JobSource>? sources, bool enabled) =>
        Apply(name, keywords, location, workplace, seniority, contract, minSalary, sources, enabled);

    public void MarkRun(DateTimeOffset at, int newMatches, string? error)
    {
        LastRunAt = at;
        LastRunNew = newMatches;
        LastRunError = error is null ? null : error.Length > 500 ? error[..500] : error;
    }

    private Result<bool> Apply(string name, string keywords, string? location, Workplace? workplace,
        Seniority? seniority, ContractType? contract, decimal? minSalary, IEnumerable<JobSource>? sources, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(keywords) || keywords.Trim().Length > MaxKeywordsLength)
            return Error.Validation($"Informe o que a rotina deve buscar (até {MaxKeywordsLength} caracteres).");
        var trimmedName = string.IsNullOrWhiteSpace(name) ? keywords.Trim() : name.Trim();
        if (trimmedName.Length > MaxNameLength)
            return Error.Validation($"O nome da rotina pode ter até {MaxNameLength} caracteres.");
        if (minSalary is < 0)
            return Error.Validation("O salário mínimo não pode ser negativo.");

        Name = trimmedName;
        Keywords = keywords.Trim();
        Location = Text.NullIfBlank(location);
        Workplace = workplace == Jobs.Workplace.Unknown ? null : workplace;
        Seniority = seniority;
        Contract = contract;
        MinSalary = minSalary;
        var list = sources?.Where(s => s != JobSource.Manual).Distinct().Select(s => s.ToString()).ToList() ?? [];
        Sources = list.Count == 0 ? null : string.Join(',', list);
        Enabled = enabled;
        return true;
    }
}

/// <summary>Vaga encontrada por uma rotina. A chave de duplicidade (título + empresa) é única por usuário.</summary>
public sealed class JobAlertMatch : Entity
{
    public const int MaxDescriptionLength = 4000;

    private JobAlertMatch() { }

    public string OwnerId { get; private set; } = string.Empty;
    public Guid AlertId { get; private set; }
    public JobSource Source { get; private set; }
    public string ExternalId { get; private set; } = string.Empty;
    public string DedupeKey { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Company { get; private set; } = string.Empty;
    public string? Location { get; private set; }
    public bool IsRemote { get; private set; }
    public Workplace Workplace { get; private set; }
    public Seniority? Seniority { get; private set; }
    public ContractType? Contract { get; private set; }
    public string? Salary { get; private set; }
    public string Url { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset FoundAt { get; private set; }
    public AlertMatchStatus Status { get; private set; }

    public static JobAlertMatch Create(string ownerId, Guid alertId, JobSource source, string externalId, string dedupeKey,
        string title, string company, string? location, bool isRemote, Workplace workplace, Seniority? seniority,
        ContractType? contract, string? salary, string url, string? description, DateTimeOffset? publishedAt, DateTimeOffset now) =>
        new()
        {
            OwnerId = ownerId,
            AlertId = alertId,
            Source = source,
            ExternalId = Cut(externalId.Trim(), 200),
            DedupeKey = Cut(dedupeKey, 450),
            Title = Cut(title.Trim(), JobOpportunity.MaxTitleLength),
            Company = Cut(company.Trim(), 200),
            Location = Text.NullIfBlank(location) is { } l ? Cut(l, 200) : null,
            IsRemote = isRemote,
            Workplace = workplace,
            Seniority = seniority,
            Contract = contract,
            Salary = Text.NullIfBlank(salary) is { } s ? Cut(s, 120) : null,
            Url = Cut(url.Trim(), 2048),
            Description = Cut(description?.Trim() ?? string.Empty, MaxDescriptionLength),
            PublishedAt = publishedAt,
            FoundAt = now,
            Status = AlertMatchStatus.New
        };

    public void SetStatus(AlertMatchStatus status) => Status = status;

    private static string Cut(string value, int max) => value.Length > max ? value[..max] : value;
}
