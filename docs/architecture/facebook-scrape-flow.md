# Luồng cào Facebook từ request đến JobPost

Chi tiết hóa các yêu cầu SCRAPE, QUOTA và RUN trong [SPEC](../SPEC.md).

Ví dụ xuyên suốt: user Pro nhập nhóm A và yêu cầu **20 tin phù hợp** (Target_Count, ký hiệu N). Số 20 là số tin user nhận được, không phải số bài đọc từ nguồn. Hệ thống đọc tối đa 60 bài (Read_Cap = 20 × hệ số 3) rồi xét lần lượt cho đến khi đủ 20 tin phù hợp. Tài liệu dùng `abc123` làm mã lượt minh họa. Trong hệ thống, giá trị này là một GUID.

```text
User bấm Thu thập Facebook (nhóm A, N = 20)
  → API kiểm tra quyền, quota, tiêu chí; chốt Read_Cap = 60 và các mốc ngày
  → PostgreSQL lưu ScrapeRun (trạng thái scraping khi có queue, pending khi chạy local)
  → API gửi RunId vào ScrapingQueue
  → DataFetcher gọi Apify đọc tối đa 60 bài và lưu đủ các bài đã đọc vào S3
  → DataFetcher gửi RunId và RawDataKey vào AIProcessingQueue
  → AIProcessor xét bài tuần tự, dừng khi đủ 20 tin phù hợp hoặc hết Time_Budget
  → AIProcessor lưu JobPost, chốt trạng thái và Stop_Reason của lượt
  → Angular đọc tiến độ từ API bằng requestId
```

## 1. User gửi form cào và số tin phù hợp cần lấy

Angular gửi `POST /api/jobs/scrape/facebook`. API xác thực user rồi gọi `ScrapeRunService.StartAsync`.

**Các trường của form**

- **Nhóm (bắt buộc)** nhận URL `/groups/<id số>`, URL `/groups/<tên>` hoặc một id số trần (thành `https://www.facebook.com/groups/<id>/`). Đầu vào sai bị từ chối với thông báo nêu cả hai dạng URL.
- **Ngành nghề (từ khóa, tùy chọn)** quyết định chế độ cào:
  - Để trống: quét bảng tin của nhóm. User chọn thứ tự bài (Mới nhất mặc định, Nổi bật, Hoạt động gần đây). Khi chọn Mới nhất, user nhập thêm số ngày đăng gần đây (mặc định 20, từ 1 đến 90). Apify tự lọc bài cũ hơn số ngày đó.
  - Có ngành nghề: tìm bài theo từ khóa trong nhóm. Thứ tự bị khóa thành "Theo từ khóa", không có số ngày, và API bỏ qua thứ tự hay số ngày nếu client vẫn gửi.
- **Số tin (N)**, **mức kinh nghiệm** (không kinh nghiệm, dưới 1 năm, 1 đến 2 năm, 3 đến 5 năm, trên 5 năm) và **cấp bậc** (intern, fresher, junior, middle, senior, lead). Hai bộ lọc mặc định để trống. Khi cào, tin không nêu kinh nghiệm hoặc cấp bậc vẫn được giữ, nên lượt cào có thể lẫn bài ngoài ý muốn. Khi duyệt kho ở trang chủ thì ngược lại: chỉ hiện tin biết chắc thuộc mức đã chọn.

**Các kiểm tra trong `StartAsync`**

Service kiểm tra quyền cào, N so với giới hạn gói (với Pro, 20 là trần của N, không phải trần số bài đọc), quota nhóm và lượt đang chạy. Nó cũng kiểm tra: mức kinh nghiệm và cấp bậc thuộc tập cho phép, thứ tự bài hợp lệ (chế độ bảng tin), số ngày từ 1 đến 90 (chỉ khi thứ tự là Mới nhất). Sau đó service chốt ba giá trị một lần lúc tiếp nhận và lưu vào `CriteriaJson`, nên xử lý lại cho cùng kết quả:

- **Read_Cap** = `min(N × 3, 500)`. Ví dụ N = 20 cho 60.
- **Freshness_Cutoff** = lúc tiếp nhận trừ số ngày. Chỉ có ở chế độ bảng tin sắp xếp Mới nhất.
- **Max_Age_Cutoff** = lúc tiếp nhận trừ Max_Post_Age (cài đặt admin, mặc định 90 ngày). Áp dụng cho cả hai chế độ.

Nếu user gửi lại cùng `Idempotency-Key`, service trả lượt đã tạo cho khóa đó.

Khi chấp nhận một lượt mới, service ghi các record cần thiết trong cùng transaction PostgreSQL.

- **`FacebookGroup`** nhận diện nhóm. Nếu nhóm A đã có, service dùng lại record. Nếu chưa có, service tạo record với URL chuẩn hóa. Tin tuyển dụng của nhóm được lưu riêng ở `JobPost`.
- **`FacebookGroupDailyUsage`** đếm nhóm khác nhau mà user Pro đã dùng trong ngày. Cào lại nhóm A trong cùng ngày giữ nguyên số suất nhóm đã dùng. Đọc dư 60 bài cho N = 20 không tốn thêm suất nhóm. Tài khoản Free bị từ chối ở bước tạo lượt.
- **`ScrapeRun`** ghi nhận lượt `abc123`, nguồn Facebook, nhóm A, người yêu cầu, `RequestedLimit` = N = 20 và trạng thái `pending`.

Các record này được lưu khi tiếp nhận lượt, trước khi gọi Apify, sau khi kiểm tra hạn mức tin mỗi ngày của nguồn (QUOTA-07). Nếu Apify lỗi trước khi có dữ liệu gốc, lượt không còn tính vào hạn mức tin, và suất nhóm được trả lại ở lần bắt đầu lượt tiếp theo (QUOTA-05). Khi xử lý thành công, service cập nhật thời điểm cào thành công gần nhất của nhóm.

[API việc làm (`JobEndpoints.MapJobEndpoints`)](../../src/JobAggregator.Presentation/Jobs/JobEndpoints.cs) · [Tiếp nhận lượt và tính quota (`ScrapeRunService.StartAsync`)](../../src/JobAggregator.Application/Scraping/ScrapeRunService.cs) · [Hoàn tất lượt (`ScrapeRunFinisher.FinishAsync`)](../../src/JobAggregator.Application/Scraping/ScrapeRunFinisher.cs)

## 2. API gửi mã lượt vào ScrapingQueue

Sau khi commit transaction, `ScrapeRunService` gửi một message vào `ScrapingQueue`. Nội dung cốt lõi của message là `{ "RunId": "abc123" }`.

- **Ghi DB** lưu công việc là gì. Lượt `abc123` cần 20 tin phù hợp từ nhóm A, đọc tối đa 60 bài, và đang ở trạng thái `pending`.
- **Gửi SQS** giao công việc. Message yêu cầu DataFetcher xử lý lượt `abc123`. Cấu hình trong SAM kết nối queue này với `DataFetcherHandler`, nên message trong queue kích hoạt worker. Dòng `pending` trong DB tự nó không kích hoạt worker.

API có thể trả mã lượt cho Angular sau bước gửi mà user không phải giữ request HTTP mở đến khi Apify hoàn thành. Cùng một mã được gọi là `ScrapeRun.Id` trong DB, `RunId` trong message và `requestId` trong API.

[Đoạn gửi SQS (`ScrapeRunService.QueueOrFailAsync`)](../../src/JobAggregator.Application/Scraping/ScrapeRunService.cs) · [Trigger của DataFetcher (`DataFetcherFunction`, sự kiện SQS)](../../template.yaml)

## 3. DataFetcher đọc dư bài Facebook, lưu raw và giao bước xử lý

1. Nhận `RunId` từ message rồi tìm `ScrapeRun` trong PostgreSQL.
2. Nếu chưa có dữ liệu gốc, nhận việc bằng cách chuyển `pending` sang `scraping`. Điều kiện `pending` giúp hai lần giao cùng một message tránh cùng bắt đầu cào.

   **Đường không dùng DB.** Với message có sẵn `Platform` và `CriteriaJson` (cách `ScrapeRunService` gửi từ nay), `DataFetcherFunction` không đọc hay ghi DB. API đã đặt lượt ở `scraping` ngay khi tạo và đưa tiêu chí vào message. Fetcher cào, lưu dữ liệu gốc và ảnh vào S3, rồi gửi vào `AIProcessingQueue`: `{ RunId, RawDataKey, ScrapedAt }` khi thành công, hoặc `{ RunId, Errors }` khi lỗi đã bắt được (Apify hay Vieclam24h lỗi). `AIProcessorFunction` ghi `RawDataKey` vào lượt, và với `Errors` thì chốt lượt `failed` kèm thông báo cho người dùng. Hệ quả: hai lần giao cùng một message có thể cùng cào (dữ liệu vẫn không trùng vì bước xử lý có khóa theo lượt), và `ApifyRunId` không còn được ghi. Message cũ chỉ có `RunId` vẫn chạy bằng đường có DB ở trên. Lượt kẹt quá 20 phút được `StartAsync` của User API đặt `failed` khi người dùng cào lượt mới.
3. Dựa vào `Platform` của lượt, chọn `FacebookScrapeWorkflow`. `FetchAsync` đọc cấu hình đã lưu rồi gọi `FacebookGroupScraper` với giới hạn là Read_Cap (60), không phải N. Scraper chọn actor Apify theo ô từ khóa:
   - Không có từ khóa: `apify~facebook-groups-scraper` quét bảng tin, gửi thứ tự bài và, khi có Freshness_Cutoff, `onlyPostsNewerThan` để Apify không trả bài cũ.
   - Có từ khóa: `scrapysocial~facebook-scraper` (endpoint tìm bài trong nhóm), không có thứ tự và không có ngày.
4. Lưu nội dung gốc vào S3. Raw giữ đủ mọi bài đã đọc (tối đa 60), kể cả bài mà bước sau không xét tới. `RawDataKey` là khóa của object chứa dữ liệu gốc, còn `RunId` là mã của lượt trong PostgreSQL.
   Ngay sau khi đọc nhóm, `DataFetcherFunction` (đang có internet) tải ảnh của các bài cần đọc bằng Vision (`NeedsVision`), thu nhỏ còn tối đa 1024x1024, nén JPEG rồi lưu vào `raw-images/{RunId}/` trong cùng bucket. Khóa ảnh ghi vào `ImageKeys` của từng bài. Việc này làm tối đa 40 giây và không bao giờ làm lượt lỗi: bài nào không lưu được thì giữ `ImageUrls` và bước xử lý tải lại từ URL như trước. Nhờ vậy `AIProcessorFunction` không cần internet, và retry vẫn có ảnh khi link CDN của Facebook đã hết hạn. Ảnh tự xóa sau 30 ngày (lifecycle của bucket).
5. Ghi `RawDataKey` vào lượt, chuyển trạng thái thành `processing` và gửi `RunId` cùng `RawDataKey` vào `AIProcessingQueue`.

DataFetcher phụ trách đọc và lưu bài gốc. Ví dụ, một bài trong dữ liệu gốc có thể là bài hỏi tìm việc hoặc bài thực sự đăng tuyển. Việc phân loại thuộc bước tiếp theo.

[DataFetcherService](../../src/JobAggregator.Application/Scraping/Fetching/DataFetcherService.cs) · [FacebookScrapeWorkflow.FetchAsync](../../src/JobAggregator.Application/Scraping/Processing/FacebookScrapeWorkflow.cs) · [FacebookGroupScraper](../../src/JobAggregator.Infrastructure/Scraping/FacebookGroupScraper.cs)

## 4. AIProcessor xét bài tuần tự và lưu JobPost

`AIProcessorHandler` nhận message từ `AIProcessingQueue`. `ScrapeProcessingService` tra lượt bằng `RunId`, tải dữ liệu theo `RawDataKey` và gọi `FacebookScrapeWorkflow.ProcessAsync`.

Workflow xét từng bài theo đúng thứ tự nguồn trả về, một bài tại một thời điểm. Vòng xét dừng ngay khi đủ N tin phù hợp (tin mới, tin cập nhật và tin đã lưu mà lần này gặp lại, miễn là khớp tiêu chí) hoặc khi hết `Time_Budget` (mặc định 780 giây, thấp hơn timeout 900 giây của hàm). Bài đã có biên nhận cuối được bỏ qua.

**Thứ tự quyết định cho mỗi bài**

1. Có Freshness_Cutoff và bài đăng trước đó: `outside_window`, không gọi Bedrock.
2. Bài đăng trước Max_Age_Cutoff: `too_old`, không gọi Bedrock và không lưu.
3. Tính mã băm nội dung. Có Non_Job_Verdict còn hạn cùng mã băm: `rejected`, không gọi Bedrock.
4. Đã có tin lưu cùng mã băm: không gọi Bedrock, chỉ so lại bản đã lưu với tiêu chí lượt này (hết hạn, từ khóa, kinh nghiệm, cấp bậc). Khớp thì `unchanged` và tính vào N. Không khớp thì `expired`, `outside_search` hoặc `outside_experience`.
5. Gọi Bedrock. Lỗi thì biên nhận `failed:*`, không lưu gì và retry được. Thành công mà không có tin thì lưu Non_Job_Verdict 30 ngày và biên nhận `rejected`. Có tin thì đánh giá theo tiêu chí lượt này.

Bài chưa được xét khi lượt đã đủ N nhận biên nhận `not_needed`. Chúng không bị tính là lỗi và không gọi Bedrock, nhưng vẫn nằm trong raw.

**Tin ngoài tiêu chí vẫn được lưu (Extra_Job).** Khi Bedrock trích xuất ra tin tuyển dụng thật nhưng tin đó không phải tin phù hợp của lượt (hết hạn, sai từ khóa, sai kinh nghiệm hoặc cấp bậc), workflow vẫn lưu tin vào `JobPost`. Tin này không tạo liên kết với user và không tính vào N. Lần cào sau gặp lại bài đó thì mã băm khớp tin đã lưu, nên bước 4 chạy và không gọi Bedrock. User cũng tìm lại được các tin này trong kho bằng bộ lọc khác mà không phải cào lại. Khi kết thúc, phản hồi nêu số tin ngoài tiêu chí đã nằm trong kho.

**Ví dụ.** Nhóm A trả 60 bài. Sau 41 bài xét, hệ thống có đủ 20 tin phù hợp. 19 bài còn lại nhận `not_needed` và lượt dừng với `target_reached`.

**Chốt lượt.** Service ghi bộ đếm, Stop_Reason và trạng thái cuối vào `ScrapeRun`:

| Tình huống | Trạng thái | Stop_Reason |
|---|---|---|
| Đủ N tin phù hợp | `complete` | `target_reached` |
| Xét hết bài nhưng chưa đủ N | `complete` | `source_exhausted`, hoặc `read_cap_reached` nếu nguồn trả đủ Read_Cap |
| Hết Time_Budget khi chưa đủ N | `partial` | `time_limit_reached` |
| Có bài `failed:*` khi chưa đủ N | `partial` (hoặc `failed` nếu chưa xử lý được bài nào) | `failed` |

Khi đủ N, bài lỗi còn lại bị bỏ qua và lượt vẫn `complete`. Angular gọi `GET /api/jobs/search/{requestId}` theo cùng mã lượt để hiển thị tiến độ (đã tìm bao nhiêu trên N, đã xét bao nhiêu bài), Stop_Reason và số bài bị loại theo từng nguyên nhân. Lịch sử và trang sử dụng hiển thị số tin phù hợp trên N cùng Stop_Reason.

Nếu bước xử lý dừng ở `partial` hoặc `failed` và lượt đủ điều kiện retry, API gửi thẳng việc vào `AIProcessingQueue`. Worker đọc lại raw đã lưu trong S3, chỉ xét các bài chưa có biên nhận cuối, nên không gọi Apify lần nữa và dùng lại cùng các mốc ngày.

[ScrapeProcessingService](../../src/JobAggregator.Application/Scraping/Processing/ScrapeProcessingService.cs) · [FacebookScrapeWorkflow.ProcessAsync](../../src/JobAggregator.Application/Scraping/Processing/FacebookScrapeWorkflow.cs) · [Retry từ dữ liệu gốc (`ScrapeRunService.RetryAsync`)](../../src/JobAggregator.Application/Scraping/ScrapeRunService.cs) · [Chốt trạng thái lượt (`ScrapeRunFinisher.FinishAsync`)](../../src/JobAggregator.Application/Scraping/ScrapeRunFinisher.cs)

## Tìm kiếm và thu thập là hai thao tác riêng

- **Tìm kiếm** đọc `JobPost` đã lưu trong PostgreSQL và trả kết quả. Thao tác chỉ đọc không gửi việc vào queue.
- **Thu thập** tạo lượt mới khi yêu cầu hợp lệ. N là số tin phù hợp, nên số tin đã có trong kho không tự được trừ khỏi N. Ví dụ, DB đang có 15 tin của nhóm A và user yêu cầu 20 tin phù hợp. Lượt vẫn đọc tối đa 60 bài từ Apify. Khi gặp lại một bài đã lưu cùng mã băm, hệ thống không gọi Bedrock mà so lại tin đã lưu với tiêu chí lượt này. Tin còn khớp được tính vào 20 (`unchanged`) và liên kết với user. Tin không khớp không được tính. Hệ thống dừng khi đủ 20, nên "cào bù" là tự nhiên: bài mới được xét tiếp cho đến khi đủ hoặc hết bài.
- **User khác cào cùng nhóm.** User B cào nhóm A vẫn phải đi qua Apify để đọc bài. Những bài đã lưu cùng mã băm (kể cả Extra_Job và Non_Job_Verdict còn hạn) không tốn Bedrock.

API trạng thái có thể trả kèm các tin sẵn có trong catalog. Nếu UI hiện tin ngay sau khi bấm Thu thập, xem trường `status` để biết lượt mới đã hoàn tất hay còn đang chạy.

[API tìm kiếm (`JobEndpoints.MapFacebook`)](../../src/JobAggregator.Presentation/Jobs/JobEndpoints.cs) · [Đọc trạng thái lượt (`ScrapeRunService.StatusAsync`)](../../src/JobAggregator.Application/Scraping/ScrapeRunService.cs)

## Chi phí và các trần

Đọc dư làm chi phí Apify và Bedrock của một lượt có thể tăng đến khoảng ba lần so với đọc đúng N bài. Các trần kiểm soát chi phí:

- **Read_Cap** = `min(N × hệ số, 500)`, hệ số mặc định 3 (biến `SCRAPE_READ_MULTIPLIER`, từ 1 đến 5). Giới hạn số bài đọc từ Apify.
- **Time_Budget** (`SCRAPE_PROCESS_BUDGET_SECONDS`, mặc định 780 giây) giới hạn thời gian xét bài. Hết giờ thì lượt `partial` với `time_limit_reached` và retry tiếp tục từ bài chưa xét.
- **Max_Post_Age** do admin đặt trong cài đặt catalog (mặc định 90 ngày, từ 1 đến 365). Bài Facebook cũ hơn bị bỏ qua trước Bedrock. Đây là lưới an toàn cho chế độ từ khóa, nơi không có cửa sổ ngày.
- Bản MVP không có trần chi phí theo ngày cho mỗi user. Chi phí thực tế cần được theo dõi.
