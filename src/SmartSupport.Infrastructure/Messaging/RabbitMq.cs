using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SmartSupport.Application.Abstractions;

namespace SmartSupport.Infrastructure.Messaging;

/// <summary>
/// RabbitMQ: broker de filas com roteamento flexível (topic exchange), ack por mensagem
/// e dead-letter. Mesma porta IEventBus: trocar de broker é só configuração.
/// </summary>
public sealed class RabbitMqEventBus(IOptions<MessagingOptions> options, ILogger<RabbitMqEventBus> logger)
    : IEventBus, IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    private async Task<IChannel> ChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true })
            return _channel;

        await _lock.WaitAsync(ct);
        try
        {
            if (_channel is { IsOpen: true })
                return _channel;

            var factory = new ConnectionFactory { Uri = new Uri(options.Value.RabbitMqUri) };
            _connection = await factory.CreateConnectionAsync(ct);
            _channel = await _connection.CreateChannelAsync(cancellationToken: ct);
            await _channel.ExchangeDeclareAsync(options.Value.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
            return _channel;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task PublishAsync<T>(string topic, string key, T message, CancellationToken ct) where T : class
    {
        var channel = await ChannelAsync(ct);
        var props = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = Guid.NewGuid().ToString(),
            CorrelationId = key
        };

        await channel.BasicPublishAsync(options.Value.Exchange, topic, mandatory: false, props,
            Encoding.UTF8.GetBytes(MessageSerializer.Serialize(message)), ct);

        logger.LogInformation("RabbitMQ {Exchange}/{Topic} <- {Key}", options.Value.Exchange, topic, key);
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }
}

public sealed class RabbitMqEventConsumer(IOptions<MessagingOptions> options, ILogger<RabbitMqEventConsumer> logger)
    : IEventConsumer
{
    public async Task ConsumeAsync(string topic, Func<string, CancellationToken, Task> handler, CancellationToken ct)
    {
        var o = options.Value;
        var factory = new ConnectionFactory { Uri = new Uri(o.RabbitMqUri) };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        var queue = $"{o.ConsumerGroup}.{topic}";
        var deadLetter = $"{queue}.dlq";

        await channel.ExchangeDeclareAsync(o.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await channel.QueueDeclareAsync(deadLetter, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = deadLetter
            }, cancellationToken: ct);
        await channel.QueueBindAsync(queue, o.Exchange, topic, cancellationToken: ct);
        await channel.BasicQosAsync(0, prefetchCount: 10, global: false, ct); // back-pressure

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                await handler(Encoding.UTF8.GetString(ea.Body.Span), ct);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Falha ao processar mensagem de {Topic}; enviando para DLQ", topic);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, ct);
            }
        };

        await channel.BasicConsumeAsync(queue, autoAck: false, consumer, ct);
        logger.LogInformation("RabbitMQ consumer inscrito em {Queue}", queue);

        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException)
        {
            // encerramento gracioso
        }
    }
}
