using TicketSystem.Shared.Models;

namespace TicketSystem.Shared.Contracts;

/// <summary>
/// DTO trả về thông tin sự kiện.
/// </summary>
public record EventResponse(
    int Id,
    string Name,
    string Venue,
    DateTimeOffset StartTime,
    int TotalTickets,
    int AvailableTickets);

/// <summary>
/// DTO đầu vào khi tạo yêu cầu đặt vé.
/// </summary>
public record CreateBookingRequest(
    int EventId,
    string UserId,
    int Quantity);

/// <summary>
/// DTO trả về thông tin yêu cầu đặt vé và trạng thái xử lý.
/// </summary>
public record BookingResponse(
    Guid Id,
    int EventId,
    string? EventName,
    string UserId,
    int Quantity,
    string Status,
    string? StatusReason,
    string CorrelationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ProcessedAt)
{
    public static BookingResponse FromEntity(Booking booking) => new(
        booking.Id,
        booking.EventId,
        booking.Event?.Name,
        booking.UserId,
        booking.Quantity,
        booking.Status.ToString(),
        booking.StatusReason,
        booking.CorrelationId,
        booking.CreatedAt,
        booking.ProcessedAt);
}

/// <summary>
/// Message gửi qua RabbitMQ để Worker kiểm tra và xác nhận đặt vé.
/// </summary>
public record BookingRequestedMessage(
    Guid BookingId,
    int EventId,
    string UserId,
    int Quantity,
    string CorrelationId,
    DateTimeOffset RequestedAt);
