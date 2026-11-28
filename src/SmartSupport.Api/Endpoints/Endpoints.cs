using SmartSupport.Api.Auth;
using SmartSupport.Api.Observability;
using SmartSupport.Application.Tickets;
using Error = SmartSupport.Domain.Common.Error;
using SmartSupport.Domain.Common;
using SmartSupport.Domain.Tickets;

namespace SmartSupport.Api.Endpoints;

public static class TicketEndpoints
{
    public static void MapTicketEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tickets").WithTags("Tickets");

        group.MapPost("/", async (CreateTicketCommand command, CreateTicketHandler handler, SupportMetrics metrics, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(command, ct);
                if (result.IsSuccess) metrics.TicketCreated();
                return result.IsSuccess
                    ? Results.Created($"/api/v1/tickets/{result.Value!.Id}", result.Value)
                    : result.Error.ToProblem();
            })
            .RequireAuthorization(Policies.TicketsWrite)
            .WithSummary("Abre um ticket. A triagem por IA ocorre de forma assíncrona (evento).");

        group.MapGet("/{id:guid}", async (Guid id, GetTicketHandler handler, CancellationToken ct) =>
                (await handler.HandleAsync(id, ct)).ToHttp())
            .RequireAuthorization(Policies.TicketsRead)
            .WithSummary("Consulta um ticket (cache-aside no Redis).");

        group.MapGet("/", async (TicketStatus? status, int? page, int? pageSize, ListTicketsHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(status, page ?? 1, pageSize ?? 20, ct)))
            .RequireAuthorization(Policies.TicketsRead)
            .WithSummary("Lista tickets com paginação e filtro por status.");

        group.MapPost("/{id:guid}/triage", async (Guid id, TriageTicketHandler handler, CancellationToken ct) =>
                (await handler.HandleAsync(id, ct)).ToHttp())
            .RequireAuthorization(Policies.TicketsWrite)
            .WithSummary("Força a triagem por IA de forma síncrona (útil para reprocessar).");

        group.MapPost("/{id:guid}/resolve", async (Guid id, ResolveRequest body, ResolveTicketHandler handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ResolveTicketCommand(id, body.Resolution), ct)).ToHttp())
            .RequireAuthorization(Policies.TicketsWrite)
            .WithSummary("Resolve um ticket.");
    }

    public sealed record ResolveRequest(string Resolution);
}

public static class AssistantEndpoints
{
    public static void MapAssistantEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/assistant/ask", async (AskAssistantCommand command, AskAssistantHandler handler, SupportMetrics metrics, CancellationToken ct) =>
            {
                metrics.AssistantQuestion();
                return (await handler.HandleAsync(command, ct)).ToHttp();
            })
            .WithTags("Assistant")
            .RequireAuthorization(Policies.TicketsRead)
            .WithSummary("Pergunta ao assistente (RAG + memória multi-turn). Reutilize o conversationId para continuar a conversa.");
    }
}

internal static class ResultHttpExtensions
{
    public static IResult ToHttp<T>(this SmartSupport.Domain.Common.Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error.ToProblem();

    public static IResult ToProblem(this Error error) => error.Code switch
    {
        "not_found" => Results.Problem(error.Message, statusCode: StatusCodes.Status404NotFound),
        "validation" => Results.Problem(error.Message, statusCode: StatusCodes.Status400BadRequest),
        _ => Results.Problem(error.Message, statusCode: StatusCodes.Status500InternalServerError)
    };
}
