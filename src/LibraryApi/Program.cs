using System.Globalization;
using System.Text;
using System.Text.Json;
using LibraryApi.Data;
using LibraryApi.Models;
using LibraryApi.Services;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});
builder.Services.AddDbContext<LibraryDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddHostedService<ReservationOutboxPublisher>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
    db.Database.EnsureCreated();
    db.Database.ExecuteSqlRaw(
        """
        CREATE TABLE IF NOT EXISTS "OutboxMessages" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_OutboxMessages" PRIMARY KEY AUTOINCREMENT,
            "ReservationId" INTEGER NOT NULL,
            "Payload" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL
        );
        """);

    foreach (var user in SeedData.Users)
    {
        if (!db.Users.Any(existing => existing.Id == user.Id))
            db.Users.Add(user);
    }

    var bookIds = db.Books.Select(book => book.Id).ToHashSet();
    db.Books.AddRange(SeedData.Books.Where(book => !bookIds.Contains(book.Id)));
    db.SaveChanges();
}

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/books", async (string? keyword, LibraryDbContext db) =>
{
    var books = await db.Books.AsNoTracking().OrderBy(book => book.Id).ToListAsync();
    if (string.IsNullOrWhiteSpace(keyword))
        return Results.Ok(books);

    var term = keyword.Trim();
    var comparer = CultureInfo.GetCultureInfo("vi-VN").CompareInfo;
    return Results.Ok(books.Where(book =>
        comparer.IndexOf(book.Title, term, CompareOptions.IgnoreCase) >= 0 ||
        comparer.IndexOf(book.Author, term, CompareOptions.IgnoreCase) >= 0 ||
        comparer.IndexOf(book.Isbn, term, CompareOptions.IgnoreCase) >= 0));
});

app.MapGet("/books/{id:int}", async (int id, LibraryDbContext db) =>
{
    var book = await db.Books.AsNoTracking().FirstOrDefaultAsync(book => book.Id == id);
    return book is null
        ? Results.NotFound(new { message = "Không tìm thấy sách." })
        : Results.Ok(book);
});

app.MapGet("/users", async (LibraryDbContext db) =>
    Results.Ok(await db.Users.AsNoTracking().OrderBy(user => user.Id).ToListAsync()));

app.MapPost("/reservations", async (CreateReservationDto dto, LibraryDbContext db, ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(dto.UserId))
        return Results.BadRequest(new { message = "Mã bạn đọc không được để trống." });

    var userId = dto.UserId.Trim();
    var user = await db.Users.FindAsync(userId);
    if (user is null)
    {
        user = new User
        {
            Id = userId,
            FullName = string.IsNullOrWhiteSpace(dto.FullName) ? userId : dto.FullName.Trim(),
            Email = dto.Email?.Trim() ?? string.Empty
        };
        db.Users.Add(user);
    }

    var book = await db.Books.FindAsync(dto.BookId);
    if (book is null)
        return Results.BadRequest(new { message = "Không tìm thấy sách." });

    var reservation = new Reservation
    {
        UserId = userId,
        BookId = dto.BookId,
        Status = "Pending",
        Message = "Yêu cầu đang chờ xử lý."
    };

    await using var transaction = await db.Database.BeginTransactionAsync();
    db.Reservations.Add(reservation);
    await db.SaveChangesAsync();

    var payload = JsonSerializer.Serialize(new
    {
        ReservationId = reservation.Id,
        reservation.BookId,
        reservation.UserId
    });
    db.OutboxMessages.Add(new OutboxMessage
    {
        ReservationId = reservation.Id,
        Payload = payload,
        CreatedAt = DateTime.UtcNow
    });
    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    logger.LogInformation("Đã tiếp nhận phiếu {ReservationId} cho sách {BookId}, đang chờ gửi RabbitMQ",
        reservation.Id, reservation.BookId);
    return Results.Accepted($"/reservations/{reservation.Id}", new { reservation.Id, reservation.Status });
});

app.MapGet("/reservations/{id:int}", async (int id, LibraryDbContext db) =>
{
    var reservation = await (
        from item in db.Reservations.AsNoTracking()
        join book in db.Books.AsNoTracking() on item.BookId equals book.Id
        where item.Id == id
        select new
        {
            item.Id,
            item.UserId,
            item.BookId,
            BookTitle = book.Title,
            item.Status,
            item.CreatedAt,
            item.Message
        }).FirstOrDefaultAsync();

    return reservation is null
        ? Results.NotFound(new { message = "Không tìm thấy phiếu đặt mượn." })
        : Results.Ok(reservation);
});

app.MapGet("/users/{userId}/reservations", async (string userId, string? status, LibraryDbContext db) =>
{
    var query =
        from reservation in db.Reservations.AsNoTracking()
        join book in db.Books.AsNoTracking() on reservation.BookId equals book.Id
        where reservation.UserId == userId
        select new
        {
            reservation.Id,
            reservation.UserId,
            reservation.BookId,
            BookTitle = book.Title,
            reservation.Status,
            reservation.CreatedAt,
            reservation.Message
        };

    if (!string.IsNullOrWhiteSpace(status))
        query = query.Where(item => item.Status.ToLower() == status.Trim().ToLower());

    return Results.Ok(await query.OrderByDescending(item => item.CreatedAt).ToListAsync());
});

app.MapPut("/reservations/{id:int}/borrow", async (int id, LibraryDbContext db, ILogger<Program> logger) =>
{
    var reservation = await db.Reservations.FindAsync(id);
    if (reservation is null)
        return Results.NotFound(new { message = "Không tìm thấy phiếu đặt mượn." });
    if (reservation.Status != "Reserved")
        return Results.Conflict(new { message = "Chỉ có thể nhận sách khi phiếu ở trạng thái Reserved." });

    reservation.Status = "Borrowed";
    reservation.Message = "Sách đã được nhận mượn.";
    await db.SaveChangesAsync();
    logger.LogInformation("Phiếu {ReservationId} chuyển sang Borrowed", id);
    return Results.Ok(reservation);
});

app.MapPut("/reservations/{id:int}/return", async (int id, LibraryDbContext db, ILogger<Program> logger) =>
{
    await using var transaction = await db.Database.BeginTransactionAsync();
    var reservation = await db.Reservations.FindAsync(id);
    if (reservation is null)
        return Results.NotFound(new { message = "Không tìm thấy phiếu đặt mượn." });
    if (reservation.Status is not ("Reserved" or "Borrowed"))
        return Results.Conflict(new { message = "Chỉ có thể trả phiếu ở trạng thái Reserved hoặc Borrowed." });

    var book = await db.Books.FindAsync(reservation.BookId);
    if (book is null)
        return Results.Conflict(new { message = "Không tìm thấy đầu sách của phiếu này." });

    book.AvailableCopies = Math.Min(book.TotalCopies, book.AvailableCopies + 1);
    reservation.Status = "Returned";
    reservation.Message = "Sách đã được trả.";
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    logger.LogInformation("Phiếu {ReservationId} đã trả; sách {BookId} được cộng lại bản khả dụng",
        id, book.Id);
    return Results.Ok(reservation);
});

app.Run();

public partial class Program;
