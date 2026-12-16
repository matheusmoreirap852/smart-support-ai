using SmartSupport.Application.Abstractions;
using SmartSupport.Domain.Common;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Jobs;

public sealed class CreateJobOpportunityHandler(IJobOpportunityRepository repository)
{
    public async Task<Result<JobOpportunityDto>> HandleAsync(
        string ownerId,
        CreateJobOpportunityCommand command,
        CancellationToken ct)
    {
        JobOpportunity opportunity;
        try
        {
            opportunity = JobOpportunity.Create(
                ownerId,
                command.Company,
                command.Role,
                command.Description,
                command.SourceUrl,
                command.Location,
                command.Workplace);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await repository.AddAsync(opportunity, ct);
        await repository.SaveChangesAsync(ct);
        return JobOpportunityDto.From(opportunity);
    }
}

public sealed class GetJobOpportunityHandler(IJobOpportunityRepository repository)
{
    public async Task<Result<JobOpportunityDto>> HandleAsync(Guid id, string ownerId, CancellationToken ct)
    {
        var opportunity = await repository.GetByIdAsync(id, ownerId, ct);
        return opportunity is null
            ? Error.NotFound("Vaga")
            : JobOpportunityDto.From(opportunity);
    }
}

public sealed class ListJobOpportunitiesHandler(IJobOpportunityRepository repository)
{
    public async Task<IReadOnlyList<JobOpportunityDto>> HandleAsync(
        string ownerId,
        VacancyStatus? vacancyStatus,
        ApplicationStage? stage,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var opportunities = await repository.ListAsync(ownerId, vacancyStatus, stage, page, pageSize, ct);
        return opportunities.Select(JobOpportunityDto.From).ToList();
    }
}

public sealed class UpdateJobApplicationHandler(IJobOpportunityRepository repository)
{
    public async Task<Result<JobOpportunityDto>> HandleAsync(
        Guid id,
        string ownerId,
        UpdateJobApplicationCommand command,
        CancellationToken ct)
    {
        var opportunity = await repository.GetByIdAsync(id, ownerId, ct);
        if (opportunity is null)
            return Error.NotFound("Vaga");

        try
        {
            opportunity.UpdateApplication(command.Stage, command.ResumeVersion, command.Notes);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await repository.SaveChangesAsync(ct);
        return JobOpportunityDto.From(opportunity);
    }
}

public sealed class UpdateVacancyStatusHandler(IJobOpportunityRepository repository)
{
    public async Task<Result<JobOpportunityDto>> HandleAsync(
        Guid id,
        string ownerId,
        VacancyStatus status,
        CancellationToken ct)
    {
        var opportunity = await repository.GetByIdAsync(id, ownerId, ct);
        if (opportunity is null)
            return Error.NotFound("Vaga");

        opportunity.UpdateVacancyStatus(status);
        await repository.SaveChangesAsync(ct);
        return JobOpportunityDto.From(opportunity);
    }
}
