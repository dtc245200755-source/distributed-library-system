using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

using var configurationDocument = JsonDocument.Parse(
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));
var configuration = configurationDocument.RootElement;
var rabbitHost = GetEnvironmentOrJson("RABBITMQ_HOST", "RabbitMQ", "Host", "localhost");
var queueName = GetEnvironmentOrJson("RABBITMQ_QUEUE", "RabbitMQ", "QueueName", "book_reservations");
var connectionString = GetEnvironmentOrJson("CONNECTION_STRING", "ConnectionStrings", "DefaultConnection",
    "Data Source=../../data/library.db");
var rabbitPort = int.Parse(GetEnvironmentOrJson("RABBITMQ_PORT", "RabbitMQ", "Port", "5672"));

Console.WriteLine("=== RESERVATION WORKER ĐANG KHỞI ĐỘNG ===");
Console.WriteLine($"[Cấu hình] RabbitMQ: {rabbitHost}:{rabbitPort} | Queue: {queueName}");
Console.WriteLine($"[Cấu hình] Database: {connectionString}");

var factory = new ConnectionFactory
{
    HostName = rabbitHost,
    Port = rabbitPort,
    AutomaticRecoveryEnabled = false
};

while (true)
{
    try
    {
        using var connection = factory.CreateConnection();
        using var channel = connection.CreateModel();
        channel.QueueDeclare(queue: queueName, durable: true, exclusive: false, autoDelete: false);
        channel.BasicQos(prefetchSize: 0, prefetchCount: 1, global: false);

        var consumer = new EventingBasicConsumer(channel);
        consumer.Received += (_, delivery) =>
        {
            try
            {
                var json = Encoding.UTF8.GetString(delivery.Body.ToArray());
                using var document = JsonDocument.Parse(json);
                var reservationId = document.RootElement.GetProperty("ReservationId").GetInt32();
                var bookId = document.RootElement.GetProperty("BookId").GetInt32();
                var userId = document.RootElement.GetProperty("UserId").GetString() ?? string.Empty;

                var options = new DbContextOptionsBuilder<WorkerDbContext>()
                    .UseSqlite(connectionString)
                    .Options;
                using var db = new WorkerDbContext(options);
                using var transaction = db.Database.BeginTransaction();
                var reservation = db.Reservations.Find(reservationId);
                var book = db.Books.Find(bookId);

                if (reservation is null || book is null)
                {
                    Console.WriteLine($"[Worker - BỎ QUA] Không tìm thấy phiếu #{reservationId} hoặc sách #{bookId}.");
                    channel.BasicAck(delivery.DeliveryTag, multiple: false);
                    return;
                }

                if (reservation.Status != "Pending")
                {
                    Console.WriteLine($"[Worker - IDEMPOTENT] Bỏ qua phiếu #{reservationId}, trạng thái {reservation.Status}.");
                    channel.BasicAck(delivery.DeliveryTag, multiple: false);
                    return;
                }

                if (book.AvailableCopies > 0)
                {
                    book.AvailableCopies--;
                    reservation.Status = "Reserved";
                    reservation.Message = "Đã giữ sách thành công! Vui lòng đến thư viện nhận sách.";
                    Console.WriteLine($"[Worker -> RESERVED] Phiếu #{reservationId}, bạn đọc {userId}, sách #{bookId}; còn {book.AvailableCopies} bản.");
                }
                else
                {
                    reservation.Status = "Rejected";
                    reservation.Message = "Rất tiếc, tất cả các bản sách này đã được đặt mượn hết!";
                    Console.WriteLine($"[Worker -> REJECTED] Phiếu #{reservationId} của {userId}; sách #{bookId} đã hết.");
                }

                db.SaveChanges();
                transaction.Commit();
                channel.BasicAck(delivery.DeliveryTag, multiple: false);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"[Worker - LỖI XỬ LÝ] {exception}");
                if (channel.IsOpen)
                {
                    try
                    {
                        channel.BasicNack(delivery.DeliveryTag, multiple: false, requeue: true);
                    }
                    catch (Exception nackException)
                    {
                        Console.Error.WriteLine($"[Worker - LỖI NACK] {nackException}");
                    }
                }
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }
        };

        channel.BasicConsume(queue: queueName, autoAck: false, consumer: consumer);
        Console.WriteLine("[Worker] Đã kết nối RabbitMQ, đang chờ yêu cầu đặt mượn.");
        while (connection.IsOpen && channel.IsOpen)
            Thread.Sleep(TimeSpan.FromSeconds(2));

        Console.Error.WriteLine("[Worker - KẾT NỐI ĐÓNG] Thử kết nối lại sau 5 giây...");
        Thread.Sleep(TimeSpan.FromSeconds(5));
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"[Worker - KẾT NỐI LẠI] {exception.Message}. Thử lại sau 5 giây...");
        Thread.Sleep(TimeSpan.FromSeconds(5));
    }
}

string GetEnvironmentOrJson(string environmentName, string section, string key, string fallback)
{
    var environmentValue = Environment.GetEnvironmentVariable(environmentName);
    if (!string.IsNullOrWhiteSpace(environmentValue))
        return environmentValue;
    if (configuration.TryGetProperty(section, out var sectionValue) &&
        sectionValue.TryGetProperty(key, out var value))
        return value.GetString() ?? fallback;
    return fallback;
}

public class WorkerDbContext(DbContextOptions<WorkerDbContext> options) : DbContext(options)
{
    public DbSet<WorkerBook> Books => Set<WorkerBook>();
    public DbSet<WorkerReservation> Reservations => Set<WorkerReservation>();
}

public class WorkerBook
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public int AvailableCopies { get; set; }
}

public class WorkerReservation
{
    public int Id { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}
