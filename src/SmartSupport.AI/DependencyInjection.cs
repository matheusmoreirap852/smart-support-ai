using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using SmartSupport.AI.Assistant;
using SmartSupport.AI.Jobs;
using SmartSupport.Application.Jobs;
using SmartSupport.AI.Rag;
using SmartSupport.AI.Triage;
using SmartSupport.Application.Abstractions;

namespace SmartSupport.AI;

public static class DependencyInjection
{
    /// <summary>
    /// Registra o Semantic Kernel com o provedor configurado (OpenAI ou Azure OpenAI).
    /// Trocar de provedor (ou usar Anthropic/Hugging Face via conector compatível) não afeta os casos de uso.
    /// </summary>
    public static IServiceCollection AddAi(this IServiceCollection services, IConfiguration config)
    {
        var options = config.GetSection(AiOptions.Section).Get<AiOptions>() ?? new AiOptions();
        services.AddSingleton(options);
        services.AddSingleton<HeuristicTriageService>();
        services.AddSingleton<KeywordResumeAnalyzer>();

        if (options.IsOnline)
        {
            var kernel = services.AddKernel();
#pragma warning disable SKEXP0010 // geradores de embedding ainda marcados como experimentais no SK
            if (options.Provider.Equals("AzureOpenAI", StringComparison.OrdinalIgnoreCase))
            {
                kernel.AddAzureOpenAIChatCompletion(options.ChatModel, options.Endpoint!, options.ApiKey!);
                kernel.AddAzureOpenAIEmbeddingGenerator(options.EmbeddingModel, options.Endpoint!, options.ApiKey!);
            }
            else
            {
                kernel.AddOpenAIChatCompletion(options.ChatModel, options.ApiKey!);
                kernel.AddOpenAIEmbeddingGenerator(options.EmbeddingModel, options.ApiKey!);
            }
#pragma warning restore SKEXP0010

            services.AddSingleton<IEmbeddingService>(sp =>
                new ProviderEmbeddingService(sp.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>()));
            services.AddSingleton<ITicketTriageService, LlmTicketTriageService>();
            services.AddSingleton<ISupportAssistant, SemanticKernelSupportAssistant>();
            services.AddSingleton<IResumeAnalyzer, LlmResumeAnalyzer>();
        }
        else
        {
            services.AddSingleton<IEmbeddingService, HashingEmbeddingService>();
            services.AddSingleton<ITicketTriageService>(sp => sp.GetRequiredService<HeuristicTriageService>());
            services.AddSingleton<ISupportAssistant, ExtractiveSupportAssistant>();
            services.AddSingleton<IResumeAnalyzer>(sp => sp.GetRequiredService<KeywordResumeAnalyzer>());
        }

        services.AddSingleton<IKnowledgeBase, VectorKnowledgeBase>();
        services.AddHostedService<KnowledgeIndexer>();
        return services;
    }
}

/// <summary>Indexa a base de conhecimento na inicialização.</summary>
internal sealed class KnowledgeIndexer(IKnowledgeBase knowledgeBase) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        foreach (var doc in KnowledgeSeed.Documents)
            await knowledgeBase.IndexAsync(doc, ct);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
