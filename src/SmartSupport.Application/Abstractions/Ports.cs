using SmartSupport.Domain.Tickets;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Abstractions;

// =====================================================================
// Portas de saída (driven ports) da Arquitetura Hexagonal.
// A Application define o contrato; Infrastructure e AI fornecem adaptadores.
// =====================================================================

/// <summary>Persistência relacional do agregado Ticket (SQL / PostgreSQL via EF Core).</summary>
public interface ITicketRepository
{
    Task AddAsync(Ticket ticket, CancellationToken ct);
    Task<Ticket?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Ticket>> ListAsync(TicketStatus? status, int page, int pageSize, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>Persiste oportunidades acompanhadas pelo usuário autenticado.</summary>
public interface IJobOpportunityRepository
{
    Task AddAsync(JobOpportunity opportunity, CancellationToken ct);
    Task<JobOpportunity?> GetByIdAsync(Guid id, string ownerId, CancellationToken ct);
    Task<IReadOnlyList<JobOpportunity>> ListAsync(
        string ownerId,
        VacancyStatus? vacancyStatus,
        ApplicationStage? stage,
        int page,
        int pageSize,
        CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>Barramento de eventos. Adaptadores: Kafka (padrão) ou RabbitMQ.</summary>
public interface IEventBus
{
    Task PublishAsync<T>(string topic, string key, T message, CancellationToken ct) where T : class;
}

/// <summary>Cache distribuído (Redis). Usado na estratégia cache-aside.</summary>
public interface ICacheStore
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct) where T : class;
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct) where T : class;
    Task RemoveAsync(string key, CancellationToken ct);
}

/// <summary>Histórico de conversas multi-turn (NoSQL / MongoDB).</summary>
public interface IConversationStore
{
    Task<IReadOnlyList<ChatTurn>> GetHistoryAsync(string conversationId, CancellationToken ct);
    Task AppendAsync(string conversationId, ChatTurn turn, CancellationToken ct);
}

/// <summary>Triagem por LLM: classifica categoria, prioridade e sugere uma resposta.</summary>
public interface ITicketTriageService
{
    Task<TriageResult> TriageAsync(string title, string description, CancellationToken ct);
}

/// <summary>Base de conhecimento vetorial para RAG (embeddings + busca por similaridade).</summary>
public interface IKnowledgeBase
{
    Task IndexAsync(KnowledgeDocument document, CancellationToken ct);
    Task<IReadOnlyList<KnowledgeMatch>> SearchAsync(string query, int top, CancellationToken ct);
}

/// <summary>Assistente conversacional com RAG e memória de conversa.</summary>
public interface ISupportAssistant
{
    Task<string> AnswerAsync(string question, IReadOnlyList<ChatTurn> history,
        IReadOnlyList<KnowledgeMatch> context, CancellationToken ct);
}

public sealed record TriageResult(
    TicketCategory Category,
    TicketPriority Priority,
    double Confidence,
    string SuggestedResponse);

public sealed record KnowledgeDocument(string Id, string Title, string Content);

public sealed record KnowledgeMatch(string Id, string Title, string Content, double Score);

public sealed record ChatTurn(string Role, string Content, DateTimeOffset At)
{
    public const string User = "user";
    public const string Assistant = "assistant";
}
