using SmartSupport.Domain.Common;

namespace SmartSupport.Domain.Jobs;

/// <summary>Etapas de uma candidatura, da vaga salva até o desfecho.</summary>
public enum ApplicationStatus
{
    Saved,
    Applied,
    InProcess,
    Interview,
    AwaitingResponse,
    Offer,
    Rejected,
    Withdrawn
}

public enum JobSource
{
    Manual,
    Adzuna,
    Remotive,
    Arbeitnow,
    GitHub,
    Jooble,
    Careerjet,
    JSearch
}

/// <summary>Modalidade de trabalho inferida da vaga.</summary>
public enum Workplace
{
    Unknown,
    Remote,
    Hybrid,
    Onsite
}

public enum Seniority
{
    Intern,
    Junior,
    Mid,
    Senior,
    Lead
}

/// <summary>Tipo de contratação (CLT, PJ, estágio, temporário/freela).</summary>
public enum ContractType
{
    Clt,
    Pj,
    Internship,
    Temporary
}

public enum ApplicationEventType
{
    Created,
    StatusChanged,
    Note,
    Analysis
}

public static class ApplicationStatuses
{
    /// <summary>Status em que a candidatura ainda depende de alguém responder.</summary>
    public static readonly ApplicationStatus[] Open =
        [ApplicationStatus.Applied, ApplicationStatus.InProcess, ApplicationStatus.Interview, ApplicationStatus.AwaitingResponse];

    public static bool IsClosed(this ApplicationStatus status) =>
        status is ApplicationStatus.Offer or ApplicationStatus.Rejected or ApplicationStatus.Withdrawn;
}

/// <summary>Uma versão do currículo do usuário (texto usado na análise e link opcional para o arquivo).</summary>
public sealed class Resume : Entity
{
    public const int MaxNameLength = 120;

    private Resume() { }

    public string OwnerId { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public string? FileUrl { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    public static Result<Resume> Create(string ownerId, string name, string content, string? fileUrl)
    {
        var error = Validate(name, content, fileUrl);
        if (error is not null) return error.Value;

        return new Resume
        {
            OwnerId = ownerId,
            Name = name.Trim(),
            Content = content.Trim(),
            FileUrl = Text.NullIfBlank(fileUrl),
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public Result<Resume> Update(string name, string content, string? fileUrl)
    {
        var error = Validate(name, content, fileUrl);
        if (error is not null) return error.Value;

        Name = name.Trim();
        Content = content.Trim();
        FileUrl = Text.NullIfBlank(fileUrl);
        UpdatedAt = DateTimeOffset.UtcNow;
        return this;
    }

    private static Error? Validate(string name, string content, string? fileUrl)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
            return Error.Validation($"Dê um nome ao currículo (até {MaxNameLength} caracteres).");
        if (string.IsNullOrWhiteSpace(content))
            return Error.Validation("Cole o texto do currículo para que ele possa ser analisado.");
        if (!string.IsNullOrWhiteSpace(fileUrl) && !Urls.IsHttp(fileUrl))
            return Error.Validation("O link do arquivo precisa começar com http:// ou https://.");
        return null;
    }
}

/// <summary>Uma vaga, encontrada na busca ou cadastrada à mão a partir de um link.</summary>
public sealed class JobOpportunity : Entity
{
    public const int MaxTitleLength = 200;

    private JobOpportunity() { }

    public string OwnerId { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Company { get; private set; } = string.Empty;
    public string? Location { get; private set; }
    public bool IsRemote { get; private set; }
    public string? Salary { get; private set; }
    public string? Url { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public JobSource Source { get; private set; }
    public string? ExternalId { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Result<JobOpportunity> Create(string ownerId, string title, string company, string? location,
        bool isRemote, string? salary, string? url, string? description, JobSource source, string? externalId,
        DateTimeOffset? publishedAt)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitleLength)
            return Error.Validation($"Informe o título da vaga (até {MaxTitleLength} caracteres).");
        if (string.IsNullOrWhiteSpace(company))
            return Error.Validation("Informe a empresa.");
        if (!string.IsNullOrWhiteSpace(url) && !Urls.IsHttp(url))
            return Error.Validation("O link da vaga precisa começar com http:// ou https://.");

        return new JobOpportunity
        {
            OwnerId = ownerId,
            Title = title.Trim(),
            Company = company.Trim(),
            Location = Text.NullIfBlank(location),
            IsRemote = isRemote,
            Salary = Text.NullIfBlank(salary),
            Url = Text.NullIfBlank(url),
            Description = description?.Trim() ?? string.Empty,
            Source = source,
            ExternalId = Text.NullIfBlank(externalId),
            PublishedAt = publishedAt,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }
}

/// <summary>
/// Agregado principal: a candidatura do usuário a uma vaga. Guarda o status, o currículo enviado,
/// o próximo passo combinado e o histórico de tudo o que aconteceu.
/// </summary>
public sealed class JobApplication : AggregateRoot
{
    private readonly List<ApplicationEvent> _events = [];

    private JobApplication() { }

    public string OwnerId { get; private set; } = string.Empty;
    public Guid JobOpportunityId { get; private set; }
    public JobOpportunity? Job { get; private set; }
    public Guid? ResumeId { get; private set; }
    public Resume? Resume { get; private set; }
    public ApplicationStatus Status { get; private set; }
    public DateTimeOffset? AppliedAt { get; private set; }
    public string? NextStep { get; private set; }
    public DateTimeOffset? NextStepAt { get; private set; }
    public string? Notes { get; private set; }
    public int? MatchScore { get; private set; }
    public string? AnalysisJson { get; private set; }
    public DateTimeOffset? AnalyzedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<ApplicationEvent> Events => _events;

    public static JobApplication Create(string ownerId, JobOpportunity job, ApplicationStatus status, Guid? resumeId,
        DateTimeOffset? appliedAt, string? notes)
    {
        var now = DateTimeOffset.UtcNow;
        var application = new JobApplication
        {
            OwnerId = ownerId,
            JobOpportunityId = job.Id,
            Job = job,
            ResumeId = resumeId,
            Status = status,
            AppliedAt = appliedAt ?? (status == ApplicationStatus.Saved ? null : now),
            Notes = Text.NullIfBlank(notes),
            CreatedAt = now,
            UpdatedAt = now
        };
        application._events.Add(ApplicationEvent.Create(application.Id, ApplicationEventType.Created, null, status, null));
        return application;
    }

    public void ChangeStatus(ApplicationStatus newStatus, string? note)
    {
        if (newStatus == Status)
        {
            if (!string.IsNullOrWhiteSpace(note)) AddNote(note);
            return;
        }

        var from = Status;
        Status = newStatus;
        if (AppliedAt is null && newStatus != ApplicationStatus.Saved)
            AppliedAt = DateTimeOffset.UtcNow;
        if (newStatus.IsClosed())
        {
            NextStep = null;
            NextStepAt = null;
        }
        Touch();
        _events.Add(ApplicationEvent.Create(Id, ApplicationEventType.StatusChanged, from, newStatus, Text.NullIfBlank(note)));
    }

    public void Update(Guid? resumeId, DateTimeOffset? appliedAt, string? nextStep, DateTimeOffset? nextStepAt, string? notes)
    {
        ResumeId = resumeId;
        if (resumeId is null) Resume = null;
        AppliedAt = appliedAt;
        NextStep = Text.NullIfBlank(nextStep);
        NextStepAt = nextStepAt;
        Notes = Text.NullIfBlank(notes);
        Touch();
    }

    public Result<ApplicationEvent> AddNote(string note)
    {
        if (string.IsNullOrWhiteSpace(note))
            return Error.Validation("A anotação está vazia.");
        var evt = ApplicationEvent.Create(Id, ApplicationEventType.Note, null, null, note.Trim());
        _events.Add(evt);
        Touch();
        return evt;
    }

    public void RecordAnalysis(int matchScore, string analysisJson)
    {
        MatchScore = Math.Clamp(matchScore, 0, 100);
        AnalysisJson = analysisJson;
        AnalyzedAt = DateTimeOffset.UtcNow;
        Touch();
        _events.Add(ApplicationEvent.Create(Id, ApplicationEventType.Analysis, null, null, $"Análise do currículo: {MatchScore}% de aderência."));
    }

    /// <summary>Candidatura aberta e sem nenhuma movimentação há mais de <paramref name="days"/> dias.</summary>
    public bool IsStale(DateTimeOffset now, int days) =>
        ApplicationStatuses.Open.Contains(Status) && now - UpdatedAt > TimeSpan.FromDays(days);

    private void Touch()
    {
        UpdatedAt = DateTimeOffset.UtcNow;
        Version++;
    }
}

/// <summary>Linha do histórico de uma candidatura.</summary>
public sealed class ApplicationEvent : Entity
{
    private ApplicationEvent() { }

    public Guid ApplicationId { get; private set; }
    public ApplicationEventType Type { get; private set; }
    public ApplicationStatus? FromStatus { get; private set; }
    public ApplicationStatus? ToStatus { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    internal static ApplicationEvent Create(Guid applicationId, ApplicationEventType type, ApplicationStatus? from,
        ApplicationStatus? to, string? note) => new()
    {
        ApplicationId = applicationId,
        Type = type,
        FromStatus = from,
        ToStatus = to,
        Note = note,
        OccurredAt = DateTimeOffset.UtcNow
    };
}

internal static class Urls
{
    public static bool IsHttp(string value) =>
        Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

internal static class Text
{
    public static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
