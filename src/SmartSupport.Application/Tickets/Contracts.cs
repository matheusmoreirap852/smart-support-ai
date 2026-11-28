using SmartSupport.Domain.Tickets;

namespace SmartSupport.Application.Tickets;

public sealed record CreateTicketCommand(string Title, string Description, string CustomerEmail);

public sealed record ResolveTicketCommand(Guid TicketId, string Resolution);

public sealed record AskAssistantCommand(string ConversationId, string Question);

public sealed record AssistantAnswer(string ConversationId, string Answer, IReadOnlyList<string> Sources);

public sealed record TicketDto(
    Guid Id,
    string Title,
    string Description,
    string CustomerEmail,
    string Status,
    string Priority,
    string Category,
    double? TriageConfidence,
    bool RequiresHumanReview,
    string? SuggestedResponse,
    string? Resolution,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static TicketDto From(Ticket t) => new(
        t.Id, t.Title, t.Description, t.CustomerEmail.Value,
        t.Status.ToString(), t.Priority.ToString(), t.Category.ToString(),
        t.TriageConfidence, t.TriageConfidence is not null && t.RequiresHumanReview,
        t.SuggestedResponse, t.Resolution, t.CreatedAt, t.UpdatedAt);
}

/// <summary>Eventos de integração: contrato público publicado no Kafka/RabbitMQ.</summary>
public static class Topics
{
    public const string TicketCreated = "support.ticket.created.v1";
    public const string TicketTriaged = "support.ticket.triaged.v1";
    public const string TicketResolved = "support.ticket.resolved.v1";
}

public sealed record TicketCreatedIntegrationEvent(Guid TicketId, string Title, string Description, DateTimeOffset OccurredAt);

public sealed record TicketTriagedIntegrationEvent(Guid TicketId, string Category, string Priority, double Confidence, bool RequiresHumanReview, DateTimeOffset OccurredAt);

public sealed record TicketResolvedIntegrationEvent(Guid TicketId, DateTimeOffset OccurredAt);
