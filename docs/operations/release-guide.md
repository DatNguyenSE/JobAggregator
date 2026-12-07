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
| Giao diện | `ng serve` tại `localhost:4200` | AWS Amplify Hosting | `environment.ts` |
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
2. **Frontend:** trong `job-aggregator-ui/src/environments/environment.ts`, đổi `apiBaseUrl` về URL API Gateway (lấy từ Output `ApiEndpoint` của SAM). Kiểm tra User Pool, app client, callback và logout URL của môi trường đích.
3. **Cognito và Google (nếu bật):** làm theo [Kết nối Google với Cognito](../architecture/google-oauth-setup.md).
4. **Secrets:** đảm bảo secret Apify (`ApifySecretName`) và secret Google (`GoogleOAuthSecretName`) đã tồn tại cùng account và region.
5. **Triển khai:**
   ```powershell
   sam build
   sam deploy
   ```
   Xem change set trước khi thực thi để tránh tạo nhầm stack mới.
6. **Kiểm tra sau triển khai:** chạy lại các luồng chính qua API Gateway và worker. Các mục nghiệm thu nằm ở [Hiện trạng và lộ trình](../status-and-roadmap.md).
