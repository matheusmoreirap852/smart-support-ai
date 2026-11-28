using SmartSupport.Application.Abstractions;
using SmartSupport.Domain.Common;
using SmartSupport.Domain.Tickets;

namespace SmartSupport.Application.Tickets;

public interface IDomainEventPublisher
{
    Task PublishAsync(AggregateRoot aggregate, CancellationToken ct);
}

/// <summary>
/// Traduz eventos de domínio (internos) em eventos de integração (contrato público
/// versionado) e publica no barramento. Em produção isso evoluiria para um Outbox.
/// </summary>
public sealed class DomainEventPublisher(IEventBus bus) : IDomainEventPublisher
{
    public async Task PublishAsync(AggregateRoot aggregate, CancellationToken ct)
    {
        foreach (var domainEvent in aggregate.DomainEvents)
        {
            var key = aggregate.Id.ToString();
            switch (domainEvent)
            {
                case TicketCreated e:
                    await bus.PublishAsync(Topics.TicketCreated, key,
                        new TicketCreatedIntegrationEvent(e.TicketId, e.Title, e.Description, e.OccurredAt), ct);
                    break;
                case TicketTriaged e:
                    var requiresReview = e.Confidence < Ticket.HumanReviewThreshold || e.Priority == TicketPriority.Critical;
                    await bus.PublishAsync(Topics.TicketTriaged, key,
                        new TicketTriagedIntegrationEvent(e.TicketId, e.Category.ToString(), e.Priority.ToString(),
                            e.Confidence, requiresReview, e.OccurredAt), ct);
                    break;
                case TicketResolved e:
                    await bus.PublishAsync(Topics.TicketResolved, key,
                        new TicketResolvedIntegrationEvent(e.TicketId, e.OccurredAt), ct);
                    break;
            }
        }

        aggregate.ClearDomainEvents();
    }
}
