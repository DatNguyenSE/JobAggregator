# 0007. Chạy migration bằng một Lambda trong VPC

Trạng thái: đã chấp nhận (2026-12-20).

## Bối cảnh
Migration EF Core từng chạy bằng `dotnet ef database update` từ máy cá nhân. RDS giờ nằm trong private subnet, nên cả máy cá nhân lẫn runner GitHub không kết nối trực tiếp được.

## Phương án
| Phương án | Nhận xét |
|---|---|
| CodeBuild chạy trong VPC | Thêm một dự án CodeBuild, role và artifact `migrations bundle` |
| Bastion hoặc SSM port forwarding từ runner | Mở thêm đường vào VPC |
| **Lambda `MigrationFunction` trong VPC, dùng chung gói code với các function khác** | Không thêm hạ tầng; pipeline chỉ cần quyền `lambda:InvokeFunction` |

## Quyết định
`MigrationFunction` đọc login owner (secret do RDS quản lý) và login ứng dụng, áp migration, rồi tạo hoặc cập nhật role ứng dụng và cấp quyền dữ liệu. Mọi bước chạy lại được. `scripts/migrate-database.sh` gọi function ở chế độ `CheckOnly` trước; nếu có migration chờ thì tạo snapshot RDS rồi mới áp dụng. Workflow Deploy chạy script này sau `sam deploy`.

## Hệ quả
- Code mới chạy trước khi migration áp xong, nên migration phải tương thích ngược: thêm cột hoặc bảng trước, xóa ở bản sau.
- Mỗi lần áp migration có một snapshot `<stack>-pre-migration-*`. Snapshot thủ công không tự hết hạn: xóa snapshot cũ khi không cần.
- Migration lớn hơn 5 phút sẽ vượt timeout của function: tăng `Timeout` hoặc tách migration.
