# Chạy và debug ở local

Đặc tả nghiệp vụ: [SPEC](../SPEC.md). Chuyển sang AWS: [Hướng dẫn phát hành](release-guide.md).

Mục tiêu: phát triển và kiểm thử cả backend lẫn frontend trên máy, không cần `sam deploy` cho mỗi thay đổi.

## 1. Sơ đồ

```text
Angular 20 (http://localhost:4200)  --HTTP-->  ASP.NET Core .NET 10 (http://localhost:5233)
        |                                                   |
   đăng nhập Cognito                                 PostgreSQL (localhost:5432)
```

- Giao diện đăng nhập qua Cognito thật. Backend mặc định yêu cầu access token.
- Cào chạy bằng `Task.Run` trong tiến trình backend khi `SCRAPING_QUEUE_URL` rỗng. Không cần SQS hay Lambda.
- Dữ liệu gốc lưu ở `temp-storage/` khi `RAW_DATA_BUCKET` rỗng (mặc định ở local).

## 2. Yêu cầu máy

1. [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
2. [Node.js 20+ và npm](https://nodejs.org/)
3. PostgreSQL đang chạy ở cổng `5432`
4. Công cụ EF Core: `dotnet tool install --global dotnet-ef`
5. Khóa Apify và quyền gọi Amazon Bedrock (credentials AWS trên máy) để thử cào Facebook. Tìm kiếm và cào Vieclam24h không cần hai thứ này

## 3. Cấu hình backend

`appsettings.Development.json` không nằm trong Git. Tạo nó từ file mẫu [`appsettings.Development.sample.json`](../../src/JobAggregator.Presentation/appsettings.Development.sample.json):

```powershell
Copy-Item src/JobAggregator.Presentation/appsettings.Development.sample.json src/JobAggregator.Presentation/appsettings.Development.json
```

Rồi điền giá trị của môi trường bạn dùng, ví dụ:

```json
{
  "Frontend": { "Origin": "http://localhost:4200" },
  "Cognito": {
    "Issuer": "https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_X1dfux91l",
    "ClientId": "3vn2393bbgadsd25bog6ijbuqg",
    "UserPoolId": "ap-southeast-1_X1dfux91l"
  },
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres;Include Error Detail=true;"
  },
  "APIFY_API_KEY": "<khóa Apify của bạn>"
}
```

- Đổi `Database`, `Username` và `Password` cho khớp PostgreSQL trên máy. `dotnet ef database update` tạo database nếu chưa có.
- File này nằm ngoài Git và bản publish. Không đưa khóa Apify vào file được commit.
- Khi deploy AWS, truyền `ApifySecretName` trỏ tới secret có trường `APIFY_API_KEY`.

`Properties/launchSettings.json` cũng không nằm trong Git. Backend chỉ cần `ASPNETCORE_ENVIRONMENT=Development` và cổng `5233`; lệnh ở mục 5 đặt cả hai mà không cần file này. Biến `SCRAPE_MAX_POSTS` (tùy chọn) hạ trần số tin mỗi lượt khi thử ở local.

## 4. Cấu hình frontend

Mở [`job-aggregator-ui/src/environments/environment.ts`](../../job-aggregator-ui/src/environments/environment.ts) và kiểm tra:

- `apiBaseUrl: 'http://localhost:5233/api/'`
- Thông tin Cognito (User Pool, app client, domain).
- `redirectSignIn: 'http://localhost:4200/auth/callback'` và `redirectSignOut: 'http://localhost:4200/'`. Hai URL này phải khớp callback và logout URL của app client.

## 5. Khởi chạy

Terminal 1, backend:

```powershell
dotnet ef database update --project src/JobAggregator.Infrastructure --startup-project src/JobAggregator.Presentation
cd src/JobAggregator.Presentation
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --no-launch-profile -- --urls http://localhost:5233
```

Nếu máy đã có `launchSettings.json` với profile `http`, `dotnet run --launch-profile http` cho kết quả tương tự.

Kết quả mong đợi: `Now listening on: http://localhost:5233`. Swagger ở `http://localhost:5233/swagger` (chỉ có ở Development).

Terminal 2, frontend:

```powershell
cd job-aggregator-ui
npm start
```

Kết quả mong đợi: `Application bundle generation complete.` Mở `http://localhost:4200`.

## 6. Token thử cho kiểm thử API

Khi cần gọi API bằng công cụ mà không có phiên Cognito, bật `Auth__EnableLocalDevTokens=true` cho tiến trình ASP.NET ở môi trường Development. Sau đó gửi một trong các header sau:

| Header | Tài khoản mô phỏng |
| :--- | :--- |
| `Authorization: Bearer dev-admin` | Admin, có sẵn gói Pro và hồ sơ mẫu |
| `Authorization: Bearer dev-user-pro` | Người dùng thường, có sẵn gói Pro và hồ sơ mẫu |
| `Authorization: Bearer dev-user-free` | Người dùng Free, hồ sơ trống |
| `Authorization: Bearer dev-user-limited` | Người dùng Free có hồ sơ mẫu |

`dev-admin` và `dev-user-pro` được tạo cùng gói Pro (hạn một năm) ở lần gọi đầu tiên. Gói đã bị đổi sau đó được giữ nguyên, nên vẫn thử được việc cấp và gỡ Pro bằng `PUT /api/admin/users/{id}/subscription`.

Trong Swagger, bấm **Authorize** và dán riêng token (ví dụ `dev-admin`), không kèm chữ `Bearer`; Swagger tự thêm. Nhờ gói Pro có sẵn, hai tài khoản này thử được mọi tính năng trên database trống.

Giao diện luôn dùng phiên Cognito. Cơ chế này tắt ở môi trường khác Development: token thử bị từ chối với `401`, Swagger và `POST /api/jobs/init-db` không tồn tại.

## 7. Kiểm thử

| Mục đích | Lệnh |
| :--- | :--- |
| Unit test Angular | `cd job-aggregator-ui` rồi `npx ng test --watch=false --browsers=ChromeHeadless` |
| Build Angular | `cd job-aggregator-ui` rồi `npx ng build` |
| Unit test (xUnit, không cần DB) | `dotnet test tests\JobAggregator.UnitTests -c Release` |
| Kiểm tra luồng Facebook | `cd tests\FacebookFlow.Checks` rồi `dotnet run` |
| Kiểm tra xác thực | `cd tests\Auth.Checks` rồi `dotnet run` |

Quy trình kiểm tra tay trước phát hành: [Hiện trạng và lộ trình](../status-and-roadmap.md).

## 8. Lỗi thường gặp

| Triệu chứng | Nguyên nhân | Cách xử lý |
| :--- | :--- | :--- |
| `Connection refused 5432` | PostgreSQL chưa chạy | Mở `services.msc`, bật service `postgresql-x64`. |
| Lỗi CORS | Backend chưa nhận đúng origin | Đặt `"Frontend": { "Origin": "http://localhost:4200" }` trong `appsettings.Development.json`. |
| `401 Unauthorized` | Thiếu access token hoặc phiên Cognito hết hạn | Đăng nhập lại. Khi gọi bằng công cụ, dùng access token đúng User Pool và app client, hoặc token thử ở mục 6. |
| `403 account_suspended` | Tài khoản đang bị khóa | Admin mở khóa ở trang `/admin`. |

## 9. Xem trace và log bằng Grafana

Phần này không bắt buộc. Không đặt biến `OTEL_EXPORTER_OTLP_ENDPOINT` thì backend không gửi gì và chạy như các mục trên ([ADR 0009](../adr/0009-observability-otlp.md)).

1. Chạy Grafana, Tempo và Loki trong một container (cần Docker Desktop):

   ```powershell
   docker compose -f docker/observability.compose.yaml up -d
   ```

2. Ở terminal backend, đặt thêm một biến trước `dotnet run`:

   ```powershell
   $env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://localhost:4318'
   ```

3. Dùng ứng dụng vài thao tác, rồi mở `http://localhost:3000` (không cần đăng nhập) và vào **Explore**.

Truy vấn mẫu với nguồn dữ liệu Tempo:

```text
{ resource.service.name = "job-aggregator-api" }
{ span.scrape.run.id = "<RunId>" }
{ name = "scrape.process" && span.scrape.status = "failed" }
```

Truy vấn mẫu với nguồn dữ liệu Loki:

```text
{service_name="job-aggregator-api"} | RunId="<RunId>"
{service_name="job-aggregator-api"} | trace_id="<mã trace>"
```

Ở local không có queue, nên request tạo lượt, bước lấy dữ liệu (`scrape.fetch`) và bước xử lý (`scrape.process`) nằm chung một trace, dưới tên dịch vụ `job-aggregator-api`. Mỗi lệnh SQL và mỗi lời gọi HTTP ra ngoài là một span con. Dữ liệu được gửi theo lô, nên hiện sau vài giây.

Tắt: bỏ biến môi trường rồi chạy lại backend. Dừng container bằng `docker compose -f docker/observability.compose.yaml down`; thêm `-v` để xóa dữ liệu đã lưu.
