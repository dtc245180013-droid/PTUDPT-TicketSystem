using Microsoft.EntityFrameworkCore;
using TicketSystem.Data;
using TicketSystem.Shared.Contracts;
using TicketSystem.Shared.Models;

namespace TicketSystem.Worker.Services;

/// <summary>
/// Xử lý xác nhận hoặc từ chối yêu cầu đặt vé và cập nhật tồn kho an toàn trong transaction.
/// </summary>
public sealed class BookingProcessor
{
    private readonly TicketDbContext _db;
    private readonly ILogger<BookingProcessor> _logger;

    public BookingProcessor(TicketDbContext db, ILogger<BookingProcessor> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task ProcessAsync(BookingRequestedMessage message, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var booking = await _db.Bookings
            .FirstOrDefaultAsync(b => b.Id == message.BookingId, cancellationToken);

        if (booking is null)
        {
            _logger.LogWarning(
                "BookingId={BookingId} not found in database. Skipping message.",
                message.BookingId);
            return;
        }

        if (booking.Status != BookingStatus.Pending)
        {
            _logger.LogInformation(
                "BookingId={BookingId} already processed with Status={Status}. Skipping duplicate delivery.",
                booking.Id,
                booking.Status);
            return;
        }

        var updatedRows = await _db.Events
            .Where(e => e.Id == booking.EventId && e.AvailableTickets >= booking.Quantity)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    e => e.AvailableTickets,
                    e => e.AvailableTickets - booking.Quantity),
                cancellationToken);

        var now = DateTimeOffset.UtcNow;

        if (updatedRows > 0)
        {
            booking.Status = BookingStatus.Confirmed;
            booking.StatusReason = "Đặt vé thành công.";
            booking.ProcessedAt = now;

            _logger.LogInformation(
                "Confirmed BookingId={BookingId} EventId={EventId} Quantity={Quantity} CorrelationId={CorrelationId}",
                booking.Id,
                booking.EventId,
                booking.Quantity,
                booking.CorrelationId);
        }
        else
        {
            var targetEvent = await _db.Events
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == booking.EventId, cancellationToken);

            booking.Status = BookingStatus.Rejected;
            booking.StatusReason = targetEvent is null
                ? "Sự kiện không tồn tại."
                : $"Không đủ vé khả dụng (còn {targetEvent.AvailableTickets} vé, yêu cầu {booking.Quantity} vé).";
            booking.ProcessedAt = now;

            _logger.LogWarning(
                "Rejected BookingId={BookingId} EventId={EventId} Quantity={Quantity} Reason={Reason} CorrelationId={CorrelationId}",
                booking.Id,
                booking.EventId,
                booking.Quantity,
                booking.StatusReason,
                booking.CorrelationId);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
