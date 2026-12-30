# Tài liệu GomViec (JobAggregatorMVP)

Bắt đầu từ [SPEC.md](SPEC.md). Đó là đặc tả tổng quát và là nguồn sự thật về nghiệp vụ. Các tài liệu còn lại đi sâu vào một phần.

## Bản đồ tài liệu

| Nhóm | Tài liệu | Dùng khi |
| :--- | :--- | :--- |
| Đặc tả | [SPEC.md](SPEC.md) | Cần biết hệ thống làm gì, ai được làm gì, hạn mức và dữ liệu. |
| Kế hoạch | [status-and-roadmap.md](status-and-roadmap.md) | Tài liệu kế hoạch duy nhất: đã xong gì, còn kiểm tra gì trước phát hành, vấn đề nào còn mở, làm gì tiếp. |
| Kiến trúc | [architecture/facebook-scrape-flow.md](architecture/facebook-scrape-flow.md) | Cần hiểu luồng cào Facebook từng bước. |
| | [architecture/google-oauth-setup.md](architecture/google-oauth-setup.md) | Cấu hình đăng nhập Google với Cognito. |
| | [architecture/admin-account-status-api.md](architecture/admin-account-status-api.md) | Hợp đồng API khóa và mở khóa tài khoản. |
| | [architecture/well-architected.md](architecture/well-architected.md) | Tự đánh giá kiến trúc AWS theo 6 trụ cột Well-Architected. |
| | [architecture/cost-estimate.md](architecture/cost-estimate.md) | Chi phí hằng tháng ước tính và các đánh đổi để giảm chi phí. |
| | [architecture/diagrams/aws-architecture.drawio](architecture/diagrams/aws-architecture.drawio) | Sơ đồ kiến trúc AWS, mở và sửa bằng draw.io (bản PNG cùng thư mục). |
| | [adr/](adr/README.md) | Quyết định kiến trúc và lý do (queue, polling, NAT, Lambda, RDS, secret, migration, observability, cache, Clean Architecture). |
| Vận hành | [operations/local-development.md](operations/local-development.md) | Chạy và debug ở máy cá nhân. |
| | [operations/release-guide.md](operations/release-guide.md) | Thứ tự triển khai các stack, cảnh báo, giới hạn, CI/CD. |
| | [operations/runbooks.md](operations/runbooks.md) | Xử lý từng alarm: DLQ, lỗi Lambda, rollback, khôi phục RDS, đổi secret. |
| | [operations/slo.md](operations/slo.md) | Mục tiêu dịch vụ, RPO và RTO. |
| | [operations/apply-by-email-setup.md](operations/apply-by-email-setup.md) | Bật ứng tuyển qua email: OAuth Gmail, KMS, bucket CV, hướng MCP. |
| Frontend | [../job-aggregator-ui/ARCHITECTURE.md](../job-aggregator-ui/ARCHITECTURE.md) | Cấu trúc code Angular. |
| Bản Word | [submission/](submission) | Bản SRS đã nộp (v2.2). Giữ nguyên, không sửa. |

## Quy ước

- **Một nguồn sự thật.** Hành vi nghiệp vụ chỉ mô tả đầy đủ ở SPEC. Tài liệu khác dẫn về mã yêu cầu (ví dụ `QUOTA-03`) thay vì chép lại.
- **Cập nhật cùng code.** Pull request đổi hành vi phải sửa SPEC trong cùng pull request.
- **Code là bằng chứng.** Khi tài liệu và code khác nhau, sửa tài liệu.
- **Tên file** viết thường, nối bằng dấu gạch ngang, tiếng Anh. Nội dung viết tiếng Việt.
- **Liên kết** dùng đường dẫn tương đối. Không dùng `file:///` hay đường dẫn tuyệt đối của máy.
- **Một file kế hoạch.** Kế hoạch mới, việc đã xong và ý tưởng đều ghi vào `status-and-roadmap.md`; không tạo file kế hoạch riêng. Tài liệu hết hiệu lực thì xóa, lịch sử còn trong git.
