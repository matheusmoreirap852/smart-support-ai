using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartSupport.Application.Tickets;

namespace SmartSupport.Infrastructure.Messaging;

/// <summary>
/// Event-Driven: consome "ticket criado" e dispara a triagem por IA fora do caminho da requisição HTTP.
/// A chamada ao LLM (lenta e sujeita a falhas) não aumenta a latência da API e pode ser reprocessada.
/// </summary>
public sealed class TicketTriageConsumer(
    IEventConsumer consumer,
    IServiceScopeFactory scopes,
    ILogger<TicketTriageConsumer> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        consumer.ConsumeAsync(Topics.TicketCreated, HandleAsync, stoppingToken);

    private async Task HandleAsync(string payload, CancellationToken ct)
    {
        var message = JsonSerializer.Deserialize<TicketCreatedIntegrationEvent>(payload, MessageSerializer.Options);
        if (message is null)
        {
            logger.LogWarning("Mensagem inválida descartada: {Payload}", payload);
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<TriageTicketHandler>();

        var result = await handler.HandleAsync(message.TicketId, ct);
        if (!result.IsSuccess)
            logger.LogWarning("Triagem do ticket {TicketId} falhou: {Error}", message.TicketId, result.Error.Message);
    }
}

public static class TriageConsumerRegistration
{
    public static IServiceCollection AddTicketTriageConsumer(this IServiceCollection services) =>
        services.AddHostedService<TicketTriageConsumer>();
}
