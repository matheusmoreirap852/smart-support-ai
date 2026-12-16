using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using SmartSupport.AI;
using SmartSupport.Application;
using SmartSupport.Application.Abstractions;
using SmartSupport.Application.Tickets;
using SmartSupport.Infrastructure;
using SmartSupport.Infrastructure.Persistence;

// Servidor MCP (Model Context Protocol): expõe os casos de uso como "tools" para agentes de IA
// (Claude Desktop, VS Code, Cursor...). O agente pode abrir tickets, consultá-los e pesquisar a base.
var builder = Host.CreateApplicationBuilder(args);

// No transporte stdio, stdout é o canal do protocolo: logs precisam ir para stderr.
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddAi(builder.Configuration);

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<SupportTools>();

var host = builder.Build();

await using (var scope = host.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SupportDbContext>();
    await DatabaseInitializer.InitializeAsync(db);
}

await host.RunAsync();

[McpServerToolType]
public sealed class SupportTools(IServiceScopeFactory scopes, IKnowledgeBase knowledgeBase)
{
    [McpServerTool(Name = "open_ticket"), Description("Abre um ticket de suporte e retorna o ticket criado.")]
    public async Task<object> OpenTicket(
        [Description("Título curto do problema")] string title,
        [Description("Descrição detalhada")] string description,
        [Description("E-mail do cliente")] string customerEmail,
        CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<CreateTicketHandler>()
            .HandleAsync(new CreateTicketCommand(title, description, customerEmail), ct);
        return result.IsSuccess ? result.Value! : new { error = result.Error.Message };
    }

    [McpServerTool(Name = "get_ticket"), Description("Consulta um ticket pelo ID, incluindo a triagem feita pela IA.")]
    public async Task<object> GetTicket([Description("ID do ticket (GUID)")] Guid id, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<GetTicketHandler>().HandleAsync(id, ct);
        return result.IsSuccess ? result.Value! : new { error = result.Error.Message };
    }

    [McpServerTool(Name = "triage_ticket"), Description("Executa a triagem por IA de um ticket aberto.")]
    public async Task<object> TriageTicket([Description("ID do ticket (GUID)")] Guid id, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<TriageTicketHandler>().HandleAsync(id, ct);
        return result.IsSuccess ? result.Value! : new { error = result.Error.Message };
    }

    [McpServerTool(Name = "search_knowledge_base"), Description("Busca semântica na base de conhecimento de suporte.")]
    public async Task<IReadOnlyList<KnowledgeMatch>> SearchKnowledgeBase(
        [Description("Pergunta ou termos de busca")] string query,
        [Description("Quantidade de resultados (1 a 5)")] int top,
        CancellationToken ct) =>
        await knowledgeBase.SearchAsync(query, Math.Clamp(top, 1, 5), ct);
}
