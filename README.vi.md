# GomViec (JobAggregatorMVP)

[English](README.md) · **Tiếng Việt**

Tin tuyển dụng tại Việt Nam nằm rải rác trên các trang việc làm và nhóm Facebook, mỗi nơi một định dạng. GomViec
thu thập tin từ **Vieclam24h** và các **nhóm Facebook công khai**, dùng mô hình AI để đưa chữ tự do và ảnh về cùng
một bộ trường, lưu vào một kho PostgreSQL và cho người dùng đã đăng nhập tìm kiếm trong kho đó.

[![.NET 10](https://img.shields.io/badge/.NET-10.0-purple.svg)](https://dotnet.microsoft.com/)
[![Angular 20](https://img.shields.io/badge/Angular-20-red.svg)](https://angular.dev/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-local%20%2F%20Amazon%20RDS-blue.svg)](https://aws.amazon.com/rds/postgresql/)
[![AWS SAM](https://img.shields.io/badge/AWS-SAM%20%2F%20CloudFormation-orange.svg)](template.yaml)

<!--
  Kho mã chưa có đường dẫn bản chạy thử và ảnh chụp màn hình.
  Khi có:
    1. Ghi đường dẫn vào đây, ví dụ:  **Bản chạy thử:** https://<distribution>.cloudfront.net
    2. Lưu ảnh thành docs/images/home.png, docs/images/scrape.png và docs/images/admin.png,
       rồi xóa chú thích này và chú thích ở mục "Ảnh chụp màn hình" bên dưới.
-->

## Hệ thống làm gì

| Phần | Người dùng làm được gì |
| :--- | :--- |
| Tìm kiếm | Tìm trong tin đã lưu của một nguồn hoặc mọi nguồn, theo từ khóa, ngành nghề, kinh nghiệm, tỉnh/thành và quận/huyện. Tìm kiếm chỉ đọc database: không tạo lượt cào và không tốn hạn mức. |
| Cào tin | Yêu cầu N tin phù hợp từ Vieclam24h (theo từ khóa) hoặc từ một nhóm Facebook. Lượt cào được đưa vào hàng đợi, trang theo dõi tiến độ, và kết quả cho biết đã đọc, khớp và loại bao nhiêu bài, cùng lý do lượt dừng. |
| Trích xuất bằng AI | Bài Facebook đi qua Amazon Bedrock (Amazon Nova Lite). Mô hình xác định bài có phải tin tuyển dụng không và trích tiêu đề, lương, yêu cầu, địa điểm, liên hệ, kể cả chữ nằm trong ảnh của bài. |
| Lịch sử | Xem các lượt cào của chính mình, hạn mức đã dùng trong ngày và thống kê. Lượt lỗi hoặc hoàn tất một phần được xử lý lại từ dữ liệu gốc đã lưu, không đọc lại nguồn. |
| Ứng tuyển | Đánh dấu tin đã ứng tuyển hoặc đã từ chối, và gửi thư ứng tuyển từ chính tài khoản Gmail của mình kèm CV. |
| Hồ sơ | Lưu hồ sơ tìm việc (ngành nghề, kỹ năng, khu vực, ca làm, lương) và lọc kho tin theo từng phần của hồ sơ. |
| Quản trị | Xem danh sách tài khoản, cấp hoặc gỡ gói Pro, khóa tài khoản (đồng bộ sang Cognito), đổi hạn mức Pro, tạm tắt việc cào và xem số liệu toàn hệ thống. Mọi thay đổi cần lý do và được ghi vào nhật ký kiểm toán. |

Gói: tài khoản **Free** tìm trong tin đã lưu. Tài khoản **Pro** được cào thêm, trong giới hạn số nhóm Facebook mỗi
ngày và số tin mỗi lượt. **Admin** quản lý tài khoản và hạn mức.

<!-- Ảnh chụp màn hình: thêm vào đây khi đã có tệp.
![Trang chủ](docs/images/home.png)
![Cào tin](docs/images/scrape.png)
![Quản trị](docs/images/admin.png)
-->

## Kiến trúc

Tìm kiếm và cào đi hai đường riêng. Một lần tìm kiếm là một truy vấn database. Một lượt cào được API tiếp nhận rồi
chạy nền qua hai hàng đợi, nên nguồn chậm hay AI chậm không giữ request nào mở.

```mermaid
flowchart TD
    UI["Angular 20 SPA"]

    subgraph Backend[".NET 10"]
        API["User API (minimal API)"]
        Fetcher["Data Fetcher"]
        AI["AI Processor"]
    end

    DB[("PostgreSQL")]
    Raw[("Dữ liệu gốc: đĩa hoặc Amazon S3")]
    Source["Vieclam24h / Apify (nhóm Facebook)"]
    Bedrock["Amazon Bedrock (Nova Lite)"]

    UI -->|tìm kiếm, tạo lượt cào, hỏi trạng thái| API
    API -->|đọc và ghi| DB
    API -->|hàng đợi cào| Fetcher
    Fetcher -->|đọc bài| Source
    Fetcher -->|lưu dữ liệu đã đọc| Raw
    Fetcher -->|hàng đợi xử lý| AI
    AI -->|phân loại và trích xuất| Bedrock
    AI -->|lưu tin, chốt lượt| DB
```

Trên máy lập trình viên không có hàng đợi: hai bước nền chạy ngay trong tiến trình API.

Trên AWS, API, bước đọc nguồn và các tác vụ theo lịch là Lambda function, database là Amazon RDS for PostgreSQL
trong subnet riêng, và ở môi trường production AI Processor chạy bằng Fargate task. Function trong VPC ra internet
bằng IPv6 nên không cần NAT gateway. Giao diện được phục vụ từ S3 qua CloudFront.

![Kiến trúc AWS](docs/architecture/diagrams/aws-architecture.png)

Lý do của các lựa chọn này được ghi trong [các quyết định kiến trúc (ADR)](docs/adr/README.md).

## Công nghệ

| Tầng | Công nghệ |
| :--- | :--- |
| Giao diện | Angular 20 (standalone component, signal, route tải chậm), AWS Amplify để đăng nhập Cognito |
| API | ASP.NET Core 10 minimal API, chạy trên AWS Lambda hoặc Kestrel |
| Dữ liệu | PostgreSQL, Entity Framework Core 10 (Npgsql), migration |
| Xử lý nền | Amazon SQS, AWS Lambda, AWS Fargate, EventBridge Scheduler |
| AI | Amazon Bedrock, Amazon Nova Lite (chữ và ảnh) |
| Đăng nhập | Amazon Cognito: email và mật khẩu, MFA bằng TOTP, đăng nhập Google có liên kết tài khoản |
| Hạ tầng | AWS SAM và CloudFormation (`template.yaml`, `infra/`), CloudFront, S3, Secrets Manager, KMS |
| Cache | `HybridCache`, trong bộ nhớ, cho phép đọc giống nhau với mọi tài khoản |
| Quan sát | Log, alarm và dashboard trên CloudWatch; tùy chọn gửi trace và log bằng OpenTelemetry qua OTLP sang Grafana (Tempo, Loki) |
| CI/CD | GitHub Actions với OIDC, cfn-lint, Checkov, gitleaks, triển khai API theo canary |

## Chạy trên máy cá nhân

Cần [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [Node.js 20 trở lên](https://nodejs.org/),
[PostgreSQL](https://www.postgresql.org/download/) chạy ở cổng 5432 và công cụ EF Core
(`dotnet tool install --global dotnet-ef`).

Đăng nhập trên giao diện cần một Amazon Cognito user pool. Cào Facebook cần khóa Apify và quyền gọi Amazon Bedrock.
Tìm kiếm và cào Vieclam24h không cần hai thứ này.

**1. Database.** Tạo file cấu hình từ file mẫu (file thật không nằm trong Git), sửa chuỗi kết nối và thông tin
Cognito trong đó, rồi áp migration:

```powershell
Copy-Item src/JobAggregator.Presentation/appsettings.Development.sample.json src/JobAggregator.Presentation/appsettings.Development.json
dotnet ef database update --project src/JobAggregator.Infrastructure --startup-project src/JobAggregator.Presentation
```

**2. Backend.** API chạy ở `http://localhost:5233`, Swagger ở `/swagger`:

```powershell
cd src/JobAggregator.Presentation
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --no-launch-profile -- --urls http://localhost:5233
```

**3. Frontend.** Ứng dụng mở ở `http://localhost:4200`:

```powershell
cd job-aggregator-ui
npm install
npm start
```

Sau khi đăng nhập, trang chủ tìm trong tin đã lưu, `/scrape` tạo lượt cào, `/history` liệt kê các lượt của bạn và
`/admin` là khu quản trị.

Để gọi API từ Swagger hoặc curl mà không có phiên Cognito, đặt `Auth__EnableLocalDevTokens=true` rồi dùng một
token thử (`dev-admin`, `dev-user-pro`, `dev-user-free`, `dev-user-limited`). Token thử chỉ có hiệu lực ở môi
trường Development. Chi tiết ở [`docs/operations/local-development.md`](docs/operations/local-development.md).

## Cấu trúc dự án

```text
src/                               Backend, một solution (JobAggregator.slnx), theo Clean Architecture
  JobAggregator.Domain/            Entity và hằng số nghiệp vụ; không phụ thuộc gì
  JobAggregator.Application/       Use case và quy tắc nghiệp vụ theo tính năng (Accounts/, Admin/, ApplyByEmail/,
                                   Catalog/, Scraping/), cùng các interface chúng cần (Abstractions/)
  JobAggregator.Infrastructure/    EF Core và PostgreSQL, AWS (SQS, S3, Bedrock, KMS, Scheduler), các nguồn cào, Google
  JobAggregator.Presentation/      Route HTTP, middleware đăng nhập, Lambda handler, adapter Cognito; ghép mọi thứ lại
job-aggregator-ui/                 Ứng dụng Angular, mỗi tính năng một thư mục
tests/                             Unit test xUnit và kiểm thử tích hợp trên PostgreSQL
infra/, template.yaml              Hạ tầng AWS dưới dạng code
docs/                              Đặc tả, quyết định kiến trúc, hướng dẫn vận hành
```

Phụ thuộc hướng vào trong: Presentation → Infrastructure → Application → Domain. Use case đọc và ghi qua một
repository cho mỗi aggregate và unit of work (`IUnitOfWork`), và chỉ gọi AWS và các nguồn cào qua interface của
chính nó; Application không tham chiếu EF Core. Endpoint gọi mỗi use case qua interface của nó (`IScrapeRunService`,
`IJobSearchService`, ...). Test kiến trúc ở `tests/JobAggregator.UnitTests/Architecture/` giữ các quy tắc này
([ADR 0011](docs/adr/0011-clean-architecture.md)).

Endpoint chỉ chuyển đổi HTTP. Nghiệp vụ nằm trong các service, mỗi service đặt tên theo việc nó làm:

| Cần tìm | Mở |
| :--- | :--- |
| Tạo, xử lý lại và đọc trạng thái một lượt cào | `src/JobAggregator.Application/Scraping/ScrapeRunService.cs` |
| Tìm trong tin đã lưu | `src/JobAggregator.Application/Catalog/JobSearchService.cs` |
| Lịch sử lượt cào, hạn mức đã dùng, thống kê | `src/JobAggregator.Application/Scraping/ScrapeHistoryService.cs` |
| Nhóm Facebook và hạn mức nhóm mỗi ngày | `src/JobAggregator.Application/Scraping/FacebookGroupService.cs` |
| Đăng nhập, hồ sơ, liên kết Google | `src/JobAggregator.Application/Accounts/` |
| Quản trị tài khoản, gói, cài đặt kho tin, trang tổng quan | `src/JobAggregator.Application/Admin/` |
| Đọc bài từ nguồn và xử lý bằng AI | `src/JobAggregator.Application/Scraping/Fetching/` và `Scraping/Processing/`; phần gọi nguồn ở `src/JobAggregator.Infrastructure/Scraping/` |
| Các interface mà use case phụ thuộc (repository, unit of work, AWS, nguồn cào) | `src/JobAggregator.Application/Abstractions/` |
| Database: context, repository, unit of work, migration | `src/JobAggregator.Infrastructure/Persistence/` |
| Ứng tuyển qua email (Gmail, CV) | `src/JobAggregator.Application/ApplyByEmail/` |
| Route HTTP | `src/JobAggregator.Presentation/Jobs/`, `Auth/` và `Apply/` |
| Cấu trúc Angular và quy tắc phụ thuộc | [`job-aggregator-ui/ARCHITECTURE.md`](job-aggregator-ui/ARCHITECTURE.md) |

## Kiểm thử

| Nội dung | Lệnh |
| :--- | :--- |
| Unit test (xUnit, không cần database) | `dotnet test tests/JobAggregator.UnitTests -c Release` |
| Kiểm tra đăng nhập và CORS | `dotnet run --project tests/Auth.Checks -c Release` |
| Kiểm tra luồng cào, một phần chạy trên PostgreSQL | `dotnet run --project tests/FacebookFlow.Checks -c Release` (các cờ xem trong `.github/workflows/ci.yml`) |
| Unit test Angular | `cd job-aggregator-ui` rồi `npx ng test --watch=false --browsers=ChromeHeadless` |
| Lint Angular, gồm cả quy tắc phụ thuộc | `cd job-aggregator-ui` rồi `npm run lint` |

CI chạy tất cả ở mỗi lần push, cùng với kiểm tra template (cfn-lint, Checkov) và quét secret (gitleaks).

## Triển khai lên AWS

Hạ tầng là code: `template.yaml` (SAM) cho ứng dụng và `infra/*.yaml` cho tài khoản, CI, mạng và database. Thứ tự
và lệnh ở [hướng dẫn phát hành](docs/operations/release-guide.md).

- **CD** (`.github/workflows/deploy.yml`): merge vào `main` tự deploy `dev`. `prod` chờ duyệt, deploy API theo
  canary và chạy migration trong VPC. GitHub đăng nhập AWS bằng OIDC nên không lưu access key.
- **Secret** nằm trong AWS Secrets Manager và được đọc lúc function khởi động. Template và `samconfig.toml` chỉ
  chứa tên secret.

## Tài liệu

Bắt đầu từ [`docs/SPEC.md`](docs/SPEC.md), đặc tả tổng quát và là nguồn sự thật về nghiệp vụ. Bản đồ đầy đủ ở
[`docs/README.md`](docs/README.md).

| Nhóm | Tài liệu |
| :--- | :--- |
| Đặc tả | [`docs/SPEC.md`](docs/SPEC.md) |
| Kế hoạch | [`docs/status-and-roadmap.md`](docs/status-and-roadmap.md): việc đã xong, việc cần kiểm tra trước phát hành, vấn đề còn mở, lộ trình |
| Kiến trúc | [`well-architected.md`](docs/architecture/well-architected.md) (tự đánh giá 6 trụ cột), [ADR](docs/adr/README.md), [`cost-estimate.md`](docs/architecture/cost-estimate.md), [`facebook-scrape-flow.md`](docs/architecture/facebook-scrape-flow.md), [`google-oauth-setup.md`](docs/architecture/google-oauth-setup.md), [`admin-account-status-api.md`](docs/architecture/admin-account-status-api.md) |
| Vận hành | [`local-development.md`](docs/operations/local-development.md), [`release-guide.md`](docs/operations/release-guide.md) (thứ tự triển khai, CI/CD), [`runbooks.md`](docs/operations/runbooks.md), [`slo.md`](docs/operations/slo.md) |
