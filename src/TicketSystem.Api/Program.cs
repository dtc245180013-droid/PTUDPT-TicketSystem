using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using TicketSystem.Api.Services;
using TicketSystem.Data;
using TicketSystem.Shared.Contracts;
using TicketSystem.Shared.Models;
using TicketSystem.Shared.Options;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

builder.Services.Configure<RabbitMqOptions>(
    builder.Configuration.GetSection(RabbitMqOptions.SectionName));

builder.Services.AddDbContext<TicketDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddSingleton<IBookingPublisher, RabbitMqBookingPublisher>();

builder.Services.AddHealthChecks()
    .AddCheck<PostgresHealthCheck>("postgres", tags: ["ready"])
    .AddCheck<RabbitMqHealthCheck>("rabbitmq", tags: ["ready"]);

var app = builder.Build();

app.Use(async (context, next) =>
{
    const string correlationHeader = "X-Correlation-ID";
    if (context.Request.Headers.TryGetValue(correlationHeader, out var incomingId) &&
        !string.IsNullOrWhiteSpace(incomingId))
    {
        context.TraceIdentifier = incomingId.ToString().Trim();
    }

    context.Response.Headers[correlationHeader] = context.TraceIdentifier;

    var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
    using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = context.TraceIdentifier }))
    {
        await next();
    }
});

await DbInitializer.InitializeAsync(app.Services, seedData: true);

app.MapHealthChecks("/health");
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapGet("/events", async (TicketDbContext db, ILogger<Program> logger, CancellationToken ct) =>
{
    logger.LogInformation("Fetching all events");
    var events = await db.Events
        .AsNoTracking()
        .OrderBy(e => e.Id)
        .Select(e => new EventResponse(
            e.Id,
            e.Name,
            e.Venue,
            e.StartTime,
            e.TotalTickets,
            e.AvailableTickets))
        .ToListAsync(ct);

    return Results.Ok(events);
});

app.MapGet("/events/{id:int}", async (int id, TicketDbContext db, ILogger<Program> logger, CancellationToken ct) =>
{
    logger.LogInformation("Fetching event detail for EventId={EventId}", id);
    var ev = await db.Events
        .AsNoTracking()
        .Where(e => e.Id == id)
        .Select(e => new EventResponse(
            e.Id,
            e.Name,
            e.Venue,
            e.StartTime,
            e.TotalTickets,
            e.AvailableTickets))
        .FirstOrDefaultAsync(ct);

    return ev is null
        ? Results.NotFound(new { message = $"Không tìm thấy sự kiện với Id = {id}." })
        : Results.Ok(ev);
});

app.MapPost("/bookings", async (
    CreateBookingRequest? request,
    HttpContext httpContext,
    TicketDbContext db,
    IBookingPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    if (request is null)
    {
        return Results.BadRequest(new { message = "Dữ liệu yêu cầu đặt vé không hợp lệ." });
    }

    if (request.EventId <= 0)
    {
        return Results.BadRequest(new { message = "EventId phải là số nguyên dương." });
    }

    if (string.IsNullOrWhiteSpace(request.UserId))
    {
        return Results.BadRequest(new { message = "UserId không được để trống." });
    }

    if (request.Quantity <= 0)
    {
        return Results.BadRequest(new { message = "Số lượng vé đặt phải lớn hơn 0." });
    }

    var targetEvent = await db.Events
        .AsNoTracking()
        .FirstOrDefaultAsync(e => e.Id == request.EventId, ct);

    if (targetEvent is null)
    {
        return Results.NotFound(new { message = $"Không tìm thấy sự kiện với Id = {request.EventId}." });
    }

    var correlationId = httpContext.TraceIdentifier;
    var trimmedUserId = request.UserId.Trim();
    var now = DateTimeOffset.UtcNow;

    var booking = new Booking
    {
        Id = Guid.NewGuid(),
        EventId = request.EventId,
        UserId = trimmedUserId,
        Quantity = request.Quantity,
        Status = BookingStatus.Pending,
        StatusReason = "Đang chờ xác nhận từ hệ thống xử lý.",
        CorrelationId = correlationId,
        CreatedAt = now
    };

    db.Bookings.Add(booking);
    await db.SaveChangesAsync(ct);

    logger.LogInformation(
        "Created pending booking BookingId={BookingId} EventId={EventId} UserId={UserId} Quantity={Quantity} CorrelationId={CorrelationId}",
        booking.Id,
        booking.EventId,
        booking.UserId,
        booking.Quantity,
        correlationId);

    var message = new BookingRequestedMessage(
        booking.Id,
        booking.EventId,
        booking.UserId,
        booking.Quantity,
        correlationId,
        now);

    try
    {
        await publisher.PublishBookingRequestedAsync(message, ct);
    }
    catch (Exception ex)
    {
        logger.LogError(
            ex,
            "Failed to publish booking request BookingId={BookingId} CorrelationId={CorrelationId}. Booking remains Pending.",
            booking.Id,
            correlationId);

        return Results.Problem(
            title: "Hàng đợi xử lý tạm thời gián đoạn",
            detail: "Yêu cầu đặt vé đã được lưu ở trạng thái Pending nhưng chưa thể gửi tới RabbitMQ. Vui lòng thử lại sau.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    booking.Event = targetEvent;
    return Results.Accepted($"/bookings/{booking.Id}", BookingResponse.FromEntity(booking));
});

app.MapGet("/bookings/{id:guid}", async (Guid id, TicketDbContext db, ILogger<Program> logger, CancellationToken ct) =>
{
    logger.LogInformation("Fetching booking status for BookingId={BookingId}", id);
    var booking = await db.Bookings
        .AsNoTracking()
        .Include(b => b.Event)
        .FirstOrDefaultAsync(b => b.Id == id, ct);

    return booking is null
        ? Results.NotFound(new { message = $"Không tìm thấy yêu cầu đặt vé với Id = {id}." })
        : Results.Ok(BookingResponse.FromEntity(booking));
});

app.MapGet("/users/{userId}/bookings", async (string userId, TicketDbContext db, ILogger<Program> logger, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(userId))
    {
        return Results.BadRequest(new { message = "UserId không được để trống." });
    }

    var normalizedUserId = userId.Trim();
    logger.LogInformation("Fetching bookings for UserId={UserId}", normalizedUserId);

    var bookings = await db.Bookings
        .AsNoTracking()
        .Include(b => b.Event)
        .Where(b => b.UserId == normalizedUserId)
        .OrderByDescending(b => b.CreatedAt)
        .Select(b => BookingResponse.FromEntity(b))
        .ToListAsync(ct);

    return Results.Ok(bookings);
});

app.Run();

public partial class Program;
