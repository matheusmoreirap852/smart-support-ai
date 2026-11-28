using FluentAssertions;
using NSubstitute;
using SmartSupport.AI.Assistant;
using SmartSupport.AI.Rag;
using SmartSupport.AI.Triage;
using SmartSupport.Application.Abstractions;
using SmartSupport.Application.Tickets;
using SmartSupport.Domain.Tickets;

namespace SmartSupport.UnitTests.AI;

public class AiTests
{
    private readonly CancellationToken _ct = CancellationToken.None;

    private async Task<VectorKnowledgeBase> SeededKnowledgeBase()
    {
        var kb = new VectorKnowledgeBase(new HashingEmbeddingService());
        foreach (var doc in KnowledgeSeed.Documents)
            await kb.IndexAsync(doc, _ct);
        return kb;
    }

    [Fact]
    public async Task KnowledgeBase_ShouldRetrieveMostRelevantArticle()
    {
        var kb = await SeededKnowledgeBase();

        var matches = await kb.SearchAsync("Como faço para redefinir minha senha? O link expira?", 3, _ct);

        matches.Should().NotBeEmpty();
        matches[0].Id.Should().Be("kb-password");
        matches.Should().BeInDescendingOrder(m => m.Score);
    }

    [Fact]
    public async Task KnowledgeBase_ShouldMatchWordVariations()
    {
        var kb = await SeededKnowledgeBase();

        var matches = await kb.SearchAsync("Cobrança duplicada: fui cobrado duas vezes na fatura", 1, _ct);

        matches[0].Id.Should().Be("kb-refund");
    }

    [Fact]
    public async Task KnowledgeBase_Reindex_ShouldReplaceDocumentChunks()
    {
        var kb = new VectorKnowledgeBase(new HashingEmbeddingService());
        await kb.IndexAsync(new KnowledgeDocument("doc", "Teste", "conteúdo antigo sobre faturas"), _ct);
        await kb.IndexAsync(new KnowledgeDocument("doc", "Teste", "conteúdo novo sobre kubernetes"), _ct);

        var matches = await kb.SearchAsync("kubernetes", 5, _ct);

        matches.Should().ContainSingle().Which.Content.Should().Contain("novo");
    }

    [Fact]
    public void Chunking_ShouldSplitLongTextWithOverlap()
    {
        var text = string.Concat(Enumerable.Repeat("abcdefghij", 150)); // 1500 caracteres

        var chunks = VectorKnowledgeBase.Split(text).ToList();

        chunks.Should().HaveCountGreaterThan(2);
        chunks.Should().OnlyContain(c => c.Length <= VectorKnowledgeBase.ChunkSize);
    }

    [Fact]
    public void Cosine_OfIdenticalVectors_ShouldBeOne()
    {
        float[] v = [1, 2, 3];

        VectorMath.Cosine(v, v).Should().BeApproximately(1, 1e-6);
    }

    [Theory]
    [InlineData("Cobrança duplicada", "Fui cobrado duas vezes na fatura do cartão", TicketCategory.Billing, TicketPriority.High)]
    [InlineData("Sistema fora do ar", "Erro 500 em produção, todos os usuários afetados", TicketCategory.Technical, TicketPriority.Critical)]
    [InlineData("Esqueci a senha", "Não consigo fazer login na minha conta", TicketCategory.Account, TicketPriority.High)]
    [InlineData("Sugestão", "Seria bom ter modo escuro, uma sugestão de melhoria", TicketCategory.FeatureRequest, TicketPriority.Low)]
    public async Task HeuristicTriage_ShouldClassifyCommonCases(string title, string description, TicketCategory category, TicketPriority priority)
    {
        var triage = new HeuristicTriageService(await SeededKnowledgeBase());

        var result = await triage.TriageAsync(title, description, _ct);

        result.Category.Should().Be(category);
        result.Priority.Should().Be(priority);
        result.Confidence.Should().BeInRange(0, 1);
        result.SuggestedResponse.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task AskAssistant_ShouldAnswerWithSources_AndPersistBothTurns()
    {
        var conversations = Substitute.For<IConversationStore>();
        conversations.GetHistoryAsync(Arg.Any<string>(), _ct).Returns([]);
        var handler = new AskAssistantHandler(await SeededKnowledgeBase(), new ExtractiveSupportAssistant(), conversations);

        var result = await handler.HandleAsync(new AskAssistantCommand("conv-1", "Qual o limite de requisições da API?"), _ct);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ConversationId.Should().Be("conv-1");
        result.Value.Sources.Should().Contain("Limites da API");
        await conversations.Received(2).AppendAsync("conv-1", Arg.Any<ChatTurn>(), _ct);
    }

    [Fact]
    public async Task AskAssistant_WithEmptyQuestion_ShouldFailValidation()
    {
        var handler = new AskAssistantHandler(Substitute.For<IKnowledgeBase>(), Substitute.For<ISupportAssistant>(),
            Substitute.For<IConversationStore>());

        var result = await handler.HandleAsync(new AskAssistantCommand("", " "), _ct);

        result.Error.Code.Should().Be("validation");
    }
}
