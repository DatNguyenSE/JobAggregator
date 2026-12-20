# Tự đánh giá theo AWS Well-Architected

Kiến trúc không cố đạt mọi tiêu chí. Thứ tự ưu tiên dưới đây là lựa chọn có chủ đích cho một MVP do một người vận hành; mỗi đánh đổi có ADR trong [`docs/adr/`](../adr/README.md).

| Trụ cột | Ưu tiên | Đã làm | Chấp nhận chưa làm |
|---|---|---|---|
| Bảo mật | Cao nhất | RDS private, hai login DB, secret đọc lúc chạy, API chỉ nhận request qua CloudFront, OIDC cho CI, CloudTrail, Access Analyzer | WAF, xoay vòng tự động login ứng dụng |
| Vận hành | Cao | IaC cho mọi stack, CI/CD có duyệt prod, canary tự rollback, alarm có runbook, log JSON theo `RunId`, dashboard | Tracing phân tán (X-Ray) |
| Chi phí | Cao | Serverless, arm64, NAT instance, RDS Single-AZ, log và dữ liệu gốc hết hạn sau 30 ngày, Budgets, Cost Anomaly Detection | Savings Plans (chưa có tải ổn định) |
| Độ tin cậy | Vừa | SQS + DLQ, retry, sweep lượt kẹt, xử lý tiếp khi hết thời gian, backup 7 ngày, snapshot trước migration | Multi-AZ, NAT dự phòng |
| Hiệu năng | Thấp | Throttling, `MaximumConcurrency`, pool kết nối nhỏ | Giảm cold start (SnapStart), RDS Proxy |
| Bền vững | Đi kèm | arm64, scale về 0, lifecycle S3 | |

## Bảo mật
- **Mạng:** RDS trong data subnet không có route ra internet; security group chỉ cho Lambda vào cổng 5432. NAT instance không mở cổng nào từ internet và dùng IMDSv2 ([`infra/network.yaml`](../../infra/network.yaml)).
- **Danh tính:** Cognito với MFA tùy chọn, token truy cập 15 phút. CI dùng OIDC, chỉ tin hai environment `dev` và `prod` của repo; quyền tạo tài nguyên nằm ở role của CloudFormation ([`infra/ci-bootstrap.yaml`](../../infra/ci-bootstrap.yaml)).
- **Secret:** không có giá trị nào trong template hay cấu hình Lambda ([ADR 0006](../adr/0006-runtime-secrets.md)). Login DB của ứng dụng không có quyền đổi schema ([ADR 0005](../adr/0005-rds-single-az.md)).
- **Bề mặt API:** CloudFront thêm header bí mật; User API từ chối request thiếu header, nên gọi thẳng URL API Gateway bị chặn. Throttling 20 request mỗi giây, burst 40.
- **Dữ liệu:** mọi bucket chặn truy cập công khai và mã hóa; RDS mã hóa; token Gmail mã hóa bằng KMS với encryption context theo tài khoản.
- **Phát hiện:** CloudTrail mọi region, IAM Access Analyzer, gitleaks quét toàn bộ lịch sử ở mỗi lần push, Dependabot ([`infra/account-baseline.yaml`](../../infra/account-baseline.yaml)).

## Vận hành
- **Thay đổi:** mỗi push chạy CI (build, toàn bộ kiểm thử trên Postgres riêng, lint, Checkov, gitleaks). Merge vào `main` tự deploy `dev`; `prod` cần người duyệt. User API ở prod dùng canary 10% trong 5 phút, tự rollback theo alarm.
- **Database:** migration chạy trong VPC sau mỗi deploy, có snapshot trước khi áp ([ADR 0007](../adr/0007-migration-function.md)).
- **Quan sát:** dashboard một trang, log JSON có `RunId`, ba truy vấn Logs Insights đã lưu, alarm gửi email cho DLQ, lỗi, throttle, 5XX, RDS và NAT. Mỗi alarm có mục trong [runbook](../operations/runbooks.md). Mục tiêu dịch vụ ở [SLO](../operations/slo.md).

## Độ tin cậy
- **Lỗi tạm thời:** SQS thử lại 3 lần, rồi đưa vào DLQ (có alarm, redrive được).
- **Function chết giữa chừng:** sweep 15 phút đóng lượt kẹt quá 20 phút.
- **Giới hạn 15 phút của Lambda:** xử lý tiếp tự động tối đa 3 lần ([ADR 0004](../adr/0004-lambda-not-fargate.md)).
- **Mất dữ liệu:** point-in-time restore 7 ngày (RPO 5 phút), snapshot trước migration, `DeletionProtection`.
- **Điểm lỗi đơn đã biết:** RDS Single-AZ và một NAT instance ([ADR 0003](../adr/0003-nat-instance.md), [ADR 0005](../adr/0005-rds-single-az.md)).

## Chi phí
Chi phí cố định của prod khoảng 27–35 USD mỗi tháng, chủ yếu là RDS và NAT ([ước tính chi phí](cost-estimate.md)). Môi trường dev không có VPC và RDS.

## Cần làm khi đã deploy
| Việc | Lý do cần hệ thống thật |
|---|---|
| Thử alarm và email (kế hoạch 0.3) | Cần topic SNS và alarm đã tạo |
| Thử canary bằng một bản cố ý lỗi (2.5) | Cần CodeDeploy và lưu lượng |
| Power Tuning bộ nhớ Lambda (4.3) | Cần đo trên function thật |
| Diễn tập khôi phục RDS, đo RTO và RPO (4.4) | Cần instance và backup thật |
| Đo cold start (4.5) | Cần log `Init Duration` thật |
