using System.Text;
using TicketSystem.Client;
using TicketSystem.Shared.Contracts;
using TicketSystem.Shared.Models;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

var apiBaseUrl = ResolveApiBaseUrl(args);
using var httpClient = new HttpClient
{
    BaseAddress = new Uri(apiBaseUrl),
    Timeout = TimeSpan.FromSeconds(15)
};

var apiClient = new TicketApiClient(httpClient);

Console.WriteLine("==========================================");
Console.WriteLine("  HỆ THỐNG ĐẶT VÉ SỰ KIỆN - CONSOLE CLIENT");
Console.WriteLine($"  API: {apiBaseUrl}");
Console.WriteLine("==========================================");

while (true)
{
    PrintMenu();
    Console.Write("Chọn chức năng (0-5): ");
    var choice = Console.ReadLine()?.Trim();

    Console.WriteLine();

    try
    {
        switch (choice)
        {
            case "1":
                await ListEventsAsync(apiClient);
                break;
            case "2":
                await ShowEventDetailAsync(apiClient);
                break;
            case "3":
                await CreateAndTrackBookingAsync(apiClient);
                break;
            case "4":
                await CheckBookingStatusAsync(apiClient);
                break;
            case "5":
                await ListUserBookingsAsync(apiClient);
                break;
            case "0":
                Console.WriteLine("Tạm biệt!");
                return;
            default:
                Console.WriteLine("Lựa chọn không hợp lệ. Vui lòng chọn từ 0 đến 5.");
                break;
        }
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"[Lỗi API] {ex.Message}");
    }
    catch (TaskCanceledException)
    {
        Console.WriteLine("[Lỗi] Hết thời gian chờ kết nối tới Ticket API.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Lỗi không mong muốn] {ex.Message}");
    }

    Console.WriteLine();
}

static string ResolveApiBaseUrl(string[] args)
{
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (args[i].Equals("--url", StringComparison.OrdinalIgnoreCase))
        {
            return args[i + 1].TrimEnd('/');
        }
    }

    var envUrl = Environment.GetEnvironmentVariable("TICKET_API_URL");
    return string.IsNullOrWhiteSpace(envUrl)
        ? "http://localhost:5000"
        : envUrl.TrimEnd('/');
}

static void PrintMenu()
{
    Console.WriteLine("-------------- MENU --------------");
    Console.WriteLine("1. Xem danh sách sự kiện");
    Console.WriteLine("2. Xem chi tiết sự kiện");
    Console.WriteLine("3. Đặt vé và theo dõi trạng thái");
    Console.WriteLine("4. Tra cứu trạng thái đơn đặt vé");
    Console.WriteLine("5. Xem lịch sử đặt vé theo UserId");
    Console.WriteLine("0. Thoát");
    Console.WriteLine("----------------------------------");
}

static async Task ListEventsAsync(TicketApiClient client)
{
    var events = await client.GetEventsAsync();
    if (events.Count == 0)
    {
        Console.WriteLine("Hiện chưa có sự kiện nào.");
        return;
    }

    Console.WriteLine($"{"ID",-4} | {"Tên sự kiện",-32} | {"Địa điểm",-22} | {"Còn/Tổng",-12} | {"Thời gian"}");
    Console.WriteLine(new string('-', 98));
    foreach (var ev in events)
    {
        Console.WriteLine(
            $"{ev.Id,-4} | {Truncate(ev.Name, 32),-32} | {Truncate(ev.Venue, 22),-22} | {$"{ev.AvailableTickets}/{ev.TotalTickets}",-12} | {ev.StartTime.LocalDateTime:dd/MM/yyyy HH:mm}");
    }
}

static async Task ShowEventDetailAsync(TicketApiClient client)
{
    Console.Write("Nhập ID sự kiện: ");
    if (!int.TryParse(Console.ReadLine(), out var eventId) || eventId <= 0)
    {
        Console.WriteLine("ID sự kiện không hợp lệ.");
        return;
    }

    var ev = await client.GetEventByIdAsync(eventId);
    if (ev is null)
    {
        Console.WriteLine($"Không tìm thấy sự kiện với ID = {eventId}.");
        return;
    }

    Console.WriteLine($"ID:             {ev.Id}");
    Console.WriteLine($"Tên sự kiện:    {ev.Name}");
    Console.WriteLine($"Địa điểm:       {ev.Venue}");
    Console.WriteLine($"Thời gian:      {ev.StartTime.LocalDateTime:dd/MM/yyyy HH:mm}");
    Console.WriteLine($"Vé khả dụng:    {ev.AvailableTickets}/{ev.TotalTickets}");
}

static async Task CreateAndTrackBookingAsync(TicketApiClient client)
{
    Console.Write("Nhập ID sự kiện: ");
    if (!int.TryParse(Console.ReadLine(), out var eventId) || eventId <= 0)
    {
        Console.WriteLine("ID sự kiện không hợp lệ.");
        return;
    }

    Console.Write("Nhập UserId (vd: user-01): ");
    var userId = Console.ReadLine()?.Trim();
    if (string.IsNullOrWhiteSpace(userId))
    {
        Console.WriteLine("UserId không được để trống.");
        return;
    }

    Console.Write("Nhập số lượng vé: ");
    if (!int.TryParse(Console.ReadLine(), out var quantity) || quantity <= 0)
    {
        Console.WriteLine("Số lượng vé phải lớn hơn 0.");
        return;
    }

    var created = await client.CreateBookingAsync(new CreateBookingRequest(eventId, userId, quantity));
    Console.WriteLine();
    Console.WriteLine($"Đã gửi yêu cầu đặt vé! BookingId = {created.Id}");
    Console.WriteLine($"Trạng thái ban đầu: {created.Status} - {created.StatusReason}");
    Console.WriteLine("Đang theo dõi kết quả xử lý từ Worker (tối đa 30 giây)...");

    var current = created;
    const int maxPolls = 30;
    for (var attempt = 1; attempt <= maxPolls; attempt++)
    {
        if (!string.Equals(current.Status, nameof(BookingStatus.Pending), StringComparison.OrdinalIgnoreCase))
        {
            break;
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
        var latest = await client.GetBookingByIdAsync(created.Id);
        if (latest is null)
        {
            Console.WriteLine("Không tìm thấy đơn đặt vé khi đang kiểm tra.");
            return;
        }

        current = latest;
        Console.WriteLine($"  [{attempt}s] Trạng thái: {current.Status}");
    }

    Console.WriteLine();
    PrintBookingDetail(current);
}

static async Task CheckBookingStatusAsync(TicketApiClient client)
{
    Console.Write("Nhập BookingId (GUID): ");
    if (!Guid.TryParse(Console.ReadLine()?.Trim(), out var bookingId))
    {
        Console.WriteLine("BookingId không đúng định dạng GUID.");
        return;
    }

    var booking = await client.GetBookingByIdAsync(bookingId);
    if (booking is null)
    {
        Console.WriteLine($"Không tìm thấy đơn đặt vé với Id = {bookingId}.");
        return;
    }

    PrintBookingDetail(booking);
}

static async Task ListUserBookingsAsync(TicketApiClient client)
{
    Console.Write("Nhập UserId: ");
    var userId = Console.ReadLine()?.Trim();
    if (string.IsNullOrWhiteSpace(userId))
    {
        Console.WriteLine("UserId không được để trống.");
        return;
    }

    var bookings = await client.GetUserBookingsAsync(userId);
    if (bookings.Count == 0)
    {
        Console.WriteLine($"Người dùng '{userId}' chưa có đơn đặt vé nào.");
        return;
    }

    Console.WriteLine($"{"BookingId",-36} | {"Event",-24} | {"SL",-4} | {"Trạng thái",-10} | {"Lý do"}");
    Console.WriteLine(new string('-', 108));
    foreach (var b in bookings)
    {
        Console.WriteLine(
            $"{b.Id,-36} | {Truncate(b.EventName ?? $"#{b.EventId}", 24),-24} | {b.Quantity,-4} | {b.Status,-10} | {b.StatusReason}");
    }
}

static void PrintBookingDetail(BookingResponse booking)
{
    Console.WriteLine("--- CHI TIẾT ĐƠN ĐẶT VÉ ---");
    Console.WriteLine($"BookingId:      {booking.Id}");
    Console.WriteLine($"Sự kiện:        {booking.EventName ?? $"#{booking.EventId}"} (Id={booking.EventId})");
    Console.WriteLine($"Người đặt:      {booking.UserId}");
    Console.WriteLine($"Số lượng:       {booking.Quantity}");
    Console.WriteLine($"Trạng thái:     {booking.Status}");
    Console.WriteLine($"Chi tiết:       {booking.StatusReason}");
    Console.WriteLine($"CorrelationId:  {booking.CorrelationId}");
    Console.WriteLine($"Tạo lúc:        {booking.CreatedAt.LocalDateTime:dd/MM/yyyy HH:mm:ss}");
    if (booking.ProcessedAt is not null)
    {
        Console.WriteLine($"Xử lý lúc:      {booking.ProcessedAt.Value.LocalDateTime:dd/MM/yyyy HH:mm:ss}");
    }
}

static string Truncate(string value, int maxLength)
{
    if (value.Length <= maxLength)
    {
        return value;
    }

    return string.Concat(value.AsSpan(0, maxLength - 3), "...");
}
