# 0005. RDS PostgreSQL Single-AZ, private, hai login

Trạng thái: đã chấp nhận (2026-12-20).

## Bối cảnh
Ứng dụng dùng EF Core với PostgreSQL. Lượng dữ liệu và truy cập ở mức MVP. Mục tiêu khôi phục: mất tối đa 5 phút dữ liệu, dừng tối đa 2 giờ ([SLO](../operations/slo.md)).

## Phương án
| Phương án | Chi phí (ước tính) | Nhận xét |
|---|---|---|
| **RDS `db.t4g.micro` Single-AZ** | 15–20 USD mỗi tháng | Backup tự động, point-in-time restore; AZ lỗi thì DB dừng |
| RDS Multi-AZ | Khoảng gấp đôi | Chuyển sang standby trong 1–2 phút |
| Aurora Serverless v2 | Tối thiểu 0,5 ACU chạy liên tục, thường đắt hơn ở tải thấp | Tự mở rộng |
| PostgreSQL hosted ngoài AWS | Có gói miễn phí | Phải mở ra internet; không nằm trong IaC và giám sát của AWS |

## Quyết định
RDS Single-AZ trong data subnet không có route ra internet (`infra/database.yaml`): mã hóa, `PubliclyAccessible: false`, backup 7 ngày, `DeletionProtection`, snapshot khi xóa hoặc thay thế, tự nới dung lượng tới 100 GiB. Chỉ security group của Lambda vào được cổng 5432. Hai login: owner do RDS quản lý mật khẩu và tự xoay vòng, chỉ migration dùng; login ứng dụng chỉ có quyền đọc ghi dữ liệu, không đổi được schema. Tham số `MultiAZ` có sẵn để bật sau.

## Hệ quả
- Một sự cố AZ làm DB dừng cho tới khi khôi phục ra instance mới ([runbook mục 6](../operations/runbooks.md#6-khôi-phục-rds)).
- Lỗi code ở ứng dụng không xóa được bảng, vì login ứng dụng không có quyền DDL.
- **Xem lại khi** cần dừng dưới vài phút: đổi `MultiAZ=true` (không đổi code).
