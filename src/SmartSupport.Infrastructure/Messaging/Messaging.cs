using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartSupport.Application.Abstractions;

namespace SmartSupport.Infrastructure.Messaging;

public sealed class MessagingOptions
{
    public const string Section = "Messaging";

    /// <summary>Kafka | RabbitMq | InMemory</summary>
    public string Provider { get; set; } = "InMemory";
    public string KafkaBootstrapServers { get; set; } = "localhost:9092";
    public string RabbitMqUri { get; set; } = "amqp://guest:guest@localhost:5672";
    public string Exchange { get; set; } = "smartsupport.events";
    public string ConsumerGroup { get; set; } = "smartsupport-worker";
}

/// <summary>Porta de entrada assíncrona: o Worker assina tópicos sem saber qual broker está por trás.</summary>
public interface IEventConsumer
{
    Task ConsumeAsync(string topic, Func<string, CancellationToken, Task> handler, CancellationToken ct);
}

internal static class MessageSerializer
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static readonly ActivitySource Activity = new("SmartSupport.Messaging");

    public static string Serialize<T>(T message) => JsonSerializer.Serialize(message, Options);
}

/// <summary>Broker em memória para rodar localmente e em testes, sem infraestrutura.</summary>
public sealed class InMemoryEventBus(ILogger<InMemoryEventBus> logger) : IEventBus, IEventConsumer
{
    private readonly ConcurrentDictionary<string, System.Threading.Channels.Channel<string>> _topics = new();

    private System.Threading.Channels.Channel<string> Topic(string name) =>
        _topics.GetOrAdd(name, _ => System.Threading.Channels.Channel.CreateUnbounded<string>());

    public async Task PublishAsync<T>(string topic, string key, T message, CancellationToken ct) where T : class
    {
        await Topic(topic).Writer.WriteAsync(MessageSerializer.Serialize(message), ct);
        logger.LogInformation("[in-memory] {Topic} <- {Key}", topic, key);
    }

    public async Task ConsumeAsync(string topic, Func<string, CancellationToken, Task> handler, CancellationToken ct)
    {
        await foreach (var payload in Topic(topic).Reader.ReadAllAsync(ct))
            await handler(payload, ct);
    }
}
