# Hướng Dẫn Chạy & Debug Dự Án Ở Local (Local Development Guide)
> **Mục tiêu:** Thoát khỏi vòng lặp `sam deploy` mất thời gian. Phát triển, sửa lỗi và kiểm thử toàn bộ Backend & Frontend trực tiếp trên máy tính với thời gian phản hồi tức thì (1–2 giây).

---

## 1. Sơ đồ vận hành môi trường Local

```
[ Angular 20 Frontend ]  ---> (HTTP REST :5233) ---> [ ASP.NET Core .NET 8 Backend ]
   http://localhost:4200                                 http://localhost:5233
            |                                                     |
            v                                                     v
   [ Dev Mode Bypass ]                                  [ PostgreSQL Local ]
  (Không cần Cognito)                                    (localhost:5432)
```

* **Frontend:** Chạy bằng `ng serve` tại `http://localhost:4200`.
* **Backend:** Chạy bằng `dotnet run` tại `http://localhost:5233`.
* **Cơ sở dữ liệu:** 
  * **Khi chạy Local:** Kết nối **PostgreSQL Local** trên máy (`localhost:5432`).
  * **Khi deploy AWS:** Chuyển sang kết nối **Amazon RDS for PostgreSQL**.
* **Xác thực:** Đã bật cờ Dev Bypass, tự động nhận diện quyền `Dev Admin Pro`, không cần Cognito.

---

## 2. Bước 1: Cấu hình Backend (.NET 8)

Mở file [`JobAggregator.Presentation/appsettings.Development.json`](file:///d:/ADMIN/Documents/Project/JobAggregatorMVP/JobAggregator.Presentation/appsettings.Development.json) và kiểm tra nội dung kết nối PostgreSQL Local:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Frontend": {
    "Origin": "http://localhost:4200"
  },
  "Cognito": {
    "Issuer": "https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_X1dfux91l",
    "ClientId": "3vn2393bbgadsd25bog6ijbuqg",
    "UserPoolId": "ap-southeast-1_X1dfux91l"
  },
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres;Include Error Detail=true;"
  }
}
```

> [!TIP]
> Bạn có thể đổi `Username` và `Password` trong chuỗi kết nối trên cho khớp với tài khoản PostgreSQL đang cài trên máy bạn.

Thêm `"APIFY_API_KEY": "<khóa Apify của bạn>"` ở cấp gốc của
`JobAggregator.Presentation/appsettings.Development.json`. ASP.NET Core nạp file
này khi chạy ở môi trường `Development`. File này nằm ngoài Git và bản publish.
Khi deploy AWS, cung cấp `ApifySecretName` với tên secret có trường `APIFY_API_KEY`.

Kiểm tra file [`JobAggregator.Presentation/Properties/launchSettings.json`](file:///d:/ADMIN/Documents/Project/JobAggregatorMVP/JobAggregator.Presentation/Properties/launchSettings.json) để đảm bảo profile `http` đã có các biến môi trường cần thiết:

```json
{
  "profiles": {
    "http": {
      "commandName": "Project",
      "dotnetRunMessages": true,
      "launchBrowser": false,
      "applicationUrl": "http://localhost:5233",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development",
        "SCRAPE_MAX_POSTS": "50"
      }
    }
  }
}
```

---

## 3. Bước 2: Cấu hình Frontend (Angular 20)

Mở file [`job-aggregator-ui/src/environments/environment.ts`](file:///d:/ADMIN/Documents/Project/JobAggregatorMVP/job-aggregator-ui/src/environments/environment.ts):

```typescript
export const environment = {
  // Trỏ về backend local thay vì AWS API Gateway
  apiBaseUrl: 'http://localhost:5233/api/',
  cognito: {
    userPoolId: 'ap-southeast-1_X1dfux91l',
    userPoolClientId: '3vn2393bbgadsd25bog6ijbuqg',
    domain: 'jobagg-a8ed3480-a058-11f1-8efd-02d611e689a5.auth.ap-southeast-1.amazoncognito.com',
    redirectSignIn: 'http://localhost:4200/auth/callback',
    redirectSignOut: 'http://localhost:4200/',
  },
} as const;
```

Angular chạy local đăng nhập qua Cognito. Kiểm tra callback và logout URL của app client khớp với cấu hình trên. Backend mặc định yêu cầu access token. Nếu cần kiểm thử API riêng bằng các tài khoản seed, có thể bật `Auth__EnableLocalDevTokens=true` trong tiến trình ASP.NET Development và gửi token test tường minh như `Bearer dev-admin`. Giao diện luôn dùng phiên Cognito.

---

## 4. Bước 3: Khởi chạy hệ thống

Mở 2 cửa sổ Terminal (PowerShell):

### 🔹 Terminal 1: Chạy Migration (nếu chạy DB mới) và Chạy Backend
```powershell
# Chạy migration tạo 13 bảng vào database PostgreSQL
dotnet ef database update --project JobAggregator.DataAccess --startup-project JobAggregator.Presentation

# Khởi chạy Backend
cd JobAggregator.Presentation
dotnet run --launch-profile http
```
*Kết quả mong đợi:*
`Now listening on: http://localhost:5233`

### 🔹 Terminal 2: Chạy Frontend
```powershell
cd job-aggregator-ui
npm start
```
*Kết quả mong đợi:*
`Application bundle generation complete.`
Mở trình duyệt truy cập: `http://localhost:4200` (sẽ tự động vào thẳng `/jobs`).

---

## 5. Bước 4: Hướng dẫn Debug và Test từng tính năng

### 1. Xem & Tìm kiếm việc làm đã có trong DB
* Tại trang `/jobs`, chọn địa điểm hoặc nhập từ khóa (ví dụ: `developer`, `sale`).
* Bấm **Tìm kiếm**.
* Request `POST /api/jobs/search` sẽ truy vấn trực tiếp vào PostgreSQL và trả về danh sách việc làm gần nhất tức thì mà không cần qua Lambda.

### 2. Kiểm thử cào dữ liệu trực tiếp tại Local
* Khi bấm **Cào việc làm** ở màn hình `/jobs`:
  * Backend tự động kích hoạt background task `Task.Run` cào dữ liệu và bóc tách.
  * Không cần SQS, không cần Lambda.
  * Dữ liệu bóc tách được lưu thẳng vào PostgreSQL Local.

### 3. Kiểm thử tự động bằng test suite
* Dự án có sẵn bộ test tích hợp: [`tests/FacebookFlow.Checks`](file:///d:/ADMIN/Documents/Project/JobAggregatorMVP/tests/FacebookFlow.Checks).
* Chạy lệnh:
  ```powershell
  cd tests\FacebookFlow.Checks
  dotnet run
  ```

---

## 6. Xử lý các lỗi phổ biến khi chạy Local

| Triệu chứng lỗi | Nguyên nhân | Cách xử lý |
| :--- | :--- | :--- |
| **Connection refused 5432** | PostgreSQL Local chưa được bật | Mở `services.msc` và đảm bảo service `postgresql-x64` đang ở trạng thái Running. |
| **CORS error (blocked by CORS policy)** | Backend chưa nhận đúng Origin `http://localhost:4200` | Kiểm tra lại `appsettings.Development.json` đã có mục `"Frontend": { "Origin": "http://localhost:4200" }`. |
| **401 Unauthorized khi gọi API** | Thiếu access token hoặc phiên Cognito hết hạn | Đăng nhập lại. Khi gọi API bằng công cụ thử, gửi Cognito access token và kiểm tra đúng app client, User Pool. |

---

## 7. Khi chuyển sang Amazon RDS for PostgreSQL
* Khi bạn tạo cơ sở dữ liệu trên **Amazon RDS for PostgreSQL**, chỉ cần:
  1. Đổi `Host` trong `JobAggregator.Presentation/appsettings.json` thành Endpoint của RDS.
  2. Chạy lệnh:
     ```powershell
     dotnet ef database update --project JobAggregator.DataAccess --startup-project JobAggregator.Presentation
     ```
  3. Deploy AWS SAM với biến `DatabaseConnectionString`.
