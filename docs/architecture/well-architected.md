# Tự đánh giá theo AWS Well-Architected

Kiến trúc không cố đạt mọi tiêu chí. Thứ tự ưu tiên dưới đây là lựa chọn có chủ đích cho một MVP do một người vận hành; mỗi đánh đổi có ADR trong [`docs/adr/`](../adr/README.md).

| Trụ cột | Ưu tiên | Đã làm | Chấp nhận chưa làm |
|---|---|---|---|
| Bảo mật | Cao nhất | RDS private, hai login DB, secret đọc lúc chạy, API chỉ nhận request qua CloudFront, OIDC cho CI, CloudTrail, Access Analyzer | WAF, xoay vòng tự động login ứng dụng |
| Vận hành | Cao | IaC cho mọi stack, CI/CD có duyệt prod, canary tự rollback, alarm có runbook, log JSON theo `RunId`, dashboard, trace và log qua OTLP sang Grafana (bật bằng tham số) | Alarm theo SLO, metric riêng cho kết quả lượt cào |
| Chi phí | Cao | Serverless, arm64, không NAT (IPv6 egress), RDS Single-AZ, log và dữ liệu gốc hết hạn sau 30 ngày, Budgets, Cost Anomaly Detection | Savings Plans (chưa có tải ổn định) |
| Độ tin cậy | Vừa | SQS + DLQ, retry, sweep lượt kẹt, xử lý tiếp khi hết thời gian, backup 7 ngày, snapshot trước migration | Multi-AZ |
| Hiệu năng | Thấp | Throttling, `MaximumConcurrency`, pool kết nối nhỏ, cache nhãn nghề trong bộ nhớ ([ADR 0010](../adr/0010-hybrid-cache-in-memory.md)) | Giảm cold start (SnapStart), RDS Proxy |
| Bền vững | Đi kèm | arm64, scale về 0, lifecycle S3 | |

## Bảo mật
- **Mạng:** RDS trong data subnet không có route ra internet; security group chỉ cho Lambda và task AI Processor vào cổng 5432. Lambda trong VPC ra ngoài bằng IPv6 qua egress-only internet gateway và chỉ mở 443 và 5432; task Fargate có IPv4 public nhưng không có cổng vào nào ([`infra/network.yaml`](../../infra/network.yaml)).
- **Danh tính:** Cognito với MFA tùy chọn, token truy cập 15 phút. CI dùng OIDC, chỉ tin hai environment `dev` và `prod` của repo; quyền tạo tài nguyên nằm ở role của CloudFormation ([`infra/ci-bootstrap.yaml`](../../infra/ci-bootstrap.yaml)).
- **Secret:** không có giá trị nào trong template hay cấu hình Lambda ([ADR 0006](../adr/0006-runtime-secrets.md)). Login DB của ứng dụng không có quyền đổi schema ([ADR 0005](../adr/0005-rds-single-az.md)).
- **Bề mặt API:** CloudFront thêm header bí mật; User API từ chối request thiếu header, nên gọi thẳng URL API Gateway bị chặn. Throttling 20 request mỗi giây, burst 40.
- **Dữ liệu:** mọi bucket chặn truy cập công khai và mã hóa; RDS mã hóa; token Gmail mã hóa bằng KMS với encryption context theo tài khoản.
- **Phát hiện:** CloudTrail mọi region, IAM Access Analyzer, gitleaks quét toàn bộ lịch sử ở mỗi lần push, Dependabot ([`infra/account-baseline.yaml`](../../infra/account-baseline.yaml)).

## Vận hành
- **Thay đổi:** mỗi push chạy CI (build, toàn bộ kiểm thử trên Postgres riêng, lint, Checkov, gitleaks). Merge vào `main` tự deploy `dev`; `prod` cần người duyệt. User API ở prod dùng canary 10% trong 5 phút, tự rollback theo alarm.
- **Database:** migration chạy trong VPC sau mỗi deploy, có snapshot trước khi áp ([ADR 0007](../adr/0007-migration-function.md)).
- **Quan sát:** dashboard một trang, log JSON có `RunId`, ba truy vấn Logs Insights đã lưu, alarm gửi email cho DLQ, lỗi, throttle, 5XX và RDS. Mỗi alarm có mục trong [runbook](../operations/runbooks.md). Mục tiêu dịch vụ ở [SLO](../operations/slo.md). Khi đặt tham số `OtlpEndpoint`, mỗi request và mỗi lượt cào còn là một trace đi qua API, hai queue, Data Fetcher và AI Processor, và log được gửi kèm mã trace sang Grafana ([ADR 0009](../adr/0009-observability-otlp.md)).

## Độ tin cậy
- **Lỗi tạm thời:** SQS thử lại 3 lần, rồi đưa vào DLQ (có alarm, redrive được).
- **Function chết giữa chừng:** lượt kẹt quá 20 phút bị đóng khi có người tạo lượt mới, và bởi sweep chạy 1 giờ sau lượt mới nhất (mỗi lượt mới dời lịch, không chạy khi không có lượt nào).
- **Giới hạn 15 phút của Lambda:** xử lý tiếp tự động tối đa 3 lần ([ADR 0004](../adr/0004-lambda-not-fargate.md)). Ở prod AI Processor chạy Fargate, Step Functions thử lại task lỗi 2 lần ([ADR 0008](../adr/0008-ipv6-egress-and-fargate-processor.md)).
- **Mất dữ liệu:** point-in-time restore 7 ngày (RPO 5 phút), snapshot trước migration, `DeletionProtection`.
- **Điểm lỗi đơn đã biết:** RDS Single-AZ ([ADR 0005](../adr/0005-rds-single-az.md)). NAT instance đã bỏ ([ADR 0008](../adr/0008-ipv6-egress-and-fargate-processor.md)).

## Chi phí
Chi phí cố định của prod khoảng 20–27 USD mỗi tháng, chủ yếu là RDS ([ước tính chi phí](cost-estimate.md)). Môi trường dev không có VPC và RDS.

## Cần làm khi đã deploy
| Việc | Lý do cần hệ thống thật |
|---|---|
| Thử alarm và email (kế hoạch 0.3) | Cần topic SNS và alarm đã tạo |
| Thử canary bằng một bản cố ý lỗi (2.5) | Cần CodeDeploy và lưu lượng |
| Power Tuning bộ nhớ Lambda (4.3) | Cần đo trên function thật |
| Diễn tập khôi phục RDS, đo RTO và RPO (4.4) | Cần instance và backup thật |
| Đo cold start (4.5) | Cần log `Init Duration` thật |

## Vấn đề đã biết
Tự rà soát ngày 2026-12-21, theo cách một người phỏng vấn CloudOps hoặc một buổi Well-Architected Review sẽ hỏi. Mã ở đầu dòng: R độ tin cậy, S bảo mật, O vận hành, P hiệu năng, C chi phí.

### Nên sửa trước khi đưa prod cho người dùng thật
| Mã | Vấn đề | Cách sửa |
|---|---|---|
| O1 | Chưa deploy lần nào: các stack, pipeline, migration và canary chưa chạy trên AWS | Deploy `dev`, chạy các việc ở mục "Cần làm khi đã deploy" |
| R2 | Sweep đo 20 phút từ lúc tạo lượt, tính cả thời gian chờ trong queue. Khi nhiều lượt cùng lúc (`MaximumConcurrency` 3 và 2), lượt đang chờ bị đặt `failed`, rồi worker vẫn xử lý và đổi trạng thái lần nữa | Worker ghi mốc hoạt động khi nhận message và khi có tiến độ; sweep tính từ mốc đó |
| R3 | Đã xử lý trong code: bỏ NAT, Lambda trong VPC ra ngoài bằng IPv6 ([ADR 0008](../adr/0008-ipv6-egress-and-fargate-processor.md)). Còn lại: chưa kiểm chứng trên AWS | Sau lần deploy đầu, thử Secrets Manager, SQS, KMS, Cognito, Gmail và một lượt Facebook |
| S4 | ImageSharp 2.1.13 có 3 lỗ hổng mức cao (GHSA-j3p4-wp97-rph4, GHSA-j9gm-c75j-xc9q, GHSA-jjfr-hcj7-qf5w), bản vá chỉ có ở 3.2.0. Code chỉ đọc JPEG/PNG từ CDN Facebook và ghi JPEG, nên khó khai thác, nhưng máy quét vẫn báo. Đã thử ngày 29/12/2026: bản 3.2.1 không build nếu thiếu khóa giấy phép Six Labors (`SixLaborsLicenseKey`); bản 3.1.x build được nhưng vẫn dính lỗ hổng | Xin khóa Six Labors (bản Community miễn phí, phải đăng ký) rồi nâng lên 3.2+, hoặc đổi thư viện |
| S5 | Throttling 20 request mỗi giây là giới hạn chung của cả stage: một client gọi dồn chiếm hết cho mọi người; khoảng 30 người cùng theo dõi lượt cào là chạm trần | Giới hạn theo IP bằng WAF rate-based rule, tách mức theo route |
| S6 | Role thực thi của CloudFormation có `AdministratorAccess` | Chính sách theo đúng dịch vụ template dùng, kèm permissions boundary |
| O7 | Đã xử lý trong code: mọi project chạy .NET 10, runtime Lambda là `dotnet10`, image worker dùng `aspnet:10.0`. Còn lại: chưa deploy bản này lên AWS | Deploy dev, rồi chạy các luồng chính: cold start của User API, migration, một lượt cào mỗi nguồn |

### Nên làm để đạt mức chuyên nghiệp
| Mã | Vấn đề | Cách sửa |
|---|---|---|
| O8 | Dev và prod chung một tài khoản: chung hạn mức Lambda (tài khoản mới khoảng 10), chung VPC. Dev chạy tải có thể làm prod bị throttle | Hai tài khoản qua AWS Organizations |
| O9 | Pipeline build lại cho prod thay vì dùng đúng gói đã chạy ở dev, và không có smoke test giữa dev và prod | `sam package` một lần, deploy cùng gói; thêm bước gọi thử API sau khi deploy dev |
| O10 | Có SLO nhưng không có alarm theo SLO: không có alarm độ trễ p95, không có alarm cho tỷ lệ lượt cào thành công. Đã xử lý một phần trong code: mỗi lượt kết thúc ghi một dòng log `Run <id> closed as <status>` có trường `Status`, `StopReason`, `Platform`, và span `scrape.process` mang cùng kết quả, nên tỷ lệ này đã đếm được bằng truy vấn | Alarm `Latency` p95, metric tùy chỉnh (Embedded Metric Format) cho kết quả lượt |
| O11 | Unit test chỉ phủ khoảng 6% số dòng; logic có DB nằm trong các check tích hợp nhưng không đo coverage; frontend chưa có test end-to-end | Thêm unit test cho phần còn lại, đo coverage cả check tích hợp, Playwright cho luồng chính |
| O12 | Không có tracing; log của User API chưa có mã request. Đã xử lý trong code: không còn `Console.WriteLine`, mã nghiệp vụ ghi log qua `ILogger` (Lambda logger trên Lambda, JSON một dòng trên Fargate) nên lỗi có `level` = `ERROR` và hiện trong truy vấn `<stack>/errors`. Tracing có bằng OpenTelemetry, tắt theo mặc định ([ADR 0009](../adr/0009-observability-otlp.md)); khi bật, log gửi sang Grafana có mã trace của request. Còn lại: log trên CloudWatch của User API vẫn chưa có mã request; chưa kiểm chứng định dạng log và tracing trên AWS | Đặt `OtlpEndpoint` cho một môi trường rồi xem một lượt cào trong Tempo; sau lần deploy tới, chạy một lượt lỗi và xem truy vấn `<stack>/errors` |
| S13 | Credential cũ từng nằm trong lịch sử git công khai và chưa được đổi; ref của PR #1 và #2 vẫn giữ commit cũ | Đổi mật khẩu, thu hồi khóa, nhờ GitHub Support xóa ref |

### Nhỏ
| Mã | Vấn đề | Cách sửa |
|---|---|---|
| S14 | Kết nối DB dùng TLS nhưng không kiểm chứng chứng chỉ (security group đã chỉ mở 443 và 5432) | `SslMode=VerifyFull` với CA bundle của RDS |
| S15 | CloudFront chưa gửi `Content-Security-Policy` | Thêm CSP vào response headers policy |
| R16 | Bucket CV không bật versioning: xóa nhầm là mất | Bật versioning và lifecycle cho bản cũ |

Các lựa chọn đã có ADR và vẫn sẽ bị hỏi: RDS Single-AZ ([0005](../adr/0005-rds-single-az.md)), IPv6 thay NAT ([0008](../adr/0008-ipv6-egress-and-fargate-processor.md)), không dùng RDS Proxy và WAF (chi phí ở quy mô MVP), polling thay WebSocket ([0002](../adr/0002-polling-instead-of-websocket.md)).
