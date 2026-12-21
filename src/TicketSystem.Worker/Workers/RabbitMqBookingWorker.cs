using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TicketSystem.Shared.Contracts;
using TicketSystem.Shared.Messaging;
using TicketSystem.Shared.Options;
using TicketSystem.Worker.Services;

namespace TicketSystem.Worker.Workers;

/// <summary>
/// Background Worker lắng nghe hàng đợi RabbitMQ và xử lý các yêu cầu đặt vé bất đồng bộ.
/// </summary>
public sealed class RabbitMqBookingWorker : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqBookingWorker> _logger;

    private IConnection? _connection;
    private IChannel? _channel;

    public RabbitMqBookingWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqBookingWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = RabbitMqTopology.CreateConnectionFactory(_options);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogInformation(
                    "Booking Worker connecting to RabbitMQ at {Host}:{Port}...",
                    _options.Host,
                    _options.Port);

                _connection = await factory.CreateConnectionAsync(stoppingToken);
                _channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await RabbitMqTopology.DeclareBookingTopologyAsync(_channel, _options, stoppingToken);

                await _channel.BasicQosAsync(
                    prefetchSize: 0,
                    prefetchCount: 1,
                    global: false,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(_channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    await HandleMessageAsync(ea, stoppingToken);
                };

                await _channel.BasicConsumeAsync(
                    queue: _options.QueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                _logger.LogInformation(
                    "Booking Worker is listening on queue '{QueueName}'.",
                    _options.QueueName);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Booking Worker failed to connect or consume from RabbitMQ. Retrying in 5 seconds...");

                await CleanupRabbitMqAsync();

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleMessageAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        if (_channel is null)
        {
            return;
        }

        BookingRequestedMessage? message;
        try
        {
            var json = Encoding.UTF8.GetString(ea.Body.Span);
            message = JsonSerializer.Deserialize<BookingRequestedMessage>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Invalid JSON payload received from queue. Discarding message.");
            await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            return;
        }

        if (message is null)
        {
            _logger.LogWarning("Empty message received from queue. Discarding.");
            await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        using var logScope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["BookingId"] = message.BookingId,
            ["CorrelationId"] = message.CorrelationId
        });

        try
        {
            var processor = scope.ServiceProvider.GetRequiredService<BookingProcessor>();
            await processor.ProcessAsync(message, stoppingToken);

            await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        }
        catch (Exception ex)
        {
            var retryCount = RabbitMqTopology.GetRetryCount(ea.BasicProperties);

            if (retryCount < _options.MaxRetryAttempts)
            {
                var nextRetry = retryCount + 1;
                _logger.LogWarning(
                    ex,
                    "Error processing BookingId={BookingId}. Scheduling retry {NextRetry}/{MaxRetry} via '{RetryQueue}'.",
                    message.BookingId,
                    nextRetry,
                    _options.MaxRetryAttempts,
                    _options.RetryQueueName);

                var retryProps = RabbitMqTopology.CreateRetryProperties(ea.BasicProperties, nextRetry);
                await _channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: _options.RetryQueueName,
                    mandatory: false,
                    basicProperties: retryProps,
                    body: ea.Body,
                    cancellationToken: stoppingToken);
            }
            else
            {
                _logger.LogError(
                    ex,
                    "BookingId={BookingId} exceeded max retries ({MaxRetry}). Moving message to DLQ '{DlqName}'.",
                    message.BookingId,
                    _options.MaxRetryAttempts,
                    _options.DeadLetterQueueName);

                var dlqProps = RabbitMqTopology.CreateDlqProperties(ea.BasicProperties, retryCount, ex.Message);
                await _channel.BasicPublishAsync(
                    exchange: _options.DeadLetterExchangeName,
                    routingKey: RabbitMqTopology.DlqRoutingKey,
                    mandatory: false,
                    basicProperties: dlqProps,
                    body: ea.Body,
                    cancellationToken: stoppingToken);
            }

            await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        }
    }

    private async Task CleanupRabbitMqAsync()
    {
        if (_channel is not null)
        {
            try
            {
                await _channel.DisposeAsync();
            }
            catch
            {
                // Ignore cleanup errors.
            }

            _channel = null;
        }

        if (_connection is not null)
        {
            try
            {
                await _connection.DisposeAsync();
            }
            catch
            {
                // Ignore cleanup errors.
            }

            _connection = null;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Stopping Booking Worker...");
        await base.StopAsync(cancellationToken);
        await CleanupRabbitMqAsync();
    }
}
