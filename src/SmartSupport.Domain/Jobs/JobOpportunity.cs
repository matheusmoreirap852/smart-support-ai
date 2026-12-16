using SmartSupport.Domain.Common;

namespace SmartSupport.Domain.Jobs;

public enum WorkplaceType { Remote, Hybrid, Onsite }

public enum VacancyStatus { Open, Closed }

public enum ApplicationStage { Interested, Preparing, Applied, Interview, Offer, Rejected, Withdrawn }

public sealed class JobOpportunity : Entity
{
    public const int MaxTextLength = 150;

    private JobOpportunity() { }

    public string OwnerId { get; private set; } = string.Empty;
    public string Company { get; private set; } = string.Empty;
    public string Role { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string? SourceUrl { get; private set; }
    public string? Location { get; private set; }
    public WorkplaceType Workplace { get; private set; }
    public VacancyStatus VacancyStatus { get; private set; }
    public ApplicationStage ApplicationStage { get; private set; }
    public string? ResumeVersion { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    public static JobOpportunity Create(
        string ownerId,
        string company,
        string role,
        string description,
        string? sourceUrl,
        string? location,
        WorkplaceType workplace,
        TimeProvider? clock = null)
    {
        if (string.IsNullOrWhiteSpace(ownerId))
            throw new DomainException("Usuário proprietário é obrigatório.");
        if (string.IsNullOrWhiteSpace(company) || company.Trim().Length > MaxTextLength)
            throw new DomainException($"Empresa é obrigatória e deve ter no máximo {MaxTextLength} caracteres.");
        if (string.IsNullOrWhiteSpace(role) || role.Trim().Length > MaxTextLength)
            throw new DomainException($"Cargo é obrigatório e deve ter no máximo {MaxTextLength} caracteres.");
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainException("Descrição da vaga é obrigatória.");
        if (!Enum.IsDefined(workplace))
            throw new DomainException("Formato de trabalho inválido.");
        if (!string.IsNullOrWhiteSpace(sourceUrl)
            && (!Uri.TryCreate(sourceUrl.Trim(), UriKind.Absolute, out var uri)
                || uri.Scheme is not ("http" or "https")))
            throw new DomainException("O link da vaga deve usar HTTP ou HTTPS.");
        if (location?.Trim().Length > MaxTextLength)
            throw new DomainException($"Localidade deve ter no máximo {MaxTextLength} caracteres.");

        return new JobOpportunity
        {
            OwnerId = ownerId.Trim(),
            Company = company.Trim(),
            Role = role.Trim(),
            Description = description.Trim(),
            SourceUrl = string.IsNullOrWhiteSpace(sourceUrl) ? null : sourceUrl.Trim(),
            Location = string.IsNullOrWhiteSpace(location) ? null : location.Trim(),
            Workplace = workplace,
            VacancyStatus = VacancyStatus.Open,
            ApplicationStage = ApplicationStage.Interested,
            CreatedAt = (clock ?? TimeProvider.System).GetUtcNow()
        };
    }

    public void UpdateApplication(
        ApplicationStage stage,
        string? resumeVersion,
        string? notes,
        TimeProvider? clock = null)
    {
        if (!Enum.IsDefined(stage))
            throw new DomainException("Etapa da candidatura inválida.");
        if (resumeVersion?.Trim().Length > MaxTextLength)
            throw new DomainException($"Versão do currículo deve ter no máximo {MaxTextLength} caracteres.");
        if (notes?.Length > 4000)
            throw new DomainException("Observações devem ter no máximo 4000 caracteres.");

        ApplicationStage = stage;
        ResumeVersion = string.IsNullOrWhiteSpace(resumeVersion) ? null : resumeVersion.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        UpdatedAt = (clock ?? TimeProvider.System).GetUtcNow();
    }

    public void UpdateVacancyStatus(VacancyStatus status, TimeProvider? clock = null)
    {
        if (!Enum.IsDefined(status))
            throw new DomainException("Situação da vaga inválida.");

        VacancyStatus = status;
        UpdatedAt = (clock ?? TimeProvider.System).GetUtcNow();
    }
}
