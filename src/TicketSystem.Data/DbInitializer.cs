using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TicketSystem.Shared.Models;

namespace TicketSystem.Data;

/// <summary>
/// Khởi tạo schema database (kèm retry khi PostgreSQL đang khởi động) và seed sự kiện mẫu.
/// </summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(
        IServiceProvider serviceProvider,
        bool seedData = true,
        CancellationToken cancellationToken = default)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("DbInitializer");

        const int maxAttempts = 10;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await db.Database.EnsureCreatedAsync(cancellationToken);

                if (seedData && !await db.Events.AnyAsync(cancellationToken))
                {
                    var now = DateTimeOffset.UtcNow;
                    db.Events.AddRange(
                        new Event
                        {
                            Name = "Tech Conference Vietnam 2026",
                            Venue = "Trung tâm Hội nghị Quốc gia, Hà Nội",
                            StartTime = now.AddDays(14),
                            TotalTickets = 100,
                            AvailableTickets = 100
                        },
                        new Event
                        {
                            Name = "Rock Night Live Concert",
                            Venue = "Nhà thi đấu Phú Thọ, TP.HCM",
                            StartTime = now.AddDays(21),
                            TotalTickets = 50,
                            AvailableTickets = 50
                        },
                        new Event
                        {
                            Name = "Distributed Systems Workshop",
                            Venue = "ICTU Innovation Hub, Thái Nguyên",
                            StartTime = now.AddDays(7),
                            TotalTickets = 20,
                            AvailableTickets = 20
                        },
                        new Event
                        {
                            Name = "AI & Cloud Summit",
                            Venue = "Ariyana Convention Centre, Đà Nẵng",
                            StartTime = now.AddDays(30),
                            TotalTickets = 5,
                            AvailableTickets = 5
                        });

                    await db.SaveChangesAsync(cancellationToken);
                    logger.LogInformation("Seeded initial events into database.");
                }

                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    ex,
                    "Database initialization attempt {Attempt}/{MaxAttempts} failed. Retrying in 3s...",
                    attempt,
                    maxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            }
        }

        // Final attempt surfaces the exception if DB remains unreachable.
        await db.Database.EnsureCreatedAsync(cancellationToken);
    }
}
