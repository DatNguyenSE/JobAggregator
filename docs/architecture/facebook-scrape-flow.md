# Luồng cào Facebook từ request đến JobPost

Chi tiết hóa các yêu cầu SCRAPE, QUOTA và RUN trong [SPEC](../SPEC.md).

Ví dụ xuyên suốt: user Pro nhập URL nhóm A và yêu cầu lấy tối đa 20 bài. Tài liệu dùng `abc123` làm mã lượt minh họa. Trong hệ thống, giá trị này là một GUID.

```text
User bấm Thu thập Facebook
  → API kiểm tra quyền và quota
  → PostgreSQL lưu ScrapeRun ở trạng thái pending
  → API gửi RunId vào ScrapingQueue
  → DataFetcher gọi Apify và lưu các bài gốc vào S3
  → DataFetcher gửi RunId và RawDataKey vào AIProcessingQueue
  → AIProcessor xử lý bài gốc, lưu JobPost và chốt trạng thái lượt
  → Angular đọc tiến độ từ API bằng requestId
```

## 1. User gửi URL nhóm và số lượng bài

Angular gửi `POST /api/jobs/scrape/facebook` với URL hoặc ID nhóm và giới hạn số bài. API xác thực user rồi gọi `JobCatalogService.StartAsync`. Service kiểm tra quyền cào, giới hạn bài mỗi lượt, quota nhóm và lượt đang chạy. Nếu user gửi lại cùng `Idempotency-Key`, service có thể trả lượt đã tạo cho khóa đó.

Khi chấp nhận một lượt mới, service ghi các record cần thiết trong cùng transaction PostgreSQL.

- **`FacebookGroup`** nhận diện nhóm. Nếu nhóm A đã có, service dùng lại record. Nếu chưa có, service tạo record với URL chuẩn hóa. Tin tuyển dụng của nhóm được lưu riêng ở `JobPost`.
- **`FacebookGroupDailyUsage`** đếm nhóm khác nhau mà user Pro đã dùng trong ngày. Cào lại nhóm A trong cùng ngày giữ nguyên số suất nhóm đã dùng. Tài khoản Free bị từ chối ở bước tạo lượt.
- **`ScrapeRun`** ghi nhận lượt `abc123`, nguồn Facebook, nhóm A, người yêu cầu, giới hạn 20 bài và trạng thái `pending`.

Các record này được lưu khi tiếp nhận lượt, trước khi gọi Apify. Nếu Apify lỗi về sau, lượt và suất nhóm đã ghi vẫn tồn tại. Khi xử lý thành công, service cập nhật thời điểm cào thành công gần nhất của nhóm.

[API việc làm](../../JobAggregator.Presentation/Jobs/JobEndpoints.cs#L28) · [Tiếp nhận lượt và tính quota](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L80) · [Hoàn tất lượt](../../JobAggregator.BusinessLogic/Services/JobSearchService.cs)

## 2. API gửi mã lượt vào ScrapingQueue

Sau khi commit transaction, `JobCatalogService` gửi một message vào `ScrapingQueue`. Nội dung cốt lõi của message là `{ "RunId": "abc123" }`.

- **Ghi DB** lưu công việc là gì. Lượt `abc123` cần lấy tối đa 20 bài từ nhóm A và đang ở trạng thái `pending`.
- **Gửi SQS** giao công việc. Message yêu cầu DataFetcher xử lý lượt `abc123`. Cấu hình trong SAM kết nối queue này với `DataFetcherHandler`, nên message trong queue kích hoạt worker. Dòng `pending` trong DB tự nó không kích hoạt worker.

API có thể trả mã lượt cho Angular sau bước gửi mà user không phải giữ request HTTP mở đến khi Apify hoàn thành. Cùng một mã được gọi là `ScrapeRun.Id` trong DB, `RunId` trong message và `requestId` trong API.

[Đoạn gửi SQS](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L165) · [Trigger của DataFetcher](../../template.yaml#L369)

## 3. DataFetcher lấy bài Facebook, lưu raw và giao bước xử lý

1. Nhận `RunId` từ message rồi tìm `ScrapeRun` trong PostgreSQL.
2. Nếu chưa có dữ liệu gốc, nhận việc bằng cách chuyển `pending` sang `scraping`. Điều kiện `pending` giúp hai lần giao cùng một message tránh cùng bắt đầu cào.
3. Dựa vào `Platform` của lượt, chọn `FacebookScrapeWorkflow`. `FetchAsync` đọc cấu hình đã lưu rồi gọi Apify lấy bài từ bảng tin của nhóm.
4. Lưu nội dung gốc vào S3. `RawDataKey` là khóa của object chứa dữ liệu gốc, còn `RunId` là mã của lượt trong PostgreSQL.
5. Ghi `RawDataKey` vào lượt, chuyển trạng thái thành `processing` và gửi `RunId` cùng `RawDataKey` vào `AIProcessingQueue`.

DataFetcher phụ trách lấy và lưu bài gốc. Ví dụ, một bài trong dữ liệu gốc có thể là bài hỏi tìm việc hoặc bài thực sự đăng tuyển. Việc phân loại thuộc bước tiếp theo.

[DataFetcherService](../../JobAggregator.BusinessLogic/Services/DataFetcherService.cs) · [FacebookScrapeWorkflow](../../JobAggregator.BusinessLogic/Services/Scraping/FacebookScrapeWorkflow.cs#L14)

## 4. AIProcessor đọc raw và lưu JobPost

`AIProcessorHandler` nhận message từ `AIProcessingQueue`. `ScrapeProcessingService` tra lượt bằng `RunId`, tải dữ liệu theo `RawDataKey` và gọi `FacebookScrapeWorkflow.ProcessAsync`.

Workflow xử lý từng bài. Bài không đổi có thể được bỏ qua, bài không tuyển dụng được loại và bài hợp lệ được thêm hoặc cập nhật vào `JobPost`. Service ghi bộ đếm và trạng thái cuối vào `ScrapeRun`. Angular gọi `GET /api/jobs/search/{requestId}` theo cùng mã lượt để hiển thị tiến độ.

Nếu bước xử lý lỗi và lượt đủ điều kiện retry, API gửi thẳng việc vào `AIProcessingQueue`. Worker đọc lại raw đã lưu trong S3, tránh phải gọi Apify thêm lần nữa.

[ScrapeProcessingService](../../JobAggregator.BusinessLogic/Services/Scraping/ScrapeProcessingService.cs#L12) · [Retry từ dữ liệu gốc](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L217)

## Tìm kiếm và thu thập là hai thao tác riêng

- **Tìm kiếm** đọc `JobPost` đã lưu trong PostgreSQL và trả kết quả. Thao tác chỉ đọc không gửi việc vào queue.
- **Thu thập** tạo lượt mới khi yêu cầu hợp lệ. Ví dụ, nếu DB đang có 15 tin của nhóm A và user yêu cầu lấy tối đa 20 bài, code vẫn yêu cầu lấy tối đa 20 bài đăng từ nguồn. Nó không tính `20 − 15` để cào bù. Số tin mới có thể ít hơn số bài lấy được do bài trùng, bài không tuyển dụng hoặc lỗi xử lý.

API trạng thái có thể trả kèm các tin sẵn có trong catalog. Nếu UI hiện tin ngay sau khi bấm Thu thập, xem trường `status` để biết lượt mới đã hoàn tất hay còn đang chạy.

[API tìm kiếm](../../JobAggregator.Presentation/Jobs/JobEndpoints.cs#L34) · [Đọc trạng thái lượt](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L264)
