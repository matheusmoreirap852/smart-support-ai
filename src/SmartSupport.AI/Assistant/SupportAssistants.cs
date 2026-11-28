using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using SmartSupport.Application.Abstractions;

namespace SmartSupport.AI.Assistant;

/// <summary>Conversa multi-turn: system prompt + contexto do RAG + histórico (MongoDB) + pergunta atual.</summary>
public sealed class SemanticKernelSupportAssistant(IChatCompletionService chat, AiOptions options) : ISupportAssistant
{
    public async Task<string> AnswerAsync(string question, IReadOnlyList<ChatTurn> history,
        IReadOnlyList<KnowledgeMatch> context, CancellationToken ct)
    {
        var chatHistory = new ChatHistory(Prompts.AssistantSystem);
        chatHistory.AddSystemMessage(Prompts.Context(context.Select(c => (c.Title, c.Content))));

        foreach (var turn in history)
        {
            if (turn.Role == ChatTurn.User) chatHistory.AddUserMessage(turn.Content);
            else chatHistory.AddAssistantMessage(turn.Content);
        }

        chatHistory.AddUserMessage(question);

        var reply = await chat.GetChatMessageContentAsync(chatHistory,
            new OpenAIPromptExecutionSettings { Temperature = options.Temperature, MaxTokens = 500 },
            cancellationToken: ct);

        return reply.Content ?? string.Empty;
    }
}

/// <summary>Assistente extrativo para o modo offline: devolve o trecho mais relevante com a fonte.</summary>
public sealed class ExtractiveSupportAssistant : ISupportAssistant
{
    public Task<string> AnswerAsync(string question, IReadOnlyList<ChatTurn> history,
        IReadOnlyList<KnowledgeMatch> context, CancellationToken ct)
    {
        var answer = context.Count == 0
            ? "Não encontrei essa informação na base de conhecimento. Que tal abrir um ticket para um especialista analisar?"
            : $"{context[0].Content} [{context[0].Title}]";
        return Task.FromResult(answer);
    }
}
