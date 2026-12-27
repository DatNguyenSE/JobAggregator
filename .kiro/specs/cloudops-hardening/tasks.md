# Kế hoạch nâng cấp vận hành (CloudOps) theo AWS Well-Architected

## Tổng quan

Mục tiêu: đưa kiến trúc từ mức "dựng được" lên mức "vận hành được", để trình bày được với nhà tuyển dụng và chuyên gia CloudOps. Kế hoạch không cố đạt mọi tiêu chí. Nó chọn thứ tự ưu tiên giữa các trụ cột, và mỗi đánh đổi đều được ghi lại.

Phạm vi: `template.yaml`, `samconfig.toml`, CI/CD (GitHub Actions), code .NET ở mức cần thiết (gỡ WebSocket, đọc secret, log, chạy tiếp lượt), tài liệu trong `docs/`. Đã quyết định giữ Lambda, không chuyển sang Fargate (2026-12-20).

Tài liệu liên quan: `docs/operations/release-guide.md` (mục 6: cảnh báo), `docs/architecture/sererless-scaling.md`, `docs/architecture/diagrams/aws-architecture.p2a.yaml`, `.kiro/specs/job-retention/tasks.md`, `.kiro/specs/profile-background-scrape/tasks.md`.

## Thứ tự ưu tiên và đánh đổi

| Trụ cột | Ưu tiên | Quyết định | Đánh đổi chấp nhận |
|---|---|---|---|
| Bảo mật | Cao nhất | RDS private, đọc secret lúc chạy, API chỉ nhận request qua CloudFront | Thêm fck-nat và công cấu hình mạng |
| Vận hành | Cao | CI/CD, alarm, log có `RunId`, runbook | Tốn công dựng ban đầu |
| Chi phí | Cao | Serverless, ARM64, fck-nat thay NAT Gateway, RDS Single-AZ, giới hạn thời gian giữ log | Đường ra internet chỉ có một máy; AZ lỗi thì DB ngừng |
| Độ tin cậy | Vừa | SQS + DLQ + retry, backup tự động, lượt tự chạy tiếp khi hết giờ | Không tự chuyển AZ, khôi phục từ snapshot |
| Hiệu năng | Thấp | Chấp nhận cold start, poll 1,8 giây, lượt cào vài phút | Người dùng chờ lâu hơn |
| Bền vững | Đi kèm | ARM64, scale về 0, lifecycle S3 | Không có |

## Hiện trạng đã kiểm tra (2026-12-20)

- `template.yaml` bị `.gitignore` (dòng 119) bỏ qua, nên file IaC chính không có lịch sử trong git.
- Không có `.github/workflows`. Deploy bằng `sam deploy` chạy tay. Migration chạy bằng `dotnet ef database update` từ máy cá nhân.
- `samconfig.toml` chỉ có mục `[default]` với URL `localhost`, stack `job-aggregator-mvp`, region `ap-southeast-1`. Stack này chưa tồn tại trên ap-southeast-1.
- Runtime `dotnet8` đã hết hạn hỗ trợ từ 2026-11-10 (cảnh báo `W2531` của `sam validate --lint` và `cfn-lint`). Mốc chặn tạo function mới: SAM CLI báo 2027-02-01, cfn-lint báo 2027-07-29.
- `Architectures: x86_64`. Mọi package NuGet đều là thư viện .NET thuần, không có phần native (ImageSharp 2.1.11, Npgsql 8, AWS SDK), nên chuyển sang ARM64 được.
- Không có `VpcConfig` và VPC endpoint nào. RDS được tạo ngoài template.
- Secret (DB, Apify, Gmail) được đọc lúc deploy bằng `{{resolve:secretsmanager:...}}` và nằm dạng rõ trong biến môi trường Lambda. `DB_CONNECTION_STRING` nằm trong `Globals`, nên mọi function đều có. Secret DB lưu nguyên chuỗi kết nối, không theo định dạng JSON chuẩn của RDS.
- Lambda không có log group riêng và không đặt thời hạn giữ log (mặc định giữ mãi). Không bật tracing.
- API Gateway: không throttling, không access log, không WAF. URL API Gateway gọi thẳng được mà không qua CloudFront. `GmailRedirectUri` có thể đang dùng URL trực tiếp đó.
- WebSocket: `$connect` để `AuthorizationType: NONE`. `Vieclam24hScrapeWorkflow.NotifyAsync` gửi `SEARCH_UPDATED` tới mọi kết nối. Angular không dùng WebSocket, mà poll `GET /api/jobs/search/{requestId}` mỗi 1.800 ms (`POLL_MS` trong `job-workspace.facade.ts`). Nhịp poll cố định, không giãn khi không có thay đổi, và vẫn chạy khi tab bị ẩn.
- Trigger SQS đặt `BatchSize: 1`, chưa có `MaximumConcurrency`.
- `RawDataBucket` chỉ có lifecycle 30 ngày cho `raw-images/`. Chưa khai báo rõ chặn truy cập công khai và mã hóa.
- AI Processor có `Time_Budget` 780 giây. Lượt lớn dừng ở `partial` / `time_limit_reached` và phải bấm xử lý lại. Lượt kẹt quá 20 phút chỉ bị đóng khi chủ lượt tạo lượt mới (`JobCatalogService.StartAsync`).

## Quyết định còn mở

- **D1. Môi trường. Đã chốt (2026-12-20):** dev và prod cùng một tài khoản, mỗi môi trường một stack (`job-aggregator-dev`, `job-aggregator-prod`). Cách khác là mỗi môi trường một tài khoản qua AWS Organizations.
- **D2. RDS. Đã chốt (2026-12-20):** Single-AZ `db.t4g.micro`, tham số `MultiAZ` để bật sau ([ADR 0005](../../../docs/adr/0005-rds-single-az.md)). Đề xuất ban đầu: Single-AZ `db.t4g.micro`. Các cách khác: Multi-AZ (chi phí máy khoảng gấp đôi) hoặc Aurora Serverless v2.
- **D3. Đường ra internet cho Lambda trong VPC. Đổi (2026-12-23):** bỏ NAT; Lambda trong VPC ra ngoài bằng IPv6 qua egress-only internet gateway, AI Processor ở prod chạy Fargate vì Bedrock chưa có IPv6 ([ADR 0008](../../../docs/adr/0008-ipv6-egress-and-fargate-processor.md)). Quyết định cũ (2026-12-20): NAT instance `t4g.nano` tự cấu hình trên Amazon Linux 2023 ([ADR 0003](../../../docs/adr/0003-nat-instance.md)). Đề xuất ban đầu: fck-nat (`t4g.nano`). Các cách khác: NAT Gateway (khoảng 40 USD mỗi tháng, chưa tính dữ liệu) hoặc interface endpoint cho từng dịch vụ (tính phí theo giờ cho mỗi AZ).
- **D4. WebSocket. Đã chốt (2026-12-20):** gỡ WebSocket, giữ poll theo mẫu Asynchronous Request-Reply (API trả `requestId`, client hỏi trạng thái). Lý do: mỗi lượt chỉ chủ lượt theo dõi, chậm vài giây vẫn chấp nhận được, và kết quả đã nằm trong DB. Xem lại khi số người cùng chờ làm Lambda concurrency hoặc kết nối RDS chạm ngưỡng alarm, hoặc khi có tính năng cần server tự đẩy thông báo. Khi đó chuyển sang AppSync Events, không quay lại API Gateway WebSocket + Lambda. Ghi thành ADR ở tác vụ 5.2.
- **D5. Đưa RDS vào IaC. Đã chốt (2026-12-20):** chưa có RDS nào nên tạo mới bằng `infra/database.yaml`. Đề xuất ban đầu: restore snapshot vào stack mới, làm cùng lúc với việc chuyển RDS sang private (tác vụ 3.4). Cách khác là import instance có sẵn vào CloudFormation.
- **D6. Nơi chạy migration khi RDS đã private. Đã chốt (2026-12-20):** Lambda `MigrationFunction` trong VPC ([ADR 0007](../../../docs/adr/0007-migration-function.md)). Đề xuất ban đầu: CodeBuild chạy trong VPC. Cách khác là một task hoặc Lambda dùng một lần.
- **D7. WAF trên CloudFront. Đã chốt (2026-12-20):** chưa làm, dùng throttling và origin header. Đề xuất ban đầu: chưa làm và dùng throttling. WAF tốn phí cố định hằng tháng cộng phí theo request.
- **D8. Thời hạn giữ JSON thô trong `RawDataBucket`. Đã chốt (2026-12-20):** 30 ngày như ảnh. Lượt quá 30 ngày không còn được xử lý lại (`JobCatalogService.RawDataRetentionDays`).
- **D9. Giá trị giới hạn. Đã chốt (2026-12-20):** `MaximumConcurrency` 2 cho AI Processor, 3 cho Data Fetcher; throttling API 20 request mỗi giây, burst 40. Chỉnh lại theo số đo thật (release-guide mục 7).

## Quy ước khi thực hiện

- Mỗi lần sửa template: `sam validate --lint` và `cfn-lint template.yaml` không được có lỗi mới. Cảnh báo `W2531` (runtime `dotnet8`) còn lại cho tới khi làm tác vụ 1.11.
- Tham số mới có giá trị mặc định giữ nguyên hành vi hiện tại, rồi bật dần (theo mẫu `CreateFrontendHosting`, `FetcherWithoutDatabase`).
- Migration chỉ được tạo, không tự áp dụng. Tạo snapshot RDS trước khi áp dụng.
- Backend có thể đang chạy trên máy chủ dự án. Build kiểm tra ra thư mục tạm (`-p:OutDir=... -p:UseAppHost=false`) và hỏi trước khi dừng tiến trình.
- Kiểm tra: `dotnet run --project tests/FacebookFlow.Checks -- --<cờ>`, `tests/Auth.Checks`, và `npm run lint`, `npm test`, `npm run build` trong `job-aggregator-ui`. Kiểm tra cần DB thì dùng Postgres thử ở cổng 55439.
- Xóa tài nguyên thật (instance RDS cũ, stack, bucket) phải hỏi chủ dự án trước.

Kích thước ước lượng tương đối: **S** dưới nửa ngày, **M** 1 đến 2 ngày, **L** từ 3 ngày. Tác vụ có `*` là tùy chọn.

## Tasks

- [ ] 0. Cảnh báo CloudWatch
  - [x] 0.1 Topic SNS `<stack>-alarms`, các tham số `AlarmEmail`, `DatabaseInstanceId`, `DatabaseConnectionsAlarmThreshold`, `DatabaseFreeStorageAlarmGiB`, và 13 alarm: DLQ (2), Lambda `Errors` (3) và `Throttles` (3), API `5XXError` (1), RDS CPU, credit CPU, dung lượng trống, số kết nối (4). Đặt `Name: <stack>-api` cho REST API để metric khớp.
  - [x] 0.2 `docs/operations/release-guide.md` mục 6: bảng alarm, lệnh deploy, cách thử.
  - [ ] 0.3 Deploy với các tham số trên, bấm xác nhận email, thử bằng `aws cloudwatch set-alarm-state`. (S)
    - Cần hệ thống đã deploy.
  - _Kết quả mong đợi: có email khi DLQ có message, Lambda lỗi hoặc bị throttle, API trả 5XX, RDS quá tải._

- [ ] 1. Nền tảng (ít công, chủ yếu sửa template)
  - [x] 1.1 Đưa `template.yaml` vào git: bỏ dòng 119 của `.gitignore`, kiểm tra file không chứa giá trị bí mật (hiện chỉ chứa tên secret). (S)
  - [x] 1.2 Log group cho từng function: `AWS::Logs::LogGroup` với `RetentionInDays: 30`, gắn qua `LoggingConfig.LogGroup` của function. Làm trước lần deploy đầu tiên để tránh trùng với log group Lambda tự tạo. (S)
  - [x] 1.3 Tag `Project` và `Environment` qua `tags` trong `samconfig.toml` (lan xuống các tài nguyên hỗ trợ tag), rồi bật cost allocation tag trong Billing. (S)
    - Còn làm tay sau lần deploy đầu: bật hai tag này trong **Billing → Cost allocation tags**.
  - [x] 1.4 Tách `samconfig.toml` thành `[dev]` và `[prod]` theo D1: tên stack, URL, tham số riêng. Deploy bằng `sam deploy --config-env <env>`. (S)
    - Tên bucket (`raw-data`, `cvs`, `frontend`) và tên queue có tiền tố là tên stack, để hai stack cùng tài khoản không trùng tên.
  - [x] 1.5 AWS Budgets theo tháng (`AWS::Budgets::Budget`, báo ở 80% thực tế và 100% dự báo, gửi tới `AlarmEmail`). Cost Anomaly Detection tạo một lần cho cả tài khoản, không theo từng môi trường. (S)
    - Budget bật bằng tham số `MonthlyBudgetUsd`, chỉ đặt ở `prod`. Cost Anomaly Detection bật tay trong console (release-guide mục 6).
  - [x] 1.6 `Architectures: [arm64]` trong `Globals`. Chạy lại toàn bộ kiểm tra, đặc biệt phần resize ảnh (ImageSharp) và gọi Bedrock. (S)
    - `sam build` đóng gói `linux-arm64` thành công. Còn thử một lượt Facebook có ảnh và một lượt Bedrock thật sau khi deploy dev.
  - [x] 1.7 `ScalingConfig.MaximumConcurrency` cho hai event SQS theo D9 (tối thiểu là 2). (S)
  - [x] 1.8 Throttling API Gateway: `MethodSettings` cho `/*` và `*` theo D9.
    - [ ]* Access log: cần `AWS::ApiGateway::Account` với role CloudWatch, khai báo một lần cho mỗi region. (S)
  - [x] 1.9 `RawDataBucket`: `PublicAccessBlockConfiguration`, `BucketEncryption`, `OwnershipControls`, thêm lifecycle cho JSON thô theo D8. Prefix của JSON thô xem trong service lưu S3. (S)
  - [x] 1.10 Gỡ WebSocket và tối ưu poll (D4 đã chốt) (M):
    - Template: `WebSocketApi`, các route, integration, deployment, stage, `WebSocketConnectFunction`, `WebSocketDisconnectFunction`, hai `Lambda::Permission`, output `WebSocketEndpoint`. Trong AI Processor: biến `WEBSOCKET_ENDPOINT` và quyền `execute-api:ManageConnections`.
    - Code: `WebSocketFunctions.cs`, `Vieclam24hScrapeWorkflow.NotifyAsync`, các hàm `AddConnectionAsync`, `RemoveConnectionAsync`, `GetAllConnectionIdsAsync` của `IJobRepository`, entity `WebSocketConnection` và `DbSet` (tạo migration xóa bảng, không áp dụng), package `AWSSDK.ApiGatewayManagementApi`.
    - Poll giãn nhịp (`job-workspace.facade.ts`): bắt đầu ở 1.800 ms. Sau vài lần liền mà trạng thái và số tin không đổi thì giãn dần, tối đa khoảng 5 giây. Có thay đổi thì quay lại 1.800 ms.
    - Ngừng poll khi tab bị ẩn (`visibilitychange`, `document.visibilityState`). Khi tab hiện lại thì hỏi ngay một lần, rồi tiếp tục theo nhịp.
    - Kiểm tra: Angular không tham chiếu WebSocket; một lượt Vieclam24h vẫn hoàn tất và giao diện cập nhật nhờ poll; unit test cho giãn nhịp, quay lại nhịp nhanh, ngừng và chạy lại theo trạng thái tab; `npm run lint`, `npm test`, `npm run build`.
    - Đã chạy: lint, 179 unit test, build Angular, build .NET và các project kiểm thử. Còn chạy: `HistoryChecks` (có thêm ca lượt quá hạn dữ liệu gốc) khi Postgres thử ở cổng 55439 bật, và một lượt Vieclam24h thật. Migration `RemoveWebSocketConnections` đã tạo, chưa áp dụng.
  - [ ] 1.11 Nâng runtime lên `dotnet10`. **Tạm hoãn (2026-12-20): giữ `dotnet8`.** Hạn chót: deploy lần đầu trước mốc AWS chặn tạo function `dotnet8` (SAM CLI báo 2027-02-01, cfn-lint báo 2027-07-29; kiểm tra mốc chính thức trên trang Lambda runtimes của AWS), và nâng trước mốc chặn cập nhật function. (L)
    - `TargetFramework` của 3 project và các project kiểm thử, EF Core, Npgsql, ASP.NET Core (`JwtBearer`, `OpenApi`), các package `Amazon.Lambda.*`, công cụ `dotnet ef`. Kiểm tra Swashbuckle còn tương thích hay phải đổi.
    - `Runtime: dotnet10` trong `Globals`. Chạy toàn bộ kiểm tra và một lượt cào thật trên dev.
  - _Kết quả mong đợi: template có lịch sử trong git, có hai môi trường, log tự hết hạn, có cảnh báo chi phí, hệ thống không mở quá nhiều kết nối DB, không còn WebSocket._

- [ ] 2. CI/CD và vận hành
  - [x] 2.1 Stack khởi tạo cho CI (`infra/ci-bootstrap.yaml`, admin deploy một lần): `AWS::IAM::OIDCProvider` cho `token.actions.githubusercontent.com`, một role cho GitHub chỉ tin repo và environment cụ thể, một CloudFormation service role mang quyền tạo tài nguyên. Nhờ vậy role của GitHub chỉ cần quyền gọi CloudFormation và tải artifact. Không dùng access key. (M)
  - [x] 2.2 `.github/workflows/ci.yml` chạy cho mỗi pull request: build .NET, chạy `tests/*.Checks` (Postgres chạy dạng service container), `npm ci`, lint, test, build Angular, `sam validate --lint`, `cfn-lint`, Checkov (ban đầu chỉ báo, chưa chặn merge). (M)
    - Thêm gitleaks quét toàn bộ lịch sử và báo gói NuGet có lỗ hổng. Chưa chạy `npm run format:check` vì 14 file chưa đúng định dạng Prettier.
    - Sửa hai assertion cũ trong `CatalogChecks` (câu thông báo đã đổi) và ngày cố định trong fixture (đã quá hạn mặc định 30 ngày). Mọi check qua trên Postgres sạch.
  - [x] 2.3 `.github/workflows/deploy.yml`: merge vào nhánh chính thì tự deploy lên dev. Prod chạy qua GitHub Environment `prod` có người duyệt. Deploy frontend bằng `scripts/deploy-frontend.ps1`. (M)
    - Tắt cho tới khi biến `DEPLOY_ENABLED` = `true`. Các bước bật ở release-guide mục 8. Còn làm tay: deploy stack `infra/ci-bootstrap.yaml`, tạo environment `dev` và `prod` (prod có người duyệt), thêm biến repo.
  - [x] 2.4 Migration trong pipeline: `dotnet ef migrations bundle` tạo artifact, tạo snapshot RDS rồi chạy bundle trước bước `sam deploy`. Migration phải tương thích ngược (thêm trước, xóa ở bản sau). Khi RDS đã private, chuyển việc chạy bundle vào VPC theo D6. (M)
    - Làm theo D6 đã chốt: `MigrationFunction` trong VPC thay cho migrations bundle. `scripts/migrate-database.sh` gọi chế độ `CheckOnly`, tạo snapshot `<stack>-pre-migration-*` khi có migration chờ, rồi áp. Workflow Deploy chạy script sau `sam deploy`. Kiểm tra: `--migrator`.
  - [x] 2.5 Deploy dần cho User API: `AutoPublishAlias: live`, `DeploymentPreference: Canary10Percent5Minutes` gắn `UserApiErrorsAlarm` và `Api5xxAlarm` để tự rollback. Thử trên dev bằng một bản cố ý lỗi. (M)
    - `UserApiDeploymentType` (dev `AllAtOnce`, prod `Canary10Percent5Minutes`). Còn thử bản cố ý lỗi sau khi deploy.
  - [x] 2.6 Log có cấu trúc: dùng `ILogger` với JSON console formatter hoặc Powertools for AWS Lambda (.NET), đưa `RunId` và `UserId` vào scope, thay dần `Console.WriteLine`. Lưu sẵn vài truy vấn CloudWatch Logs Insights, ví dụ "mọi log của một `RunId`". (M)
    - `LoggingConfig.LogFormat: JSON` trong `Globals`; handler SQS ghi bắt đầu, kết thúc, lỗi kèm `RunId`, `Step`, `ElapsedMs`. Ba truy vấn đã lưu: `run-timeline`, `errors`, `slow-steps`. `Console.WriteLine` cũ vẫn ra dạng `message` của JSON.
  - [x] 2.7 Một CloudWatch dashboard (`AWS::CloudWatch::Dashboard`): độ sâu queue và DLQ, lỗi và thời gian chạy của Lambda, độ trễ và 5XX của API, các chỉ số RDS. (S)
    - `<stack>-operations`, Output `DashboardUrl`.
  - [x] 2.8 `.github/dependabot.yml` cho NuGet, npm và GitHub Actions. (S)
    - Đã nâng ImageSharp 2.1.11 lên 2.1.13 (hết các lỗ hổng mức cao biết lúc đó; từ 2026-12-21 có thêm 3 lỗ hổng cao chỉ vá ở 3.2.0, xem vấn đề S4 trong well-architected.md), EF Core 8.0.8 lên 8.0.34 và Npgsql EF 8.0.8 lên 8.0.11 (hết lỗ hổng cao ở `System.Text.Json`, `Microsoft.Extensions.Caching.Memory`). Còn GHSA-gwg2-r3hj-4w44 (mức trung bình, mọi bản tới 4.1.1): ở bản 2.x chỉ chạm tới khi đọc `IccProfile.Entries`, code không dùng.
  - [x] 2.9 `docs/operations/runbooks.md`: redrive DLQ, rollback (CodeDeploy và CloudFormation), khôi phục RDS từ snapshot hoặc theo thời điểm, đổi secret, xử lý lượt kẹt. (M)
    - `docs/operations/runbooks.md`.
  - _Kết quả mong đợi: mỗi pull request có kết quả kiểm tra; deploy không cần máy cá nhân; bản lỗi tự rollback; mỗi alarm có runbook đi kèm._

- [ ] 3. Mạng, dữ liệu và secret
  - [x] 3.1 Stack mạng: VPC 2 AZ, public subnet (fck-nat theo D3), private subnet cho ứng dụng, private subnet cho dữ liệu, S3 gateway endpoint, route table. fck-nat chạy trong Auto Scaling Group cỡ 1 để tự dựng lại khi máy hỏng. (L)
    - `infra/network.yaml`. Thay ASG bằng một instance với alarm EC2 recover và reboot (đơn giản hơn, route vẫn trỏ instance ID). NAT tự cài iptables trên Amazon Linux 2023, IMDSv2, Session Manager.
  - [x] 3.2 RDS trong IaC theo D2 và D5: `PubliclyAccessible: false`, `StorageEncrypted: true`, `BackupRetentionPeriod: 7`, `DeletionProtection: true`, `DeletionPolicy` và `UpdateReplacePolicy: Snapshot`, `MaxAllocatedStorage` để tự nới dung lượng, `ManageMasterUserPassword: true`. Ứng dụng dùng user riêng, không dùng master. (M)
    - `infra/database.yaml`, một stack mỗi môi trường. Login ứng dụng `jobagg_app` trong secret `job-aggregator/<env>/db-app` (định dạng JSON của RDS); `MigrationFunction` tạo role và cấp quyền dữ liệu.
  - [x] 3.3 Security group: chỉ SG của Lambda được vào cổng 5432 của SG RDS. Không mở cổng vào cho fck-nat ngoài lưu lượng từ private subnet. (S)
    - Trong `infra/network.yaml`: DB SG chỉ nhận 5432 từ Lambda SG; NAT SG chỉ nhận từ CIDR của VPC.
  - [x] 3.4 Chuyển dữ liệu: snapshot RDS cũ, restore vào subnet group mới, đổi secret, chạy lại kiểm tra. Giữ instance cũ ở trạng thái dừng vài ngày rồi mới xóa (hỏi trước khi xóa). (M)
    - Không áp dụng: chưa có RDS nào được deploy. Nếu cần chuyển dữ liệu từ PostgreSQL local hoặc hosted, dùng `pg_dump` và `pg_restore` qua CloudShell trong VPC (runbook mục 8).
  - [x] 3.5 `VpcConfig` cho User API và AI Processor. Data Fetcher ở ngoài VPC. Đặt `FetcherWithoutDatabase=true` khi `ScrapingQueue` trống (quy trình ở release-guide mục 5). Kiểm tra Cognito, KMS, SQS, Bedrock, Gmail vẫn gọi được qua fck-nat. (M)
    - `VpcConfig` theo `NetworkStackName` cho User API, AI Processor, sweep và migration. Bỏ tham số `FetcherWithoutDatabase`: chưa có message cũ nào, Fetcher không còn biến DB.
  - [x] 3.6 Đọc secret lúc chạy (M):
    - `RuntimeSecrets` (Presentation) đọc `DB_SECRET_ARN`, `APIFY_SECRET_ARN`, `GMAIL_SECRET_ARN`, `ORIGIN_VERIFY_SECRET_ARN` lúc khởi động. Secret DB nhận cả JSON của RDS lẫn `DB_CONNECTION_STRING` cũ. Kiểm tra trong `tests/Auth.Checks`.
    - Biến môi trường chỉ chứa ARN của secret. Code đọc qua AWS Parameters and Secrets Lambda Extension hoặc SDK có cache. Quyền `secretsmanager:GetSecretValue` chỉ trên đúng các ARN cần.
    - Bỏ `{{resolve:secretsmanager:...}}` khỏi `Globals` và khỏi từng function (DB, Apify, Gmail client secret).
    - Đổi secret DB sang JSON chuẩn của RDS (`username`, `password`, `host`, `port`, `dbname`) và dựng chuỗi kết nối trong code. Đây là điều kiện để xoay vòng mật khẩu tự động ở tác vụ 3.7.
  - [x] 3.7 Xoay vòng mật khẩu: master do RDS quản lý. User của ứng dụng xoay vòng bằng Secrets Manager, hàm xoay vòng chạy trong VPC. Nếu chưa làm được thì ghi quy trình đổi tay vào runbook. (M)
    - Owner do RDS quản lý và tự xoay vòng 7 ngày. Login ứng dụng đổi tay theo runbook mục 9 (migration đặt lại mật khẩu role); chưa có hàm xoay vòng tự động.
  - [x] 3.8 Chặn gọi thẳng API Gateway (M):
    - `OriginVerifySecret` + `OriginCustomHeaders` trên CloudFront; `OriginVerification` trả 403 khi thiếu header. Chỉ bật khi `CreateFrontendHosting=true`. `GmailRedirectUri` phải dùng địa chỉ CloudFront.
    - Trước tiên đổi `GmailRedirectUri` sang `<FrontendUrl>/api/account/gmail/callback` và đăng ký lại bên Google.
    - CloudFront gắn header bí mật (`OriginCustomHeaders`), User API từ chối request thiếu header này.
  - [ ]* 3.9 WAF trên CloudFront theo D7: bộ luật AWS quản lý và luật giới hạn theo IP. (S)
    - Chưa làm theo D7.
  - [x] 3.10 Bật IAM Access Analyzer. Kiểm tra CloudTrail có trail ghi vào S3. (S)
    - `infra/account-baseline.yaml`: CloudTrail mọi region, Access Analyzer, Cost Anomaly Detection.
  - _Kết quả mong đợi: RDS không còn truy cập được từ internet; secret không còn hiện trong cấu hình Lambda; gọi thẳng URL API Gateway bị từ chối; mọi luồng vẫn chạy._

- [ ] 4. Độ tin cậy và tác vụ nền
  - [ ] 4.1 EventBridge Scheduler (`Type: ScheduleV2`, `ScheduleExpressionTimezone: Asia/Ho_Chi_Minh`, tham số `State` mặc định `DISABLED`, `RetryPolicy`, DLQ riêng cho lịch kèm alarm):
    - [ ] a. Dọn tin cũ lúc 02:00 (tác vụ 6 của `.kiro/specs/job-retention/tasks.md`). Cần xong các tác vụ 1 đến 5 của spec đó trước. (M)
      - Chưa làm: cần các tác vụ 1 đến 5 và quyết định D1 đến D4 của spec job-retention.
    - [x] b. Quét lượt kẹt (đổi 2026-12-24: một lịch chung, dời sang 1 giờ sau mỗi lượt mới, thay `rate(15 minutes)`): đặt `failed` cho lượt ở `scraping` hoặc `processing` quá 20 phút, dùng lại logic của `StartAsync`, không còn phải đợi chủ lượt tạo lượt mới. (M)
      - `StaleRunSweepFunction` (lịch một lần `StaleRunSweepSchedule`, ban đầu là ScheduleV2 `rate(15 minutes)`), `JobCatalogService.CloseStaleRunsAsync` dùng chung với `StartAsync` (đóng lượt kẹt của mọi người), alarm `stale-run-sweep-errors`. Kiểm tra: `--stale-sweep`.
    - [ ] c. Cào nền buổi tối (`.kiro/specs/profile-background-scrape/tasks.md`). (L)
      - Chưa làm: cần các quyết định còn mở của spec profile-background-scrape.
  - [x] 4.2 AI Processor tự chạy tiếp khi hết `Time_Budget`: gửi lại message vào `AIProcessingQueue` kèm số lần chạy tiếp, dừng ở một số lần tối đa. Kiểm tra quota không bị tính hai lần, và thêm cờ kiểm tra trong `tests/FacebookFlow.Checks`. (M)
    - `ScrapeContinuation` + `ScrapeProcessingService.ContinueIfTimeLimitedAsync`, số lần nằm trong message (`ContinueCount`), không cần migration. Không tính quota: giống Xử lý lại. Kiểm tra: `--continuation`.
  - [ ] 4.3 AWS Lambda Power Tuning cho từng function: chọn bộ nhớ theo số đo, ghi kết quả vào tài liệu. (S)
    - Cần hệ thống đã deploy.
  - [ ] 4.4 Diễn tập khôi phục: restore theo thời điểm vào một instance tạm, chạy kiểm tra đọc, đo thời gian, ghi RTO và RPO đo được. Hỏi trước khi xóa instance tạm. (M)
    - Cần hệ thống đã deploy. Quy trình ở runbook mục 6.
  - [ ]* 4.5 Cold start của User API: đo `Init Duration`, thử ReadyToRun hoặc SnapStart (SnapStart có tính phí), giữ cách nào có lợi theo số đo. (M)
    - Cần hệ thống đã deploy.
  - _Kết quả mong đợi: không còn lượt kẹt quá 35 phút; lượt lớn chạy xong mà không cần bấm xử lý lại; bộ nhớ Lambda chọn theo số đo; RTO và RPO là số đã đo thật._

- [ ] 5. Tài liệu trình bày (làm song song với các giai đoạn)
  - [x] 5.1 `docs/architecture/well-architected.md`: bảng ưu tiên ở trên, tự đánh giá theo 6 trụ cột, nêu cái đã làm và cái chấp nhận chưa làm. (M)
    - `docs/architecture/well-architected.md`.
  - [x] 5.2 `docs/adr/`: mỗi quyết định lớn một file ngắn (bối cảnh, lựa chọn, hệ quả). Gồm: hai queue SQS, fck-nat thay NAT Gateway, giữ Lambda không chuyển Fargate, RDS Single-AZ, đọc secret lúc chạy, và (M):
    - `docs/adr/0001` đến `0007`.
    - **Asynchronous Request-Reply bằng poll thay WebSocket** (theo D4):
      - Bối cảnh: lượt cào chạy vài phút, chỉ chủ lượt theo dõi, kết quả lưu trong DB.
      - Phương án đã cân nhắc, kèm giá theo trang giá AWS: API Gateway WebSocket + Lambda ($1 mỗi triệu message, $0,25 mỗi triệu phút kết nối, cần authorizer và nơi lưu kết nối) và AppSync Events ($1 mỗi triệu thao tác, $0,08 mỗi triệu phút kết nối, xác thực Cognito và quản lý kết nối sẵn).
      - Lý do chọn poll: frontend vốn đã poll, gỡ được 2 Lambda và một route không xác thực, không thêm dịch vụ mới.
      - Hệ quả: mỗi lần poll là một lần gọi Lambda và một truy vấn DB, nên poll giãn nhịp và ngừng khi tab ẩn (tác vụ 1.10).
      - Khi nào xem lại, và hướng nâng cấp sang AppSync Events (kênh theo id tài khoản nội bộ, vì tài khoản đã liên kết Google có hai `sub`).
  - [x] 5.3 `docs/architecture/cost-estimate.md`: chi phí ước tính theo tháng ở hai mức tải, kèm link AWS Pricing Calculator. (S)
    - `docs/architecture/cost-estimate.md`.
  - [x] 5.4 `docs/operations/slo.md`: SLO và alarm tương ứng. Đề xuất: 95% request API dưới 1 giây; 99% lượt cào kết thúc trong 20 phút; không có message nằm trong DLQ quá 24 giờ. (S)
    - `docs/operations/slo.md`.
  - [x] 5.5 Cập nhật sơ đồ (`aws-architecture.p2a.yaml` và PNG) và README sau mỗi giai đoạn. (S)
    - Sơ đồ và README cập nhật theo kiến trúc hiện tại.

## Thứ tự và phụ thuộc

- 1.1 làm đầu tiên để mọi thay đổi sau có lịch sử.
- 1.11 phải xong trước lần deploy đầu tiên nếu ngày deploy sau mốc chặn tạo function `dotnet8`.
- 1.4 trước 2.3, vì pipeline deploy theo từng môi trường.
- 2.4 chạy được ngay khi runner còn kết nối được RDS. Sau giai đoạn 3 phải chuyển vào VPC theo D6.
- 3.1 trước 3.2 đến 3.5. 3.6 trước 3.7.
- 4.1a cần các tác vụ 1 đến 5 của spec job-retention.
- Giai đoạn 5 viết dần, mỗi giai đoạn xong thì cập nhật.

## Ghi chú

- Nếu chỉ có thời gian cho một phần: giai đoạn 0, giai đoạn 1 và tác vụ 5.1. Phần này cho thấy rõ nhất khả năng vận hành hệ thống.
- Chi phí tăng thêm đáng kể chỉ ở giai đoạn 3: fck-nat vài USD mỗi tháng, cộng WAF nếu bật. Các phần khác gần như miễn phí ở quy mô hiện tại.
