namespace TicketSystem.Shared.Models;

/// <summary>
/// Yêu cầu đặt vé của người dùng.
/// </summary>
public class Booking
{
    public Guid Id { get; set; }
    public int EventId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public BookingStatus Status { get; set; } = BookingStatus.Pending;
    public string? StatusReason { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }

    public Event? Event { get; set; }
}
