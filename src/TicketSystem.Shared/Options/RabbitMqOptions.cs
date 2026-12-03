namespace TicketSystem.Shared.Options;

/// <summary>
/// Cấu hình kết nối RabbitMQ đọc từ appsettings hoặc biến môi trường.
/// </summary>
public class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public string ExchangeName { get; set; } = "booking.exchange";
    public string QueueName { get; set; } = "booking.requests";
    public string RoutingKey { get; set; } = "booking.requested";
    public string RetryQueueName { get; set; } = "booking.requests.retry";
    public string DeadLetterExchangeName { get; set; } = "booking.dlx";
    public string DeadLetterQueueName { get; set; } = "booking.requests.dlq";
    public int MaxRetryAttempts { get; set; } = 3;
    public int RetryDelayMilliseconds { get; set; } = 5000;
}
