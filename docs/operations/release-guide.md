# Hướng dẫn phát hành: từ local lên AWS

Đặc tả nghiệp vụ: [SPEC](../SPEC.md). Chạy local: [Chạy và debug ở local](local-development.md).

Cùng một mã nguồn chạy được ở hai chế độ. Hệ thống tự chọn chế độ dựa vào môi trường và biến cấu hình, không cần sửa C# khi chuyển.

## 1. So sánh hai chế độ

| Thành phần | Local (Development) | AWS (Production) | Cách hệ thống nhận biết |
| :--- | :--- | :--- | :--- |
| Xác thực | Cognito JWT. Token thử `dev-*` chỉ khi bật `Auth:EnableLocalDevTokens` | Cognito JWT Bearer | `app.Environment.IsDevelopment()` và cờ cấu hình |
| Điều phối cào | `Task.Run` trực tiếp trong tiến trình | `ScrapingQueue` (SQS) → `DataFetcherFunction` | `SCRAPING_QUEUE_URL` rỗng thì chạy trực tiếp |
| Xử lý AI | Gọi thẳng `AiJobProcessorService` sau khi cào | `AIProcessingQueue` → `AIProcessorFunction` | `AI_PROCESSING_QUEUE_URL` rỗng thì chạy trực tiếp |
| Dữ liệu gốc | Thư mục `temp-storage/raw-jobs/` | S3 `RawDataBucket` | `S3StorageService` tự chuyển sang đĩa khi lỗi S3 hoặc thiếu credentials |
| Giao diện | `ng serve` tại `localhost:4200` | S3 riêng tư + Amazon CloudFront | `environment.ts` (local), `environment.production.ts` (bản build production) |
| Cơ sở dữ liệu | PostgreSQL local | Amazon RDS for PostgreSQL | `ConnectionStrings:DefaultConnection` |

## 2. Hành vi theo chế độ

- **Token thử:** chỉ có ở Development và chỉ khi bật cờ. Ở Production, mọi request cần JWT hợp lệ từ Cognito. Danh sách token thử xem [mục 6 của hướng dẫn local](local-development.md#6-token-thử-cho-kiểm-thử-api).
- **Cào trực tiếp:** khi `SCRAPING_QUEUE_URL` rỗng, `JobCatalogService` chạy `DataFetcherService.ProcessScrapingRequestAsync` bằng `Task.Run`. Nếu `AI_PROCESSING_QUEUE_URL` cũng rỗng, bước xử lý AI chạy tiếp ngay trong tiến trình và chốt lượt.
- **Cào qua queue:** SAM truyền URL queue vào Lambda, hệ thống gửi message vào SQS. Luồng đầy đủ: [Luồng cào Facebook](../architecture/facebook-scrape-flow.md).
- **Lưu trữ gốc:** `S3StorageService` lưu vào `temp-storage/raw-jobs/` khi S3 lỗi và đọc lại từ đó khi tải không được từ S3.

## 3. Danh sách việc trước khi phát hành

1. **Database đích:** cập nhật `ConnectionStrings:DefaultConnection` hoặc `DatabaseSecretName`, sao lưu, rồi áp migration:
   ```powershell
   dotnet ef database update --project JobAggregator.DataAccess --startup-project JobAggregator.Presentation
   ```
2. **Frontend:** bản build production dùng `job-aggregator-ui/src/environments/environment.production.ts` (angular.json thay `environment.ts` bằng file này). Script `scripts/deploy-frontend.ps1` tự ghi file từ Output của stack (`ApiEndpoint`, Cognito, `FrontendUrl`), nên không sửa tay. Xem mục 4.
3. **Cognito và Google (nếu bật):** làm theo [Kết nối Google với Cognito](../architecture/google-oauth-setup.md).
4. **Secrets:** đảm bảo secret Apify (`ApifySecretName`) và secret Google (`GoogleOAuthSecretName`) đã tồn tại cùng account và region.
5. **Triển khai:** mỗi môi trường là một stack riêng, cấu hình trong `samconfig.toml` (`[dev]` → `job-aggregator-dev`, `[prod]` → `job-aggregator-prod`).
   ```powershell
   sam build
   sam deploy --config-env dev    # hoặc prod
   ```
   `sam deploy` không kèm `--config-env` sẽ không có cấu hình deploy, nên không thể tạo nhầm stack thứ ba. Tham số của từng môi trường ghi trong `parameter_overrides` của môi trường đó. `--parameter-overrides` trên dòng lệnh **thay toàn bộ** giá trị này chứ không gộp, nên khi dùng phải truyền đủ mọi tham số. Xem change set trước khi thực thi.
6. **Kiểm tra sau triển khai:** chạy lại các luồng chính qua API Gateway và worker. Các mục nghiệm thu nằm ở [Hiện trạng và lộ trình](../status-and-roadmap.md).

## 4. Frontend trên S3 + CloudFront
Template tạo bucket riêng tư và distribution CloudFront (Origin Access Control, HTTPS). Distribution có hai origin: S3 cho giao diện, và API Gateway cho đường `/api/*` (không cache, chuyển tiếp header `Authorization`). Route không có đuôi file (như `/history`) trả về `index.html` nhờ một CloudFront Function. API Gateway được đặt về `REGIONAL` để đứng sau CloudFront riêng này khi tham số `CreateFrontendHosting=true`. Mặc định là `false`, nên stack hiện có không đổi.

Triển khai lần đầu gồm hai bước, vì địa chỉ CloudFront chỉ biết sau khi tạo:
1. Tạo hosting. Môi trường `prod` trong `samconfig.toml` đã đặt `CreateFrontendHosting=true`:
   ```powershell
   sam build
   sam deploy --config-env prod
   ```
   Lấy Output `FrontendUrl` (dạng `https://dxxxx.cloudfront.net`).
2. Triển khai lại với địa chỉ này để Cognito và CORS chấp nhận:
   `FrontendOrigin=<FrontendUrl>`, `AuthCallbackUrl=<FrontendUrl>/auth/callback`, `AuthLogoutUrl=<FrontendUrl>/`.
   Nếu bật Google, các URL này không ảnh hưởng redirect URI của Google (vẫn là `CognitoGoogleRedirectUri`).

Mỗi lần phát hành giao diện, chạy từ thư mục `job-aggregator-ui`:
```powershell
./scripts/deploy-frontend.ps1
```
Script ghi `environment.production.ts`, chạy `npm ci` và build production, đẩy lên S3 (JS/CSS cache một năm, `index.html` không cache), rồi invalidate CloudFront. Cần AWS CLI với quyền đọc stack, ghi bucket và tạo invalidation.

Môi trường `dev` trong `samconfig.toml` trỏ về `localhost`. Ghi các URL ở trên vào `parameter_overrides` của `[prod.deploy.parameters]`, không sửa bản dev.

Trình duyệt chỉ gọi một địa chỉ (CloudFront). Bản build production đặt `apiBaseUrl` là `/api/` (cùng origin), nên frontend không còn phụ thuộc CORS. URL API Gateway trực tiếp vẫn truy cập được. Redirect URI của Gmail (`GmailRedirectUri`) có thể tiếp tục dùng URL đó, hoặc đổi sang `<FrontendUrl>/api/account/gmail/callback` rồi đăng ký lại bên Google.

Sau khi kiểm tra bản CloudFront chạy tốt (đăng nhập, gọi API, tải lại trang con như `/history`), xóa ứng dụng Amplify Hosting cũ trong console. Gói `aws-amplify` trong `package.json` là thư viện đăng nhập Cognito, không phải Amplify Hosting, nên giữ nguyên.

## 5. Data Fetcher không dùng DB
`DataFetcherFunction` đọc tiêu chí từ chính message trong `ScrapingQueue` và trả kết quả qua `AIProcessingQueue`, nên không cần DB. Việc này cho phép đặt Fetcher ngoài VPC (gọi Apify và Vieclam24h trực tiếp, không cần NAT) khi RDS ở private subnet. Template có tham số `FetcherWithoutDatabase` (mặc định `false`) để gỡ `DB_CONNECTION_STRING` khỏi Fetcher.

Triển khai theo hai bước, vì message cũ trong hàng đợi chỉ có `RunId` và cần DB:
1. Triển khai bản này với `FetcherWithoutDatabase=false`. Message mới đi đường không DB, message cũ vẫn xử lý bằng đường cũ. Chạy thử một lượt Facebook và một lượt Vieclam24h, kèm một lượt lỗi (ví dụ nhóm không tồn tại) để xem lượt chuyển `failed` với thông báo đúng.
2. Khi `ScrapingQueue` trống (xem `ApproximateNumberOfMessages`), triển khai lại với `FetcherWithoutDatabase=true`. Từ đây Fetcher không có chuỗi kết nối. Nếu lỡ còn message cũ, chúng sẽ lỗi, thử lại ba lần rồi vào `ScrapingDeadLetterQueue`.

Lỗi cứng của Fetcher (hết giờ, hết bộ nhớ) không còn cập nhật lượt. Lượt ở `scraping` quá 20 phút được đặt `failed` khi chính tài khoản đó bấm cào lượt mới (`JobCatalogService.StartAsync`). Kiểm tra bằng `dotnet run --project tests/FacebookFlow.Checks -- --fetch-split`.

## 6. Cảnh báo CloudWatch
Template tạo topic SNS `<stack>-alarms` và các alarm gửi vào đó. Mỗi alarm gửi email khi vượt ngưỡng và gửi thêm một email khi trở lại bình thường. RDS nằm ngoài stack, nên 4 alarm RDS chỉ được tạo khi có `DatabaseInstanceId`.

| Alarm | Báo khi | Việc cần làm |
|---|---|---|
| `scraping-dlq-not-empty`, `ai-processing-dlq-not-empty` | Có message lỗi 3 lần nằm trong DLQ | Đọc log của Lambda tương ứng, sửa lỗi, rồi bấm **Start DLQ redrive** trong console SQS |
| `user-api-errors`, `data-fetcher-errors`, `ai-processor-errors` | Lambda crash hoặc hết giờ | Đọc CloudWatch Logs của function |
| `*-throttles` | Chạm giới hạn chạy đồng thời của tài khoản | Xin tăng quota Lambda concurrency (Service Quotas) |
| `api-5xx` | Từ 5 lỗi 5XX trong 5 phút | Đọc log của `UserApiFunction` |
| `db-cpu-high` | CPU RDS trên 80% trong 15 phút | Tìm truy vấn chậm, nâng cấp máy |
| `db-cpu-credits-low` | Máy `db.t3`/`db.t4g` sắp hết credit CPU | Giảm tải hoặc đổi loại máy |
| `db-storage-low` | Dung lượng trống dưới `DatabaseFreeStorageAlarmGiB` | Dọn tin cũ hoặc tăng dung lượng |
| `db-connections-high` | Số kết nối trên `DatabaseConnectionsAlarmThreshold` | Giảm `Maximum Pool Size`, đặt `MaximumConcurrency`, hoặc thêm RDS Proxy |

Bật bằng cách thêm vào `parameter_overrides` của môi trường trong `samconfig.toml`, rồi `sam deploy --config-env <env>`:
```text
AlarmEmail="<email>" DatabaseInstanceId="<id RDS>" DatabaseConnectionsAlarmThreshold="<80% max_connections>" DatabaseFreeStorageAlarmGiB="<20% dung lượng đã cấp>"
```
- `max_connections` lấy bằng `SHOW max_connections;` trên database.
- Ngân sách tháng: thêm `MonthlyBudgetUsd="<số USD>"` (cần `AlarmEmail`), **chỉ ở một môi trường** (`prod`), vì AWS Budgets tính cho cả tài khoản. Email báo khi chi phí thực tế vượt 80% và khi dự báo vượt 100%. Apify tính tiền ngoài AWS, nên đặt giới hạn chi tiêu trên trang Apify.
- Cost Anomaly Detection bật một lần cho cả tài khoản trong console Billing (**Cost Anomaly Detection → Create monitor**, loại *AWS services*), không đưa vào template để mỗi stack không tạo thêm một monitor.
- Sau deploy, AWS gửi email "Subscription Confirmation". Phải bấm **Confirm subscription** thì mới nhận cảnh báo.
- Thử đường gửi email: `aws cloudwatch set-alarm-state --alarm-name <stack>-api-5xx --state-value ALARM --state-reason "test"`. Alarm tự về trạng thái thật ở lần đánh giá tiếp theo.
- Chi phí: 10 alarm đầu tiên miễn phí, sau đó khoảng 0,10 USD mỗi alarm mỗi tháng.

## 7. Giới hạn, log và thời hạn lưu
| Thiết lập | Giá trị | Vượt giới hạn thì sao | Muốn đổi |
|---|---|---|---|
| Throttling API (cả stage) | 20 request mỗi giây, burst 40 | Request vượt nhận `429 Too Many Requests` | `MethodSettings` của `JobAggregatorApi` |
| `MaximumConcurrency` của Data Fetcher | 3 lượt cào cùng lúc | Lượt thứ 4 trở đi chờ trong `ScrapingQueue`, không lỗi | `ScalingConfig` của event SQS |
| `MaximumConcurrency` của AI Processor | 2 lượt xử lý cùng lúc | Chờ trong `AIProcessingQueue`, không lỗi | Như trên |
| Log Lambda | Giữ 30 ngày, log group `/aws/lambda/<stack>/<hàm>` | Log cũ tự xóa | `RetentionInDays` |
| Dữ liệu gốc trong `RawDataBucket` | `raw-jobs/` và `raw-images/` tự xóa sau 30 ngày | Lượt tạo quá 30 ngày không còn nút **Xử lý lại** (`JobCatalogService.RawDataRetentionDays`) | Đổi cả lifecycle trong template và hằng số trong code |

Tăng `MaximumConcurrency` thì mỗi lượt bắt đầu sớm hơn khi đông người, đổi lại tốn thêm kết nối RDS, lời gọi Apify và Bedrock cùng lúc, và dễ chạm giới hạn concurrency của tài khoản (tài khoản mới có thể chỉ có khoảng 10). Tăng cùng lúc với alarm `db-connections-high` và `*-throttles`.

Hàm chạy trên Graviton (`arm64`). `sam build` đóng gói cho `linux-arm64`; mọi thư viện đều là .NET thuần, không có phần native.

## 8. CI/CD (GitHub Actions)
| Workflow | Chạy khi | Làm gì |
|---|---|---|
| `.github/workflows/ci.yml` | Mỗi push lên `main` và mỗi pull request | Build .NET; chạy `tests/Auth.Checks` và mọi cờ của `tests/FacebookFlow.Checks` (Postgres 17 chạy dạng service ở cổng 55439); lint, test, build Angular; `cfn-lint` (cảnh báo không làm fail); Checkov (chỉ báo cáo); gitleaks quét toàn bộ lịch sử; báo gói NuGet có lỗ hổng |
| `.github/workflows/deploy.yml` | CI thành công trên `main`, hoặc bấm **Run workflow** | Deploy `dev`, rồi chờ duyệt ở environment `prod` để deploy `prod` và đẩy frontend. **Tắt** cho tới khi biến `DEPLOY_ENABLED` là `true` |
| `.github/dependabot.yml` | Thứ Hai hằng tuần | Mở PR nâng bản minor và patch cho NuGet, npm và GitHub Actions. Bản major (ví dụ .NET 10, ImageSharp 3+) làm theo kế hoạch, không tự mở |

GitHub đăng nhập AWS bằng OIDC, không lưu access key. Bật deploy tự động theo thứ tự:
1. Admin tạo stack khởi tạo một lần:
   ```powershell
   aws cloudformation deploy --template-file infra/ci-bootstrap.yaml --stack-name job-aggregator-ci --capabilities CAPABILITY_NAMED_IAM --region ap-southeast-1
   ```
   Nếu tài khoản đã có identity provider `token.actions.githubusercontent.com`, thêm `--parameter-overrides CreateOidcProvider=false`.
2. Trong GitHub, **Settings → Environments**: tạo `dev` và `prod`. Ở `prod`, bật **Required reviewers** và chọn chính bạn.
3. **Settings → Secrets and variables → Actions → Variables**: thêm `AWS_DEPLOY_ROLE_ARN` và `CFN_EXECUTION_ROLE_ARN` (lấy từ Output của stack khởi tạo).
4. Deploy tay lần đầu mỗi môi trường bằng `sam deploy --config-env <env>` (mục 3). Lần này tạo luôn stack `aws-sam-cli-managed-default` chứa bucket artifact mà pipeline dùng lại.
5. Thêm biến `DEPLOY_ENABLED` = `true`. Từ đây merge vào `main` sẽ tự deploy.

`parameter_overrides` của từng môi trường trong `samconfig.toml` phải có đủ tham số bắt buộc (`DatabaseSecretName`, `ApifySecretName`). Đó là **tên** secret, không phải giá trị, nên ghi vào file được. Migration DB vẫn chạy tay trước khi deploy bản có migration mới.

Trong **Settings → Code security**, bật **Dependabot alerts**, **Dependabot security updates**, **Secret scanning** và **Push protection**.
