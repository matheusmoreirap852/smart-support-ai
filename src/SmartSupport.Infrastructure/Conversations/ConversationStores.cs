using System.Collections.Concurrent;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using SmartSupport.Application.Abstractions;

namespace SmartSupport.Infrastructure.Conversations;

/// <summary>
/// NoSQL (MongoDB) para o histórico de conversas: documento por conversa, esquema
/// flexível e escrita por append. O ticket fica no SQL, onde há transações e consultas relacionais.
/// </summary>
public sealed class MongoConversationStore(IMongoDatabase database) : IConversationStore
{
    private const int MaxTurns = 20;

    private readonly IMongoCollection<ConversationDocument> _collection =
        database.GetCollection<ConversationDocument>("conversations");

    public async Task<IReadOnlyList<ChatTurn>> GetHistoryAsync(string conversationId, CancellationToken ct)
    {
        var doc = await _collection.Find(c => c.Id == conversationId).FirstOrDefaultAsync(ct);
        return doc?.Turns.TakeLast(MaxTurns).Select(t => new ChatTurn(t.Role, t.Content, t.At)).ToList()
               ?? (IReadOnlyList<ChatTurn>)[];
    }

    public Task AppendAsync(string conversationId, ChatTurn turn, CancellationToken ct) =>
        _collection.UpdateOneAsync(
            c => c.Id == conversationId,
            Builders<ConversationDocument>.Update
                .Push(c => c.Turns, new TurnDocument { Role = turn.Role, Content = turn.Content, At = turn.At })
                .Set(c => c.UpdatedAt, DateTimeOffset.UtcNow),
            new UpdateOptions { IsUpsert = true },
            ct);

    public sealed class ConversationDocument
    {
        [BsonId] public string Id { get; set; } = string.Empty;
        public List<TurnDocument> Turns { get; set; } = [];
        public DateTimeOffset UpdatedAt { get; set; }
    }

    public sealed class TurnDocument
    {
        public string Role { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTimeOffset At { get; set; }
    }
}

public sealed class InMemoryConversationStore : IConversationStore
{
    private readonly ConcurrentDictionary<string, List<ChatTurn>> _store = new();

    public Task<IReadOnlyList<ChatTurn>> GetHistoryAsync(string conversationId, CancellationToken ct)
    {
        var turns = _store.TryGetValue(conversationId, out var list) ? list.ToList() : [];
        return Task.FromResult<IReadOnlyList<ChatTurn>>(turns);
    }

    public Task AppendAsync(string conversationId, ChatTurn turn, CancellationToken ct)
    {
        var list = _store.GetOrAdd(conversationId, _ => []);
        lock (list) list.Add(turn);
        return Task.CompletedTask;
    }
}
