# Chạy và debug ở local

Đặc tả nghiệp vụ: [SPEC](../SPEC.md). Chuyển sang AWS: [Hướng dẫn phát hành](release-guide.md).

Mục tiêu: phát triển và kiểm thử cả backend lẫn frontend trên máy, không cần `sam deploy` cho mỗi thay đổi.

## 1. Sơ đồ

```text
Angular 20 (http://localhost:4200)  --HTTP-->  ASP.NET Core .NET 8 (http://localhost:5233)
        |                                                   |
   đăng nhập Cognito                                 PostgreSQL (localhost:5432)
```

- Giao diện đăng nhập qua Cognito thật. Backend mặc định yêu cầu access token.
- Cào chạy bằng `Task.Run` trong tiến trình backend khi `SCRAPING_QUEUE_URL` rỗng. Không cần SQS hay Lambda.
- Dữ liệu gốc lưu ở `temp-storage/` khi không có S3.

## 2. Yêu cầu máy

1. [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
2. [Node.js 20+ và npm](https://nodejs.org/)
3. PostgreSQL đang chạy ở cổng `5432`
4. Khóa Apify để thử cào Facebook

## 3. Cấu hình backend

Mở [`JobAggregator.Presentation/appsettings.Development.json`](../../JobAggregator.Presentation/appsettings.Development.json):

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

- Đổi `Username` và `Password` cho khớp PostgreSQL trên máy.
- File này nằm ngoài Git và bản publish. Không đưa khóa Apify vào file được commit.
- Khi deploy AWS, truyền `ApifySecretName` trỏ tới secret có trường `APIFY_API_KEY`.

Profile `http` trong [`launchSettings.json`](../../JobAggregator.Presentation/Properties/launchSettings.json) cần `ASPNETCORE_ENVIRONMENT=Development` và `SCRAPE_MAX_POSTS=50`, cổng `5233`.

## 4. Cấu hình frontend

Mở [`job-aggregator-ui/src/environments/environment.ts`](../../job-aggregator-ui/src/environments/environment.ts) và kiểm tra:

- `apiBaseUrl: 'http://localhost:5233/api/'`
- Thông tin Cognito (User Pool, app client, domain).
- `redirectSignIn: 'http://localhost:4200/auth/callback'` và `redirectSignOut: 'http://localhost:4200/'`. Hai URL này phải khớp callback và logout URL của app client.

## 5. Khởi chạy

Terminal 1, backend:

```powershell
dotnet ef database update --project JobAggregator.DataAccess --startup-project JobAggregator.Presentation
cd JobAggregator.Presentation
dotnet run --launch-profile http
```

Kết quả mong đợi: `Now listening on: http://localhost:5233`.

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
| `Authorization: Bearer dev-admin` | Admin, gói Pro |
| `Authorization: Bearer dev-user-pro` | Người dùng Pro |
| `Authorization: Bearer dev-user-free` | Người dùng Free |
| `Authorization: Bearer dev-user-limited` | Người dùng bị giới hạn |

Giao diện luôn dùng phiên Cognito. Cơ chế này tắt ở môi trường khác Development.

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
