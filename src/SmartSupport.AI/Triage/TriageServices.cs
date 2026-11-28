using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using SmartSupport.Application.Abstractions;
using SmartSupport.Domain.Tickets;

namespace SmartSupport.AI.Triage;

/// <summary>
/// Triagem com LLM orquestrada pelo Semantic Kernel, em uma cadeia (chain) de 2 passos:
/// 1) classificação estruturada em JSON; 2) RAG + rascunho de resposta fundamentado na base.
/// Se o LLM falhar ou devolver JSON inválido, cai para a heurística (degradação graciosa).
/// </summary>
public sealed class LlmTicketTriageService(
    IChatCompletionService chat,
    IKnowledgeBase knowledgeBase,
    HeuristicTriageService fallback,
    AiOptions options,
    ILogger<LlmTicketTriageService> logger) : ITicketTriageService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<TriageResult> TriageAsync(string title, string description, CancellationToken ct)
    {
        try
        {
            // Passo 1: classificação (saída estruturada)
            var classifyHistory = new ChatHistory(Prompts.TriageSystem);
            classifyHistory.AddUserMessage($"Ticket: \"{title}\" / \"{description}\"");

            var classification = await chat.GetChatMessageContentAsync(classifyHistory, new OpenAIPromptExecutionSettings
            {
                Temperature = 0,
                ResponseFormat = "json_object"
            }, cancellationToken: ct);

            var payload = JsonSerializer.Deserialize<TriagePayload>(classification.Content ?? "{}", Json)
                          ?? throw new InvalidOperationException("Resposta vazia do LLM.");

            // Passo 2: RAG + rascunho de resposta
            var context = await knowledgeBase.SearchAsync($"{title}\n{description}", 3, ct);
            var draftHistory = new ChatHistory(Prompts.DraftResponseSystem);
            draftHistory.AddSystemMessage(Prompts.Context(context.Select(c => (c.Title, c.Content))));
            draftHistory.AddUserMessage($"{title}\n{description}");

            var draft = await chat.GetChatMessageContentAsync(draftHistory,
                new OpenAIPromptExecutionSettings { Temperature = options.Temperature }, cancellationToken: ct);

            return new TriageResult(
                Enum.TryParse<TicketCategory>(payload.Category, true, out var cat) ? cat : TicketCategory.Other,
                Enum.TryParse<TicketPriority>(payload.Priority, true, out var pri) ? pri : TicketPriority.Medium,
                Math.Clamp(payload.Confidence, 0, 1),
                draft.Content ?? string.Empty);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Falha na triagem por LLM ({PromptVersion}); usando heurística.", Prompts.Version);
            return await fallback.TriageAsync(title, description, ct);
        }
    }

    private sealed record TriagePayload(string Category, string Priority, double Confidence, string? Reasoning);
}

/// <summary>Triagem por regras (palavras-chave + RAG): modo offline e fallback do LLM.</summary>
public sealed class HeuristicTriageService(IKnowledgeBase knowledgeBase) : ITicketTriageService
{
    private static readonly (TicketCategory Category, string[] Keywords)[] CategoryRules =
    [
        (TicketCategory.Billing, ["cobran", "fatura", "pagamento", "reembolso", "estorno", "cartão", "boleto", "plano"]),
        (TicketCategory.Account, ["senha", "login", "acesso", "conta", "sso", "autentica"]),
        (TicketCategory.Technical, ["erro", "api", "lento", "fora do ar", "bug", "falha", "429", "500", "export", "integra"]),
        (TicketCategory.FeatureRequest, ["sugest", "seria bom", "gostaria que", "funcionalidade", "melhoria"])
    ];

    private static readonly string[] CriticalWords = ["fora do ar", "indisponível", "perda de dados", "vazamento", "todos os usuários", "produção parada"];
    private static readonly string[] HighWords = ["urgente", "duplicad", "não consigo", "bloquead", "cobrado duas"];
    private static readonly string[] LowWords = ["dúvida", "sugest", "como faço", "gostaria"];

    public async Task<TriageResult> TriageAsync(string title, string description, CancellationToken ct)
    {
        var text = $"{title} {description}".ToLowerInvariant();

        var scored = CategoryRules
            .Select(r => (r.Category, Hits: r.Keywords.Count(text.Contains)))
            .OrderByDescending(x => x.Hits)
            .ToList();

        var best = scored[0];
        var category = best.Hits > 0 ? best.Category : TicketCategory.Other;

        var priority = CriticalWords.Any(text.Contains) ? TicketPriority.Critical
            : HighWords.Any(text.Contains) ? TicketPriority.High
            : LowWords.Any(text.Contains) ? TicketPriority.Low
            : TicketPriority.Medium;

        var second = scored.Count > 1 ? scored[1].Hits : 0;
        var confidence = best.Hits == 0 ? 0.3 : Math.Min(0.95, 0.55 + 0.1 * (best.Hits - second) + 0.05 * best.Hits);

        var context = await knowledgeBase.SearchAsync($"{title}\n{description}", 1, ct);
        var suggestion = context.Count > 0
            ? $"Olá! Obrigado por entrar em contato. {context[0].Content} Se ainda precisar de ajuda, nossa equipe dará continuidade. [{context[0].Title}]"
            : "Olá! Recebemos seu chamado e um especialista dará continuidade em breve.";

        return new TriageResult(category, priority, Math.Round(confidence, 2), suggestion);
    }
}
