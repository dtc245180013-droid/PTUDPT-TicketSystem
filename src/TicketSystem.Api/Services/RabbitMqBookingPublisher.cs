using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using TicketSystem.Shared.Contracts;
using TicketSystem.Shared.Messaging;
using TicketSystem.Shared.Options;

namespace TicketSystem.Api.Services;

/// <summary>
/// Publisher gửi yêu cầu đặt vé tới RabbitMQ kèm cơ chế tự động phục hồi kết nối và topology.
/// </summary>
public sealed class RabbitMqBookingPublisher : IBookingPublisher, IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqBookingPublisher> _logger;
    private readonly ConnectionFactory _connectionFactory;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);

    private IConnection? _connection;
    private IChannel? _channel;
    private bool _disposed;

    public RabbitMqBookingPublisher(
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqBookingPublisher> logger)
    {
        _options = options.Value;
        _logger = logger;

        _connectionFactory = RabbitMqTopology.CreateConnectionFactory(_options);
    }

    public async Task PublishBookingRequestedAsync(
        BookingRequestedMessage message,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var payload = JsonSerializer.Serialize(message, JsonOptions);
        var body = Encoding.UTF8.GetBytes(payload);

        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = message.BookingId.ToString(),
            CorrelationId = message.CorrelationId,
            Timestamp = new AmqpTimestamp(message.RequestedAt.ToUnixTimeSeconds())
        };

        await _connectionLock.WaitAsync(cancellationToken);
        try
        {
            var channel = await EnsureChannelAsync(cancellationToken);

            await channel.BasicPublishAsync(
                exchange: _options.ExchangeName,
                routingKey: _options.RoutingKey,
                mandatory: false,
                basicProperties: properties,
                body: body,
                cancellationToken: cancellationToken);

            _logger.LogInformation(
                "Published BookingRequestedMessage BookingId={BookingId} EventId={EventId} Quantity={Quantity} CorrelationId={CorrelationId}",
                message.BookingId,
                message.EventId,
                message.Quantity,
                message.CorrelationId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "RabbitMQ publish failed for BookingId={BookingId}. Resetting channel for next recovery attempt.",
                message.BookingId);
            await ResetChannelAsync();
            throw;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    private async Task<IChannel> EnsureChannelAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true } && _channel is { IsOpen: true })
        {
            return _channel;
        }

        await ResetChannelAsync();

        if (_connection is not { IsOpen: true })
        {
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            _logger.LogInformation(
                "Connecting to RabbitMQ at {Host}:{Port} (VirtualHost={VirtualHost})",
                _options.Host,
                _options.Port,
                _options.VirtualHost);

            _connection = await _connectionFactory.CreateConnectionAsync(cancellationToken);
            _connection.ConnectionShutdownAsync += (_, args) =>
            {
                _logger.LogWarning(
                    "RabbitMQ connection shutdown: ReplyCode={ReplyCode}, ReplyText={ReplyText}",
                    args.ReplyCode,
                    args.ReplyText);
                return Task.CompletedTask;
            };
            _connection.RecoverySucceededAsync += (_, _) =>
            {
                _logger.LogInformation("RabbitMQ connection recovery succeeded.");
                return Task.CompletedTask;
            };
        }

        _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await RabbitMqTopology.DeclareBookingTopologyAsync(_channel, _options, cancellationToken);

        return _channel;
    }

    private async Task ResetChannelAsync()
    {
        if (_channel is not null)
        {
            try
            {
                await _channel.DisposeAsync();
            }
            catch
            {
                // Ignore disposal errors when resetting a broken channel.
            }

            _channel = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await ResetChannelAsync();

        if (_connection is not null)
        {
            try
            {
                await _connection.DisposeAsync();
            }
            catch
            {
                // Ignore disposal errors on shutdown.
            }

            _connection = null;
        }

        _connectionLock.Dispose();
    }
}
