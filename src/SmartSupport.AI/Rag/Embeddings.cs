using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace SmartSupport.AI.Rag;

public interface IEmbeddingService
{
    Task<float[]> EmbedAsync(string text, CancellationToken ct);
}

/// <summary>Embeddings reais via provedor (OpenAI / Azure OpenAI) usando a abstração Microsoft.Extensions.AI.</summary>
public sealed class ProviderEmbeddingService(IEmbeddingGenerator<string, Embedding<float>> generator) : IEmbeddingService
{
    public async Task<float[]> EmbedAsync(string text, CancellationToken ct)
    {
        var embedding = await generator.GenerateAsync(text, cancellationToken: ct);
        return embedding.Vector.ToArray();
    }
}

/// <summary>
/// Embedding local por "hashing trick" (bag-of-words com hash em 512 dimensões).
/// Não captura semântica como um modelo real, mas permite demonstrar e testar o pipeline de RAG offline.
/// </summary>
public sealed partial class HashingEmbeddingService : IEmbeddingService
{
    public const int Dimensions = 512;
    private const int StemLength = 5;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct)
    {
        var vector = new float[Dimensions];
        foreach (Match m in Word().Matches(Normalize(text)))
        {
            var token = m.Value;
            if (token.Length < 3) continue;
            // Stemming simples por prefixo: "cobrança", "cobrado" e "cobranças" viram "cobra".
            if (token.Length > StemLength) token = token[..StemLength];
            var hash = BitConverter.ToUInt32(MD5.HashData(Encoding.UTF8.GetBytes(token)), 0);
            vector[hash % Dimensions] += 1f;
        }
        return Task.FromResult(VectorMath.Normalize(vector));
    }

    private static string Normalize(string text)
    {
        var lower = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(lower.Length);
        foreach (var c in lower)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString();
    }

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex Word();
}

public static class VectorMath
{
    public static float[] Normalize(float[] v)
    {
        var norm = MathF.Sqrt(v.Sum(x => x * x));
        if (norm == 0) return v;
        for (var i = 0; i < v.Length; i++) v[i] /= norm;
        return v;
    }

    public static double Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            na += a[i] * a[i];
            nb += b[i] * b[i];
        }
        return na == 0 || nb == 0 ? 0 : dot / (Math.Sqrt(na) * Math.Sqrt(nb));
    }
}
