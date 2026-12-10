# Implementation Plan: scrape-exact-count

## Overview

Ngôn ngữ triển khai: C# (.NET 8) cho backend và TypeScript (Angular 20) cho giao diện, theo codebase hiện có. Kế hoạch đi từ các lớp thuần (không đụng DB hay Bedrock) tới lược đồ dữ liệu, luồng Facebook, luồng Vieclam24h, API trạng thái, giao diện và tài liệu. Các tác vụ kiểm thử dựa trên thuộc tính dùng FsCheck trong `tests/FacebookFlow.Checks`, chạy bằng cờ `--properties`.

Quy ước khi thực hiện:

- Backend đang chạy trên máy chủ dự án. Build bằng `-c Release` và hỏi chủ dự án trước khi dừng tiến trình.
- Migration chỉ được tạo, không tự áp dụng lên môi trường đích. Sao lưu trước khi áp dụng (NFR-07).
- Đo thời gian thật của một lượt Facebook 60 bài trước khi chốt hệ số đọc dư 3 (xem tác vụ 6.3).

## Tasks

- [x] 1. Lớp thuần: kinh nghiệm, chính sách khớp, Read_Cap
  - [x] 1.1 Tạo `ScrapeOutcomes`, `ExperienceLevels` và `SeniorityLevels`
    - Tạo `ScrapeOutcomes` (hằng số biên nhận, `IsMatching`, `IsTerminal`), `ExperienceLevels` (`All`, `FromVieclam24hCode`, `Normalize`, `Matches`, `Predicate`) và `SeniorityLevels` (`All` gồm `Intern`, `Fresher`, `Junior`, `Middle`, `Senior`, `Lead`; `FromVieclam24hWorkMethod`, `Normalize`, `Matches`, `Predicate`) trong `JobAggregator.BusinessLogic/Services/Scraping`, đều `public static`.
    - `ExperienceLevels.FromVieclam24hCode`: 1 sang `NoExperience`, 2 sang `UnderOneYear`, 3 và 4 sang `OneToTwoYears`, 5 đến 7 sang `ThreeToFiveYears`, mã khác trả null. `SeniorityLevels.FromVieclam24hWorkMethod`: 3 (thực tập) sang `Intern`, khác trả null. Hai trường độc lập, không suy trường này từ trường kia.
    - _Requirements: 6.2, 6.3, 6.4, 6.5, 6.7, 6.9, 6.10, 6.11_
  - [ ]* 1.2 Viết kiểm thử thuộc tính cho mức kinh nghiệm và cấp bậc luôn thuộc tập đóng
    - Thêm gói FsCheck vào `FacebookFlow.Checks.csproj` và cờ `--properties` trong `Program.cs`, đặt `MaxTest = 200`, gắn nhãn `Feature: scrape-exact-count, Property N`.
    - **Property 12: Mức kinh nghiệm và cấp bậc luôn thuộc tập đóng**
    - **Validates: Requirements 6.2, 6.3, 6.4, 6.5, 6.6, 6.7**
  - [ ]* 1.3 Viết kiểm thử thuộc tính cho bộ lọc kinh nghiệm và cấp bậc tương đương mô hình tham chiếu
    - **Property 13: Bộ lọc kinh nghiệm và cấp bậc tương đương mô hình tham chiếu**
    - **Validates: Requirements 6.9, 6.10, 6.11**
  - [x] 1.4 Tạo `MatchPolicy`
    - Hàm `Evaluate` nhận cả bộ lọc kinh nghiệm và bộ lọc cấp bậc, trả `MatchResult` theo thứ tự ưu tiên `OutsideWindow`, `TooOld`, `Expired`, `OutsideSearch`, `OutsideExperience` (gồm sai kinh nghiệm lẫn sai cấp bậc). Nhận hai cutoff: cửa sổ ngày và tuổi tối đa, cutoff null thì bỏ qua kiểm tra tương ứng. Hàm `ToOutcome` đổi kết quả sang giá trị biên nhận. Hàm `Decide(attempt, result, existedBefore)` trả `JobDecision`: lưu vào kho khi trích xuất thành công và có tin (kể cả tin ngoài tiêu chí), liên kết user và tính vào N chỉ khi `Matching`, biên nhận `inserted` hoặc `updated` khi `Matching` và biên nhận ngoài tiêu chí khi không khớp.
    - _Requirements: 1.3, 1.4, 2.5, 5.1, 5.2, 5.3, 5.5, 5.7, 6.9, 6.10, 12.6_
  - [ ]* 1.5 Viết kiểm thử thuộc tính cho chính sách khớp
    - **Property 5: Chính sách khớp**
    - **Validates: Requirements 1.3, 1.4, 2.5, 3.9, 6.9, 6.10, 12.6**
  - [x] 1.6 Tạo `ReadCap` và `FreshnessPolicy`
    - `ReadCap.For(target, multiplier)` bằng `min(target × multiplier, 500)`, `ReadCap.MultiplierFromEnvironment` đọc `SCRAPE_READ_MULTIPLIER` (mặc định 3, giới hạn 1 đến 5).
    - `FreshnessPolicy.IsValidDays` (vắng mặt hoặc 1 đến 90) và `FreshnessPolicy.CutoffFor(isFeedMode, sortOrder, days, nowUtc)`: chỉ trả cutoff khi bảng tin và `CHRONOLOGICAL`, mặc định 20 ngày, mọi trường hợp khác trả null.
    - `FreshnessPolicy.IsValidMaxPostAge` (1 đến 365) và `FreshnessPolicy.MaxAgeCutoffFor(nowUtc, days)` bằng `nowUtc − days`, áp dụng cho mọi chế độ.
    - _Requirements: 2.2, 2.3, 3.1, 3.2, 12.1, 12.4, 12.7_
  - [ ]* 1.7 Viết kiểm thử thuộc tính cho quyết định cửa sổ ngày và tuổi tối đa
    - **Property 6: Quyết định cửa sổ ngày và tuổi tối đa**
    - **Validates: Requirements 2.2, 2.3, 2.7, 12.4, 12.7**
  - [ ]* 1.8 Viết kiểm thử thuộc tính cho công thức Read_Cap
    - **Property 7: Công thức Read_Cap**
    - **Validates: Requirements 3.1**
  - [x] 1.9 Tạo `GroupReference`
    - `GroupReference.Normalize(input)` trả `https://www.facebook.com/groups/<token>/` cho URL `/groups/<id số>` hoặc `/groups/<tên>` (host `facebook.com`, `www.facebook.com`, `m.facebook.com`, https, không cổng, không thông tin đăng nhập) và cho chuỗi chỉ gồm chữ số. Đầu vào khác trả null. Hàm lũy đẳng. Dùng lại quy tắc của `FacebookGroupScraper.NormalizeGroupUrl` và `normalizeFacebookUrl` hiện có.
    - _Requirements: 11.1, 11.2, 11.3_
  - [ ]* 1.10 Viết kiểm thử thuộc tính cho chuẩn hóa tham chiếu nhóm
    - **Property 17: Chuẩn hóa tham chiếu nhóm**
    - **Validates: Requirements 11.1, 11.2, 11.3**

- [x] 2. Vòng chọn bài, quyết định trạng thái và Non_Job_Verdict
  - [x] 2.1 Tạo `SelectionLoop`
    - `RunAsync` đếm biên nhận khớp có sẵn, duyệt bài theo thứ tự, bỏ qua bài có biên nhận cuối, gán `not_needed` khi đã đủ N, dừng với hint `time_limit_reached` khi hết ngân sách, và trả hint `target_reached`, `time_limit_reached` hoặc `exhausted`.
    - _Requirements: 1.1, 1.2, 1.5, 3.3, 3.4, 3.6, 3.10, 9.2_
  - [ ]* 2.2 Viết kiểm thử thuộc tính cho số tin phù hợp không vượt N
    - **Property 1: Số tin phù hợp không vượt N và đạt N nếu nguồn đủ**
    - **Validates: Requirements 1.1, 1.2, 1.5**
  - [ ]* 2.3 Viết kiểm thử thuộc tính cho việc không xét thêm sau khi đủ N
    - **Property 2: Không xét thêm sau khi đủ N và đánh dấu bài còn lại**
    - **Validates: Requirements 1.5, 3.4, 3.6**
  - [ ]* 2.4 Viết kiểm thử thuộc tính cho thứ tự xét
    - **Property 3: Thứ tự xét giữ nguyên và mỗi bài tối đa một lần**
    - **Validates: Requirements 3.3**
  - [ ]* 2.5 Viết kiểm thử thuộc tính cho việc tiếp tục từ biên nhận
    - **Property 4: Tiếp tục từ biên nhận cho kết quả như chạy một mạch**
    - **Validates: Requirements 9.2**
  - [x] 2.6 Tạo `ScrapeFinish` và `ScrapeOutcomeSummary`
    - `ScrapeFinish.Decide` theo bảng quyết định trong thiết kế. `ScrapeOutcomeSummary.From` tính `MatchedCount`, `ExaminedCount` và phân loại theo nguyên nhân (`ScrapeProgress`, `ScrapeBreakdown`).
    - _Requirements: 1.6, 3.7, 3.10, 8.1, 8.3, 8.4, 8.5_
  - [ ]* 2.7 Viết kiểm thử thuộc tính cho bảng quyết định trạng thái
    - **Property 14: Bảng quyết định trạng thái cuối lượt**
    - **Validates: Requirements 1.6, 3.7, 3.10, 8.5**
  - [ ]* 2.8 Viết kiểm thử thuộc tính cho tóm tắt biên nhận
    - **Property 15: Tóm tắt biên nhận phân hoạch nhất quán**
    - **Validates: Requirements 8.1, 8.3, 8.4**
  - [x] 2.9 Tạo `VerdictPolicy` và overload hash theo phiên bản
    - `VerdictPolicy.ShouldStore` (thành công và rỗng), `VerdictPolicy.ShouldSkipBedrock` (cùng hash, chưa hết hạn). Thêm `FacebookContentHash.Compute(post, version)`, hàm cũ gọi overload với `ExtractionVersion`.
    - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.5_
  - [ ]* 2.10 Viết kiểm thử thuộc tính cho quy tắc lưu verdict
    - **Property 9: Quy tắc lưu Non_Job_Verdict**
    - **Validates: Requirements 4.1, 4.3, 4.4**
  - [ ]* 2.11 Viết kiểm thử thuộc tính cho tra cứu verdict
    - **Property 10: Tra cứu Non_Job_Verdict**
    - **Validates: Requirements 4.2**
  - [ ]* 2.12 Viết kiểm thử thuộc tính cho hash theo phiên bản
    - **Property 11: Hash nội dung phụ thuộc phiên bản trích xuất**
    - **Validates: Requirements 4.5**
  - [ ]* 2.13 Viết kiểm thử thuộc tính cho quyết định lưu, liên kết và đếm tin đã trích xuất
    - **Property 18: Quyết định lưu, liên kết và đếm tin đã trích xuất**
    - **Validates: Requirements 5.1, 5.2, 5.3, 5.5, 5.7**

- [x] 3. Checkpoint: lớp thuần chạy đúng
  - Build `-c Release`, chạy `FacebookFlow.Checks --properties` và các cờ hiện có (`--history`, `--pro`, `--catalog`). Đảm bảo mọi kiểm thử đạt, hỏi chủ dự án nếu có thắc mắc.

- [x] 4. Lược đồ dữ liệu và ánh xạ
  - [x] 4.1 Thêm thực thể và cấu hình DbContext
    - `JobPost.ExperienceLevel` và `JobPost.SeniorityLevel` (`varchar(20)` null), `ScrapeRun.StopReason` (`varchar(30)` null), `ScrapeRun.ReadStatsJson` (`text` null), thực thể `NonJobVerdict` (khóa ghép `Platform`, `ExternalId`, `ContentHash`; `CreatedAt`; `ExpiresAt` có chỉ mục). Tin ngoài tiêu chí dùng chính bảng `JobPosts`, không thêm bảng cache. Thêm `CatalogSettings.MaxPostAgeDays` (`int`, mặc định 90) và mở rộng `CK_CatalogSettings_Limits` thành 1 đến 365 cho cột này.
    - _Requirements: 4.1, 6.1, 8.2, 12.1_
  - [x] 4.2 Tạo migration `AddScrapeExactCount`
    - Chỉ tạo migration, không áp dụng lên môi trường đích. Cột `ExperienceLevel` và `SeniorityLevel` không có giá trị mặc định để tin cũ giữ null. Cột `MaxPostAgeDays` có mặc định 90 để dòng cài đặt duy nhất hiện có nhận giá trị 90.
    - _Requirements: 6.1, 6.12, 12.1_
  - [x] 4.3 Cập nhật ánh xạ DTO và truy vấn tìm kiếm
    - Thêm `ExperienceLevel` và `SeniorityLevel` vào `JobPostDto` và hai chiều trong `JobPostMappingExtensions`. Thêm tham số `string[]? experienceLevels` và `string[]? seniorityLevels` vào `JobSearchQuery.Apply` dùng `ExperienceLevels.Predicate` và `SeniorityLevels.Predicate`.
    - _Requirements: 6.1, 6.8, 6.11_

- [x] 5. Input của lượt và tiếp nhận yêu cầu
  - [x] 5.1 Mở rộng DTO và các record input
    - `SearchCriteriaDto`: `FacebookFreshnessDays`, `ExperienceLevels`, `SeniorityLevels`. `FacebookScrapeInput`: `FreshnessDays`, `FreshnessCutoff`, `MaxAgeCutoff`, `ReadCap`, `ExperienceLevels`, `SeniorityLevels`. `Vieclam24hScrapeInput`: `ExperienceLevels`, `SeniorityLevels`. Cập nhật `From`.
    - _Requirements: 2.1, 2.6, 6.8_
  - [ ]* 5.2 Viết kiểm thử thuộc tính cho tuần tự hóa input
    - **Property 8: Input của lượt qua lại tuần tự hóa không đổi**
    - **Validates: Requirements 2.6, 12.5**
  - [x] 5.3 Cập nhật `JobCatalogService.StartAsync` và `ReadAsync`
    - Kiểm tra `ExperienceLevels` và `SeniorityLevels` trước khi ghi lượt hay suất nhóm. Với Facebook, tính `MaxAgeCutoff` bằng `FreshnessPolicy.MaxAgeCutoffFor` từ `CatalogSettings.MaxPostAgeDays` (mọi chế độ) và lưu vào input của lượt. Tính `FreshnessCutoff` bằng `FreshnessPolicy.CutoffFor` (chỉ bảng tin sắp xếp mới nhất, kiểm tra số ngày 1 đến 90 khi có cutoff) và `ReadCap` bằng `ReadCap.For`, đặt `FacebookOnlyPostsNewerThan` chỉ khi có cutoff. Chế độ từ khóa bỏ qua `FacebookViewOption` và `FacebookFreshnessDays`. Chế độ bảng tin từ chối `FacebookViewOption` ngoài tập cho phép (giữ thông điệp hiện có). Giữ nguyên kiểm tra `PostsPerRun`, suất nhóm, idempotency và lượt đang chạy. `ReadAsync` truyền `ExperienceLevels` và `SeniorityLevels` vào `JobSearchQuery.Apply`.
    - _Requirements: 2.1, 2.2, 2.3, 2.4, 2.6, 2.7, 3.1, 3.2, 6.8, 7.1, 7.2, 7.3, 7.4, 9.3, 9.4, 11.7, 11.8, 12.5, 12.7_
  - [x] 5.5 Cập nhật `NormalizeGroupUrl` dùng `GroupReference`
    - `FacebookGroupScraper.NormalizeGroupUrl` gọi `GroupReference.Normalize`, ném `ArgumentException` nêu cả hai dạng URL (id và tên) khi đầu vào sai. Giữ nguyên mặc định `GroupUrl` khi đầu vào vắng mặt.
    - _Requirements: 11.1, 11.2, 11.3_
  - [ ]* 5.4 Viết kiểm thử ví dụ cho `StartAsync`
    - Nhận và từ chối `FacebookFreshnessDays`, mặc định 20, từ chối mức kinh nghiệm lạ, N bằng trần `PostsPerRun` được chấp nhận, không tốn thêm suất nhóm khi `ReadCap` lớn hơn N, khóa idempotency và lượt đang chạy vẫn đúng.
    - _Requirements: 2.1, 2.2, 2.3, 7.1, 7.2, 7.3_
  - [x] 5.6 Thêm `MaxPostAgeDays` vào cài đặt danh mục của admin
    - Thêm trường vào `CatalogSettings` (thực thể và cấu hình EF), `CatalogSettingsEndpoints` (`GET` trả thêm trường, `PUT` nhận, kiểm tra 1 đến 365 bằng `FreshnessPolicy.IsValidMaxPostAge`, giữ phiên bản, lý do và `AdminAudit`), và `ScrapeCatalogWriter.GetMaxPostAgeDaysAsync`. Đổi giá trị không tính lại tin đã lưu.
    - _Requirements: 12.1, 12.2, 12.4_
  - [ ]* 5.7 Viết kiểm thử ví dụ cho cài đặt tuổi tối đa
    - `GET` trả 90 mặc định, `PUT` chấp nhận 1 và 365, từ chối 0 và 366, `AdminAudit` ghi lại thay đổi.
    - _Requirements: 12.1, 12.4_

- [x] 6. Luồng Facebook
  - [x] 6.1 Cập nhật prompt và trích xuất kinh nghiệm, cấp bậc
    - Thêm `ExperienceLevel` và `SeniorityLevel` vào schema và quy tắc của `FacebookJobExtractor` trong cùng một lần gọi Bedrock. Điền `ExperienceLevel` khi bài nêu số năm hoặc "không yêu cầu kinh nghiệm", điền `SeniorityLevel` khi bài có từ chỉ cấp bậc, điền cả hai khi bài nêu cả hai, không suy trường này từ trường kia hay từ chức danh. Tăng `ExtractionVersion` lên `facebook-v4-experience-seniority`, chuẩn hóa bằng `ExperienceLevels.Normalize` và `SeniorityLevels.Normalize`.
    - _Requirements: 4.5, 6.4, 6.5, 6.6, 6.7_
  - [x] 6.2 Cập nhật `FetchAsync` và `FacebookGroupScraper`
    - Truyền `ReadCap` (nếu có, ngược lại `MaxJobs`) cho scraper. `BuildInput`: Feed_Mode gửi `startUrls`, `resultsLimit = ReadCap`, `viewOption` và `onlyPostsNewerThan` chỉ khi có cutoff. Keyword_Mode gửi `endpoint`, nhóm, `keyword`, `maxItems = ReadCap` và `splitItems = true` (đổi từ `oneRowPerResult`), không gửi thứ tự, ngày hay `maxPages`. Raw vẫn lưu đủ mọi bài đã đọc.
    - _Requirements: 2.4, 2.7, 3.1, 3.5, 11.7_
  - [x] 6.3 Viết lại `FacebookScrapeWorkflow.ProcessAsync` dùng `SelectionLoop`
    - Hàm `judge` theo sơ đồ trong thiết kế: kiểm tra cửa sổ ngày (`outside_window`), kiểm tra tuổi tối đa bằng `MaxAgeCutoff` của input (`too_old`, không gọi Bedrock, không lưu), tra `NonJobVerdict`, so sánh hash với bản đã lưu (đánh giá lại bản đã lưu theo tiêu chí lượt hiện tại: khớp thì `unchanged` có liên kết và tính vào N, không khớp thì giữ biên nhận ngoài tiêu chí), gọi Bedrock, áp `JobExpiry`, đánh giá bằng `MatchPolicy` và quyết định bằng `MatchPolicy.Decide`. Khi trích xuất được tin, luôn gọi `SaveJobAsync` (kể cả tin ngoài tiêu chí, ghi biên nhận `expired`, `outside_search` hoặc `outside_experience` để không tạo liên kết `UserScrapedJobs` và không tính vào N). Lưu verdict (hạn 30 ngày) khi Bedrock thành công và rỗng. Truy vấn `existing` lấy thêm `ExpiresAt`, `ExperienceLevel`, `SeniorityLevel`. Nạp verdict bằng một truy vấn, xóa verdict hết hạn đầu mỗi lần xử lý. Đặt `ScrapeRun.StopReason` hint (`read_cap_reached` khi `SourceItemCount >= ReadCap`, ngược lại `source_exhausted`). Lượt không có `ReadCap` chạy theo hành vi cũ (`Target = int.MaxValue`). Đọc `SCRAPE_PROCESS_BUDGET_SECONDS` (mặc định 780). Mở rộng danh sách biên nhận bỏ qua khi retry. Đo thời gian thật của một lượt 60 bài trước khi chốt hệ số 3.
    - _Requirements: 1.1, 1.3, 1.4, 1.5, 2.5, 3.3, 3.4, 3.6, 3.7, 3.10, 4.1, 4.2, 4.3, 4.4, 5.1, 5.2, 5.3, 5.4, 5.5, 5.7, 6.9, 6.10, 9.1, 9.2, 12.5, 12.6, 12.7_
  - [ ]* 6.4 Viết kiểm thử tích hợp cho workflow Facebook
    - Dùng DB thật và Bedrock giả: đủ N sớm thì bài còn lại là `not_needed` và Bedrock không bị gọi; không đủ thì báo đúng nguyên nhân; tin ngoài tiêu chí được lưu vào `JobPosts` nhưng không có liên kết `UserScrapedJobs` và không tính vào N; bài không tuyển dụng không gọi lại Bedrock ở lần cào sau; lượt 1 lọc "Senior" làm các bài sai cấp bậc được lưu vào kho, lượt 2 trên cùng nhóm lọc "Fresher" gặp lại chúng mà Bedrock giả không bị gọi, tin khớp được liên kết và tính vào N; tìm kiếm kho theo "Fresher" sau lượt 1 trả các bài đó còn "Tin tôi đã cào" của lượt 1 không chứa chúng; bài đăng cũ hơn `MaxPostAgeDays` ở cả hai chế độ không gọi Bedrock và không vào `JobPosts`; lượt đủ N bỏ qua bài lỗi và không hiện nút Xử lý lại; retry đọc lại raw và không gọi Apify.
    - _Requirements: 1.5, 1.7, 3.4, 3.6, 4.2, 5.1, 5.2, 5.3, 5.4, 5.5, 9.1, 9.2, 12.6, 12.7_
  - [ ]* 6.5 Mở rộng cờ `--replay` in `ExperienceLevel` và `SeniorityLevel` của từng tin
    - Dùng để chủ dự án kiểm tra thủ công rằng model không suy diễn mức kinh nghiệm từ chức danh hay cấp bậc: bài chỉ ghi "Senior" không được ra số năm, bài chỉ ghi số năm không được ra cấp bậc, bài ghi cả hai thì ra cả hai.
    - _Requirements: 6.4, 6.5, 6.6, 6.7_

- [x] 7. Luồng Vieclam24h
  - [x] 7.1 Tạo hàm chọn tin Vieclam24h
    - Hàm thuần nhận dãy trang, N, bộ lọc kinh nghiệm, bộ lọc cấp bậc và thời điểm hiện tại, trả `min(N, số mục khớp)` mục khớp đầu tiên, đọc tối đa 5 trang, và báo các mục bị bỏ vì hết hạn hoặc sai bộ lọc.
    - _Requirements: 3.8, 3.9_
  - [ ]* 7.2 Viết kiểm thử thuộc tính cho việc chọn tin Vieclam24h
    - **Property 16: Chọn tin Vieclam24h theo thứ tự đến đủ N**
    - **Validates: Requirements 3.8, 3.9**
  - [x] 7.3 Cập nhật `ViecLam24hScraper`
    - Dùng hàm chọn ở 7.1 để bỏ mục hết hạn, sai kinh nghiệm và sai cấp bậc trước khi tải trang chi tiết, ánh xạ `experience_range` bằng `ExperienceLevels.FromVieclam24hCode` và `working_method` bằng `SeniorityLevels.FromVieclam24hWorkMethod`, trả raw dạng đối tượng `vieclam24h-jobs` kèm thống kê đọc và hint dừng.
    - _Requirements: 3.8, 3.9, 6.2, 6.3_
  - [x] 7.4 Cập nhật `Vieclam24hScrapeWorkflow.ProcessAsync`
    - Nhận raw dạng đối tượng hoặc mảng cũ, ghi `ReadStatsJson` và hint dừng vào `ScrapeRun`, giữ nguyên lưu `JobPost` và liên kết user.
    - _Requirements: 3.7, 3.8, 8.3_
  - [ ]* 7.5 Viết kiểm thử ví dụ cho scraper Vieclam24h
    - Dùng trang giả: tin hết hạn và sai kinh nghiệm không tạo request chi tiết, dừng khi đủ N, đọc tối đa 5 trang.
    - _Requirements: 3.8, 3.9_

- [x] 8. Hoàn tất lượt và API trạng thái
  - [x] 8.1 Cập nhật `JobSearchService.FinishAsync`
    - Gọi `ScrapeFinish.Decide`, ghi `ScrapeRun.StopReason` cuối, tính `Handled` từ mọi biên nhận cuối và cập nhật `BuildSummary` cho khớp (số tin phù hợp, lý do dừng, phân loại).
    - _Requirements: 1.6, 3.7, 3.10, 8.2, 8.5_
  - [x] 8.2 Mở rộng `JobSearchResponse` và `JobCatalogService.StatusAsync`
    - Thêm `TargetCount`, `MatchedCount`, `ExaminedCount`, `StopReason`, `Breakdown`. Thêm `ReadCount`: Facebook bằng `FetchedCount`, Vieclam24h bằng `ReadStatsJson.ItemsRead`. `FetchedCount` là số bài hoặc tin được đưa vào xử lý. `Breakdown` thêm `TooOld`. Với Vieclam24h lấy nguyên nhân loại từ `ReadStatsJson`.
    - _Requirements: 8.1, 8.2, 8.3, 8.4, 8.6, 8.7_
  - [ ]* 8.3 Viết kiểm thử ví dụ cho API trạng thái
    - Lượt đang xử lý trả tiến độ, lượt kết thúc thiếu trả lý do và phân loại, lượt đủ N trả mới, cập nhật, không đổi, `ReadCount` đúng theo Facebook và Vieclam24h.
    - _Requirements: 8.1, 8.2, 8.3, 8.4, 8.6, 8.7_
  - [x] 8.4 Cập nhật lịch sử và trang sử dụng ở backend
    - `JobCatalogService.HistoryAsync` và `UsageAsync`, cùng `RunHistoryItem` và `UsageRunItem`: thêm `MatchedCount` bằng `InsertedCount + UpdatedCount + UnchangedCount` (chiếu thêm cột `UnchangedCount` và `StopReason`), giữ `RequestedLimit` là Target_Count.
    - _Requirements: 13.1, 13.2, 13.3_
  - [ ]* 8.5 Viết kiểm thử ví dụ cho lịch sử và trang sử dụng
    - `GET /api/jobs/runs` và `GET /api/jobs/usage` trả `MatchedCount` bằng tổng mới, cập nhật, không đổi, và `StopReason`. Chỉ trả lượt của chính chủ như hiện nay.
    - _Requirements: 13.1, 13.2, 13.3_

- [x] 9. Checkpoint: backend hoàn chỉnh
  - Build `-c Release`, chạy `--properties`, `--history`, `--pro`, `--catalog` và các kiểm thử tích hợp mới. Đảm bảo mọi kiểm thử đạt, hỏi chủ dự án nếu có thắc mắc.

- [x] 10. Giao diện Angular
  - [x] 10.1 Cập nhật mô hình và dịch vụ
    - Thêm `FacebookFreshnessDays?`, `ExperienceLevels?` và `SeniorityLevels?` vào tiêu chí, `targetCount`, `matchedCount`, `examinedCount`, `stopReason`, `breakdown` vào `JobSearchResponse` trong `job.model.ts`. `job.service.ts` chuyển các trường mới vào thân yêu cầu cào và tìm kiếm.
    - _Requirements: 2.1, 6.8, 8.6_
  - [x] 10.2 Thêm thành phần `experience-filter` và trường mới trong form cào
    - Thành phần standalone dùng signals, nhận danh sách giá trị và nhãn tiếng Việt, dùng hai lần: nhóm chip mức kinh nghiệm (không yêu cầu, dưới 1 năm, 1-2 năm, 3-5 năm, trên 5 năm) và nhóm chip cấp bậc (thực tập, fresher, junior, middle, senior, lead). `scrape-workspace` thêm hai nhóm chip cho cả hai nguồn. Mặc định không chọn chip nào. Ngay cạnh hai nhóm hiện lời nhắc "Lọc theo kinh nghiệm có thể bỏ sót những bài có kinh nghiệm thấp hoặc cao hơn." Ô số ngày và ô sắp xếp thuộc tác vụ 10.5.
    - _Requirements: 6.8, 6.13, 6.14_
  - [x] 10.5 Thiết kế lại form cào Facebook
    - Trong `facebook-panel` và `scrape-workspace`: ô nhóm bắt buộc nhận URL `/groups/<id>`, URL `/groups/<tên>` hoặc id trần (cập nhật `normalizeFacebookUrl` cùng quy tắc với `GroupReference`, đổi placeholder và thông báo lỗi nêu cả hai dạng). Ô ngành nghề trống: hiện ô Sắp xếp (Mới nhất mặc định, Nổi bật, Hoạt động gần đây) và, khi Mới nhất, ô "Đăng trong vòng (ngày)" (mặc định 20, 1 đến 90). Có ngành nghề: ô Sắp xếp khóa hiển thị "Theo từ khóa", không gửi giá trị thứ tự và ẩn ô số ngày. Gửi `FacebookViewOption` và `FacebookFreshnessDays` theo đúng trạng thái.
    - _Requirements: 2.1, 2.2, 2.3, 11.1, 11.2, 11.3, 11.4, 11.5, 11.6, 11.7_
  - [x] 10.3 Hiển thị tiến độ, lý do dừng và bộ lọc ở trang chủ
    - Dòng tiến độ khi đang xử lý, lý do dừng và phân loại khi kết thúc thiếu, thông báo rõ khi đủ N. Khi có tin ngoài tiêu chí đã nằm trong kho (tổng số biên nhận `expired`, `outside_search`, `outside_experience`), hiện thêm dòng nhắc user tìm trong kho để xem. Thêm hai nhóm bộ lọc kinh nghiệm và cấp bậc vào bộ lọc trang chủ bằng cùng thành phần.
    - _Requirements: 5.6, 6.8, 6.11, 8.1, 8.2, 8.3, 8.4_
  - [ ]* 10.4 Viết kiểm thử Jasmine cho form và tiến độ
    - Form gửi `FacebookFreshnessDays`, `ExperienceLevels` và `SeniorityLevels`, mặc định 20, thành phần tiến độ hiển thị đúng dòng và lý do dừng. Ô nhóm nhận URL id, URL tên và id trần. Ô trống ngành nghề thì có ô sắp xếp và (khi Mới nhất) ô số ngày. Có ngành nghề thì ô sắp xếp khóa ở "Theo từ khóa" và ô số ngày ẩn.
    - _Requirements: 2.1, 2.2, 6.13, 6.14, 8.1, 8.2, 11.1, 11.2, 11.4, 11.5, 11.6_
  - [x] 10.6 Thêm ô tuổi tối đa vào thẻ cài đặt danh mục của admin
    - `catalog-settings` và `admin-users.service.ts`: thêm `maxPostAgeDays` vào `CatalogSettings`, `updateCatalogSettings` và giao diện, ô "Tuổi tối đa của bài Facebook (ngày)" từ 1 đến 365, mặc định 90, giữ lý do và phiên bản hiện có. Nhãn ngay cạnh ô: "Bài Facebook đăng cũ hơn số ngày này sẽ bị bỏ qua trước khi xử lý bằng AI và không được lưu. Đặt quá thấp có thể bỏ sót tin còn hạn. Đặt quá cao sẽ tốn chi phí cho bài cũ."
    - _Requirements: 12.2, 12.3, 12.4_
  - [x] 10.7 Đổi nhãn hạn mức thành "tin phù hợp mỗi lượt"
    - Sửa nhãn ở `overview.html` ("Bài mỗi lượt (Pro)"), `membership.html` ("Số bài/lượt"), `usage-overview.html` ("Số bài tối đa mỗi lượt" và dòng nói Vieclam24h chỉ bị giới hạn số bài mỗi lượt), `sidebar.html` ("Tối đa N bài mỗi lượt") và `scrape-limit-controls.html` ("Số bài sẽ đọc từ nhóm", "Số bài yêu cầu cào tối đa" và "bài/lượt"). Không đổi tên trường `postsPerRun` trong API.
    - _Requirements: 7.5_
  - [x] 10.8 Cập nhật trang lịch sử và trang lịch sử sử dụng
    - Thêm `matchedCount`, `stopReason` vào các mô hình `RunHistoryItem` và `UsageRunItem` trong `job.model.ts`. `run-history` và trang lịch sử sử dụng hiển thị "số tin phù hợp trên số yêu cầu" (ví dụ 7/10), lý do dừng bằng tiếng Việt, và cột đã đọc dùng `ReadCount` khi có.
    - _Requirements: 13.1, 13.2_
  - [ ]* 10.9 Viết kiểm thử Jasmine cho thẻ admin, nhãn và lịch sử
    - Thẻ admin gửi `maxPostAgeDays` và hiển thị nhãn, các nhãn đã đổi xuất hiện, trang lịch sử hiển thị 7/10 và lý do dừng.
    - _Requirements: 7.5, 12.2, 12.3, 13.1, 13.2_

- [x] 11. Cập nhật tài liệu
  - [x] 11.1 Cập nhật `docs/SPEC.md`
    - Thay SCRAPE-05 bằng quy tắc N là số tin phù hợp, cập nhật QUOTA-01 (20 bài mỗi lượt là trần của N), RUN (bộ đếm và lý do dừng mới), mô tả cửa sổ ngày (chỉ chế độ bảng tin mới nhất), Read_Cap, Non_Job_Verdict, Extra_Job (tin ngoài tiêu chí được lưu vào kho, không liên kết user, không tính vào N), Experience_Level, Seniority_Level, hai chế độ cào Facebook và form mới (SCRAPE-02: nhóm nhận id hoặc tên, thứ tự theo từ khóa hay theo bảng tin), hai biến môi trường mới và sửa mô hình Bedrock cho khớp code (`NovaLiteInference`). Thêm cài đặt Max_Post_Age của admin, RUN-04 và QUOTA-06 hiển thị số tin phù hợp và lý do dừng, và nhãn "tin phù hợp mỗi lượt".
    - _Requirements: 10.1, 10.2, 10.3, 10.4_
  - [x] 11.2 Cập nhật `docs/architecture/facebook-scrape-flow.md`
    - Thay mục "Tìm kiếm và thu thập là hai thao tác riêng" bỏ câu không cào bù, mô tả đọc dư, dừng khi đủ N, `not_needed`, Non_Job_Verdict và Extra_Job (tin ngoài tiêu chí vẫn được lưu vào kho, không liên kết user, không tính vào N).
    - _Requirements: 10.3, 10.4_

- [x] 12. Checkpoint cuối
  - Chạy toàn bộ kiểm thử backend và Angular, rà soát danh sách tài liệu ở mục 11, đảm bảo mọi kiểm thử đạt, hỏi chủ dự án nếu có thắc mắc.

## Notes

- Các tác vụ đánh dấu `*` là tùy chọn (kiểm thử). Bỏ qua được để ra MVP nhanh hơn, nhưng các thuộc tính 1, 2, 4, 5 và 14 bảo vệ quy tắc cốt lõi "đủ N tin phù hợp" nên nên giữ.
- Tác vụ 1.2 là nơi đầu tiên thêm FsCheck. Các tác vụ kiểm thử thuộc tính khác phụ thuộc vào nó.
- Tăng `ExtractionVersion` (tác vụ 6.1) làm mọi bài Facebook đã lưu bị trích xuất lại một lần khi gặp lại, tốn Bedrock một lần.
- Cửa sổ ngày chỉ áp dụng cho chế độ bảng tin sắp xếp mới nhất, nơi Apify tự lọc. Chế độ từ khóa không có cửa sổ ngày vì actor `group-search-posts` không hỗ trợ.
- Chủ dự án đã xác nhận `group-search-posts` với `maxItems = 30` trả đủ 30 bài, nên không thêm `maxPages`.
- Bản MVP không có trần chi phí theo ngày cho mỗi user. Một lượt có thể đọc tối đa gấp ba lần N (Pro: 60 bài), nên cần theo dõi chi phí Apify và Bedrock thực tế sau khi triển khai.
- Bài lỗi sau khi lượt đã đủ N bị bỏ qua và không có nút Xử lý lại (Requirement 1.7).
- Hai tác vụ 5.5 và 6.2 cùng sửa `FacebookGroupScraper.cs`, và 10.2, 10.5 cùng sửa `scrape-workspace`, nên được xếp ở các đợt khác nhau trong đồ thị phụ thuộc.

## Follow-up (sau spec, làm khi cần)

- [x] F1. Card tin hiện "Chưa rõ" khi thiếu tên công ty.
- [x] F2. `GroupNameResolver`: lấy tên nhóm từ thẻ `<title>` khi tên chỉ là ID.
- [x] F3. `FacebookGroup.Province` + `GroupProvinceInference` (đoán tỉnh từ tên nhóm), lọc nhóm theo khu vực (`GET /api/jobs/facebook-groups?province=`), migration `AddFacebookGroupProvince`.
- [ ] F4. (Admin) Cho admin sửa tay tên và khu vực của nhóm: endpoint `PUT /api/admin/facebook-groups/{id}` (Name, Province, kiểm tra tỉnh nằm trong danh sách `LOCATIONS`), dropdown tỉnh và ô tên ngay trên card nhóm trong trang admin. Cần cho nhóm riêng tư (không lấy được tên) và nhóm đoán sai tỉnh. Sau khi admin sửa, `Infer` và `GroupNameResolver` không ghi đè nữa.
- [ ] F5. (Tùy chọn) Đoán tỉnh từ `location` của các tin đã cào khi tên nhóm không có địa danh.

## Task Dependency Graph

```json
{
  "waves": [
    { "id": 0, "tasks": ["4.1", "1.6", "5.1", "1.9"] },
    { "id": 1, "tasks": ["1.1", "4.2", "5.5", "5.6"] },
    { "id": 2, "tasks": ["1.2", "1.4", "2.1", "2.6", "2.9", "4.3", "5.3", "6.1", "7.1"] },
    { "id": 3, "tasks": ["1.3", "1.5", "1.7", "1.8", "1.10", "2.2", "2.3", "2.4", "2.5", "2.7", "2.8", "2.10", "2.11", "2.12", "2.13", "5.2", "5.4", "5.7", "6.2", "6.3", "6.5", "7.2", "7.3", "8.1", "8.2"] },
    { "id": 4, "tasks": ["3", "6.4", "7.4", "7.5", "8.3", "8.4", "10.1"] },
    { "id": 5, "tasks": ["8.5", "10.2", "10.6", "10.7", "10.8"] },
    { "id": 6, "tasks": ["9", "10.3", "10.5", "11.1", "11.2"] },
    { "id": 7, "tasks": ["10.4", "10.9"] },
    { "id": 8, "tasks": ["12"] }
  ]
}
```
