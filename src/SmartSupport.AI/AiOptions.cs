namespace SmartSupport.AI;

public sealed class AiOptions
{
    public const string Section = "AI";

    /// <summary>OpenAI | AzureOpenAI | Offline. Offline usa heurísticas e embeddings locais (sem custo, determinístico).</summary>
    public string Provider { get; set; } = "Offline";

    public string? ApiKey { get; set; }

    /// <summary>Endpoint do Azure OpenAI (https://&lt;recurso&gt;.openai.azure.com/).</summary>
    public string? Endpoint { get; set; }

    /// <summary>Modelo (OpenAI) ou deployment (Azure OpenAI) de chat.</summary>
    public string ChatModel { get; set; } = "gpt-4o-mini";

    /// <summary>Modelo (OpenAI) ou deployment (Azure OpenAI) de embeddings.</summary>
    public string EmbeddingModel { get; set; } = "text-embedding-3-small";

    public double Temperature { get; set; } = 0.1;

    public bool IsOnline => !Provider.Equals("Offline", StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrWhiteSpace(ApiKey);
}
