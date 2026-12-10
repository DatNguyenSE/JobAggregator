# Serverless hay server 24/7, và cách scale khi nhiều user

Ngày ghi: (điền ngày)
Phạm vi: JobAggregatorMVP (AWS SAM: API Gateway, Lambda, SQS, S3, Bedrock, RDS PostgreSQL, Cognito)

## 1. Kết luận

Giữ kiến trúc serverless hiện tại và dọn gọn. Không cần chuyển sang server 24/7 ở giai đoạn MVP.

Lý do:
- Cào dữ liệu và xử lý AI đến theo đợt và chủ yếu chờ Apify hoặc Bedrock. Lambda + SQS hợp với kiểu tải này và đã có sẵn retry, DLQ.
- Chi phí gần 0 khi ít người dùng.
- Mục tiêu dự án gồm học và portfolio, nên serverless có giá trị riêng.
- Code đã tách Presentation, BusinessLogic, DataAccess. `Program.cs` là ASP.NET Core Minimal API, chỉ dòng `AddAWSLambdaHosting` gắn nó vào Lambda. Nếu cần chuyển sang server sau này, chỉ phải sửa lớp Presentation.

## 2. Điểm yếu hiện tại

1. Hai tầng queue (`ScrapingQueue` rồi `AIProcessingQueue`) có thể nhiều hơn mức cần.
2. WebSocket API cùng 2 Lambda connect/disconnect là phần nặng nhất. Có thể thay bằng polling qua `GET /api/jobs/search/{requestId}`.
3. Cold start của .NET 8.
4. Khó debug local luồng SQS + Lambda.
5. RDS PostgreSQL là chi phí cố định lớn nhất, dù chọn hướng nào.

## 3. Nếu chuyển sang server 24/7, thành phần nào đổi

| Thành phần | Số phận |
|---|---|
| `UserApiFunction` | Bỏ Lambda. Cùng code chạy trên server, bỏ `AddAWSLambdaHosting`. |
| API Gateway REST | Bỏ. Thay bằng Nginx hoặc Caddy. |
| `DataFetcherFunction`, `AIProcessorFunction` | Bỏ Lambda, giữ logic. Chạy trong `BackgroundService`. |
| SQS và DLQ | Tùy chọn: giữ (server poll), gộp còn 1 queue, hoặc thay bằng Hangfire/Channel. |
| WebSocket API và 2 Lambda | Bỏ. Dùng SignalR hoặc polling. |
| S3, Cognito, Bedrock, RDS, Secrets Manager | Giữ. |

## 4. Điểm nghẽn khi nhiều user (theo mức ưu tiên)

1. **Kết nối PostgreSQL.** Mỗi Lambda instance mở kết nối riêng. Dùng RDS Proxy, đặt `Maximum Pool Size` nhỏ trong connection string, giới hạn đồng thời cho Lambda.
2. **Giới hạn đồng thời của tài khoản AWS.** Tài khoản mới có thể chỉ có khoảng 10 đồng thời (template đã bỏ `ReservedConcurrentExecutions` vì lý do này). Gửi yêu cầu tăng quota qua Service Quotas sớm vì cần thời gian duyệt.
3. **Apify và Bedrock.** Có giới hạn tốc độ và chi phí riêng. Đặt `MaximumConcurrency` trên event source mapping của SQS, dùng cache, giữ giới hạn gói Free/Pro.
4. **Cold start API.** Bật SnapStart hoặc Provisioned Concurrency, tăng `MemorySize` lên 512–1024MB.
5. **API Gateway.** Bật throttling theo từng route.
6. **Frontend.** Host Angular trên S3 + CloudFront.

## 5. Giám sát cần có trước khi tăng user

- CloudWatch Alarm: lỗi Lambda, throttle, độ sâu DLQ, số kết nối RDS.
- AWS Budgets: cảnh báo chi phí Bedrock và Apify.

## 6. Thứ tự thực hiện đề xuất

1. Xin tăng quota Lambda concurrency.
2. RDS Proxy và giới hạn pool kết nối.
3. `MaximumConcurrency` cho queue và rate limit theo user.
4. Cảnh báo và giám sát.
5. SnapStart hoặc tăng bộ nhớ cho API.
6. CloudFront cho frontend.
7. (Tùy chọn) Bỏ WebSocket sang polling, gộp 2 queue.

## 7. Khi nào cần xem lại hạ tầng

- Hóa đơn Lambda vượt giá một server tương đương.
- DB vẫn nghẽn dù đã có RDS Proxy.
- Tác vụ cào kéo dài hơn 15 phút.
- Cần kết nối giữ lâu (realtime thật sự).

## 8. Câu hỏi còn mở

- Số người dùng đồng thời mục tiêu: vài chục, vài trăm hay hàng nghìn?
- Frontend Angular host ở đâu?
- Frontend có phụ thuộc WebSocket không, và có chấp nhận polling không?
