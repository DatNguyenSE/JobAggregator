# Runbook vận hành

Mỗi mục ứng với một alarm hoặc một tình huống hay gặp. Lệnh dùng AWS CLI ở region `ap-southeast-1`; `<stack>` là `job-aggregator-dev` hoặc `job-aggregator-prod`. Dashboard của stack: Output `DashboardUrl`. Các truy vấn Logs Insights đã lưu nằm ở **CloudWatch → Logs Insights → Saved queries → `<stack>/...`**.

## 1. DLQ có message (`*-dlq-not-empty`)
Message đã lỗi 3 lần và nằm trong `ScrapingDeadLetterQueue` hoặc `AIProcessingDeadLetterQueue`.
1. Xem nội dung để lấy `RunId`:
   ```bash
   aws sqs receive-message --queue-url <url DLQ> --max-number-of-messages 1 --visibility-timeout 0
   ```
2. Chạy truy vấn `<stack>/run-timeline` với `RunId` đó để xem bước nào lỗi và vì sao.
3. Sửa nguyên nhân: deploy bản vá, khóa Apify hết hạn, quyền Bedrock, DB không kết nối được…
4. Đưa message về queue gốc: console SQS → DLQ → **Start DLQ redrive**, hoặc:
   ```bash
   aws sqs start-message-move-task --source-arn <arn DLQ>
   ```
5. Nếu không cần xử lý lại (ví dụ lượt đã được đóng), xóa message bằng **Purge** trên DLQ.

## 2. Lambda lỗi (`*-errors`) hoặc API trả 5XX (`api-5xx`)
1. Chạy truy vấn `<stack>/errors` cho khoảng thời gian của alarm.
2. Lỗi ngay sau một lần deploy: với prod, CodeDeploy đã tự rollback nếu alarm bật trong lúc canary chạy. Nếu không, xem mục 5.
3. Lỗi kết nối DB (`Npgsql`, `timeout`): kiểm tra alarm `db-connections-high` và trạng thái RDS. Nếu Lambda trong VPC không gọi được dịch vụ bên ngoài, xem mục 7.

## 3. Lambda bị throttle (`*-throttles`)
Tài khoản chạm giới hạn chạy đồng thời. Kiểm tra quota **Lambda → Concurrent executions** trong Service Quotas và gửi yêu cầu tăng. Trong lúc chờ, giảm `MaximumConcurrency` của hai trigger SQS. Message vẫn nằm trong queue, không mất.

## 4. Lượt cào bị kẹt
Lượt ở `pending`, `scraping` hoặc `processing` quá 20 phút bị đặt `failed` ở hai chỗ: khi bất kỳ ai tạo lượt mới, và khi `StaleRunSweepFunction` chạy. Sweep chạy theo một lịch một lần dùng chung (`stale-run-sweep` trong schedule group mang tên stack): mỗi lượt mới dời lịch sang 1 giờ sau, còn sweep tự hẹn lại 1 giờ nếu vẫn còn lượt đang chạy. Không có lượt nào thì sweep không chạy. Muốn chạy ngay:
```bash
aws lambda invoke --function-name <StaleRunSweepFunction> out.json && cat out.json
```
Lượt dừng vì hết thời gian xử lý được tự xử lý tiếp tối đa 3 lần (`SCRAPE_MAX_CONTINUATIONS`). Sau đó chủ lượt bấm **Xử lý lại** nếu dữ liệu gốc còn (30 ngày).

## 5. Rollback một bản deploy
- **User API (prod):** CodeDeploy chuyển 10% request sang bản mới trong 5 phút và tự quay lại khi `user-api-errors` hoặc `api-5xx` bật. Quay lại tay: console CodeDeploy → deployment đang chạy → **Stop and roll back**.
- **Cả stack:** deploy lại commit trước đó. Chạy lại workflow **Deploy** trên commit đó (Actions → Deploy → Run workflow), hoặc checkout commit đó rồi `sam build && sam deploy --config-env <env>`.
- **Stack kẹt ở `UPDATE_ROLLBACK_FAILED`:** console CloudFormation → **Continue update rollback**, bỏ qua tài nguyên đã bị xóa tay nếu được hỏi.
- **Migration:** chỉ thêm, không xóa trong cùng một bản (cột hay bảng bị bỏ được xóa ở bản sau). Nhờ vậy code cũ chạy được trên schema mới và rollback code không cần rollback DB. Nếu migration làm hỏng dữ liệu, khôi phục từ snapshot `<stack>-pre-migration-*` (mục 6).

## 6. Khôi phục RDS
Không ghi đè instance đang chạy. Khôi phục ra một instance mới, kiểm tra, rồi mới chuyển ứng dụng sang.
1. Theo thời điểm (trong `BackupRetentionDays`, mặc định 7 ngày):
   ```bash
   aws rds restore-db-instance-to-point-in-time --source-db-instance-identifier job-aggregator-prod \
     --target-db-instance-identifier job-aggregator-prod-restore --restore-time 2026-12-20T10:00:00Z \
     --db-subnet-group-name <subnet group của stack DB> --vpc-security-group-ids <DatabaseSecurityGroupId> --no-publicly-accessible
   ```
   Hoặc từ snapshot: `aws rds restore-db-instance-from-db-snapshot --db-snapshot-identifier <snapshot> ...` với cùng các tham số mạng.
2. Kiểm tra dữ liệu bằng CloudShell trong VPC (mục 8).
3. Chuyển ứng dụng: sửa `host` trong secret `job-aggregator/prod/db-app` sang endpoint mới, rồi deploy lại stack app để function mới đọc secret.
4. Ghi lại thời gian từ lúc bắt đầu tới lúc ứng dụng chạy lại (RTO) và mốc dữ liệu khôi phục được (RPO) vào [SLO](slo.md).

## 7. Lambda trong VPC không ra được Internet, hoặc AI Processor lỗi
**Lambda trong VPC** (User API, Sweep, Migration) ra ngoài bằng IPv6 qua egress-only internet gateway ([ADR 0008](../adr/0008-ipv6-egress-and-fargate-processor.md)). Dấu hiệu: timeout khi gọi Secrets Manager, SQS, KMS, Cognito hoặc Gmail. Kiểm tra lần lượt:
1. Route table của app subnet có `::/0` tới egress-only internet gateway.
2. Function có `Ipv6AllowedForDualStack` và biến `USE_IPV6_EGRESS=true`.
3. Dịch vụ có IPv6: `nslookup -type=AAAA <tên miền>`. SQS và KMS dùng tên `*.api.aws`. Dịch vụ chỉ có IPv4 thì không gọi được từ VPC: thêm interface endpoint cho riêng nó.

**AI Processor trên Fargate** (alarm `ai-processor-failed`): mở execution lỗi của state machine `<stack>-ai-processor` để xem lý do task dừng, rồi đọc log group `/aws/ecs/<stack>/ai-processor` theo RunId. Task không khởi động được (không kéo được image, hết capacity) thì kiểm tra tham số SSM `/job-aggregator/ai-processor-image` trỏ tới một image có trong ECR. Sửa xong thì chạy lại lượt từ giao diện.

## 8. Truy cập database bằng tay
RDS không có địa chỉ công khai. Dùng **CloudShell → Actions → Create VPC environment**, chọn VPC của `job-aggregator-network`, app subnet và `LambdaSecurityGroupId`. Lấy mật khẩu từ Secrets Manager (`job-aggregator/prod/db-app` cho đọc ghi dữ liệu, secret do RDS quản lý cho owner), rồi `psql "host=<endpoint> dbname=jobaggregator user=jobagg_app sslmode=require"`.

## 9. Đổi secret
| Secret | Cách đổi | Có hiệu lực khi |
|---|---|---|
| Owner RDS (do RDS quản lý) | RDS tự xoay vòng 7 ngày một lần | Ngay: migration đọc secret mỗi lần chạy |
| `job-aggregator/<env>/db-app` | Sinh mật khẩu mới trong secret, chạy `scripts/migrate-database.sh <stack>` (đặt lại mật khẩu role), rồi deploy lại stack app | Function mới đọc secret lúc khởi động |
| Apify, Gmail, Google | Cập nhật giá trị trong Secrets Manager, deploy lại stack app | Như trên |
| `<stack>/origin-verify` | Cập nhật giá trị, deploy lại stack app (CloudFront và User API đọc cùng secret) | Sau khi CloudFront cập nhật xong, vài phút |

## 10. Chi phí bất thường
Email từ AWS Budgets (`<stack>-monthly-cost`) hoặc Cost Anomaly Detection (`job-aggregator-daily`): mở **Cost Explorer**, nhóm theo *Service* và lọc tag `Project=JobAggregator`. Nguyên nhân hay gặp: Bedrock (nhiều lượt Facebook), log CloudWatch tăng đột biến, NAT chuyển nhiều dữ liệu.
