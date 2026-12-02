using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

Console.WriteLine("=== RESERVATION WORKER ĐANG KHỞI ĐỘNG ===");

// Đọc cấu hình từ biến môi trường (tách khỏi mã nguồn để dùng chung cho máy cá nhân và Docker)
var rabbitHost = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
var queueName = Environment.GetEnvironmentVariable("RABBITMQ_QUEUE") ?? "book_reservations";
var connString = Environment.GetEnvironmentVariable("CONNECTION_STRING") ?? "Data Source=../../data/library.db";

Console.WriteLine($"[Cấu hình] RabbitMQ Host: {rabbitHost} | Queue: {queueName}");
Console.WriteLine($"[Cấu hình] Database: {connString}");

var factory = new ConnectionFactory { HostName = rabbitHost };

// Vòng lặp chịu lỗi (Resilience): Tự động thử kết nối lại nếu RabbitMQ chưa bật hoặc tạm ngắt
while (true)
{
    try
    {
        using var connection = factory.CreateConnection();
        using var channel = connection.CreateModel();

        channel.QueueDeclare(queue: queueName, durable: true, exclusive: false, autoDelete: false);
        channel.BasicQos(prefetchSize: 0, prefetchCount: 1, global: false);

        var consumer = new EventingBasicConsumer(channel);
        consumer.Received += (model, ea) =>
        {
            var body = ea.Body.ToArray();
            var json = Encoding.UTF8.GetString(body);
            Console.WriteLine($"\n[Worker] Nhận thông điệp từ RabbitMQ: {json}");

            try
            {
                using var doc = JsonDocument.Parse(json);
                int resId = doc.RootElement.GetProperty("ReservationId").GetInt32();
                int bookId = doc.RootElement.GetProperty("BookId").GetInt32();
                string userId = doc.RootElement.GetProperty("UserId").GetString() ?? "";

                // Kết nối CSDL SQLite dùng chung để kiểm tra số bản khả dụng
                var options = new DbContextOptionsBuilder<WorkerDbContext>()
                    .UseSqlite(connString)
                    .Options;

                using var db = new WorkerDbContext(options);

                var reservation = db.Reservations.Find(resId);
                var book = db.Books.Find(bookId);

                if (reservation is null || book is null)
                {
                    Console.WriteLine($"[Worker - BỎ QUA] Không tìm thấy phiếu #{resId} hoặc sách #{bookId}.");
                    channel.BasicAck(ea.DeliveryTag, multiple: false);
                    return;
                }

                Console.WriteLine($"[Worker] Đang kiểm tra sách '{book.Title}' (ID: {book.Id}) - Số bản khả dụng hiện tại: {book.AvailableCopies}");

                if (book.AvailableCopies > 0)
                {
                    // Còn sách: Trừ 1 bản khả dụng và duyệt Reserved
                    book.AvailableCopies -= 1;
                    reservation.Status = "Reserved";
                    reservation.Message = "Đã giữ sách thành công! Vui lòng đến thư viện nhận sách.";
                    Console.WriteLine($"[Worker -> RESERVED] Đã duyệt phiếu #{resId} cho bạn đọc '{userId}'. Số bản còn lại: {book.AvailableCopies}");
                }
                else
                {
                    // Hết sách: Chuyển trạng thái Rejected
                    reservation.Status = "Rejected";
                    reservation.Message = "Rất tiếc, tất cả các bản sách này đã được đặt mượn hết!";
                    Console.WriteLine($"[Worker -> REJECTED] Từ chối phiếu #{resId} của '{userId}' do hết sách khả dụng.");
                }

                db.SaveChanges();

                // Xác nhận đã xử lý xong message với RabbitMQ
                channel.BasicAck(ea.DeliveryTag, multiple: false);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Worker - LỖI XỬ LÝ] {ex.Message}");
                // Đẩy lại vào queue nếu lỗi tạm thời khi đọc/ghi DB
                channel.BasicNack(ea.DeliveryTag, multiple: false, requeue: true);
                Thread.Sleep(1000);
            }
        };

        channel.BasicConsume(queue: queueName, autoAck: false, consumer: consumer);
        Console.WriteLine("[Worker] Đã kết nối RabbitMQ thành công! Đang chờ yêu cầu đặt mượn...");

        while (connection.IsOpen)
        {
            Thread.Sleep(2000);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Worker - CHỊU LỖI] Chưa kết nối được RabbitMQ ({ex.Message}). Thử lại sau 5 giây...");
        Thread.Sleep(5000);
    }
}

// DbContext tối giản ánh xạ đúng tới bảng Books và Reservations trong library.db
public class WorkerDbContext : DbContext
{
    public WorkerDbContext(DbContextOptions<WorkerDbContext> options) : base(options) { }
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