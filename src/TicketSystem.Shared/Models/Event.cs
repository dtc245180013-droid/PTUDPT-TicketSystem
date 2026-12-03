namespace TicketSystem.Shared.Models;

/// <summary>
/// Thông tin sự kiện mở bán vé.
/// </summary>
public class Event
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Venue { get; set; } = string.Empty;
    public DateTimeOffset StartTime { get; set; }
    public int TotalTickets { get; set; }
    public int AvailableTickets { get; set; }
}
