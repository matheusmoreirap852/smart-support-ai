using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Jobs;

public sealed record CreateJobOpportunityCommand(
    string Company,
    string Role,
    string Description,
    string? SourceUrl,
    string? Location,
    WorkplaceType Workplace);

public sealed record UpdateJobApplicationCommand(
    ApplicationStage Stage,
    string? ResumeVersion,
    string? Notes);

public sealed record JobOpportunityDto(
    Guid Id,
    string Company,
    string Role,
    string Description,
    string? SourceUrl,
    string? Location,
    string Workplace,
    string VacancyStatus,
    string ApplicationStage,
    string? ResumeVersion,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static JobOpportunityDto From(JobOpportunity opportunity) => new(
        opportunity.Id,
        opportunity.Company,
        opportunity.Role,
        opportunity.Description,
        opportunity.SourceUrl,
        opportunity.Location,
        opportunity.Workplace.ToString(),
        opportunity.VacancyStatus.ToString(),
        opportunity.ApplicationStage.ToString(),
        opportunity.ResumeVersion,
        opportunity.Notes,
        opportunity.CreatedAt,
        opportunity.UpdatedAt);
}
