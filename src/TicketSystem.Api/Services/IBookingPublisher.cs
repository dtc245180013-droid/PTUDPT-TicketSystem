using TicketSystem.Shared.Contracts;

namespace TicketSystem.Api.Services;

/// <summary>
/// Trừu tượng hóa việc đẩy yêu cầu xác nhận vé sang hàng đợi bất đồng bộ.
/// </summary>
public interface IBookingPublisher
{
    Task PublishBookingRequestedAsync(BookingRequestedMessage message, CancellationToken cancellationToken = default);
}
