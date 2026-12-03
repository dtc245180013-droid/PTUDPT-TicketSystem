namespace TicketSystem.Shared.Models;

/// <summary>
/// Trạng thái xử lý bất đồng bộ của một yêu cầu đặt vé.
/// </summary>
public enum BookingStatus
{
    Pending = 0,
    Confirmed = 1,
    Rejected = 2
}
