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
5. **Triển khai:**
   ```powershell
   sam build
   sam deploy
   ```
   Xem change set trước khi thực thi để tránh tạo nhầm stack mới.
6. **Kiểm tra sau triển khai:** chạy lại các luồng chính qua API Gateway và worker. Các mục nghiệm thu nằm ở [Hiện trạng và lộ trình](../status-and-roadmap.md).

## 4. Frontend trên S3 + CloudFront
Template tạo bucket riêng tư và distribution CloudFront (Origin Access Control, HTTPS). Distribution có hai origin: S3 cho giao diện, và API Gateway cho đường `/api/*` (không cache, chuyển tiếp header `Authorization`). Route không có đuôi file (như `/history`) trả về `index.html` nhờ một CloudFront Function. API Gateway được đặt về `REGIONAL` để đứng sau CloudFront riêng này khi tham số `CreateFrontendHosting=true`. Mặc định là `false`, nên stack hiện có không đổi.

Triển khai lần đầu gồm hai bước, vì địa chỉ CloudFront chỉ biết sau khi tạo:
1. Tạo hosting, giữ nguyên các tham số còn lại:
   ```powershell
   sam build
   sam deploy --parameter-overrides CreateFrontendHosting=true <các tham số hiện có>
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

`samconfig.toml` hiện trỏ về `localhost`. Khi triển khai production, truyền các tham số URL ở trên, đừng ghi đè bản dev.

Trình duyệt chỉ gọi một địa chỉ (CloudFront). Bản build production đặt `apiBaseUrl` là `/api/` (cùng origin), nên frontend không còn phụ thuộc CORS. URL API Gateway trực tiếp vẫn truy cập được. Redirect URI của Gmail (`GmailRedirectUri`) có thể tiếp tục dùng URL đó, hoặc đổi sang `<FrontendUrl>/api/account/gmail/callback` rồi đăng ký lại bên Google.

Sau khi kiểm tra bản CloudFront chạy tốt (đăng nhập, gọi API, tải lại trang con như `/history`), xóa ứng dụng Amplify Hosting cũ trong console. Gói `aws-amplify` trong `package.json` là thư viện đăng nhập Cognito, không phải Amplify Hosting, nên giữ nguyên.

## 5. Data Fetcher không dùng DB
`DataFetcherFunction` đọc tiêu chí từ chính message trong `ScrapingQueue` và trả kết quả qua `AIProcessingQueue`, nên không cần DB. Việc này cho phép đặt Fetcher ngoài VPC (gọi Apify và Vieclam24h trực tiếp, không cần NAT) khi RDS ở private subnet. Template có tham số `FetcherWithoutDatabase` (mặc định `false`) để gỡ `DB_CONNECTION_STRING` khỏi Fetcher.

Triển khai theo hai bước, vì message cũ trong hàng đợi chỉ có `RunId` và cần DB:
1. Triển khai bản này với `FetcherWithoutDatabase=false`. Message mới đi đường không DB, message cũ vẫn xử lý bằng đường cũ. Chạy thử một lượt Facebook và một lượt Vieclam24h, kèm một lượt lỗi (ví dụ nhóm không tồn tại) để xem lượt chuyển `failed` với thông báo đúng.
2. Khi `ScrapingQueue` trống (xem `ApproximateNumberOfMessages`), triển khai lại với `FetcherWithoutDatabase=true`. Từ đây Fetcher không có chuỗi kết nối. Nếu lỡ còn message cũ, chúng sẽ lỗi, thử lại ba lần rồi vào `ScrapingDeadLetterQueue`.

Lỗi cứng của Fetcher (hết giờ, hết bộ nhớ) không còn cập nhật lượt. Lượt ở `scraping` quá 20 phút được đặt `failed` khi chính tài khoản đó bấm cào lượt mới (`JobCatalogService.StartAsync`). Kiểm tra bằng `dotnet run --project tests/FacebookFlow.Checks -- --fetch-split`.
