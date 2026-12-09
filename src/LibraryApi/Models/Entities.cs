namespace LibraryApi.Models;

// 1. Bảng Người dùng (Bạn đọc)
public class User
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

// 2. Bảng Sách & Số bản
public class Book
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Isbn { get; set; } = string.Empty;
    public int TotalCopies { get; set; }       // Tổng số bản
    public int AvailableCopies { get; set; }   // Số bản khả dụng đang có sẵn
}

// 3. Bảng Yêu cầu đặt mượn & Trạng thái xử lý
public class Reservation
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int BookId { get; set; }
    public string Status { get; set; } = "Pending";    // Pending, Reserved, Rejected, Borrowed, Returned
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Message { get; set; } = string.Empty;
}

public class OutboxMessage
{
    public int Id { get; set; }
    public int ReservationId { get; set; }
    public string Payload { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public record CreateReservationDto(string UserId, int BookId, string? FullName = null, string? Email = null);

public static class SeedData
{
    public static readonly User[] Users =
    [
        new() { Id = "SV01", FullName = "Đỗ Thùy Trang", Email = "dtc245200755@ictu.edu.vn" },
        new() { Id = "SV02", FullName = "Nguyễn Văn An", Email = "annv@ictu.edu.vn" },
        new() { Id = "SV03", FullName = "Trần Thị Bình", Email = "binhtt@ictu.edu.vn" }
    ];

    public static readonly Book[] Books =
    [
        new() { Id = 1, Title = "Lập trình C# và .NET 10", Author = "Microsoft Press", Isbn = "ISBN-001", TotalCopies = 5, AvailableCopies = 3 },
        new() { Id = 2, Title = "Thiết kế Hệ thống phân tán", Author = "Martin Kleppmann", Isbn = "ISBN-002", TotalCopies = 4, AvailableCopies = 2 },
        new() { Id = 3, Title = "Nhập môn RabbitMQ & Microservices", Author = "Gavin Roy", Isbn = "ISBN-003", TotalCopies = 2, AvailableCopies = 0 },
        new() { Id = 4, Title = "Clean Code — Mã sạch cho lập trình viên", Author = "Robert C. Martin", Isbn = "ISBN-004", TotalCopies = 6, AvailableCopies = 4 },
        new() { Id = 5, Title = "Kiến trúc phần mềm thực chiến", Author = "Mark Richards", Isbn = "ISBN-005", TotalCopies = 3, AvailableCopies = 2 },
        new() { Id = 6, Title = "Cấu trúc dữ liệu và Giải thuật", Author = "Lê Minh Hoàng", Isbn = "ISBN-006", TotalCopies = 8, AvailableCopies = 5 },
        new() { Id = 7, Title = "Cơ sở dữ liệu phân tán & NoSQL", Author = "Nguyễn Văn An", Isbn = "ISBN-007", TotalCopies = 4, AvailableCopies = 1 },
        new() { Id = 8, Title = "Docker và Kubernetes từ cơ bản đến nâng cao", Author = "Nigel Poulton", Isbn = "ISBN-008", TotalCopies = 5, AvailableCopies = 3 },
        new() { Id = 9, Title = "Trí tuệ nhân tạo & Học máy ứng dụng", Author = "Trần Quang Huy", Isbn = "ISBN-009", TotalCopies = 4, AvailableCopies = 2 },
        new() { Id = 10, Title = "An toàn thông tin và Bảo mật mạng", Author = "Phạm Minh Tuấn", Isbn = "ISBN-010", TotalCopies = 3, AvailableCopies = 0 },
        new() { Id = 11, Title = "Tuổi trẻ đáng giá bao nhiêu", Author = "Rosie Nguyễn", Isbn = "ISBN-011", TotalCopies = 7, AvailableCopies = 5 },
        new() { Id = 12, Title = "Đắc nhân tâm", Author = "Dale Carnegie", Isbn = "ISBN-012", TotalCopies = 10, AvailableCopies = 6 }
    ];
}