# Kế Hoạch Chuyển Đổi Môi Trường (Dev-to-Prod Plan)
> **Mục tiêu:** Giữ nguyên 100% cấu hình và mã nguồn AWS Production, đồng thời cung cấp "chế độ công tắc" (Development Mode) để dev và test siêu tốc dưới Local.

---

## 1. Bản đồ đối chiếu kiến trúc (Architecture Comparison)

| Thành phần | Chế độ Local (Development) | Chế độ AWS (Production) | Cách hệ thống tự nhận biết |
| :--- | :--- | :--- | :--- |
| **Xác thực (Auth)** | Tự động gán quyền **Dev Admin Pro** cho request không token. | Xác thực chặt chẽ qua **AWS Cognito JWT Bearer** (chữ ký RSA). | Cờ `app.Environment.IsDevelopment()` trong `Program.cs`. |
| **Điều phối Cào việc** | **Direct Task.Run:** Chạy ngầm trong C# process, không cần SQS. | **SQS Event-Driven:** Đẩy vào `ScrapingQueue` ➔ `DataFetcherFunction`. | Kiểm tra biến `SCRAPING_QUEUE_URL` (nếu rỗng ➔ Direct). |
| **Bóc tách & Lưu trữ** | Tự động gọi thẳng `AIProcessor` sau khi cào xong. | Đẩy vào `AIProcessingQueue` ➔ `AIProcessorFunction`. | Kiểm tra biến `AI_PROCESSING_QUEUE_URL` (nếu rỗng ➔ Direct). |
| **Lưu dữ liệu thô** | Lưu vào đĩa cục bộ (`temp-storage/`) nếu không có S3. | Lưu trữ lâu dài trên **Amazon S3 RawDataBucket**. | `try/catch` fallback tự động trong `S3StorageService`. |
| **Giao diện Web** | `http://localhost:4200` (Angular CLI `ng serve`). | **AWS Amplify Hosting** phục vụ tệp tĩnh đã build. | Cấu hình trong `environment.ts`. |
| **Cơ sở dữ liệu** | **PostgreSQL Local** (`localhost:5432`). | **Amazon RDS for PostgreSQL**. | Chuỗi kết nối trong `ConnectionStrings:DefaultConnection`. |

---

## 2. Các điểm gắn "Công tắc" trong Code

### 2.1. Backend (`JobAggregator.Presentation/Program.cs`)
* **Dev Auth Middleware:**
  * Khi `app.Environment.IsDevelopment()`, nếu request không có header `Authorization`, hệ thống tự động gắn Claims:
    * `sub`: `00000000-0000-0000-0000-000000000001`
    * `email`: `dev.admin@jobaggregator.local`
    * `cognito:groups`: `Admin`
    * `role`: `Admin`
  * Đồng thời tự động seed 1 record vào `AppUsers` và `UserSubscriptions` với gói `Pro` để có đầy đủ quyền cào dữ liệu và quản trị.
* **Production:**
  * Middleware này tự động tắt khi chạy trên Lambda (vì biến môi trường lúc đó là `Production`). Mọi request bắt buộc phải có JWT hợp lệ từ Cognito.

### 2.2. Điều phối cào (`JobCatalogService.cs` & `DataFetcherService.cs`)
* **Local Mode:**
  * Nếu biến `SCRAPING_QUEUE_URL` không có hoặc rỗng:
    Hệ thống khởi chạy một background worker `Task.Run` gọi thẳng `DataFetcherService.ProcessScrapingRequestAsync`.
  * Trong `DataFetcherService`, nếu `AI_PROCESSING_QUEUE_URL` rỗng:
    Hệ thống gọi thẳng luồng xử lý `AiJobProcessorService.ProcessJobDataAsync` và cập nhật `IJobSearchService.FinishAsync`.
* **Production Mode:**
  * Biến `SCRAPING_QUEUE_URL` được AWS SAM truyền vào Lambda: hệ thống đẩy tin nhắn vào hàng đợi SQS bình thường.

### 2.3. Kho lưu trữ S3 (`S3StorageService.cs`)
* Tích hợp cơ chế fallback: Nếu `_s3Client.PutObjectAsync` gặp lỗi mạng hoặc thiếu AWS Credentials, dữ liệu thô tự động lưu vào thư mục `temp-storage/raw-jobs/` trên máy.
* Khi download dữ liệu, nếu không tải được từ S3 sẽ tự đọc từ `temp-storage/`.

### 2.4. Frontend (`job-aggregator-ui`)
* Trong `environment.ts`:
  * `apiBaseUrl`: `'http://localhost:5233/api/'`
  * `devBypassAuth`: `true`
* Trong `auth.guard.ts`: Nếu `devBypassAuth` bật, cho phép truy cập thẳng mà không yêu cầu session Cognito.

---

## 3. Checklist khi sẵn sàng Deploy lên AWS Production

Sau này khi bạn đã hoàn thiện mọi tính năng ở Local và muốn deploy lên AWS, bạn **chỉ cần làm đúng 2 bước nhỏ**:

1. **Bước 1 (Frontend):** 
   Mở `job-aggregator-ui/src/environments/environment.ts`:
   - Đổi `apiBaseUrl` về URL của AWS API Gateway (được in ra ở phần Output của SAM).
   - Tắt cờ `devBypassAuth: false`.
2. **Bước 2 (Deploy SAM):**
   Mở terminal tại thư mục gốc dự án:
   ```powershell
   sam build
   sam deploy
   ```

Toàn bộ logic bảo mật Cognito, phân quyền SQS và Lambda sẽ tự động hoạt động trên AWS mà không cần sửa bất kỳ file C# nào!
