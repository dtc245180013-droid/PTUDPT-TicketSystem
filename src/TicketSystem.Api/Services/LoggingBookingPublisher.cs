using TicketSystem.Shared.Contracts;

namespace TicketSystem.Api.Services;

/// <summary>
/// Cài đặt tạm thời cho Tuần 3 trước khi tích hợp RabbitMQ ở Tuần 4.
/// </summary>
public class LoggingBookingPublisher : IBookingPublisher
{
    private readonly ILogger<LoggingBookingPublisher> _logger;

    public LoggingBookingPublisher(ILogger<LoggingBookingPublisher> logger)
    {
        _logger = logger;
    }

    public Task PublishBookingRequestedAsync(BookingRequestedMessage message, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[StubPublisher] Queued BookingId={BookingId} EventId={EventId} UserId={UserId} Quantity={Quantity} CorrelationId={CorrelationId}",
            message.BookingId,
            message.EventId,
            message.UserId,
            message.Quantity,
            message.CorrelationId);

        return Task.CompletedTask;
    }
}
