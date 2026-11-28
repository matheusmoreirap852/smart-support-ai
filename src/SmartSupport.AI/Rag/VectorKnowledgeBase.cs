using System.Collections.Concurrent;
using SmartSupport.Application.Abstractions;

namespace SmartSupport.AI.Rag;

/// <summary>
/// Vector store em memória: chunking com sobreposição, embeddings e busca por similaridade de cosseno.
/// A porta IKnowledgeBase permite trocar por pgvector, Qdrant ou Azure AI Search sem tocar nos casos de uso.
/// </summary>
public sealed class VectorKnowledgeBase(IEmbeddingService embeddings) : IKnowledgeBase
{
    public const int ChunkSize = 600;
    public const int ChunkOverlap = 100;
    public const double MinScore = 0.10;

    private readonly ConcurrentDictionary<string, Chunk> _chunks = new();

    public async Task IndexAsync(KnowledgeDocument document, CancellationToken ct)
    {
        foreach (var key in _chunks.Keys.Where(k => k.StartsWith(document.Id + "#", StringComparison.Ordinal)))
            _chunks.TryRemove(key, out _);

        var index = 0;
        foreach (var text in Split(document.Content))
        {
            var vector = await embeddings.EmbedAsync($"{document.Title}\n{text}", ct);
            _chunks[$"{document.Id}#{index++}"] = new Chunk(document.Id, document.Title, text, vector);
        }
    }

    public async Task<IReadOnlyList<KnowledgeMatch>> SearchAsync(string query, int top, CancellationToken ct)
    {
        var q = await embeddings.EmbedAsync(query, ct);
        return _chunks.Values
            .Select(c => new KnowledgeMatch(c.DocumentId, c.Title, c.Text, VectorMath.Cosine(q, c.Vector)))
            .Where(m => m.Score >= MinScore)
            .OrderByDescending(m => m.Score)
            .DistinctBy(m => m.Id) // um trecho por documento, para diversificar as fontes
            .Take(top)
            .ToList();
    }

    internal static IEnumerable<string> Split(string content)
    {
        content = content.Trim();
        if (content.Length <= ChunkSize)
        {
            yield return content;
            yield break;
        }

        for (var start = 0; start < content.Length; start += ChunkSize - ChunkOverlap)
        {
            var length = Math.Min(ChunkSize, content.Length - start);
            yield return content.Substring(start, length);
            if (start + length >= content.Length) yield break;
        }
    }

    private sealed record Chunk(string DocumentId, string Title, string Text, float[] Vector);
}
