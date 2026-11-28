using Microsoft.Extensions.Logging;
using SmartSupport.Application.Abstractions;
using SmartSupport.Domain.Common;
using SmartSupport.Domain.Tickets;

namespace SmartSupport.Application.Tickets;

// Portas de entrada (driving ports): casos de uso chamados por REST, GraphQL, Worker e MCP.

public sealed class CreateTicketHandler(ITicketRepository repository, IDomainEventPublisher events)
{
    public async Task<Result<TicketDto>> HandleAsync(CreateTicketCommand command, CancellationToken ct)
    {
        Ticket ticket;
        try
        {
            ticket = Ticket.Open(command.Title, command.Description, command.CustomerEmail);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await repository.AddAsync(ticket, ct);
        await repository.SaveChangesAsync(ct);

        // Fluxo assíncrono: a API responde 201 na hora e a triagem por IA
        // acontece no Worker ao consumir o evento "ticket criado".
        await events.PublishAsync(ticket, ct);

        return TicketDto.From(ticket);
    }
}

/// <summary>Leitura com estratégia cache-aside no Redis.</summary>
public sealed class GetTicketHandler(ITicketRepository repository, ICacheStore cache)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    public static string CacheKey(Guid id) => $"ticket:{id}";

    public async Task<Result<TicketDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var cached = await cache.GetAsync<TicketDto>(CacheKey(id), ct);
        if (cached is not null)
            return cached;

        var ticket = await repository.GetByIdAsync(id, ct);
        if (ticket is null)
            return Error.NotFound("Ticket");

        var dto = TicketDto.From(ticket);
        await cache.SetAsync(CacheKey(id), dto, Ttl, ct);
        return dto;
    }
}

public sealed class ListTicketsHandler(ITicketRepository repository)
{
    public async Task<IReadOnlyList<TicketDto>> HandleAsync(TicketStatus? status, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var tickets = await repository.ListAsync(status, page, pageSize, ct);
        return tickets.Select(TicketDto.From).ToList();
    }
}

/// <summary>Triagem por IA. Chamado pelo Worker (assíncrono) ou pela API (síncrono, sob demanda).</summary>
public sealed class TriageTicketHandler(
    ITicketRepository repository,
    ITicketTriageService triage,
    ICacheStore cache,
    IDomainEventPublisher events,
    ILogger<TriageTicketHandler> logger)
{
    public async Task<Result<TicketDto>> HandleAsync(Guid ticketId, CancellationToken ct)
    {
        var ticket = await repository.GetByIdAsync(ticketId, ct);
        if (ticket is null)
            return Error.NotFound("Ticket");

        if (ticket.Status != TicketStatus.Open)
        {
            // Idempotência: o mesmo evento pode chegar mais de uma vez (at-least-once).
            logger.LogInformation("Ticket {TicketId} já triado, ignorando.", ticketId);
            return TicketDto.From(ticket);
        }

        var result = await triage.TriageAsync(ticket.Title, ticket.Description, ct);
        ticket.Triage(result.Category, result.Priority, result.Confidence, result.SuggestedResponse);

        await repository.SaveChangesAsync(ct);
        await cache.RemoveAsync(GetTicketHandler.CacheKey(ticketId), ct);
        await events.PublishAsync(ticket, ct);

        logger.LogInformation("Ticket {TicketId} triado como {Category}/{Priority} (confiança {Confidence:P0}).",
            ticketId, result.Category, result.Priority, result.Confidence);

        return TicketDto.From(ticket);
    }
}

public sealed class ResolveTicketHandler(ITicketRepository repository, ICacheStore cache, IDomainEventPublisher events)
{
    public async Task<Result<TicketDto>> HandleAsync(ResolveTicketCommand command, CancellationToken ct)
    {
        var ticket = await repository.GetByIdAsync(command.TicketId, ct);
        if (ticket is null)
            return Error.NotFound("Ticket");

        try
        {
            ticket.Resolve(command.Resolution);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await repository.SaveChangesAsync(ct);
        await cache.RemoveAsync(GetTicketHandler.CacheKey(ticket.Id), ct);
        await events.PublishAsync(ticket, ct);
        return TicketDto.From(ticket);
    }
}

/// <summary>Assistente multi-turn com RAG: busca contexto na base vetorial e mantém histórico no MongoDB.</summary>
public sealed class AskAssistantHandler(IKnowledgeBase knowledgeBase, ISupportAssistant assistant, IConversationStore conversations)
{
    public const int TopK = 3;

    public async Task<Result<AssistantAnswer>> HandleAsync(AskAssistantCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Question))
            return Error.Validation("Pergunta é obrigatória.");

        var conversationId = string.IsNullOrWhiteSpace(command.ConversationId)
            ? Guid.NewGuid().ToString("N")
            : command.ConversationId;

        var history = await conversations.GetHistoryAsync(conversationId, ct);
        var context = await knowledgeBase.SearchAsync(command.Question, TopK, ct);
        var answer = await assistant.AnswerAsync(command.Question, history, context, ct);

        var now = DateTimeOffset.UtcNow;
        await conversations.AppendAsync(conversationId, new ChatTurn(ChatTurn.User, command.Question, now), ct);
        await conversations.AppendAsync(conversationId, new ChatTurn(ChatTurn.Assistant, answer, now), ct);

        return new AssistantAnswer(conversationId, answer, context.Select(c => c.Title).ToList());
    }
}
