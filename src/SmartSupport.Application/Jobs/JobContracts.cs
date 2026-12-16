using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Jobs;

public sealed record ResumeRequest(string Name, string Content, string? FileUrl);

public sealed record ResumeDto(Guid Id, string Name, string Content, string? FileUrl, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt)
{
    public static ResumeDto From(Resume r) => new(r.Id, r.Name, r.Content, r.FileUrl, r.CreatedAt, r.UpdatedAt);
}

public sealed record JobDto(
    Guid Id, string Title, string Company, string? Location, bool IsRemote, string? Salary, string? Url,
    string Description, JobSource Source, string? ExternalId, DateTimeOffset? PublishedAt)
{
    public static JobDto From(JobOpportunity j) =>
        new(j.Id, j.Title, j.Company, j.Location, j.IsRemote, j.Salary, j.Url, j.Description, j.Source, j.ExternalId, j.PublishedAt);
}

/// <summary>Dados da vaga ao registrar uma candidatura: ou uma vaga da busca (Source + ExternalId) ou uma vaga manual.</summary>
public sealed record JobInput(
    string Title, string Company, string? Location, bool IsRemote, string? Salary, string? Url, string? Description,
    JobSource Source = JobSource.Manual, string? ExternalId = null, DateTimeOffset? PublishedAt = null);

public sealed record CreateApplicationRequest(
    JobInput Job, ApplicationStatus Status = ApplicationStatus.Saved, Guid? ResumeId = null,
    DateTimeOffset? AppliedAt = null, string? Notes = null);

public sealed record UpdateApplicationRequest(
    Guid? ResumeId, DateTimeOffset? AppliedAt, string? NextStep, DateTimeOffset? NextStepAt, string? Notes);

public sealed record ChangeStatusRequest(ApplicationStatus Status, string? Note);

public sealed record AddNoteRequest(string Note);

public sealed record ApplicationEventDto(
    Guid Id, ApplicationEventType Type, ApplicationStatus? FromStatus, ApplicationStatus? ToStatus, string? Note, DateTimeOffset OccurredAt);

public sealed record ApplicationSummaryDto(
    Guid Id, JobDto Job, ApplicationStatus Status, Guid? ResumeId, string? ResumeName, DateTimeOffset? AppliedAt,
    string? NextStep, DateTimeOffset? NextStepAt, int? MatchScore, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool IsStale);

public sealed record ApplicationDetailDto(
    Guid Id, JobDto Job, ApplicationStatus Status, ResumeDto? Resume, DateTimeOffset? AppliedAt, string? NextStep,
    DateTimeOffset? NextStepAt, string? Notes, int? MatchScore, ResumeAnalysis? Analysis, DateTimeOffset? AnalyzedAt,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<ApplicationEventDto> History);

public sealed record JobSearchResultDto(JobSearchResult Job, Guid? SavedJobId);

public sealed record JobSearchResponse(IReadOnlyList<JobSearchResultDto> Results, IReadOnlyList<JobSourceStatus> Sources);

public sealed record JobSourceStatus(JobSource Source, bool Configured, int Count, string? Error);

public sealed record JobSourceInfo(JobSource Source, bool Configured);

public sealed record DashboardDto(
    int Total,
    IReadOnlyDictionary<ApplicationStatus, int> ByStatus,
    int AppliedLast7Days,
    int AppliedLast30Days,
    double? ResponseRate,
    double? InterviewRate,
    double? AverageMatchScore,
    IReadOnlyList<ApplicationSummaryDto> Stale,
    IReadOnlyList<ApplicationSummaryDto> UpcomingSteps,
    IReadOnlyList<string> Tips);
