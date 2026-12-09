// 2. GET /books: Tra cứu danh sách sách (hỗ trợ tìm theo tên sách, tác giả, ISBN)
app.MapGet("/books", async (string? keyword, LibraryDbContext db) =>
{
    var books = await db.Books.ToListAsync();
    if (!string.IsNullOrWhiteSpace(keyword))
    {
        var kw = keyword.Trim();
        books = books.Where(b =>
            b.Title.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
            b.Author.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
            b.Isbn.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
    }
    return books;
});