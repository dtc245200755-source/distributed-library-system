using Microsoft.EntityFrameworkCore;
using LibraryApi.Models;

namespace LibraryApi.Data;

public class LibraryDbContext : DbContext
{
    public LibraryDbContext(DbContextOptions<LibraryDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Book> Books => Set<Book>();
    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Nạp sẵn bạn đọc mẫu
        modelBuilder.Entity<User>().HasData(
            new User { Id = "SV01", FullName = "Đỗ Thùy Trang", Email = "dtc245200755@ictu.edu.vn" },
            new User { Id = "SV02", FullName = "Nguyễn Văn An", Email = "annv@ictu.edu.vn" },
            new User { Id = "SV03", FullName = "Trần Thị Bình", Email = "binhtt@ictu.edu.vn" }
        );

        // Nạp sẵn 12 đầu sách & tác giả đa dạng để tìm kiếm và đặt mượn
        modelBuilder.Entity<Book>().HasData(
            new Book { Id = 1, Title = "Lập trình C# và .NET 10", Author = "Microsoft Press", Isbn = "ISBN-001", TotalCopies = 5, AvailableCopies = 3 },
            new Book { Id = 2, Title = "Thiết kế Hệ thống phân tán", Author = "Martin Kleppmann", Isbn = "ISBN-002", TotalCopies = 4, AvailableCopies = 2 },
            new Book { Id = 3, Title = "Nhập môn RabbitMQ & Microservices", Author = "Gavin Roy", Isbn = "ISBN-003", TotalCopies = 2, AvailableCopies = 0 },
            new Book { Id = 4, Title = "Clean Code — Mã sạch cho lập trình viên", Author = "Robert C. Martin", Isbn = "ISBN-004", TotalCopies = 6, AvailableCopies = 4 },
            new Book { Id = 5, Title = "Kiến trúc phần mềm thực chiến", Author = "Mark Richards", Isbn = "ISBN-005", TotalCopies = 3, AvailableCopies = 2 },
            new Book { Id = 6, Title = "Cấu trúc dữ liệu và Giải thuật", Author = "Lê Minh Hoàng", Isbn = "ISBN-006", TotalCopies = 8, AvailableCopies = 5 },
            new Book { Id = 7, Title = "Cơ sở dữ liệu phân tán & NoSQL", Author = "Nguyễn Văn An", Isbn = "ISBN-007", TotalCopies = 4, AvailableCopies = 1 },
            new Book { Id = 8, Title = "Docker và Kubernetes từ cơ bản đến nâng cao", Author = "Nigel Poulton", Isbn = "ISBN-008", TotalCopies = 5, AvailableCopies = 3 },
            new Book { Id = 9, Title = "Trí tuệ nhân tạo & Học máy ứng dụng", Author = "Trần Quang Huy", Isbn = "ISBN-009", TotalCopies = 4, AvailableCopies = 2 },
            new Book { Id = 10, Title = "An toàn thông tin và Bảo mật mạng", Author = "Phạm Minh Tuấn", Isbn = "ISBN-010", TotalCopies = 3, AvailableCopies = 0 },
            new Book { Id = 11, Title = "Tuổi trẻ đáng giá bao nhiêu", Author = "Rosie Nguyễn", Isbn = "ISBN-011", TotalCopies = 7, AvailableCopies = 5 },
            new Book { Id = 12, Title = "Đắc nhân tâm", Author = "Dale Carnegie", Isbn = "ISBN-012", TotalCopies = 10, AvailableCopies = 6 }
        );
    }
}