using Microsoft.EntityFrameworkCore;
using TicketSystem.Data;
using TicketSystem.Shared.Contracts;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

builder.Services.AddDbContext<TicketDbContext>(options =>
    options.UseNpgsql(connectionString));

var app = builder.Build();

await DbInitializer.InitializeAsync(app.Services, seedData: true);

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

app.Run();
