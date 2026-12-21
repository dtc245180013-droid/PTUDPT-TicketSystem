using Microsoft.EntityFrameworkCore;
using TicketSystem.Data;
using TicketSystem.Shared.Options;
using TicketSystem.Worker.Services;
using TicketSystem.Worker.Workers;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

builder.Services.Configure<RabbitMqOptions>(
    builder.Configuration.GetSection(RabbitMqOptions.SectionName));

builder.Services.AddDbContext<TicketDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<BookingProcessor>();
builder.Services.AddHostedService<RabbitMqBookingWorker>();

var host = builder.Build();

await DbInitializer.InitializeAsync(host.Services, seedData: false);

await host.RunAsync();
