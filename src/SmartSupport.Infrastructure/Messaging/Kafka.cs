using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartSupport.Application.Abstractions;

namespace SmartSupport.Infrastructure.Messaging;

/// <summary>
/// Kafka: log distribuído e particionado. Escolhido como padrão porque permite replay,
/// alto throughput e ordenação por chave (TicketId = chave da partição).
/// </summary>
public sealed class KafkaEventBus : IEventBus, IDisposable
{
    private readonly IProducer<string, string> _producer;
    private readonly ILogger<KafkaEventBus> _logger;

    public KafkaEventBus(IOptions<MessagingOptions> options, ILogger<KafkaEventBus> logger)
    {
        _logger = logger;
        _producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = options.Value.KafkaBootstrapServers,
            Acks = Acks.All,              // durabilidade: aguarda todas as réplicas
            EnableIdempotence = true,     // evita duplicidade no produtor
            LingerMs = 5
        }).Build();
    }

    public async Task PublishAsync<T>(string topic, string key, T message, CancellationToken ct) where T : class
    {
        using var activity = MessageSerializer.Activity.StartActivity($"{topic} publish", ActivityKind.Producer);
        var headers = new Headers();
        if (Activity.Current is { } current)
            headers.Add("traceparent", Encoding.UTF8.GetBytes(current.Id!)); // propagação W3C para o trace distribuído

        var result = await _producer.ProduceAsync(topic, new Message<string, string>
        {
            Key = key,
            Value = MessageSerializer.Serialize(message),
            Headers = headers
        }, ct);

        _logger.LogInformation("Kafka {Topic} [{Partition}] @{Offset} <- {Key}",
            topic, result.Partition.Value, result.Offset.Value, key);
    }

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
    }
}

public sealed class KafkaEventConsumer(IOptions<MessagingOptions> options, ILogger<KafkaEventConsumer> logger) : IEventConsumer
{
    public Task ConsumeAsync(string topic, Func<string, CancellationToken, Task> handler, CancellationToken ct) =>
        Task.Run(async () =>
        {
            using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
            {
                BootstrapServers = options.Value.KafkaBootstrapServers,
                GroupId = options.Value.ConsumerGroup,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false // commit manual após processar = at-least-once
            }).Build();

            consumer.Subscribe(topic);
            logger.LogInformation("Kafka consumer inscrito em {Topic}", topic);

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var record = consumer.Consume(ct);
                    using var activity = MessageSerializer.Activity.StartActivity($"{topic} process", ActivityKind.Consumer);
                    await handler(record.Message.Value, ct);
                    consumer.Commit(record);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ConsumeException ex)
                {
                    logger.LogError(ex, "Erro consumindo {Topic}", topic);
                }
            }

            consumer.Close();
        }, ct);
}
