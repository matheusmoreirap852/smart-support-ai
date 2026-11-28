using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SmartSupport.Application.Abstractions;
using SmartSupport.Application.Tickets;
using SmartSupport.Domain.Tickets;

namespace SmartSupport.UnitTests.Application;

public class TicketHandlersTests
{
    private readonly ITicketRepository _repository = Substitute.For<ITicketRepository>();
    private readonly ICacheStore _cache = Substitute.For<ICacheStore>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly CancellationToken _ct = CancellationToken.None;

    private DomainEventPublisher Publisher => new(_bus);

    [Fact]
    public async Task Create_WithValidCommand_ShouldPersist_AndPublishTicketCreated()
    {
        var handler = new CreateTicketHandler(_repository, Publisher);

        var result = await handler.HandleAsync(new CreateTicketCommand("Fatura duplicada", "Fui cobrado duas vezes", "a@b.com"), _ct);

        result.IsSuccess.Should().BeTrue();
        await _repository.Received(1).AddAsync(Arg.Any<Ticket>(), _ct);
        await _repository.Received(1).SaveChangesAsync(_ct);
        await _bus.Received(1).PublishAsync(Topics.TicketCreated, result.Value!.Id.ToString(),
            Arg.Is<TicketCreatedIntegrationEvent>(e => e.TicketId == result.Value.Id), _ct);
    }

    [Fact]
    public async Task Create_WithInvalidEmail_ShouldReturnValidationError_WithoutSideEffects()
    {
        var handler = new CreateTicketHandler(_repository, Publisher);

        var result = await handler.HandleAsync(new CreateTicketCommand("t", "d", "invalido"), _ct);

        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("validation");
        await _repository.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
        await _bus.DidNotReceiveWithAnyArgs().PublishAsync<object>(default!, default!, default!, default);
    }

    [Fact]
    public async Task Get_OnCacheHit_ShouldNotQueryDatabase()
    {
        var cached = TicketDto.From(Ticket.Open("t", "d", "a@b.com"));
        _cache.GetAsync<TicketDto>(GetTicketHandler.CacheKey(cached.Id), _ct).Returns(cached);

        var result = await new GetTicketHandler(_repository, _cache).HandleAsync(cached.Id, _ct);

        result.Value.Should().Be(cached);
        await _repository.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    [Fact]
    public async Task Get_OnCacheMiss_ShouldLoadFromDatabase_AndPopulateCache()
    {
        var ticket = Ticket.Open("t", "d", "a@b.com");
        _repository.GetByIdAsync(ticket.Id, _ct).Returns(ticket);

        var result = await new GetTicketHandler(_repository, _cache).HandleAsync(ticket.Id, _ct);

        result.IsSuccess.Should().BeTrue();
        await _cache.Received(1).SetAsync(GetTicketHandler.CacheKey(ticket.Id), Arg.Any<TicketDto>(), GetTicketHandler.Ttl, _ct);
    }

    [Fact]
    public async Task Get_WhenMissing_ShouldReturnNotFound()
    {
        var result = await new GetTicketHandler(_repository, _cache).HandleAsync(Guid.NewGuid(), _ct);

        result.Error.Code.Should().Be("not_found");
    }

    [Fact]
    public async Task Triage_ShouldApplyAiResult_InvalidateCache_AndPublishEvent()
    {
        var ticket = Ticket.Open("Sistema fora do ar", "Ninguém consegue acessar", "a@b.com");
        ticket.ClearDomainEvents();
        _repository.GetByIdAsync(ticket.Id, _ct).Returns(ticket);

        var triage = Substitute.For<ITicketTriageService>();
        triage.TriageAsync(ticket.Title, ticket.Description, _ct)
            .Returns(new TriageResult(TicketCategory.Technical, TicketPriority.Critical, 0.92, "Estamos verificando."));

        var handler = new TriageTicketHandler(_repository, triage, _cache, Publisher, NullLogger<TriageTicketHandler>.Instance);

        var result = await handler.HandleAsync(ticket.Id, _ct);

        result.Value!.Priority.Should().Be("Critical");
        result.Value.RequiresHumanReview.Should().BeTrue();
        await _cache.Received(1).RemoveAsync(GetTicketHandler.CacheKey(ticket.Id), _ct);
        await _bus.Received(1).PublishAsync(Topics.TicketTriaged, ticket.Id.ToString(),
            Arg.Is<TicketTriagedIntegrationEvent>(e => e.RequiresHumanReview), _ct);
    }

    [Fact]
    public async Task Triage_WhenAlreadyTriaged_ShouldBeIdempotent()
    {
        var ticket = Ticket.Open("t", "d", "a@b.com");
        ticket.Triage(TicketCategory.Billing, TicketPriority.Low, 0.9);
        _repository.GetByIdAsync(ticket.Id, _ct).Returns(ticket);
        var triage = Substitute.For<ITicketTriageService>();

        var handler = new TriageTicketHandler(_repository, triage, _cache, Publisher, NullLogger<TriageTicketHandler>.Instance);
        var result = await handler.HandleAsync(ticket.Id, _ct);

        result.IsSuccess.Should().BeTrue();
        await triage.DidNotReceiveWithAnyArgs().TriageAsync(default!, default!, default);
        await _repository.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Resolve_ShouldPublishTicketResolved()
    {
        var ticket = Ticket.Open("t", "d", "a@b.com");
        ticket.ClearDomainEvents();
        _repository.GetByIdAsync(ticket.Id, _ct).Returns(ticket);

        var result = await new ResolveTicketHandler(_repository, _cache, Publisher)
            .HandleAsync(new ResolveTicketCommand(ticket.Id, "Resolvido"), _ct);

        result.Value!.Status.Should().Be("Resolved");
        await _bus.Received(1).PublishAsync(Topics.TicketResolved, ticket.Id.ToString(),
            Arg.Any<TicketResolvedIntegrationEvent>(), _ct);
    }
}
