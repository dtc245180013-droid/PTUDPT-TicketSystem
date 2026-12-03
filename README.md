# Đề tài 03 - Hệ thống đặt vé sự kiện phân tán (.NET 10)

Hệ thống đặt vé sự kiện áp dụng kiến trúc hướng sự kiện bất đồng bộ với **ASP.NET Core Minimal API**, **RabbitMQ**, **Background Worker**, **PostgreSQL** và **Docker Compose**.

## Kiến trúc hệ thống

```text
Client -> Ticket API -> RabbitMQ -> Booking Worker -> PostgreSQL
               |                                          ^
               +----------------> PostgreSQL <------------+
```

## Kế hoạch thực hiện (8 tuần)

- **Tuần 1:** Khởi tạo solution, domain models (`Event`, `Booking`, `BookingStatus`) và contracts dùng chung.
- **Tuần 2:** Thiết lập PostgreSQL (EF Core), seed dữ liệu và API tra cứu sự kiện (`GET /events`, `GET /events/{id}`).
- **Tuần 3:** Hiện thực các API đặt vé (`POST /bookings`, `GET /bookings/{id}`, `GET /users/{userId}/bookings`) và validation.
- **Tuần 4:** Tích hợp RabbitMQ Publisher trong Ticket API với cơ chế phục hồi kết nối.
- **Tuần 5:** Xây dựng Booking Worker xử lý xác nhận/từ chối vé bất đồng bộ và cập nhật tồn kho an toàn.
- **Tuần 6:** Xây dựng Console Client tương tác và theo dõi trạng thái xử lý đặt vé.
- **Tuần 7:** Viết Dockerfile cho từng service và `docker-compose.yml` chạy toàn hệ thống.
- **Tuần 8:** Bổ sung tính năng mở rộng (Retry/DLQ, Idempotent consumer, Correlation ID, Health check), kiểm thử tự động và hoàn thiện tài liệu.
