# Thiết lập ứng tuyển qua email (Gmail)

Yêu cầu nghiệp vụ: [SPEC, mục APPLY](../SPEC.md). Tài liệu này là các bước cấu hình ngoài code để bật tính năng trên một môi trường. Khi chưa cấu hình, phần còn lại của ứng dụng vẫn chạy bình thường: tab "Ứng tuyển qua email" của trang hồ sơ (`/profile?tab=apply`) vẫn hiện ô tải CV và nút Gmail nhưng báo "hệ thống chưa bật", và API trả `503 apply_not_configured`.

## 1. Google Cloud: OAuth client cho Gmail

1. Trong Google Cloud Console, chọn (hoặc tạo) project, bật **Gmail API**.
2. **OAuth consent screen**: loại *External*, điền tên ứng dụng, email hỗ trợ, tên miền. Thêm scope `openid`, `.../auth/userinfo.email` và `https://www.googleapis.com/auth/gmail.send`. Không thêm scope đọc thư.
3. **Credentials → Create credentials → OAuth client ID**, loại *Web application*. Thêm **Authorized redirect URI** đúng bằng
   `https://<api-id>.execute-api.<region>.amazonaws.com/Prod/api/account/gmail/callback`
   (local: `http://localhost:<cổng API>/api/account/gmail/callback`).
4. **Publishing status**: chuyển sang *In production*. Ở chế độ *Testing*, refresh token chỉ sống 7 ngày, người dùng sẽ phải kết nối lại mỗi tuần, và chỉ tài khoản trong danh sách test dùng được.
5. `gmail.send` là scope nhạy cảm. Ứng dụng chưa được Google xác minh vẫn chạy, nhưng người dùng thấy cảnh báo "ứng dụng chưa được xác minh" và có giới hạn 100 người dùng. Để mở rộng, gửi yêu cầu xác minh (cần trang chủ, chính sách quyền riêng tư, video minh họa luồng cấp quyền). Việc này mất vài ngày đến vài tuần.

## 2. AWS

1. Tạo secret trong Secrets Manager, ví dụ `jobaggregator/gmail-oauth`, dạng JSON:
   ```json
   { "client_id": "....apps.googleusercontent.com", "client_secret": "..." }
   ```
2. Deploy với hai tham số mới:
   ```powershell
   sam deploy --parameter-overrides GmailOAuthSecretName=jobaggregator/gmail-oauth `
     GmailRedirectUri=https://<api-id>.execute-api.<region>.amazonaws.com/Prod/api/account/gmail/callback
   ```
   `GmailRedirectUri` là tham số (không lấy từ API trong template) để tránh phụ thuộc vòng giữa API và hàm Lambda. Lần deploy đầu có thể để trống, lấy URL API từ Output `ApiEndpoint`, đăng ký trên Google, rồi deploy lại.
3. Stack tự tạo:
   - `CvBucket`: riêng tư, chặn truy cập công khai, mã hóa SSE-S3, CORS chỉ cho `PUT` từ `FrontendOrigin`.
   - `GmailTokenKey`: khóa KMS xoay vòng hằng năm. `UserApiFunction` chỉ được `Encrypt`/`Decrypt` với encryption context `purpose = gmail-refresh-token`.
   - Biến môi trường `CV_BUCKET`, `GMAIL_TOKEN_KMS_KEY_ID`, `Gmail__ClientId`, `Gmail__ClientSecret`, `Gmail__RedirectUri` và 14 route API mới.
4. Áp migration (sao lưu RDS trước): `AddUserJobStatuses`, `AddJobApplyContact`, `AddApplyByEmail`.

## 3. Chạy ở máy local

- Đặt `Gmail:ClientId`, `Gmail:ClientSecret`, `Gmail:RedirectUri` bằng user-secrets của `JobAggregator.Presentation`, không ghi vào `appsettings*.json`:
  ```powershell
  dotnet user-secrets set "Gmail:ClientId" "<id>" --project src/JobAggregator.Presentation
  dotnet user-secrets set "Gmail:ClientSecret" "<secret>" --project src/JobAggregator.Presentation
  dotnet user-secrets set "Gmail:RedirectUri" "http://localhost:<cổng>/api/account/gmail/callback" --project src/JobAggregator.Presentation
  ```
- Không có `GMAIL_TOKEN_KMS_KEY_ID` thì môi trường Development dùng ASP.NET Data Protection (khóa trong hồ sơ người dùng Windows). Token mã hóa kiểu này không dùng được trên Lambda.
- CV: khi `CV_BUCKET` trống ở Development, CV được lưu ra ổ đĩa (`<thư mục chạy backend>/temp-storage/cvs/`), giống dữ liệu cào khi không có S3. URL tải lên trỏ về `PUT /api/account/cv/local-upload` của chính API (chỉ có ở chế độ này). Muốn thử với S3 thật thì đặt `CV_BUCKET`, thông tin AWS của máy và CORS `PUT` cho `http://localhost:4200` trên bucket. Trên AWS luôn dùng S3 (`CvBucket`).

## 4. Giới hạn và an toàn

- Mỗi tài khoản gửi tối đa 20 thư mỗi ngày (giờ Việt Nam), một người nhận mỗi thư. Hằng số `ApplyEmailService.DailyLimit`.
- Người dùng luôn xem và bấm Gửi; server gửi đúng nội dung đó sau khi kiểm tra lại. Không có gửi hàng loạt hay gửi tự động.
- Tiêu đề và tên tệp được mã hóa theo RFC 2047/2231, nên xuống dòng trong tiêu đề không thể thêm header (ví dụ `Bcc:`).
- Log không chứa nội dung thư, địa chỉ người nhận hay token. Lỗi từ Google chỉ ghi mã lỗi.

## 5. Hướng tới MCP

Việc gửi đi qua `IApplyMailSender` (`GmailApplySender`), còn chuẩn bị thư nằm trong `ApplyEmailService.PreviewAsync`. Một MCP server sau này có thể bọc hai bước này thành hai tool, giữ nguyên bước người dùng xác nhận:

| Tool | Gọi tới | Trả về |
| :--- | :--- | :--- |
| `prepare_application(jobId)` | `POST /api/jobs/{id}/apply/preview` | Người nhận, tiêu đề, nội dung, tên CV, những gì còn thiếu |
| `send_application(jobId, to, subject, body)` | `POST /api/jobs/{id}/apply` | Mã thư Gmail, hoặc mã lỗi APPLY |

Tool nên dùng access token Cognito của chính người dùng (cùng quyền như web) và yêu cầu client MCP hỏi người dùng trước khi gọi `send_application`.
