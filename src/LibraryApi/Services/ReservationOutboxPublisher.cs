using LibraryApi.Data;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

namespace LibraryApi.Services;

public sealed class ReservationOutboxPublisher(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<ReservationOutboxPublisher> logger) : BackgroundService
{
    private readonly string _host = configuration["RabbitMQ:Host"]
        ?? "localhost";
    private readonly string _queue = configuration["RabbitMQ:QueueName"]
        ?? "book_reservations";
    private readonly int _port = configuration.GetValue<int?>("RabbitMQ:Port") ?? 5672;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                var message = await db.OutboxMessages
                    .OrderBy(item => item.Id)
                    .FirstOrDefaultAsync(stoppingToken);

                if (message is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
                    continue;
                }

                var factory = new ConnectionFactory { HostName = _host, Port = _port };
                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                channel.QueueDeclare(_queue, durable: true, exclusive: false, autoDelete: false);
                channel.ConfirmSelect();

                var properties = channel.CreateBasicProperties();
                properties.Persistent = true;
                channel.BasicPublish("", _queue, mandatory: true, properties,
                    System.Text.Encoding.UTF8.GetBytes(message.Payload));
                if (!channel.WaitForConfirms(TimeSpan.FromSeconds(5)))
                    throw new InvalidOperationException("RabbitMQ did not confirm the reservation message.");

                var reservationId = message.ReservationId;
                db.OutboxMessages.Remove(message);
                await db.SaveChangesAsync(stoppingToken);
                logger.LogInformation("Đã gửi phiếu {ReservationId} vào RabbitMQ queue {Queue}",
                    reservationId, _queue);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Chưa gửi được outbox tới RabbitMQ {Host}:{Port}; sẽ thử lại sau 10 giây",
                    _host, _port);
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
    }
}
