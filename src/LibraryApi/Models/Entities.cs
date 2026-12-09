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

public record CreateReservationDto(string UserId, int BookId);