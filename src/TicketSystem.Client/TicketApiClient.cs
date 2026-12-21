using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TicketSystem.Shared.Contracts;

namespace TicketSystem.Client;

/// <summary>
/// Client giao tiếp với Ticket API qua HTTP/JSON.
/// </summary>
public sealed class TicketApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    public TicketApiClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<IReadOnlyList<EventResponse>> GetEventsAsync(CancellationToken ct = default)
    {
        var events = await _http.GetFromJsonAsync<List<EventResponse>>("/events", JsonOptions, ct);
        return events ?? [];
    }

    public async Task<EventResponse?> GetEventByIdAsync(int eventId, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync($"/events/{eventId}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await EnsureSuccessOrThrowAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<EventResponse>(JsonOptions, ct);
    }

    public async Task<BookingResponse> CreateBookingAsync(CreateBookingRequest request, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("/bookings", request, JsonOptions, ct);
        await EnsureSuccessOrThrowAsync(response, ct);

        return await response.Content.ReadFromJsonAsync<BookingResponse>(JsonOptions, ct)
            ?? throw new InvalidOperationException("API không trả về thông tin đơn đặt vé.");
    }

    public async Task<BookingResponse?> GetBookingByIdAsync(Guid bookingId, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync($"/bookings/{bookingId}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await EnsureSuccessOrThrowAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<BookingResponse>(JsonOptions, ct);
    }

    public async Task<IReadOnlyList<BookingResponse>> GetUserBookingsAsync(string userId, CancellationToken ct = default)
    {
        var encodedUserId = Uri.EscapeDataString(userId);
        using var response = await _http.GetAsync($"/users/{encodedUserId}/bookings", ct);
        await EnsureSuccessOrThrowAsync(response, ct);

        var bookings = await response.Content.ReadFromJsonAsync<List<BookingResponse>>(JsonOptions, ct);
        return bookings ?? [];
    }

    private static async Task EnsureSuccessOrThrowAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var rawBody = await response.Content.ReadAsStringAsync(ct);
        string? message = null;

        if (!string.IsNullOrWhiteSpace(rawBody))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawBody);
                if (doc.RootElement.TryGetProperty("message", out var msgProp))
                {
                    message = msgProp.GetString();
                }
                else if (doc.RootElement.TryGetProperty("detail", out var detailProp))
                {
                    message = detailProp.GetString();
                }
            }
            catch
            {
                // Ignore JSON parse errors and fall back to raw body.
            }
        }

        throw new HttpRequestException(
            message ?? $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase}): {rawBody}",
            null,
            response.StatusCode);
    }
}
