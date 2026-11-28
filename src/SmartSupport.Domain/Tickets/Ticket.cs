using SmartSupport.Domain.Common;

namespace SmartSupport.Domain.Tickets;

/// <summary>
/// Raiz de agregado do contexto de Suporte. As regras de transição de estado ficam
/// aqui (modelo rico) e cada mudança relevante gera um evento de domínio.
/// </summary>
public sealed class Ticket : AggregateRoot
{
    public const int MaxTitleLength = 150;
    public const double HumanReviewThreshold = 0.7;

    private Ticket() { } // EF Core

    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public CustomerEmail CustomerEmail { get; private set; } = null!;
    public TicketStatus Status { get; private set; }
    public TicketPriority Priority { get; private set; }
    public TicketCategory Category { get; private set; }
    public double? TriageConfidence { get; private set; }
    public string? SuggestedResponse { get; private set; }
    public string? Resolution { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    public static Ticket Open(string title, string description, string customerEmail, TimeProvider? clock = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Título é obrigatório.");
        if (title.Trim().Length > MaxTitleLength)
            throw new DomainException($"Título deve ter no máximo {MaxTitleLength} caracteres.");
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainException("Descrição é obrigatória.");

        var ticket = new Ticket
        {
            Title = title.Trim(),
            Description = description.Trim(),
            CustomerEmail = CustomerEmail.Create(customerEmail),
            Status = TicketStatus.Open,
            Priority = TicketPriority.Medium,
            Category = TicketCategory.Uncategorized,
            CreatedAt = (clock ?? TimeProvider.System).GetUtcNow()
        };

        ticket.Raise(new TicketCreated(ticket.Id, ticket.Title, ticket.Description, ticket.CustomerEmail.Value));
        return ticket;
    }

    /// <summary>Aplica a triagem, feita pela IA ou por um agente humano.</summary>
    public void Triage(TicketCategory category, TicketPriority priority, double confidence, string? suggestedResponse = null)
    {
        if (Status is TicketStatus.Resolved or TicketStatus.Closed)
            throw new DomainException("Não é possível triar um ticket resolvido ou fechado.");
        if (confidence is < 0 or > 1)
            throw new DomainException("Confiança deve estar entre 0 e 1.");

        Category = category;
        Priority = priority;
        TriageConfidence = confidence;
        SuggestedResponse = suggestedResponse;
        Status = TicketStatus.Triaged;
        Touch();

        Raise(new TicketTriaged(Id, category, priority, confidence));
    }

    public void StartProgress()
    {
        if (Status is not (TicketStatus.Open or TicketStatus.Triaged))
            throw new DomainException($"Ticket em '{Status}' não pode iniciar atendimento.");
        Status = TicketStatus.InProgress;
        Touch();
    }

    public void Resolve(string resolution)
    {
        if (string.IsNullOrWhiteSpace(resolution))
            throw new DomainException("Resolução é obrigatória.");
        if (Status is TicketStatus.Resolved or TicketStatus.Closed)
            throw new DomainException("Ticket já está resolvido.");

        Resolution = resolution.Trim();
        Status = TicketStatus.Resolved;
        Touch();
        Raise(new TicketResolved(Id, Resolution));
    }

    public void Close()
    {
        if (Status != TicketStatus.Resolved)
            throw new DomainException("Apenas tickets resolvidos podem ser fechados.");
        Status = TicketStatus.Closed;
        Touch();
    }

    /// <summary>Regra de negócio: triagem com baixa confiança ou prioridade crítica exige revisão humana.</summary>
    public bool RequiresHumanReview =>
        TriageConfidence < HumanReviewThreshold || Priority == TicketPriority.Critical;

    private void Touch()
    {
        UpdatedAt = DateTimeOffset.UtcNow;
        Version++;
    }
}
