using HotChocolate.Authorization;
using SmartSupport.Api.Auth;
using SmartSupport.Application.Tickets;
using SmartSupport.Domain.Tickets;

namespace SmartSupport.Api.GraphQL;

/// <summary>
/// GraphQL (Hot Chocolate) sobre os mesmos casos de uso do REST: o cliente escolhe
/// exatamente os campos de que precisa (ex.: um dashboard que só quer status e prioridade).
/// </summary>
public sealed class Query
{
    [Authorize(Policy = Policies.TicketsRead)]
    public async Task<TicketDto?> GetTicket(Guid id, [Service] GetTicketHandler handler, CancellationToken ct)
    {
        var result = await handler.HandleAsync(id, ct);
        return result.IsSuccess ? result.Value : null;
    }

    [Authorize(Policy = Policies.TicketsRead)]
    public Task<IReadOnlyList<TicketDto>> GetTickets(TicketStatus? status, int page, int pageSize,
        [Service] ListTicketsHandler handler, CancellationToken ct) =>
        handler.HandleAsync(status, page == 0 ? 1 : page, pageSize == 0 ? 20 : pageSize, ct);
}

public sealed class Mutation
{
    [Authorize(Policy = Policies.TicketsWrite)]
    public async Task<TicketDto> OpenTicket(string title, string description, string customerEmail,
        [Service] CreateTicketHandler handler, CancellationToken ct)
    {
        var result = await handler.HandleAsync(new CreateTicketCommand(title, description, customerEmail), ct);
        return result.IsSuccess
            ? result.Value!
            : throw new GraphQLException(ErrorBuilder.New().SetMessage(result.Error.Message).SetCode(result.Error.Code).Build());
    }

    [Authorize(Policy = Policies.TicketsRead)]
    public async Task<AssistantAnswer> AskAssistant(string question, string? conversationId,
        [Service] AskAssistantHandler handler, CancellationToken ct)
    {
        var result = await handler.HandleAsync(new AskAssistantCommand(conversationId ?? string.Empty, question), ct);
        return result.IsSuccess
            ? result.Value!
            : throw new GraphQLException(result.Error.Message);
    }
}
