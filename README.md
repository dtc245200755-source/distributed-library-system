# Đề tài 20 — Hệ thống thư viện và đặt mượn sách phân tán

Ứng dụng minh họa quy trình tìm sách, gửi yêu cầu đặt mượn và xử lý bất đồng bộ bằng C#/.NET 10, ASP.NET Core Minimal API, SQLite, RabbitMQ và Docker Compose. Giao diện tiếng Việt được phục vụ trực tiếp từ `src/LibraryApi/wwwroot/index.html`; CSS và JavaScript đều nằm trong file, không tải tài nguyên từ CDN.

## Kiến trúc

```text
Trình duyệt
    │ REST
    ▼
LibraryApi ───────────────► SQLite (library.db)
    │ ghi Reservation + Outbox trong cùng transaction
    ▼
Outbox BackgroundService ─► RabbitMQ (queue bền vững)
                                  │
                                  ▼
                            ReservationWorker
                                  │
                                  └────────────► SQLite (library.db)
```

`LibraryApi` ghi phiếu ở trạng thái `Pending` cùng bản tin outbox vào SQLite. Dịch vụ nền xác nhận bản tin với RabbitMQ rồi mới xóa outbox; khi broker tạm ngừng, bản tin tiếp tục được thử gửi lại. Worker xác nhận (`Reserved`) hoặc từ chối (`Rejected`) yêu cầu, chỉ xử lý phiếu `Pending` để tránh trừ tồn kho nhiều lần. API và Worker dùng chung file DB qua volume Docker.

## Dữ liệu mẫu

- `Users`: bạn đọc `SV01`, `SV02`, `SV03`; API cũng tự tạo bạn đọc nếu nhận mã mới.
- `Books`: 12 đầu sách, bao gồm hai đầu sách hết bản để kiểm thử tình huống `Rejected`.
- `Reservations`: các trạng thái `Pending`, `Reserved`, `Rejected`, `Borrowed`, `Returned`.

Database được lưu tại `data/library.db`. Không commit file DB; khi khởi động lần đầu ứng dụng sẽ tạo schema và nạp dữ liệu mẫu. Với database cũ, ứng dụng bổ sung các đầu sách/bạn đọc mẫu còn thiếu và tạo bảng outbox nếu chưa có.

## API

| Phương thức | Đường dẫn | Mô tả |
|---|---|---|
| `GET` | `/books?keyword=` | Danh mục sách; tìm theo tên, tác giả hoặc ISBN, không phân biệt hoa thường |
| `GET` | `/books/{id}` | Chi tiết sách |
| `GET` | `/users` | Danh sách bạn đọc |
| `POST` | `/reservations` | Tạo phiếu `Pending` và xếp message vào outbox |
| `GET` | `/reservations/{id}` | Trạng thái phiếu, gồm tên sách |
| `GET` | `/users/{userId}/reservations?status=` | Phiếu của bạn đọc, kèm tên sách và lọc trạng thái tùy chọn |
| `PUT` | `/reservations/{id}/borrow` | Chuyển `Reserved` → `Borrowed` |
| `PUT` | `/reservations/{id}/return` | Chuyển `Reserved` hoặc `Borrowed` → `Returned`, hoàn bản sách |

Ví dụ gửi yêu cầu:

```json
{
  "userId": "SV01",
  "bookId": 1
}
```

Có thể thêm `fullName` và `email` khi gửi mã bạn đọc chưa tồn tại.

## Chạy bằng Docker Compose

Cần cài Docker Desktop và bật Docker Engine. Tại thư mục gốc:

```powershell
docker compose up -d --build
```

- Web và API: http://localhost:5000
- RabbitMQ Management: http://localhost:15672 (`guest` / `guest`)

Dừng các dịch vụ:

```powershell
docker compose down
```

Dữ liệu SQLite được giữ trong `data/` sau khi dừng container.

## Kiểm thử chịu lỗi khi Worker tạm dừng

Kịch bản này xác nhận API vẫn ghi phiếu `Pending` vào SQLite và outbox khi Worker dừng; sau khi Worker khởi động lại, message trong RabbitMQ được xử lý thành `Reserved` hoặc `Rejected`.

```powershell
docker compose stop reservation-worker

$body = @{ userId = "SV01"; bookId = 1 } | ConvertTo-Json
$created = Invoke-RestMethod -Method Post `
  -Uri "http://localhost:5000/reservations" `
  -ContentType "application/json" -Body $body
$id = $created.id
Invoke-RestMethod -Uri "http://localhost:5000/reservations/$id"

docker compose start reservation-worker
for ($i = 0; $i -lt 30; $i++) {
  $reservation = Invoke-RestMethod -Uri "http://localhost:5000/reservations/$id"
  if ($reservation.status -ne "Pending") { break }
  Start-Sleep -Seconds 1
}
$reservation.status
```

Kết quả cuối là `Reserved` nếu còn bản sách hoặc `Rejected` nếu sách đã hết. Có thể kiểm thử nhánh từ chối bằng `bookId = 3` (đầu sách mẫu đã hết bản).

## Build và chạy cục bộ

Cần .NET 10 SDK. Tại thư mục gốc:

```powershell
dotnet build .\DistributedLibrarySystem.slnx
dotnet run --project .\src\LibraryApi\LibraryApi.csproj
dotnet run --project .\src\ReservationWorker\ReservationWorker.csproj
```

Để xử lý đặt mượn khi chạy cục bộ, RabbitMQ phải hoạt động tại `localhost:5672`. Có thể khởi động riêng broker bằng Docker:

```powershell
docker compose up rabbitmq
```

API nhận cấu hình qua biến môi trường `ConnectionStrings__DefaultConnection`, `RabbitMQ__Host`, `RabbitMQ__Port` và `RabbitMQ__QueueName`; nếu không đặt, API mặc định dùng `data/library.db` và RabbitMQ tại `localhost:5672` với queue `book_reservations`. Worker nhận `CONNECTION_STRING`, `RABBITMQ_HOST`, `RABBITMQ_PORT` và `RABBITMQ_QUEUE` (hoặc dùng giá trị dự phòng trong `src/ReservationWorker/appsettings.json`). Compose đặt host RabbitMQ là service `rabbitmq`, DB là `/app/data/library.db`, và cổng API là `5000`.

## Lịch sử Git gợi ý cho bài tập

Nếu cần trình bày tiến độ theo các giai đoạn, hãy tạo commit riêng theo trình tự dưới đây. Không nên viết lại lịch sử Git hiện có:

1. `chore: initialize .NET 10 solution and project structure`
2. `feat(api): add SQLite entities, seed data, and REST endpoints`
3. `feat(messaging): add RabbitMQ outbox and retry publishing`
4. `feat(worker): process reservations with acknowledgements and idempotency`
5. `feat(web): add offline Vietnamese library interface`
6. `docs(docker): add Compose deployment and project guide`
