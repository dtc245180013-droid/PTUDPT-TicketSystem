using Microsoft.EntityFrameworkCore;
using TicketSystem.Shared.Models;

namespace TicketSystem.Data;

/// <summary>
/// DbContext dùng chung cho Ticket API và Booking Worker để truy cập dữ liệu sự kiện và đơn đặt vé.
/// </summary>
public class TicketDbContext : DbContext
{
    public TicketDbContext(DbContextOptions<TicketDbContext> options) : base(options)
    {
    }

    public DbSet<Event> Events => Set<Event>();
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Event>(entity =>
        {
            entity.ToTable("events");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Venue).IsRequired().HasMaxLength(200);
            entity.Property(e => e.TotalTickets).IsRequired();
            entity.Property(e => e.AvailableTickets).IsRequired();
        });

        modelBuilder.Entity<Booking>(entity =>
        {
            entity.ToTable("bookings");
            entity.HasKey(b => b.Id);
            entity.Property(b => b.UserId).IsRequired().HasMaxLength(100);
            entity.Property(b => b.Quantity).IsRequired();
            entity.Property(b => b.Status)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(32);
            entity.Property(b => b.StatusReason).HasMaxLength(500);
            entity.Property(b => b.CorrelationId).HasMaxLength(100);
            entity.HasIndex(b => b.UserId);
            entity.HasIndex(b => b.EventId);

            entity.HasOne(b => b.Event)
                .WithMany()
                .HasForeignKey(b => b.EventId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
