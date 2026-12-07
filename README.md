# 🌟 JobAggregatorMVP — Hệ Thống Tổng Hợp Việc Làm Đa Nguồn

> **Nền tảng thu thập, bóc tách cấu trúc bằng GenAI và tìm kiếm việc làm từ đa kênh (Vieclam24h, Nhóm Facebook) trên giao diện Web Angular và cơ sở dữ liệu PostgreSQL (Local & Amazon RDS).**

[![.NET 8](https://img.shields.io/badge/.NET-8.0-purple.svg)](https://dotnet.microsoft.com/)
[![Angular](https://img.shields.io/badge/Angular-20-red.svg)](https://angular.dev/)
[![PostgreSQL](https://img.shields.io/badge/Database-PostgreSQL%20Local%20%2F%20Amazon%20RDS-blue.svg)](https://aws.amazon.com/rds/postgresql/)

---

## 📌 1. Giới Thiệu Dự Án

**JobAggregatorMVP** giúp giải quyết bài toán phân mảnh tin tuyển dụng tại Việt Nam:
* **Tự động thu thập (Crawl/Scrape):** Thu thập tin việc làm từ **Vieclam24h** và các **Nhóm Facebook tuyển dụng** (qua Apify).
* **Chuẩn hóa thông minh bằng AI (Amazon Bedrock Claude 3 Haiku):** Trích xuất tự động các trường (*Tiêu đề, Mức lương, Yêu cầu, Địa điểm, Liên hệ*), kèm tính năng **AI Vision đọc chữ từ ảnh banner Facebook**.
* **Tìm kiếm tức thì (High Performance):** Tách biệt luồng truy vấn DB với luồng cào ngầm; người dùng tìm kiếm dữ liệu đã lưu với tốc độ phản hồi tính bằng mili-giây.
* **Cơ sở dữ liệu:** Quản lý dữ liệu tập trung trên **PostgreSQL Local** (khi dev) và sẵn sàng chuyển sang **Amazon RDS for PostgreSQL** (khi deploy).

---

## 🏗️ 2. Kiến Trúc Hệ Thống (Architecture)

<details>
<summary><b>🔍 Bấm vào đây để xem chi tiết Sơ đồ Kiến trúc & Luồng hoạt động</b></summary>
<br/>

Hệ thống phân tách rõ ràng giữa luồng tìm kiếm trực tiếp và luồng cào xử lý ngầm:

```mermaid
flowchart TD
    subgraph Client["🖥️ Frontend (Angular 20)"]
        UI["Web UI (localhost:4200)"]
    end

    subgraph Backend["⚙️ Backend (.NET 8 Minimal API)"]
        API["User API (localhost:5233)"]
        Fetcher["Data Fetcher Service"]
        AI["AI Processor (Claude 3 Haiku)"]
    end

    subgraph Storage["🗄️ Database & Dịch vụ ngoài"]
        DB[("PostgreSQL Local / Amazon RDS")]
        S3[("Local Disk / Amazon S3 (Raw JSON)")]
        Apify["Apify Actor (Facebook)"]
    end

    UI -->|1. Tìm kiếm / Cào việc| API
    API -->|2. Đọc nhanh dữ liệu| DB
    API -->|3. Kích hoạt cào ngầm| Fetcher
    Fetcher -->|4. Lấy bài viết| Apify
    Fetcher -->|5. Lưu JSON thô| S3
    Fetcher -->|6. Chuyển dữ liệu| AI
    AI -->|7. Bóc tách & Chuẩn hóa| DB
    UI -.->|8. Tự cập nhật giao diện| API
```

> 👉 **Đặc tả và kiến trúc chi tiết:** [**`docs/SPEC.md`**](docs/SPEC.md) · [Luồng cào Facebook](docs/architecture/facebook-scrape-flow.md)

</details>

---

## 🚀 3. Hướng Dẫn Chạy & Debug Ở Môi Trường Local (Local First)

Dự án hiện tại được cấu hình để **chạy PostgreSQL ở Local trước**, sau đó khi bạn chuẩn bị hạ tầng AWS thì chuyển sang **Amazon RDS for PostgreSQL**.

### 📋 Yêu cầu môi trường máy tính:
1. [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
2. [Node.js (v20+) & npm](https://nodejs.org/)
3. [PostgreSQL](https://www.postgresql.org/download/) cài sẵn trên máy (service đang chạy cổng `5432`).

---

### Bước 1: Khởi tạo Database PostgreSQL Local
1. Mở file [`JobAggregator.Presentation/appsettings.Development.json`](JobAggregator.Presentation/appsettings.Development.json) kiểm tra chuỗi kết nối:
   ```json
   "ConnectionStrings": {
     "DefaultConnection": "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres;Include Error Detail=true;"
   }
   ```
   *(Sửa lại `Username` và `Password` đúng với tài khoản PostgreSQL trên máy của bạn).*
2. Chạy lệnh áp dụng các migration và tạo bảng dữ liệu:
   ```powershell
   dotnet ef database update --project JobAggregator.DataAccess --startup-project JobAggregator.Presentation
   ```

---

### Bước 2: Khởi động Backend (.NET 8)
Mở một cửa sổ Terminal:
```powershell
cd JobAggregator.Presentation
dotnet run --launch-profile http
```
* **Địa chỉ Backend:** `http://localhost:5233`
* **Xác thực:** Giao diện đăng nhập qua Cognito. Để gọi API bằng công cụ mà không có phiên Cognito, bật `Auth__EnableLocalDevTokens=true` rồi dùng token thử (xem [`docs/operations/local-development.md`](docs/operations/local-development.md)).

---

### Bước 3: Khởi động Frontend (Angular 20)
Mở một cửa sổ Terminal thứ hai:
```powershell
cd job-aggregator-ui
npm start
```
* **Địa chỉ Frontend:** `http://localhost:4200`
* Mở trình duyệt và đăng nhập. Trang tìm kiếm và cào là [**`/scrape`**](http://localhost:4200/scrape) (đường dẫn cũ `/jobs` chuyển hướng về đây).

---

## 🎮 4. Hướng Dẫn Kiểm Thử Các Tính Năng Chính

| Tính năng | Thao tác trên giao diện | Cơ chế hoạt động ngầm |
| :--- | :--- | :--- |
| **🔍 Tìm kiếm việc làm** | Vào `/scrape`, chọn tỉnh/thành hoặc gõ từ khóa (vd: `sale`, `developer`) ➔ Bấm **Tìm kiếm**. | API gọi trực tiếp vào bảng `JobPosts` trên PostgreSQL, trả kết quả tức thì. |
| **🕷️ Cào việc từ Vieclam24h** | Chọn nguồn **Việc Làm 24h**, gõ từ khóa và số lượng bài ➔ Bấm **Cào việc làm**. | C# cào trực tiếp từ HTML/Next.js của Vieclam24h, bóc tách và lưu vào DB. |
| **👥 Cào việc từ Facebook** | Chọn nguồn **Facebook**, chọn một nhóm trong danh sách ➔ Bấm **Cào việc làm**. | C# gọi Apify Actor lấy bài viết ➔ Claude 3 Haiku bóc tách và lưu DB. |
| **📜 Xem lịch sử cào** | Truy cập đường dẫn `/history`. | Hiển thị danh sách các lần cào trước đó kèm số bài thành công/thất bại. |
| **🔄 Xử lý lại (Retry)** | Tại trang `/history`, các đợt bị lỗi sẽ có nút **Xử lý lại**. | Sử dụng lại dữ liệu gốc đã lưu trong đĩa/S3 để phân tích lại, không cào lại từ đầu. |
| **👑 Quản trị hệ thống** | Truy cập đường dẫn `/admin`. | Xem danh sách người dùng, cấp/thu hồi gói Pro, cập nhật hạn mức Quota. |

---

## 📂 5. Cấu Trúc Thư Mục Dự Án

```text
JobAggregatorMVP/
├── JobAggregator.Presentation/     # ASP.NET Core Minimal APIs & AWS Lambda Handlers
├── JobAggregator.BusinessLogic/    # Xử lý nghiệp vụ lõi (Clean Architecture)
├── JobAggregator.DataAccess/       # Tầng truy xuất dữ liệu (Entity Framework Core 8)
├── job-aggregator-ui/              # Ứng dụng Frontend (Angular 20 Standalone)
├── tests/                          # Bộ kiểm thử tự động (Auth.Checks, FacebookFlow.Checks)
├── docs/                           # Thư mục toàn bộ tài liệu kỹ thuật chi tiết
├── template.yaml                   # AWS SAM CloudFormation template cho production
└── README.md                       # Tài liệu hướng dẫn chính (File này)
```

---

## 📖 6. Mục Lục Tài Liệu (`/docs`)

Bắt đầu từ [**`docs/SPEC.md`**](docs/SPEC.md), đặc tả tổng quát và là nguồn sự thật về nghiệp vụ. Bản đồ đầy đủ ở [`docs/README.md`](docs/README.md).

| Nhóm | Tài liệu |
| :--- | :--- |
| Đặc tả | [`docs/SPEC.md`](docs/SPEC.md) |
| Tiến độ | [`docs/status-and-roadmap.md`](docs/status-and-roadmap.md): hiện trạng, việc cần kiểm tra trước phát hành, lộ trình |
| Kiến trúc | [`facebook-scrape-flow.md`](docs/architecture/facebook-scrape-flow.md), [`google-oauth-setup.md`](docs/architecture/google-oauth-setup.md), [`admin-account-status-api.md`](docs/architecture/admin-account-status-api.md) |
| Vận hành | [`local-development.md`](docs/operations/local-development.md), [`release-guide.md`](docs/operations/release-guide.md) |
| Lưu trữ | [`docs/archive/`](docs/archive) |

---

## ☁️ 7. Chuyển Đổi Sang Amazon RDS for PostgreSQL (Khi Sẵn Sàng)

Khi bạn khởi tạo Instance cơ sở dữ liệu trên **Amazon RDS for PostgreSQL**:

1. **Cập nhật Connection String:** Mở `JobAggregator.Presentation/appsettings.json`, điền endpoint của RDS:
   ```json
   "ConnectionStrings": {
     "DefaultConnection": "Host=your-rds-endpoint.ap-southeast-1.rds.amazonaws.com;Port=5432;Database=jobaggregator;Username=postgres;Password=your_password;SSL Mode=Require;Trust Server Certificate=true;"
   }
   ```
2. **Đồng bộ bảng dữ liệu lên RDS:**
   ```powershell
   dotnet ef database update --project JobAggregator.DataAccess --startup-project JobAggregator.Presentation
   ```
3. **Triển khai AWS SAM:**
   ```powershell
   sam build
   sam deploy --parameter-overrides DatabaseConnectionString="<CHUỖI_KẾT_NỐI_RDS>"
   ```
