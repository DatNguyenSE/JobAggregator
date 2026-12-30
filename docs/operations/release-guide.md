# Hướng dẫn phát hành: từ local lên AWS

Đặc tả nghiệp vụ: [SPEC](../SPEC.md). Chạy local: [Chạy và debug ở local](local-development.md).

Cùng một mã nguồn chạy được ở hai chế độ. Hệ thống tự chọn chế độ dựa vào môi trường và biến cấu hình, không cần sửa C# khi chuyển.

## 1. So sánh hai chế độ

| Thành phần | Local (Development) | AWS (Production) | Cách hệ thống nhận biết |
| :--- | :--- | :--- | :--- |
| Xác thực | Cognito JWT. Token thử `dev-*` chỉ khi bật `Auth:EnableLocalDevTokens` | Cognito JWT Bearer | `app.Environment.IsDevelopment()` và cờ cấu hình |
| Điều phối cào | `Task.Run` trực tiếp trong tiến trình | `ScrapingQueue` (SQS) → `DataFetcherFunction` | `SCRAPING_QUEUE_URL` rỗng thì chạy trực tiếp |
| Xử lý AI | Gọi thẳng `ScrapeProcessingService` sau khi cào | `AIProcessingQueue` → `AIProcessorFunction` (dev) hoặc Pipe → Step Functions → task Fargate (prod) | `AI_PROCESSING_QUEUE_URL` rỗng thì chạy trực tiếp |
| Dữ liệu gốc | Thư mục `temp-storage/raw-jobs/` | S3 `RawDataBucket` | `RAW_DATA_BUCKET` rỗng thì `S3StorageService` lưu ra đĩa; có bucket thì chỉ dùng S3 |
| Giao diện | `ng serve` tại `localhost:4200` | S3 riêng tư + Amazon CloudFront | `environment.ts` (local), `environment.production.ts` (bản build production) |
| Cơ sở dữ liệu | PostgreSQL local | RDS PostgreSQL private (`infra/database.yaml`) | `ConnectionStrings:DefaultConnection` (local); `DB_SECRET_ARN` (AWS) |
| Secret | appsettings, user-secrets | Secrets Manager, đọc lúc function khởi động | Biến `*_SECRET_ARN` có hay không ([ADR 0006](../adr/0006-runtime-secrets.md)) |

## 2. Hành vi theo chế độ

- **Token thử:** chỉ có ở Development và chỉ khi bật cờ. Ở Production, mọi request cần JWT hợp lệ từ Cognito. Danh sách token thử xem [mục 6 của hướng dẫn local](local-development.md#6-token-thử-cho-kiểm-thử-api).
- **Cào trực tiếp:** khi `SCRAPING_QUEUE_URL` rỗng, `ScrapeRunService` chạy `DataFetcherService.ProcessScrapingRequestAsync` bằng `Task.Run`. Nếu `AI_PROCESSING_QUEUE_URL` cũng rỗng, bước xử lý AI chạy tiếp ngay trong tiến trình và chốt lượt.
- **Cào qua queue:** SAM truyền URL queue vào Lambda, hệ thống gửi message vào SQS. Luồng đầy đủ: [Luồng cào Facebook](../architecture/facebook-scrape-flow.md).
- **Lưu trữ gốc:** chế độ do cấu hình quyết định và không đổi lúc chạy. Khi `RAW_DATA_BUCKET` rỗng (máy dev), `S3StorageService` lưu và đọc ở `temp-storage/raw-jobs/`. Khi có bucket (AWS), nó chỉ dùng S3: lỗi S3 được báo lên, lượt bị đánh dấu lỗi hoặc SQS giao lại message. Nó không ghi tạm ra đĩa của Lambda, vì bước xử lý chạy ở tiến trình khác sẽ không đọc được tệp đó.

## 3. Thứ tự triển khai
Hạ tầng chia thành bốn stack, mỗi stack có vòng đời riêng:

| Stack | Template | Số lượng | Nội dung |
|---|---|---|---|
| `job-aggregator-account` | `infra/account-baseline.yaml` | 1 mỗi tài khoản | CloudTrail, IAM Access Analyzer, Cost Anomaly Detection |
| `job-aggregator-ci` | `infra/ci-bootstrap.yaml` | 1 mỗi tài khoản | OIDC cho GitHub, role deploy, role thực thi của CloudFormation (mục 8), ECR và tham số SSM của image AI Processor |
| `job-aggregator-network` | `infra/network.yaml` | 1 mỗi tài khoản, dev và prod dùng chung | VPC 2 AZ, app subnet dual-stack, egress-only internet gateway (không NAT), S3 gateway endpoint, security group |
| `job-aggregator-<env>-db` | `infra/database.yaml` | 1 mỗi môi trường dùng RDS | RDS private, login ứng dụng trong Secrets Manager |
| `job-aggregator-<env>` | `template.yaml` (SAM) | 1 mỗi môi trường | API, Lambda, SQS, S3, Cognito, CloudFront, alarm, dashboard |

Lần đầu cho một tài khoản mới:
1. **Secret có sẵn:** tạo trong Secrets Manager (cùng region) secret Apify có khóa `APIFY_API_KEY`, và nếu bật thì secret Google (`client_id`, `client_secret`) và Gmail. Chỉ ghi **tên** secret vào `samconfig.toml`.
2. **Tài khoản và mạng:**
   ```powershell
   aws cloudformation deploy --template-file infra/account-baseline.yaml --stack-name job-aggregator-account --parameter-overrides AlertEmail=<email> --region ap-southeast-1
   aws cloudformation deploy --template-file infra/network.yaml --stack-name job-aggregator-network --region ap-southeast-1
   ```
3. **Database (prod):**
   ```powershell
   aws cloudformation deploy --template-file infra/database.yaml --stack-name job-aggregator-prod-db --parameter-overrides Environment=prod --region ap-southeast-1
   ```
   Tạo RDS mất khoảng 10 phút.
4. **Image AI Processor (prod chạy trên Fargate, [ADR 0008](../adr/0008-ipv6-egress-and-fargate-processor.md)):** stack `job-aggregator-ci` (mục 8) phải có trước. Push image rồi ghi URI vào SSM, từ thư mục gốc của repo:
   ```bash
   image=<account>.dkr.ecr.ap-southeast-1.amazonaws.com/job-aggregator/ai-processor:$(git rev-parse HEAD)
   aws ecr get-login-password --region ap-southeast-1 | docker login --username AWS --password-stdin "${image%%/*}"
   docker buildx build --platform linux/arm64 -f docker/ai-processor.Dockerfile -t "$image" --push .
   aws ssm put-parameter --name /job-aggregator/ai-processor-image --type String --value "$image" --overwrite
   ```
   Từ lần sau, workflow Deploy tự làm bước này.
5. **Ứng dụng:** `sam build` rồi `sam deploy --config-env prod`. `[prod]` trong `samconfig.toml` đã trỏ `NetworkStackName` và `DatabaseStackName`. Xem change set trước khi thực thi.
6. **Migration:** `scripts/migrate-database.sh job-aggregator-prod` (bash, cần AWS CLI). Script gọi `MigrationFunction` trong VPC: lần đầu tạo toàn bộ bảng và login ứng dụng. Từ lần sau, pipeline tự chạy script này (mục 8).
7. **Frontend:** làm theo mục 4 (deploy lần hai với địa chỉ CloudFront, rồi `deploy-frontend.ps1`).
8. **Kiểm tra:** đăng nhập, tìm tin, một lượt Vieclam24h, một lượt Facebook, một lượt lỗi. Lượt Facebook là lần đầu Lambda trong VPC đi bằng IPv6 và task Fargate gọi Bedrock: xem log `<stack>/errors` nếu có timeout. Xác nhận email SNS và thử một alarm (mục 6).

Môi trường `dev` có thể chạy ngoài VPC với một PostgreSQL có sẵn: để trống `NetworkStackName` và `DatabaseStackName`, đặt `DatabaseSecretName` là secret có khóa `DB_CONNECTION_STRING`. Khi đó không có `MigrationFunction`; áp migration bằng `dotnet ef database update` từ máy có quyền vào database đó. Template từ chối `DatabaseStackName` khi thiếu `NetworkStackName`, vì RDS không có địa chỉ công khai.

`sam deploy` không kèm `--config-env` không có cấu hình deploy, nên không thể tạo nhầm stack thứ ba. `--parameter-overrides` trên dòng lệnh **thay toàn bộ** `parameter_overrides` của môi trường chứ không gộp.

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
   Nếu bật Gmail, đặt luôn `GmailRedirectUri=<FrontendUrl>/api/account/gmail/callback` và đăng ký lại URI này bên Google: User API từ chối request không đi qua CloudFront.

Mỗi lần phát hành giao diện, chạy từ thư mục `job-aggregator-ui`:
```powershell
./scripts/deploy-frontend.ps1
```
Script ghi `environment.production.ts`, chạy `npm ci` và build production, đẩy lên S3 (JS/CSS cache một năm, `index.html` không cache), rồi invalidate CloudFront. Cần AWS CLI với quyền đọc stack, ghi bucket và tạo invalidation.

Môi trường `dev` trong `samconfig.toml` trỏ về `localhost`. Ghi các URL ở trên vào `parameter_overrides` của `[prod.deploy.parameters]`, không sửa bản dev.

Trình duyệt chỉ gọi một địa chỉ (CloudFront). Bản build production đặt `apiBaseUrl` là `/api/` (cùng origin), nên frontend không còn phụ thuộc CORS. CloudFront gắn header `X-Origin-Verify` (giá trị trong secret `<stack>/origin-verify`) vào mọi request `/api/*`; User API trả 403 cho request thiếu header, nên gọi thẳng URL API Gateway bị chặn. Khi `CreateFrontendHosting=false` (dev), không có header và không kiểm tra.

Sau khi kiểm tra bản CloudFront chạy tốt (đăng nhập, gọi API, tải lại trang con như `/history`), xóa ứng dụng Amplify Hosting cũ trong console. Gói `aws-amplify` trong `package.json` là thư viện đăng nhập Cognito, không phải Amplify Hosting, nên giữ nguyên.

## 5. Function, mạng và database
| Function | Mạng | Database | Secret đọc lúc khởi động |
|---|---|---|---|
| `UserApiFunction` | App subnet (khi có `NetworkStackName`) | Login ứng dụng | DB, Gmail, origin |
| `DataFetcherFunction` | Ngoài VPC: gọi Apify, Vieclam24h và tải ảnh trực tiếp | Không | Apify |
| AI Processor: `AIProcessorFunction` (dev), task Fargate (prod) | Dev: ngoài VPC. Prod: public subnet, IPv4 public trong lúc chạy, không có cổng vào | Login ứng dụng | DB |
| `StaleRunSweepFunction` (1 giờ sau lượt mới nhất, rồi mỗi giờ khi còn lượt đang chạy) | App subnet | Login ứng dụng | DB |
| `MigrationFunction` (pipeline gọi) | App subnet | Owner (migration) và login ứng dụng | DB, owner |

Data Fetcher đọc tiêu chí từ chính message trong `ScrapingQueue` và trả kết quả qua `AIProcessingQueue`. Lỗi cứng của Fetcher (hết giờ, hết bộ nhớ) không cập nhật lượt; `StaleRunSweepFunction` đặt `failed` cho lượt ở `pending`, `scraping` hoặc `processing` quá 20 phút. Lượt Facebook dừng vì hết thời gian xử lý được tự xử lý tiếp tối đa `SCRAPE_MAX_CONTINUATIONS` lần (mặc định 3). Kiểm tra bằng `--fetch-split`, `--stale-sweep` và `--continuation` của `tests/FacebookFlow.Checks`.

## 6. Cảnh báo CloudWatch
Template tạo topic SNS `<stack>-alarms` và các alarm gửi vào đó. Mỗi alarm gửi email khi vượt ngưỡng và gửi thêm một email khi trở lại bình thường. 4 alarm RDS dùng instance của `DatabaseStackName`, hoặc `DatabaseInstanceId` cho một instance quản lý ở nơi khác. Mỗi alarm có mục xử lý trong [runbook](runbooks.md). Dashboard: Output `DashboardUrl`.

| Alarm | Báo khi | Việc cần làm |
|---|---|---|
| `scraping-dlq-not-empty`, `ai-processing-dlq-not-empty` | Có message lỗi 3 lần nằm trong DLQ | Đọc log của Lambda tương ứng, sửa lỗi, rồi bấm **Start DLQ redrive** trong console SQS |
| `ai-processor-failed` (prod) | Task Fargate của một lượt lỗi 3 lần | Execution lỗi trong Step Functions, rồi log group `ai-processor` |
| `user-api-errors`, `data-fetcher-errors`, `ai-processor-errors` (dev), `stale-run-sweep-errors` | Lambda crash hoặc hết giờ | Truy vấn đã lưu `<stack>/errors` |
| `*-throttles` | Chạm giới hạn chạy đồng thời của tài khoản | Xin tăng quota Lambda concurrency (Service Quotas) |
| `api-5xx` | Từ 5 lỗi 5XX trong 5 phút | Đọc log của `UserApiFunction` |
| `db-cpu-high` | CPU RDS trên 80% trong 15 phút | Tìm truy vấn chậm, nâng cấp máy |
| `db-cpu-credits-low` | Máy `db.t3`/`db.t4g` sắp hết credit CPU | Giảm tải hoặc đổi loại máy |
| `db-storage-low` | Dung lượng trống dưới `DatabaseFreeStorageAlarmGiB` | Dọn tin cũ hoặc tăng dung lượng |
| `db-connections-high` | Số kết nối trên `DatabaseConnectionsAlarmThreshold` | Giảm `Maximum Pool Size`, đặt `MaximumConcurrency`, hoặc thêm RDS Proxy |

Bật bằng cách thêm vào `parameter_overrides` của môi trường trong `samconfig.toml`, rồi `sam deploy --config-env <env>`:
```text
AlarmEmail="<email>" DatabaseConnectionsAlarmThreshold="<80% max_connections>" DatabaseFreeStorageAlarmGiB="<20% dung lượng đã cấp>"
```
- `max_connections` lấy bằng `SHOW max_connections;` trên database.
- Ngân sách tháng: thêm `MonthlyBudgetUsd="<số USD>"` (cần `AlarmEmail`), **chỉ ở một môi trường** (`prod`), vì AWS Budgets tính cho cả tài khoản. Email báo khi chi phí thực tế vượt 80% và khi dự báo vượt 100%. Apify tính tiền ngoài AWS, nên đặt giới hạn chi tiêu trên trang Apify.
- Cost Anomaly Detection, CloudTrail và IAM Access Analyzer nằm ở stack `infra/account-baseline.yaml` (một lần cho cả tài khoản).
- Sau deploy, AWS gửi email "Subscription Confirmation". Phải bấm **Confirm subscription** thì mới nhận cảnh báo.
- Thử đường gửi email: `aws cloudwatch set-alarm-state --alarm-name <stack>-api-5xx --state-value ALARM --state-reason "test"`. Alarm tự về trạng thái thật ở lần đánh giá tiếp theo.
- Chi phí: 10 alarm đầu tiên miễn phí, sau đó khoảng 0,10 USD mỗi alarm mỗi tháng.

## 7. Giới hạn, log và thời hạn lưu
| Thiết lập | Giá trị | Vượt giới hạn thì sao | Muốn đổi |
|---|---|---|---|
| Throttling API (cả stage) | 20 request mỗi giây, burst 40 | Request vượt nhận `429 Too Many Requests` | `MethodSettings` của `JobAggregatorApi` |
| `MaximumConcurrency` của Data Fetcher | 3 lượt cào cùng lúc | Lượt thứ 4 trở đi chờ trong `ScrapingQueue`, không lỗi | `ScalingConfig` của event SQS |
| `MaximumConcurrency` của AI Processor | 2 lượt xử lý cùng lúc | Chờ trong `AIProcessingQueue`, không lỗi | Như trên |
| Log Lambda | JSON, giữ 30 ngày (migration 90 ngày), log group `/aws/lambda/<stack>/<hàm>` | Log cũ tự xóa | `RetentionInDays` |
| Dữ liệu gốc trong `RawDataBucket` | `raw-jobs/` và `raw-images/` tự xóa sau 30 ngày | Lượt tạo quá 30 ngày không còn nút **Xử lý lại** (`ScrapeRunService.RawDataRetentionDays`) | Đổi cả lifecycle trong template và hằng số trong code |

Tăng `MaximumConcurrency` thì mỗi lượt bắt đầu sớm hơn khi đông người, đổi lại tốn thêm kết nối RDS, lời gọi Apify và Bedrock cùng lúc, và dễ chạm giới hạn concurrency của tài khoản (tài khoản mới có thể chỉ có khoảng 10). Tăng cùng lúc với alarm `db-connections-high` và `*-throttles`.

Hàm chạy trên Graviton (`arm64`). `sam build` đóng gói cho `linux-arm64`; mọi thư viện đều là .NET thuần, không có phần native.

## 8. CI/CD (GitHub Actions)
| Workflow | Chạy khi | Làm gì |
|---|---|---|
| `.github/workflows/ci.yml` | Mỗi push lên `main` và mỗi pull request | Build .NET; chạy `tests/Auth.Checks` và mọi cờ của `tests/FacebookFlow.Checks` (Postgres 17 chạy dạng service ở cổng 55439); lint, test, build Angular; `cfn-lint` (cảnh báo không làm fail); Checkov (chỉ báo cáo); gitleaks quét toàn bộ lịch sử; báo gói NuGet có lỗ hổng |
| `.github/workflows/deploy.yml` | CI thành công trên `main`, hoặc bấm **Run workflow** | Deploy `dev`, rồi chờ duyệt ở environment `prod` để deploy `prod` và đẩy frontend. **Tắt** cho tới khi biến `DEPLOY_ENABLED` là `true` |
| `.github/dependabot.yml` | Thứ Hai hằng tuần | Mở PR nâng bản minor và patch cho NuGet, npm và GitHub Actions. Bản major (ví dụ ImageSharp 3+) làm theo kế hoạch, không tự mở |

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

Sau `sam deploy`, workflow chạy `scripts/migrate-database.sh <stack>`: hỏi `MigrationFunction` có migration chờ không; nếu có thì tạo snapshot `<stack>-pre-migration-*` rồi áp. Stack không có `DatabaseStackName` thì bỏ qua bước này. Vì code mới chạy trước khi migration xong, migration phải tương thích ngược ([ADR 0007](../adr/0007-migration-function.md)). User API ở prod dùng `UserApiDeploymentType=Canary10Percent5Minutes`: CodeDeploy tự rollback khi `user-api-errors` hoặc `api-5xx` bật.

**Ngoại lệ đã biết, migration `20261229110417_NormalizePlatformNames`.** Migration này đổi tên nguồn trong `JobPosts`, `NonJobVerdicts` và `ScrapeRuns` về chữ thường (`ViecLam24h` thành `vieclam24h`) rồi thêm ràng buộc CHECK, nên không tương thích ngược hoàn toàn:

- Trong vài phút giữa `sam deploy` và lúc migration chạy xong, code mới so sánh đúng chữ thường. Tin Vieclam24h còn lưu theo cách viết cũ tạm thời không hiện trong tìm kiếm. Tin được cào trong khoảng này tạo thành bản thứ hai; migration gộp hai bản, giữ bản cào sau cùng và chuyển liên kết, đánh dấu và thư đã gửi sang bản đó.
- Nếu phải quay về code cũ sau khi migration đã chạy, hãy gỡ ba ràng buộc `CK_JobPosts_Platform_Lowercase`, `CK_NonJobVerdicts_Platform_Lowercase` và `CK_ScrapeRuns_Platform_Lowercase` trước (phần `Down` của migration). Code cũ ghi `ViecLam24h` và sẽ bị ràng buộc từ chối.

`parameter_overrides` của từng môi trường trong `samconfig.toml` phải có đủ tham số bắt buộc (`ApifySecretName`, và `DatabaseStackName` hoặc `DatabaseSecretName`). Đó là **tên** stack và secret, không phải giá trị, nên ghi vào file được.

Trong **Settings → Code security**, bật **Dependabot alerts**, **Dependabot security updates**, **Secret scanning** và **Push protection**.

## 9. Trace và log sang Grafana (tùy chọn)
Tắt theo mặc định. Khi bật, mỗi request và mỗi lượt cào là một trace trong Tempo, và log được gửi kèm mã trace sang Loki. Log trên CloudWatch, alarm và dashboard không đổi ([ADR 0009](../adr/0009-observability-otlp.md)). Phần này chưa được chạy trên AWS.

1. Tạo một stack Grafana Cloud. Ở trang cấu hình OpenTelemetry của stack, lấy URL của cổng OTLP và instance ID, rồi tạo một token có quyền ghi.
2. Kiểm tra cổng đó có IPv6, vì function trong VPC chỉ ra ngoài bằng IPv6: `nslookup -type=AAAA <host của cổng OTLP>`. Ngày 2026-12-30, `otlp-gateway-prod-ap-southeast-1.grafana.net` có bản ghi AAAA, còn `otlp-gateway-prod-ap-southeast-0.grafana.net` thì không.
3. Tạo trong Secrets Manager (cùng region) một secret có khóa `headers`, giá trị `Authorization=Basic%20<base64 của "instanceID:token">`. Chỉ ghi **tên** secret vào `samconfig.toml`.
4. Thêm vào `parameter_overrides` của môi trường, rồi `sam deploy --config-env <env>`:
   ```text
   OtlpEndpoint="https://otlp-gateway-prod-ap-southeast-1.grafana.net/otlp" OtlpSecretName="<tên secret>"
   ```
5. Tạo một lượt cào. Trong Grafana mở **Explore**, chọn Tempo và tìm `{ span.scrape.run.id = "<RunId>" }`. Trace phải có span của `job-aggregator-api`, `job-aggregator-fetcher` và `job-aggregator-processor`.

- Tên dịch vụ: `job-aggregator-api`, `job-aggregator-fetcher`, `job-aggregator-processor`, `job-aggregator-sweep`. Tên stack nằm ở thuộc tính `deployment.environment.name`.
- Mỗi request tới User API chờ thêm một lượt gửi, tối đa 1 giây. Mỗi lần khởi động lạnh đọc thêm một secret.
- Nội dung log và câu SQL rời AWS sang Grafana Cloud.
- Tắt: bỏ `OtlpEndpoint` khỏi `parameter_overrides` rồi deploy lại.
