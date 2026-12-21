using System.Text;
using RabbitMQ.Client;
using TicketSystem.Shared.Options;

namespace TicketSystem.Shared.Messaging;

/// <summary>
/// Khai báo topology RabbitMQ dùng chung (Exchange, Queue, Retry Queue và Dead-Letter Queue).
/// </summary>
public static class RabbitMqTopology
{
    public const string DlqRoutingKey = "booking.dlq";
    public const string RetryCountHeader = "x-retry-count";
    public const string ErrorMessageHeader = "x-error-message";

    public static ConnectionFactory CreateConnectionFactory(RabbitMqOptions options) => new()
    {
        HostName = options.Host,
        Port = options.Port,
        UserName = options.UserName,
        Password = options.Password,
        VirtualHost = options.VirtualHost,
        AutomaticRecoveryEnabled = true,
        TopologyRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
        RequestedHeartbeat = TimeSpan.FromSeconds(30)
    };

    public static async Task DeclareBookingTopologyAsync(
        IChannel channel,
        RabbitMqOptions options,
        CancellationToken cancellationToken = default)
    {
        await channel.ExchangeDeclareAsync(
            exchange: options.ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: options.DeadLetterExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            queue: options.DeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: options.DeadLetterQueueName,
            exchange: options.DeadLetterExchangeName,
            routingKey: DlqRoutingKey,
            cancellationToken: cancellationToken);

        var mainQueueArgs = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = options.DeadLetterExchangeName,
            ["x-dead-letter-routing-key"] = DlqRoutingKey
        };

        await channel.QueueDeclareAsync(
            queue: options.QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: mainQueueArgs,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: options.QueueName,
            exchange: options.ExchangeName,
            routingKey: options.RoutingKey,
            cancellationToken: cancellationToken);

        var retryQueueArgs = new Dictionary<string, object?>
        {
            ["x-message-ttl"] = options.RetryDelayMilliseconds,
            ["x-dead-letter-exchange"] = options.ExchangeName,
            ["x-dead-letter-routing-key"] = options.RoutingKey
        };

        await channel.QueueDeclareAsync(
            queue: options.RetryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: retryQueueArgs,
            cancellationToken: cancellationToken);
    }

    public static int GetRetryCount(IReadOnlyBasicProperties? properties)
    {
        if (properties?.Headers is null ||
            !properties.Headers.TryGetValue(RetryCountHeader, out var rawValue) ||
            rawValue is null)
        {
            return 0;
        }

        return rawValue switch
        {
            int intVal => intVal,
            long longVal => (int)longVal,
            byte[] bytes when int.TryParse(Encoding.UTF8.GetString(bytes), out var parsed) => parsed,
            _ => 0
        };
    }

    public static BasicProperties CreateRetryProperties(
        IReadOnlyBasicProperties? source,
        int nextRetryCount)
    {
        var headers = source?.Headers is not null
            ? new Dictionary<string, object?>(source.Headers)
            : new Dictionary<string, object?>();

        headers[RetryCountHeader] = nextRetryCount;

        return new BasicProperties
        {
            Persistent = true,
            ContentType = source?.ContentType ?? "application/json",
            MessageId = source?.MessageId,
            CorrelationId = source?.CorrelationId,
            Headers = headers
        };
    }

    public static BasicProperties CreateDlqProperties(
        IReadOnlyBasicProperties? source,
        int retryCount,
        string errorMessage)
    {
        var headers = source?.Headers is not null
            ? new Dictionary<string, object?>(source.Headers)
            : new Dictionary<string, object?>();

        headers[RetryCountHeader] = retryCount;
        headers[ErrorMessageHeader] = errorMessage;

        return new BasicProperties
        {
            Persistent = true,
            ContentType = source?.ContentType ?? "application/json",
            MessageId = source?.MessageId,
            CorrelationId = source?.CorrelationId,
            Headers = headers
        };
    }
}
