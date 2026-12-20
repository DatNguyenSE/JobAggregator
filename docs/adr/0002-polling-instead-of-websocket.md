# 0002. Theo dõi lượt cào bằng polling, bỏ WebSocket

Trạng thái: đã chấp nhận (2026-12-20).

## Bối cảnh
Lượt cào chạy vài phút. Chỉ chủ lượt theo dõi, chậm vài giây vẫn chấp nhận được, và kết quả đã nằm trong PostgreSQL. Template từng có API Gateway WebSocket với hai Lambda connect/disconnect: `$connect` không xác thực, backend gửi `SEARCH_UPDATED` cho mọi kết nối, mỗi lần kết nối mở một kết nối DB, còn Angular không dùng WebSocket mà đã poll `GET /api/jobs/search/{requestId}`.

## Phương án
| Phương án | Giá (trang giá AWS) | Nhận xét |
|---|---|---|
| **Polling theo mẫu Asynchronous Request-Reply** | Request REST, khoảng 3,5 USD mỗi triệu | API trả `requestId`, client hỏi trạng thái. Không thêm dịch vụ |
| API Gateway WebSocket + Lambda, sửa lại | 1 USD mỗi triệu message + 0,25 USD mỗi triệu phút kết nối | Cần authorizer, nơi lưu kết nối, lọc theo người dùng |
| AWS AppSync Events | 1 USD mỗi triệu thao tác + 0,08 USD mỗi triệu phút kết nối | Quản lý kết nối và xác thực Cognito sẵn |

## Quyết định
Gỡ WebSocket (template, hai Lambda, bảng `WebSocketConnections`). Giữ polling, với nhịp 1,8 giây, giãn dần tới 5 giây khi tiến độ không đổi, và dừng khi tab ẩn.

## Hệ quả
- Ít tài nguyên và bỏ được một route không xác thực.
- Mỗi lần poll là một lần gọi Lambda và một truy vấn DB; giãn nhịp và dừng khi tab ẩn giữ số này thấp.
- **Xem lại khi** số người cùng chờ làm Lambda concurrency hoặc kết nối RDS chạm ngưỡng alarm, hoặc khi có tính năng cần server tự đẩy thông báo (ví dụ tin mới từ nhóm theo dõi). Khi đó dùng AppSync Events, với kênh theo id tài khoản nội bộ (tài khoản đã liên kết Google có hai `sub`), và giữ API REST để đọc trạng thái lúc mở trang.
