# Design Document

## Overview

Thiết kế này đổi nghĩa của "số lượng yêu cầu" trong luồng cào chủ động: N là số **tin phù hợp** (Matching_Job), không phải số bài đọc từ nguồn. Nó cũng thêm cửa sổ ngày cho Facebook, hai tiêu chí có cấu trúc (mức kinh nghiệm theo năm và cấp bậc intern, junior, senior...), bộ nhớ "không phải tin tuyển dụng", và báo cáo tiến độ cùng lý do dừng.

Các quyết định chính:

- **Một lần đọc dư, không lặp nhiều đợt.** Facebook đọc tối đa `Read_Cap = min(N × 3, 500)` bài trong một lần gọi Apify. Vòng xét bài chạy tuần tự và dừng gọi Bedrock ngay khi đủ N. Raw vẫn lưu đủ mọi bài đã đọc.
- **Tách phần quyết định ra hàm thuần.** Quy tắc khớp, vòng chọn bài, quyết định trạng thái cuối lượt, ánh xạ kinh nghiệm và tóm tắt biên nhận nằm trong các lớp `public static` không đụng DB hay Bedrock. Nhờ vậy kiểm thử thuộc tính chạy nhanh và không cần dịch vụ ngoài.
- **Biên nhận (receipt) là nguồn sự thật của tiến độ.** `ProcessingResultsJson` đã ghi kết quả theo `ExternalId`. Thiết kế mở rộng bộ giá trị biên nhận thay vì thêm nhiều cột đếm. Retry dùng lại cơ chế này nên nối tiếp đúng chỗ dừng.
- **Tin ngoài tiêu chí vẫn được lưu vào kho (Extra_Job).** Tin tuyển dụng thật mà Bedrock đã trích xuất nhưng không phải Matching_Job của lượt được lưu vào `JobPosts` như mọi tin khác, không liên kết với user và không tính vào N. Lần cào sau gặp lại bài đó thì mã băm khớp tin đã lưu, nên không gọi Bedrock, và hệ thống chỉ so lại tiêu chí trên bản đã lưu (cơ chế nhận tin trùng hiện có). User tìm lại được các tin này bằng bộ lọc khác trong kho mà không phải cào lại. Không cần bảng cache riêng.
- **Tuổi tối đa của bài (Max_Post_Age) do admin đặt.** Bài Facebook đăng trước `Max_Age_Cutoff` (tiếp nhận trừ Max_Post_Age, mặc định 90 ngày, 1 đến 365) bị bỏ qua trước Bedrock ở cả hai chế độ và không được lưu. Chế độ từ khóa không có cửa sổ ngày nên đây là lưới an toàn chi phí duy nhất cho bài rất cũ. Giá trị nằm trong `CatalogSettings` cùng chỗ với `DefaultExpiryDays`, với nhãn giải thích ngay cạnh ô để admin không đặt nhầm.
- **Cutoff cố định lúc tiếp nhận.** `FreshnessCutoff` được tính một lần trong `StartAsync` và lưu vào `CriteriaJson`, nên xử lý lại cho kết quả giống lần đầu. Cutoff chỉ có ở chế độ bảng tin sắp xếp mới nhất, nơi Apify tự lọc ngày. Chế độ từ khóa không có cửa sổ ngày.
- **Form cào Facebook thiết kế lại.** Nhóm bắt buộc, nhận cả URL id lẫn URL tên và id trần. Ô ngành nghề trống thì user chọn thứ tự bài và (khi Mới nhất) số ngày. Có ngành nghề thì thứ tự khóa ở "Theo từ khóa" và không có số ngày.
- **Vieclam24h lọc trước khi tải trang chi tiết.** Hạn nộp (`resume_apply_expired`), `experience_range` và `working_method` có sẵn trong mục danh sách, nên tin hết hạn, sai kinh nghiệm hoặc sai cấp bậc bị bỏ trước khi tốn một request chi tiết.
- **Bản đồ tương thích.** Lượt tạo trước khi triển khai không có `ReadCap` trong `CriteriaJson`. Với lượt đó vòng xét bài chạy như cũ (không dừng sớm), nên lượt đang chạy lúc nâng cấp không đổi hành vi.

Các giả định đã nêu trong Requirements (hệ số 3, giữ tin không nêu kinh nghiệm, cửa sổ mặc định 20 ngày và tối đa 90, 20 bài/lượt là trần của N) được giữ nguyên ở đây.

### Phát hiện khi đọc code, ảnh hưởng thiết kế

1. Hai chế độ dùng hai actor khác nhau, chọn theo ô từ khóa (`FacebookGroupScraper.ScrapeJobsAsJsonAsync`). Feed_Mode dùng `apify~facebook-groups-scraper`, có `viewOption` (thứ tự) và `onlyPostsNewerThan` (lọc ngày ngay ở nguồn nên Apify không trả và không tính tiền bài cũ). Keyword_Mode dùng `scrapysocial~facebook-scraper`, endpoint `group-search-posts`, không có tham số thứ tự hay ngày (đã đối chiếu schema: `sort`, `locationId`, `date` đều thuộc endpoint khác). Vì vậy **cửa sổ ngày chỉ áp dụng cho Feed_Mode có Sort_Order `CHRONOLOGICAL`**, và Keyword_Mode không có cửa sổ ngày. Tin quá cũ ở Keyword_Mode vẫn bị loại nếu đã hết hạn (`ExpiresAt`).
   - Chủ dự án đã chạy thử `group-search-posts` với `maxItems = 30`: actor trả đủ 30 bài trong 17 giây. Nên **không thêm `maxPages`**.
   - Code đang gửi tham số `oneRowPerResult`, nhưng tên đúng trong schema là `splitItems`. Thiết kế đổi sang `splitItems: true`.
   - Giá của actor `scrapysocial`: 0,005 USD cho mỗi lần khởi động và 0,0035 USD cho mỗi kết quả (gói Free). Đọc 60 bài khoảng 0,215 USD.
   - Cột "Created at" trên console Apify hiện năm 1970 vì console đọc giây như mili-giây. `ToFacebookPost` đã đọc `createdAt` theo giây nên không bị ảnh hưởng.
2. `FacebookContentHash` đã chứa `ExtractionVersion`. Thêm hai trường `ExperienceLevel` và `SeniorityLevel` vào prompt buộc phải tăng phiên bản, nên **mọi bài Facebook đã lưu sẽ bị trích xuất lại một lần** khi gặp lại (tốn Bedrock một lần). Đây là chi phí chấp nhận được và cũng làm các Non_Job_Verdict cũ hết hiệu lực đúng như Requirement 4.5.
3. Hàm AIProcessor có timeout 900 giây (`template.yaml`) và hàng đợi có `VisibilityTimeout` 5400 giây. Xét tuần tự tới 60 bài (Pro, N = 20) có thể tiến gần giới hạn khi nhiều bài có ảnh. Vì vậy cần `Time_Budget` (mặc định 780 giây) và Stop_Reason `time_limit_reached`.
4. Hàm DataFetcher có timeout 300 giây, Apify chạy tối đa 180 giây và client chờ tối đa 230 giây. Đọc 3N bài vẫn nằm trong giới hạn này với Pro, nhưng chưa được đo thực tế. Task đầu tiên nên đo thời gian một lượt 60 bài trước khi chốt hệ số 3.
5. Với admin, `Read_Cap` bị chặn ở 500 (trần hiện có của Apify trong code). Admin yêu cầu N = 500 thì không có đọc dư.
6. SPEC.md ghi Bedrock dùng Claude 3 Haiku nhưng code gọi `NovaLiteInference`. Tài liệu cần sửa cho khớp code.

## Architecture

```mermaid
flowchart TD
    A[User bấm cào: N, từ khóa, W ngày, kinh nghiệm, cấp bậc] --> B[JobCatalogService.StartAsync]
    B -->|kiểm tra N, W, kinh nghiệm, cấp bậc; tính Cutoff, ReadCap; ghi suất nhóm| C[(ScrapeRun pending)]
    C --> D[DataFetcher: FetchAsync]
    D -->|Feed_Mode mới nhất: onlyPostsNewerThan = Cutoff, resultsLimit = ReadCap<br/>Keyword_Mode: maxItems = ReadCap, không có ngày| E[Apify]
    E --> F[(Raw: đủ mọi bài đã đọc)]
    F --> G[AIProcessor: FacebookScrapeWorkflow.ProcessAsync]
    G --> H[SelectionLoop: xét tuần tự, dừng khi đủ N hoặc hết Time_Budget]
    H --> I[PostJudge: quyết định từng bài]
    I --> J[(JobPosts, UserScrapedJobs, NonJobVerdicts)]
    H --> K[ScrapeRun: biên nhận, StopReason hint]
    K --> L[JobSearchService.FinishAsync + ScrapeFinish.Decide]
    L --> M[GET /api/jobs/search/requestId: tiến độ, lý do dừng, phân loại]
```

### Quyết định cho từng bài Facebook

```mermaid
flowchart TD
    P[Bài tiếp theo trong raw] --> T{Đã có biên nhận cuối?}
    T -->|có| S0[Bỏ qua, giữ biên nhận]
    T -->|không| Q{Đã đủ N?}
    Q -->|đủ| NN[not_needed]
    Q -->|chưa| BU{Hết Time_Budget?}
    BU -->|hết| STOP[Dừng, StopReason hint = time_limit_reached]
    BU -->|chưa| W{Có Cutoff và đăng trước Cutoff?}
    W -->|có| OW[outside_window]
    W -->|không| TO{Đăng trước Max_Age_Cutoff?}
    TO -->|có| TOO[too_old]
    TO -->|không| H[Tính ContentHash]
    H --> V{Có Non_Job_Verdict còn hạn, cùng hash?}
    V -->|có| RJ[rejected]
    V -->|không| X{Đã lưu, cùng hash?}
    X -->|có| EV1[Đánh giá bản đã lưu: hết hạn, từ khóa, kinh nghiệm, cấp bậc]
    EV1 -->|khớp| UC[unchanged]
    EV1 -->|không| NM1[expired / outside_search / outside_experience]
    X -->|không| BR[Gọi Bedrock]
    BR -->|lỗi| FL[failed:*, không lưu verdict]
    BR -->|thành công, rỗng| VS[Lưu Non_Job_Verdict 30 ngày] --> RJ
    BR -->|có tin| EV2[Áp JobExpiry, đánh giá: hết hạn, từ khóa, kinh nghiệm, cấp bậc]
    EV2 -->|khớp| SV[Lưu JobPost, liên kết user] --> IU[inserted / updated]
    EV2 -->|không| NM2[Lưu JobPost như Extra_Job, không liên kết user, không tính N<br/>biên nhận expired / outside_search / outside_experience]
```

Thứ tự ưu tiên khi một bài vi phạm nhiều điều kiện: `outside_window`, rồi `too_old`, rồi `expired`, rồi `outside_search`, rồi `outside_experience` (gồm cả sai mức kinh nghiệm lẫn sai cấp bậc). Mỗi bài có đúng một nguyên nhân, nên các nguyên nhân phân hoạch tập bài đã xét.

### Luồng Vieclam24h

`ViecLam24hScraper` đọc tối đa 5 trang. Với mỗi mục: tính hạn nộp, mức kinh nghiệm và cấp bậc từ dữ liệu danh sách, bỏ mục hết hạn hoặc sai bộ lọc (đếm vào thống kê), chỉ khi mục khớp mới tải trang chi tiết. Dừng khi đủ N tin khớp hoặc hết trang. Kết quả raw chuyển từ mảng thành một đối tượng có `Jobs` và thống kê đọc (xem Data Models). Workflow xử lý vẫn đọc được raw dạng mảng cũ.

## Components and Interfaces

### Lớp thuần (mới, `JobAggregator.BusinessLogic/Services/Scraping`, `public static`)

```csharp
public static class ScrapeOutcomes
{
    public const string Inserted = "inserted", Updated = "updated", Unchanged = "unchanged";
    public const string Rejected = "rejected", OutsideSearch = "outside_search";
    public const string OutsideWindow = "outside_window", TooOld = "too_old", OutsideExperience = "outside_experience";
    public const string Expired = "expired", NotNeeded = "not_needed";
    public static bool IsMatching(string outcome);   // inserted | updated | unchanged
    public static bool IsTerminal(string outcome);   // mọi giá trị trên; "failed:*" thì không
}

public static class ExperienceLevels
{
    public static readonly IReadOnlyList<string> All;        // NoExperience, UnderOneYear, OneToTwoYears, ThreeToFiveYears, OverFiveYears
    public static string? FromVieclam24hCode(int code);      // 1→NoExperience, 2→UnderOneYear, 3|4→OneToTwoYears, 5|6|7→ThreeToFiveYears, khác→null
    public static string? Normalize(string? modelValue);     // giá trị thuộc All hoặc null
    public static bool Matches(string? level, IReadOnlyCollection<string> filter); // filter rỗng, level null, hoặc level ∈ filter
    public static Expression<Func<JobPost, bool>> Predicate(IReadOnlyCollection<string> filter); // dùng trong truy vấn EF
}

public static class SeniorityLevels
{
    public static readonly IReadOnlyList<string> All;        // Intern, Fresher, Junior, Middle, Senior, Lead
    public static string? FromVieclam24hWorkMethod(int workMethod); // 3 (thực tập) → Intern, khác → null
    public static string? Normalize(string? modelValue);     // giá trị thuộc All hoặc null
    public static bool Matches(string? level, IReadOnlyCollection<string> filter); // filter rỗng, level null, hoặc level ∈ filter
    public static Expression<Func<JobPost, bool>> Predicate(IReadOnlyCollection<string> filter);
}

public enum MatchResult { Matching, OutsideWindow, TooOld, Expired, OutsideSearch, OutsideExperience }

public static class MatchPolicy
{
    public static MatchResult Evaluate(DateTime now, DateTime? freshnessCutoff, DateTime? maxAgeCutoff, DateTime postedUtc,
        DateTime? expiresAtUtc, bool keywordMatches, string? experienceLevel, IReadOnlyCollection<string> experienceFilter,
        string? seniorityLevel, IReadOnlyCollection<string> seniorityFilter);
    public static string ToOutcome(MatchResult result); // Matching → null; còn lại → outside_window | expired | ...

    // Quyết định cho một lần trích xuất: lưu vào kho khi thành công và có tin; liên kết user và tính vào N chỉ khi Matching.
    public static JobDecision Decide(ExtractionAttempt attempt, MatchResult result, bool existedBefore);
}

public sealed record JobDecision(bool SaveToCatalog, bool LinkToUser, bool CountsTowardTarget, string? Outcome);

public static class ReadCap
{
    public static int For(int target, int multiplier);         // min(target × multiplier, 500), tối thiểu bằng min(target, 500)
    public static int MultiplierFromEnvironment();             // SCRAPE_READ_MULTIPLIER, mặc định 3, giới hạn 1..5
}

public static class FreshnessPolicy
{
    public const int DefaultDays = 20, MinDays = 1, MaxDays = 90;
    public static bool IsValidDays(int? days);                  // null hợp lệ (dùng mặc định 20); còn lại 1..90
    // Cutoff chỉ có khi Feed_Mode và sortOrder = CHRONOLOGICAL: nowUtc − (days ?? 20). Mọi trường hợp khác trả null.
    public static DateTime? CutoffFor(bool isFeedMode, string? sortOrder, int? days, DateTime nowUtc);
    public const int DefaultMaxPostAgeDays = 90, MinMaxPostAgeDays = 1, MaxMaxPostAgeDays = 365;
    public static bool IsValidMaxPostAge(int days);                              // 1..365
    public static DateTime MaxAgeCutoffFor(DateTime nowUtc, int maxPostAgeDays); // nowUtc − maxPostAgeDays, mọi chế độ
}

public static class GroupReference
{
    // "https://www.facebook.com/groups/<token>/" (token là id số hoặc tên, [A-Za-z0-9._-]+), hoặc null nếu đầu vào sai.
    // Nhận URL facebook.com | www.facebook.com | m.facebook.com có đường dẫn /groups/<token> (có hoặc không dấu / cuối),
    // hoặc một chuỗi chỉ gồm chữ số (id trần). Tính lũy đẳng: Normalize(Normalize(x)) = Normalize(x).
    public static string? Normalize(string? input);
}

public sealed record SelectionOptions(int Target, TimeSpan Budget);
public sealed record SelectionResult(string StopHint, int Judged); // target_reached | exhausted | time_limit_reached

public static class SelectionLoop
{
    public static Task<SelectionResult> RunAsync(IReadOnlyList<string> postIds, IDictionary<string, string> receipts,
        SelectionOptions options, Func<string, Task<string>> judge, Func<string, Task> recordProgress, Func<TimeSpan> elapsed);
}

public static class ScrapeFinish
{
    public sealed record Input(int Target, int Matched, int Failed, int Handled, string? Hint, string? Error);
    public sealed record Decision(string Status, string StopReason);
    public static Decision Decide(Input input);
}

public static class ScrapeOutcomeSummary
{
    public static ScrapeProgress From(IReadOnlyDictionary<string, string> receipts, int target, int readCount);
}

public static class VerdictPolicy
{
    public static bool ShouldStore(ExtractionAttempt attempt);                       // thành công và rỗng
    public static bool ShouldSkipBedrock(NonJobVerdict? verdict, string hash, DateTime now); // cùng hash, chưa hết hạn
}
```

`SelectionLoop.RunAsync` hoạt động như sau:

1. `matched` bằng số biên nhận hiện có thỏa `IsMatching` (tính cả kết quả của lần chạy trước khi retry).
2. Duyệt `postIds` theo thứ tự. Bài đã có biên nhận cuối thì bỏ qua.
3. Nếu `matched >= Target`: đặt `not_needed` cho bài, ghi tiến độ, tiếp tục (không gọi `judge`).
4. Nếu `elapsed() >= Budget`: dừng với hint `time_limit_reached`. Các bài còn lại không có biên nhận, nên retry tiếp tục từ đây.
5. Ngược lại gọi `judge(id)`, ghi biên nhận, tăng `matched` nếu `IsMatching`.
6. Hint khi kết thúc: `target_reached` nếu `matched >= Target`, `time_limit_reached` nếu bị ngắt do thời gian, còn lại `exhausted`.

`Target` bằng `int.MaxValue` cho lượt cũ không có `ReadCap`.

`ScrapeFinish.Decide` (thứ tự đánh giá):

| Điều kiện | Status | StopReason |
|---|---|---|
| `Error != null` | `Handled > 0` ? `partial` : `failed` | `failed` |
| `Matched >= Target` | `complete` | `target_reached` |
| `Hint == time_limit_reached` | `partial` | `time_limit_reached` |
| `Failed > 0` | `Handled > 0` ? `partial` : `failed` | `failed` |
| còn lại | `complete` | `Hint` là `read_cap_reached` thì giữ, ngược lại `source_exhausted` |

`Handled` gồm mọi biên nhận cuối (cả các giá trị mới), thay cho phép cộng `Inserted + Updated + Unchanged + Rejected + OutsideSearch` trong `JobSearchService.FinishAsync` hiện nay.

`FacebookScrapeWorkflow` suy ra hint `read_cap_reached` hay `source_exhausted` khi vòng trả `exhausted`: `batch.SourceItemCount >= ReadCap` thì `read_cap_reached`, ngược lại `source_exhausted`. Hint này được ghi vào `ScrapeRun.StopReason` trước khi `FinishAsync` chốt.

### Thay đổi ở các lớp hiện có

| Tệp | Thay đổi |
|---|---|
| `SearchCriteriaDto` | Thêm `FacebookFreshnessDays` (`int?`), `ExperienceLevels` (`string[]`) và `SeniorityLevels` (`string[]`). Endpoint hiện có bind trực tiếp DTO này, không cần DTO mới. |
| `JobCatalogService.StartAsync` | Kiểm tra `FacebookFreshnessDays` (mặc định 20, 1 đến 90), `ExperienceLevels` (mỗi giá trị thuộc `ExperienceLevels.All`) và `SeniorityLevels` (mỗi giá trị thuộc `SeniorityLevels.All`). Tính `MaxAgeCutoff` bằng `FreshnessPolicy.MaxAgeCutoffFor` từ `CatalogSettings.MaxPostAgeDays` (cho Facebook, mọi chế độ), `FreshnessCutoff` bằng `FreshnessPolicy.CutoffFor`, `ReadCap`, và đặt `FacebookOnlyPostsNewerThan` (định dạng `yyyy-MM-dd`) chỉ khi có cutoff. Chế độ từ khóa bỏ qua `FacebookViewOption` và `FacebookFreshnessDays`. Chế độ bảng tin kiểm tra `FacebookViewOption` thuộc tập cho phép (giữ nguyên thông điệp lỗi hiện có). Giữ nguyên kiểm tra `MaxJobs` so với `PostsPerRun`, suất nhóm và khóa idempotency. |
| `FacebookGroupScraper.NormalizeGroupUrl` | Gọi `GroupReference.Normalize`, ném `ArgumentException` với thông điệp nêu cả hai dạng (`https://www.facebook.com/groups/<id>/` và `https://www.facebook.com/groups/<tên>/`) khi kết quả là null. Mặc định `GroupUrl` khi đầu vào vắng mặt giữ nguyên. |
| `FacebookGroupScraper.BuildInput` | Keyword_Mode: gửi `endpoint`, `groupId` hoặc `groupName`, `keyword`, `maxItems = ReadCap`, `splitItems = true` (thay cho `oneRowPerResult`), không gửi thứ tự, ngày hay `maxPages`. Feed_Mode: gửi `startUrls`, `resultsLimit = ReadCap`, `viewOption`, và `onlyPostsNewerThan` chỉ khi có cutoff. |
| `JobCatalogService.ReadAsync` | Truyền `ExperienceLevels` và `SeniorityLevels` vào `JobSearchQuery.Apply` (tham số tùy chọn mới). |
| `JobCatalogService.StatusAsync` | Thêm các trường tiến độ vào `JobSearchResponse` từ `ScrapeOutcomeSummary` và `ScrapeRun.StopReason`. |
| `JobSearchQuery.Apply` | Thêm `string[]? experienceLevels = null` và `string[]? seniorityLevels = null`, dùng `ExperienceLevels.Predicate` và `SeniorityLevels.Predicate`. |
| `FacebookScrapeInput` | Thêm `FreshnessDays`, `FreshnessCutoff`, `MaxAgeCutoff`, `ReadCap`, `ExperienceLevels`, `SeniorityLevels`. `ReadCap` null nghĩa là lượt cũ, và `MaxAgeCutoff` null nghĩa là không kiểm tra tuổi tối đa. |
| `Vieclam24hScrapeInput` | Thêm `ExperienceLevels` và `SeniorityLevels`. |
| `FacebookScrapeWorkflow.FetchAsync` | Truyền `ReadCap` (nếu có) thay cho `MaxJobs` cho scraper. |
| `FacebookScrapeWorkflow.ProcessAsync` | Thay vòng `foreach` bằng `SelectionLoop.RunAsync` với `judge` là hàm xử lý từng bài (sơ đồ trên). Nạp trước các `NonJobVerdict` còn hạn của danh sách bài bằng một truy vấn, giống cách nạp `existing`. Thứ tự quyết định: cửa sổ ngày, tuổi tối đa, verdict, bản đã lưu cùng hash, Bedrock. Khi Bedrock trích xuất được tin nhưng không phải Matching_Job, vẫn gọi `SaveJobAsync` (kèm `FacebookGroupId`, `ContentHash`, `LastScrapedAt`) và ghi biên nhận `expired`, `outside_search` hoặc `outside_experience`. Biên nhận này không phải `inserted`, `updated` hay `unchanged` nên `RecordProgressAsync` không tạo liên kết `UserScrapedJobs` và tin không tính vào N. Bản đã lưu cùng hash được đánh giá lại theo tiêu chí lượt hiện tại: khớp thì biên nhận `unchanged` (có liên kết và tính vào N), không khớp thì giữ biên nhận ngoài tiêu chí. Truy vấn `existing` lấy thêm `ExpiresAt`, `ExperienceLevel`, `SeniorityLevel`. Mở rộng danh sách biên nhận bỏ qua khi retry. |
| `FacebookJobExtractor` | Thêm `ExperienceLevel` và `SeniorityLevel` vào schema và quy tắc prompt trong cùng một lần gọi Bedrock, tăng `ExtractionVersion` lên `facebook-v4-experience-seniority`, chuẩn hóa bằng `ExperienceLevels.Normalize` và `SeniorityLevels.Normalize`. Quy tắc prompt: điền `ExperienceLevel` chỉ khi bài nêu số năm hoặc "không yêu cầu kinh nghiệm", điền `SeniorityLevel` chỉ khi bài có từ chỉ cấp bậc (thực tập, intern, fresher, junior, middle, senior, lead, trưởng nhóm), điền cả hai khi bài nêu cả hai, không suy trường này từ trường kia hay từ chức danh. |
| `FacebookContentHash` | Thêm overload `Compute(post, version)`. Hàm cũ gọi overload với `ExtractionVersion`. |
| `ViecLam24hScraper` | Lọc hết hạn, kinh nghiệm và cấp bậc trước khi tải trang chi tiết, đếm thống kê, dừng khi đủ N, trả raw dạng đối tượng. Ánh xạ `experience_range` bằng `ExperienceLevels.FromVieclam24hCode` và `working_method` bằng `SeniorityLevels.FromVieclam24hWorkMethod`. |
| `Vieclam24hScrapeWorkflow.ProcessAsync` | Nhận raw dạng đối tượng hoặc mảng cũ, ghi `ReadStatsJson` và hint dừng. |
| `JobSearchService.FinishAsync` | Gọi `ScrapeFinish.Decide`, ghi `StopReason`, dùng `Handled` mới trong `BuildSummary`. |
| `JobPostMappingExtensions` | Ánh xạ `ExperienceLevel` và `SeniorityLevel` hai chiều. |
| `CatalogSettings`, `CatalogSettingsEndpoints`, `ScrapeCatalogWriter` | Thêm `MaxPostAgeDays` (mặc định 90, mở rộng ràng buộc `CK_CatalogSettings_Limits` thành 1 đến 365). `GET /api/admin/settings/catalog` trả thêm trường này, `PUT` nhận và kiểm tra 1 đến 365, giữ cơ chế phiên bản, lý do và `AdminAudit` hiện có. Đổi giá trị không tính lại tin đã lưu. `ScrapeCatalogWriter.GetMaxPostAgeDaysAsync` đọc giá trị. |
| `JobCatalogService.HistoryAsync`, `UsageAsync`, `RunHistoryItem`, `UsageRunItem` | Thêm `MatchedCount` (bằng `InsertedCount + UpdatedCount + UnchangedCount`, cột `UnchangedCount` đã có trên `ScrapeRun`) và `StopReason`. `RequestedLimit` là Target_Count. |

### Cấu hình môi trường

| Biến | Mặc định | Ý nghĩa |
|---|---|---|
| `SCRAPE_READ_MULTIPLIER` | 3 | Hệ số nhân của Read_Cap, giới hạn 1 đến 5. |
| `SCRAPE_PROCESS_BUDGET_SECONDS` | 780 | Time_Budget của một lượt xử lý, giới hạn 30 đến 840, để chừa biên an toàn dưới timeout 900 giây. |

### Giao diện Angular

- `facebook-panel` và `scrape-workspace` (form cào Facebook thiết kế lại), theo thứ tự trên màn hình:
  1. **Nhóm (bắt buộc):** một ô nhập nhận URL `/groups/<id>` hoặc `/groups/<tên>`, hoặc chỉ id số. Placeholder và thông báo lỗi nêu cả hai dạng. `normalizeFacebookUrl` trong `facebook-url.ts` dùng cùng quy tắc với `GroupReference.Normalize`. Lịch sử URL và danh sách nhóm đã lưu giữ nguyên.
  2. **Ngành nghề (từ khóa, tùy chọn):** ô nhập hiện có.
  3. **Sắp xếp:** khi ô ngành nghề trống, ô chọn có ba giá trị (Mới nhất mặc định, Nổi bật, Hoạt động gần đây). Khi có ngành nghề, ô này khóa, chỉ hiển thị "Theo từ khóa" và không gửi giá trị thứ tự lên API.
  4. **Đăng trong vòng (ngày):** chỉ hiện khi ô ngành nghề trống và thứ tự là Mới nhất (mặc định 20, từ 1 đến 90). Ẩn trong mọi trường hợp khác.
  5. **Số tin, mức kinh nghiệm, cấp bậc:** số tin phù hợp cần lấy (N), và hai nhóm chip chọn mức kinh nghiệm và cấp bậc. Chip dùng một thành phần dùng chung `experience-filter` (standalone, signals, nhận danh sách giá trị và nhãn), dùng hai lần ở form cào và ở bộ lọc trang chủ. Vieclam24h dùng lại hai nhóm chip này.
- `job.model.ts`: thêm `FacebookFreshnessDays?`, `ExperienceLevels?`, `SeniorityLevels?` vào tiêu chí. Thêm `targetCount`, `matchedCount`, `examinedCount`, `stopReason`, `breakdown` vào `JobSearchResponse`.
- `job.service.ts`: chuyển các trường mới vào thân yêu cầu cào và tìm kiếm.
- Khu vực kết quả: hiển thị dòng tiến độ ("Đã tìm 6/10 tin phù hợp, đã xét 14/24 bài") khi đang xử lý, và lý do dừng cùng phân loại khi kết thúc thiếu. Khi có tin ngoài tiêu chí đã nằm trong kho (tổng số biên nhận `expired`, `outside_search` và `outside_experience`), hiện thêm dòng như "Có 8 tin ngoài tiêu chí đã lưu trong kho, hãy tìm trong kho để xem".
- Hai nhóm chip kinh nghiệm và cấp bậc mặc định không chọn gì (không lọc). Ngay cạnh hai nhóm hiện lời nhắc: "Lọc theo kinh nghiệm có thể bỏ sót những bài có kinh nghiệm thấp hoặc cao hơn."
- Thẻ admin `catalog-settings`: thêm ô "Tuổi tối đa của bài Facebook (ngày)" (1 đến 365, mặc định 90) cạnh ô số ngày hết hạn hiện có, cùng lý do thay đổi và phiên bản hiện có. Nhãn ngay cạnh ô: "Bài Facebook đăng cũ hơn số ngày này sẽ bị bỏ qua trước khi xử lý bằng AI và không được lưu. Đặt quá thấp có thể bỏ sót tin còn hạn. Đặt quá cao sẽ tốn chi phí cho bài cũ." Giao diện `CatalogSettings` và `updateCatalogSettings` trong `admin-users.service.ts` thêm `maxPostAgeDays`.
- Đổi nhãn "bài mỗi lượt" thành "tin phù hợp mỗi lượt" ở các nơi hiển thị hoặc sửa hạn mức: `overview.html` ("Bài mỗi lượt (Pro)"), `membership.html` ("Số bài/lượt"), `usage-overview.html` ("Số bài tối đa mỗi lượt" và dòng nói Vieclam24h chỉ bị giới hạn số bài mỗi lượt), `sidebar.html` ("Tối đa N bài mỗi lượt"), `scrape-limit-controls.html` ("Số bài sẽ đọc từ nhóm", "Số bài yêu cầu cào tối đa" và "bài/lượt"). Với Pro, 20 tin phù hợp ứng với đọc tối đa 60 bài (hệ số 3), nên không còn nhãn nào ngụ ý 20 là số bài đọc.
- `run-history` và trang lịch sử sử dụng: hiển thị "số tin phù hợp trên số yêu cầu" (ví dụ 7/10) và lý do dừng bằng tiếng Việt, dùng `MatchedCount`, `RequestedLimit` và `StopReason` mới. Cột "đọc bao nhiêu bài" dùng `ReadCount`.

## Data Models

### Bảng và cột mới (một migration EF Core: `AddScrapeExactCount`)

| Đối tượng | Cột | Kiểu | Ghi chú |
|---|---|---|---|
| `JobPosts` | `ExperienceLevel` | `varchar(20)` null | Không giá trị mặc định, tin cũ giữ null. |
| `JobPosts` | `SeniorityLevel` | `varchar(20)` null | Không giá trị mặc định, tin cũ giữ null. Độc lập với `ExperienceLevel`. |
| `CatalogSettings` | `MaxPostAgeDays` | `int` not null, mặc định 90 | Ràng buộc 1 đến 365. Dòng cài đặt duy nhất hiện có nhận giá trị 90. |
| `ScrapeRuns` | `StopReason` | `varchar(30)` null | Hint khi đang xử lý, giá trị cuối sau `FinishAsync`. |
| `ScrapeRuns` | `ReadStatsJson` | `text` null | Thống kê đọc của Vieclam24h: `ItemsRead`, `SkippedExpired`, `SkippedExperience`, `PagesRead`. |
| `NonJobVerdicts` | `Platform`, `ExternalId`, `ContentHash` | khóa chính ghép | |
| `NonJobVerdicts` | `CreatedAt`, `ExpiresAt` | `timestamptz` | Hạn 30 ngày. Chỉ mục trên `ExpiresAt`. |

Dọn dẹp: đầu mỗi lần `ProcessAsync` của Facebook xóa các hàng hết hạn của `NonJobVerdicts` bằng `ExecuteDeleteAsync`. Mỗi hàng chỉ vài chục byte nên không cần tác vụ nền riêng.

Tin ngoài tiêu chí (Extra_Job) nằm trong `JobPosts` nên không có bảng mới nào cho chúng. Hệ quả có chủ ý: số tin của nhóm (`GroupsAsync`), danh sách nhóm nghề và kết quả tìm kiếm trong kho đều tính cả các tin này, và mọi tài khoản tìm trong nhóm đó đều thấy chúng. `UserScrapedJobs` chỉ chứa tin khớp tiêu chí của chính lượt.

### Mở rộng input của lượt (trong `CriteriaJson`)

```json
{
  "FacebookGroupUrl": "https://www.facebook.com/groups/...",
  "FacebookSearchKeyword": null,
  "FacebookOnlyPostsNewerThan": "2026-11-17",
  "FreshnessDays": 20,
  "FreshnessCutoff": "2026-11-17T09:30:00Z",
  "MaxAgeCutoff": "2026-09-08T09:30:00Z",
  "ReadCap": 60,
  "ExperienceLevels": ["NoExperience", "UnderOneYear"],
  "SeniorityLevels": ["Intern", "Fresher"],
  "MaxJobs": 20
}
```

`MaxJobs` và `ScrapeRun.RequestedLimit` giữ nguyên nghĩa là N.

### Bộ giá trị biên nhận

`inserted`, `updated`, `unchanged` (khớp), `rejected`, `outside_search`, `outside_window`, `outside_experience`, `expired` (không khớp), `not_needed` (bỏ qua vì đã đủ N), `failed:*` (lỗi, retry được). Bài có biên nhận cuối không bị xét lại khi retry.

### Raw của Vieclam24h

```json
{ "Kind": "vieclam24h-jobs", "Jobs": [ /* JobPostDto */ ], "ItemsRead": 38, "SkippedExpired": 9,
  "SkippedExperience": 11, "PagesRead": 3, "Hint": "target_reached" }
```

Workflow nhận thêm raw dạng mảng cũ (bắt đầu bằng `[`) để xử lý lại các lượt đã lưu.

### Phản hồi trạng thái (thêm vào `JobSearchResponse`)

```csharp
public int TargetCount { get; set; }       // N
public int MatchedCount { get; set; }      // inserted + updated + unchanged
public int ExaminedCount { get; set; }     // mọi biên nhận trừ not_needed
public int ReadCount { get; set; }         // số mục đọc từ nguồn (xem cách tính bên dưới)
public string? StopReason { get; set; }
public ScrapeBreakdown? Breakdown { get; set; }
// ScrapeBreakdown: New, Updated, Unchanged, NotRecruitment, OutsideKeyword, OutsideWindow,
//                  TooOld, OutsideExperience, Expired, Failed, NotNeeded
```

`FetchedCount` (cột sẵn có) là số bài hoặc tin được đưa vào xử lý: Facebook là số bài dùng được sau khi bỏ trùng, Vieclam24h là số tin còn lại sau khi lọc hết hạn, kinh nghiệm và cấp bậc ở bước danh sách. `ReadCount` trong phản hồi là số mục đọc từ nguồn: Facebook bằng `FetchedCount`, Vieclam24h bằng `ReadStatsJson.ItemsRead` (số mục kết quả tìm kiếm đã đọc trước khi lọc). Với Vieclam24h, các nguyên nhân loại lấy từ `ReadStatsJson` (`SkippedExpired`, `SkippedExperience`). Giao diện luôn dùng `ReadCount` khi hiển thị "đã đọc bao nhiêu".

## Error Handling

| Tình huống | Xử lý |
|---|---|
| `FacebookFreshnessDays` ngoài 1 đến 90 (khi cửa sổ ngày được áp dụng) | `ArgumentException` với thông điệp tiếng Việt, API trả lỗi 400 như các kiểm tra khác trong `StartAsync`. |
| `FacebookFreshnessDays` gửi kèm khi Keyword_Mode hoặc thứ tự khác `CHRONOLOGICAL` | Bỏ qua giá trị, không có cutoff, không báo lỗi. |
| `FacebookViewOption` ngoài tập cho phép ở Feed_Mode | `ArgumentException` "Thứ tự sắp xếp bài Facebook không hợp lệ." (thông điệp hiện có). |
| `Group_Reference` sai (không phải URL nhóm hợp lệ hay id số) | `ArgumentException` nêu cả hai dạng URL. Giao diện hiển thị cùng thông điệp ở ô nhập trước khi gọi API. |
| Mức kinh nghiệm hoặc cấp bậc không thuộc tập đóng | `ArgumentException`, từ chối trước khi ghi lượt hay suất nhóm. |
| `MaxPostAgeDays` ngoài 1 đến 365 trong `PUT /api/admin/settings/catalog` | Trả 400 với thông điệp tiếng Việt như kiểm tra `DefaultExpiryDays` hiện có. Ràng buộc cơ sở dữ liệu `CK_CatalogSettings_Limits` là lớp bảo vệ thứ hai. |
| Lượt tạo trước khi nâng cấp không có `MaxAgeCutoff` | Không kiểm tra tuổi tối đa, chạy như cũ. |
| Bedrock lỗi hoặc không đọc được ảnh | Biên nhận `failed:*` như hiện nay, không lưu verdict, không lưu tin, không tính vào N. Lượt chưa đủ N thì `partial` và retry được. |
| Hết Time_Budget trước khi đủ N | Dừng, hint `time_limit_reached`, trạng thái `partial`. Bài chưa xét không có biên nhận nên retry tiếp tục từ đó. |
| Đủ N nhưng còn bài lỗi trong số đã xét | Trạng thái `complete`, `target_reached`. Bài lỗi vẫn có biên nhận `failed:*` để tra cứu, nhưng nút Xử lý lại không hiện vì lượt `complete`. |
| Model trả `ExperienceLevel` hoặc `SeniorityLevel` ngoài tập đóng | `Normalize` trả null cho trường đó, trường còn lại không bị ảnh hưởng, tin vẫn được xét. |
| Lượt tạo trước khi nâng cấp (không có `ReadCap`) | Chạy theo quy tắc cũ: `Target = int.MaxValue`, `Read` theo `MaxJobs`. |
| Apify báo lỗi hoặc `no_items` | Giữ nguyên xử lý hiện có (`FacebookSearchException`, lượt `failed`). |
| Raw Vieclam24h dạng mảng cũ | Workflow nhận cả hai dạng. Thiếu thống kê thì bỏ qua các số liệu loại. |
| Ghi verdict thất bại (lỗi DB) | Không chặn việc xét bài. Bài vẫn có biên nhận `rejected`, chỉ mất lợi ích tiết kiệm Bedrock ở lần sau. |

## Testing Strategy

Dự án kiểm thử hiện có (`tests/FacebookFlow.Checks`, `tests/Auth.Checks`) là chương trình console chạy theo cờ (`--history`, `--pro`, `--catalog`), không dùng xUnit. Thiết kế giữ cách này và thêm cờ `--properties`.

**Kiểm thử dựa trên thuộc tính.** Thư viện: **FsCheck** (gói NuGet `FsCheck`, dùng được từ C#), thêm vào `FacebookFlow.Checks.csproj`. Mỗi thuộc tính chạy tối thiểu 200 lần (`MaxTest = 200`). Mỗi thuộc tính ghi nhãn `Feature: scrape-exact-count, Property N: <tên>`. Các thuộc tính chạy trên lớp thuần và hàm giả (judge, đồng hồ, trang Vieclam24h), không cần cơ sở dữ liệu, Apify hay Bedrock.

**Kiểm thử ví dụ và tích hợp** (tái sử dụng bộ khung hiện có của `CatalogChecks`, `ProChecks`, `HistoryChecks`, Bedrock giả):

- `StartAsync`: nhận và từ chối `FacebookFreshnessDays`, mặc định 20, từ chối mức kinh nghiệm hoặc cấp bậc lạ, `PostsPerRun` áp cho N, không tốn thêm suất nhóm khi `ReadCap` lớn hơn N, khóa idempotency và lượt đang chạy vẫn đúng.
- `FacebookGroupScraper.BuildInput`: Feed_Mode `CHRONOLOGICAL` có `onlyPostsNewerThan`, Feed_Mode `TOP_POSTS` và `RECENT_ACTIVITY` không có, Keyword_Mode không có thứ tự, ngày hay `maxPages` và có `splitItems = true` và `maxItems = ReadCap`. Thứ tự lạ ở Feed_Mode bị từ chối, và thứ tự gửi kèm ở Keyword_Mode bị bỏ qua. Thông điệp lỗi đầu vào nhóm nêu cả hai dạng URL.
- Thủ công (đã thực hiện bởi chủ dự án): chạy `group-search-posts` với `maxItems = 30` trên Apify Console, kết quả đủ 30 bài.
- Tuổi tối đa: bài đăng cũ hơn `MaxPostAgeDays` bị bỏ qua ở cả hai chế độ, Bedrock giả không bị gọi và bài không vào `JobPosts`. `PUT` cài đặt từ chối 0 và 366, chấp nhận 1 và 365. Thẻ admin hiển thị nhãn giải thích cạnh ô.
- Lịch sử và sử dụng: `GET /api/jobs/runs` và `GET /api/jobs/usage` trả `MatchedCount` bằng tổng mới, cập nhật, không đổi, và `StopReason`. `GET /api/jobs/search/{id}` trả `ReadCount` đúng theo từng nguồn.
- Angular: nhãn "tin phù hợp mỗi lượt" xuất hiện ở các màn hình đã liệt kê. Bộ lọc kinh nghiệm và cấp bậc mặc định không chọn gì và có lời nhắc kèm theo.
- Angular (Jasmine): ô nhập nhóm chấp nhận URL id, URL tên và id trần. Khi ô ngành nghề trống thì thấy ô sắp xếp và (khi Mới nhất) ô số ngày. Khi nhập ngành nghề thì ô sắp xếp khóa ở "Theo từ khóa" và ô số ngày ẩn.
- `FacebookScrapeWorkflow` với DB thật và Bedrock giả: đủ N sớm thì bài còn lại là `not_needed` và Bedrock không bị gọi; không đủ thì báo đúng nguyên nhân; tin ngoài tiêu chí không được lưu và không liên kết user; retry đọc lại raw, không gọi Apify.
- `ViecLam24hScraper` với trang giả: tin hết hạn, sai kinh nghiệm hoặc sai cấp bậc không tạo request chi tiết.
- Phát lại (`--replay`) một mẫu bài thật qua prompt mới để kiểm tra hai trường `ExperienceLevel` và `SeniorityLevel` không bị suy diễn từ chức danh hoặc từ nhau: bài chỉ ghi "Senior" không được ra số năm, bài chỉ ghi "2 năm kinh nghiệm" không được ra cấp bậc. Đây là kiểm tra thủ công vì kết quả phụ thuộc model.
- Angular (Jasmine, sẵn có): form gửi `FacebookFreshnessDays`, `ExperienceLevels` và `SeniorityLevels`, mặc định 20, thành phần tiến độ hiển thị đúng dòng và lý do dừng. Không dùng kiểm thử thuộc tính cho giao diện.
- `FacebookScrapeWorkflow` với DB thật và Bedrock giả (Extra_Job): lượt 1 lọc "Senior" làm các bài sai cấp bậc được lưu vào `JobPosts` nhưng không có liên kết `UserScrapedJobs` và không tính vào N. Lượt 2 trên cùng nhóm lọc "Fresher" gặp lại các bài đó, Bedrock giả không bị gọi, tin khớp được liên kết với user và tính vào N. Tìm kiếm kho theo bộ lọc "Fresher" sau lượt 1 trả các bài đó, còn "Tin tôi đã cào" của lượt 1 không chứa chúng.
- Kiểm tra khói sau migration: cột `ExperienceLevel` và `SeniorityLevel` null với tin cũ, bảng `NonJobVerdicts` tồn tại.

**Không kiểm thử tự động:** cập nhật tài liệu (Requirement 10) được kiểm bằng danh sách rà soát trong task cuối.

**Chạy kiểm thử khi backend đang chạy:** build bằng `-c Release` như bạn yêu cầu, không dừng tiến trình backend.

## Correctness Properties

*Một thuộc tính là một đặc điểm phải đúng với mọi lần thực thi hợp lệ của hệ thống. Nó nối đặc tả đọc được bởi người với bảo đảm kiểm chứng được bằng máy.*

### Property 1: Số tin phù hợp không vượt N và đạt N nếu nguồn đủ

*For any* danh sách bài với kết quả đánh giá tùy ý và *for any* N ≥ 1, sau khi chạy `SelectionLoop` với ngân sách thời gian không giới hạn, số biên nhận khớp (`inserted`, `updated`, `unchanged`) không vượt N. Nếu danh sách có ít nhất N bài mà `judge` cho kết quả khớp thì số biên nhận khớp bằng đúng N.

**Validates: Requirements 1.1, 1.2, 1.5**

### Property 2: Không xét thêm sau khi đủ N và đánh dấu bài còn lại

*For any* danh sách bài và *for any* N, sau thời điểm số biên nhận khớp bằng N, `judge` không được gọi cho bài nào nữa, và mọi bài chưa có biên nhận cuối đều nhận `not_needed`. Không bài nào nhận `not_needed` trước thời điểm đó, và `not_needed` không bao giờ được tính là lỗi.

**Validates: Requirements 1.5, 3.4, 3.6**

### Property 3: Thứ tự xét giữ nguyên và mỗi bài tối đa một lần

*For any* danh sách bài (kể cả có mã trùng nhau), dãy bài được đưa cho `judge` là một dãy con của danh sách đầu vào theo đúng thứ tự, và không bài nào được đưa cho `judge` quá một lần.

**Validates: Requirements 3.3**

### Property 4: Tiếp tục từ biên nhận cho kết quả như chạy một mạch

*For any* danh sách bài, N và điểm dừng giả định k, nếu chạy vòng chọn với `judge` bị ngắt sau k bài rồi chạy lại với biên nhận đã có, thì tập biên nhận cuối bằng tập biên nhận của một lần chạy không gián đoạn. Lần chạy lại không bao giờ gọi `judge` cho bài đã có biên nhận cuối, và các bài khớp từ lần trước được tính vào N.

**Validates: Requirements 9.2**

### Property 5: Chính sách khớp

*For any* tin với thời điểm đăng, hạn, mức kinh nghiệm, cấp bậc, kết quả khớp từ khóa, bộ lọc kinh nghiệm, bộ lọc cấp bậc, cutoff cửa sổ ngày, cutoff tuổi tối đa và thời điểm hiện tại, `MatchPolicy.Evaluate` trả `Matching` khi và chỉ khi tin đăng không trước cutoff cửa sổ ngày (nếu có), không trước cutoff tuổi tối đa (nếu có), chưa hết hạn, khớp từ khóa, thỏa bộ lọc kinh nghiệm và thỏa bộ lọc cấp bậc (mức rỗng luôn thỏa). Khi không khớp, kết quả là đúng một nguyên nhân theo thứ tự ưu tiên `OutsideWindow`, `TooOld`, `Expired`, `OutsideSearch`, `OutsideExperience` (gồm cả sai kinh nghiệm lẫn sai cấp bậc). Một bài đăng trước một trong hai cutoff không bao giờ trả `Matching`, bất kể các điều kiện khác.

**Validates: Requirements 1.3, 1.4, 2.5, 3.9, 6.9, 6.10, 12.6**

### Property 6: Quyết định cửa sổ ngày và tuổi tối đa

*For any* số nguyên làm số ngày tuổi tối đa, `FreshnessPolicy.IsValidMaxPostAge` trả đúng khi và chỉ khi giá trị nằm trong 1 đến 365, và `FreshnessPolicy.MaxAgeCutoffFor(nowUtc, days)` trả đúng `nowUtc − days` trong mọi chế độ. *For any* số nguyên (hoặc giá trị vắng mặt) làm số ngày, `FreshnessPolicy.IsValidDays` trả đúng khi giá trị vắng mặt hoặc nằm trong 1 đến 90, và sai với mọi giá trị khác. *For any* tổ hợp (chế độ, thứ tự, số ngày hợp lệ, thời điểm hiện tại), `FreshnessPolicy.CutoffFor` trả đúng `nowUtc − (số ngày hoặc 20)` khi và chỉ khi chế độ là bảng tin và thứ tự là `CHRONOLOGICAL`, và trả null trong mọi tổ hợp còn lại (chế độ từ khóa, hoặc bảng tin có thứ tự khác).

**Validates: Requirements 2.2, 2.3, 2.7, 12.4, 12.7**

### Property 7: Công thức Read_Cap

*For any* N ≥ 1 và hệ số từ 1 đến 5, `ReadCap.For(N, hệ số)` bằng `min(N × hệ số, 500)`, không nhỏ hơn `min(N, 500)` và không vượt 500.

**Validates: Requirements 3.1**

### Property 8: Input của lượt qua lại tuần tự hóa không đổi

*For any* `FacebookScrapeInput` hợp lệ (gồm cutoff, `ReadCap`, số ngày, danh sách mức kinh nghiệm, danh sách cấp bậc, cutoff tuổi tối đa), tuần tự hóa thành `CriteriaJson` rồi đọc lại cho giá trị bằng giá trị gốc.

**Validates: Requirements 2.6, 12.5**

### Property 9: Quy tắc lưu Non_Job_Verdict

*For any* kết quả của một lần trích xuất bài, `VerdictPolicy.ShouldStore` trả đúng khi và chỉ khi lần trích xuất thành công và không có tin nào. Lần trích xuất lỗi (Bedrock, đọc ảnh) và lần trích xuất có tin (kể cả tin ngoài tiêu chí) không bao giờ lưu verdict.

**Validates: Requirements 4.1, 4.3, 4.4**

### Property 10: Tra cứu Non_Job_Verdict

*For any* verdict, hash và thời điểm hiện tại, `VerdictPolicy.ShouldSkipBedrock` trả đúng khi và chỉ khi verdict tồn tại, có cùng hash và `ExpiresAt` chưa qua.

**Validates: Requirements 4.2**

### Property 11: Hash nội dung phụ thuộc phiên bản trích xuất

*For any* bài và hai phiên bản trích xuất khác nhau, `FacebookContentHash.Compute` cho hai hash khác nhau. Với cùng phiên bản và cùng nội dung, hash bằng nhau. Vì verdict và tin đã lưu khóa theo hash này, mục lưu dưới phiên bản cũ không bao giờ khớp hash của phiên bản mới.

**Validates: Requirements 4.5**

### Property 12: Mức kinh nghiệm và cấp bậc luôn thuộc tập đóng

*For any* chuỗi do model trả và *for any* số nguyên là mã nguồn Vieclam24h, `ExperienceLevels.Normalize`, `ExperienceLevels.FromVieclam24hCode`, `SeniorityLevels.Normalize` và `SeniorityLevels.FromVieclam24hWorkMethod` trả null hoặc một giá trị thuộc tập đóng tương ứng (`ExperienceLevels.All` hoặc `SeniorityLevels.All`). Mã kinh nghiệm không thuộc 1 đến 7 trả null. Hình thức làm việc khác 3 trả null cấp bậc. Hai trường được chuẩn hóa độc lập: chuẩn hóa giá trị của trường này không bao giờ thay đổi kết quả của trường kia.

**Validates: Requirements 6.2, 6.3, 6.4, 6.5, 6.6, 6.7**

### Property 13: Bộ lọc kinh nghiệm và cấp bậc tương đương mô hình tham chiếu

*For any* danh sách tin có mức kinh nghiệm và cấp bậc (kể cả rỗng) và *for any* hai bộ lọc, biểu thức `ExperienceLevels.Predicate` và `SeniorityLevels.Predicate` biên dịch ra, kết hợp bằng "và", chọn đúng các tin mà `ExperienceLevels.Matches` và `SeniorityLevels.Matches` cùng chọn: tin có mức rỗng luôn thỏa bộ lọc tương ứng, tin có mức chỉ thỏa khi mức nằm trong bộ lọc, và bộ lọc rỗng chọn mọi tin.

**Validates: Requirements 6.9, 6.10, 6.11**

### Property 14: Bảng quyết định trạng thái cuối lượt

*For any* bộ giá trị (đích N, số tin khớp, số lỗi, số bài đã xử lý, hint, lỗi ngoài), `ScrapeFinish.Decide` trả: `complete` kèm `target_reached` khi số tin khớp ≥ N và không có lỗi ngoài, bất kể số bài lỗi đã xét; `partial` kèm `time_limit_reached` khi hint là hết thời gian và chưa đủ N; `partial` khi còn bài lỗi, chưa đủ N và đã xử lý được ít nhất một bài; `complete` kèm `source_exhausted` hoặc `read_cap_reached` khi không còn lỗi, chưa đủ N và nguồn hết. Mọi đầu vào cho đúng một cặp (trạng thái, lý do).

**Validates: Requirements 1.6, 1.7, 3.7, 3.10, 8.5**

### Property 15: Tóm tắt biên nhận phân hoạch nhất quán

*For any* tập biên nhận và N, `ScrapeOutcomeSummary.From` cho `MatchedCount = New + Updated + Unchanged`, và các phần `New`, `Updated`, `Unchanged`, `NotRecruitment`, `OutsideKeyword`, `OutsideWindow`, `TooOld`, `OutsideExperience`, `Expired`, `Failed`, `NotNeeded` cộng lại bằng tổng số biên nhận. `ExaminedCount` bằng tổng số biên nhận trừ `NotNeeded`.

**Validates: Requirements 8.1, 8.3, 8.4, 13.3**

### Property 16: Chọn tin Vieclam24h theo thứ tự đến đủ N

*For any* dãy trang giả chứa các mục với hạn và mức kinh nghiệm tùy ý (kể cả mục đã lưu từ trước) và *for any* N và bộ lọc kinh nghiệm và cấp bậc, hàm chọn của Vieclam24h trả đúng `min(N, số mục khớp)` mục đầu tiên khớp theo thứ tự đọc, không đọc quá 5 trang, và mục hết hạn hoặc sai bộ lọc không bao giờ khiến yêu cầu tải trang chi tiết.

**Validates: Requirements 3.8, 3.9**

### Property 17: Chuẩn hóa tham chiếu nhóm

*For any* id số hợp lệ, *for any* tên nhóm gồm ký tự `[A-Za-z0-9._-]` và *for any* URL nhóm Facebook thuộc các dạng được chấp nhận (có hoặc không dấu `/` cuối, host `facebook.com`, `www.facebook.com`, `m.facebook.com`), `GroupReference.Normalize` trả `https://www.facebook.com/groups/<token>/` với `<token>` là id hoặc tên đó, và `Normalize(Normalize(x))` bằng `Normalize(x)`. *For any* đầu vào không phải URL nhóm hợp lệ và không phải chuỗi chỉ gồm chữ số (kể cả URL bài viết, URL có `http`, có cổng, có thông tin đăng nhập, hoặc host khác), kết quả là null.

**Validates: Requirements 11.1, 11.2, 11.3**

### Property 18: Quyết định lưu, liên kết và đếm tin đã trích xuất

*For any* lần trích xuất bài (thành công có tin, thành công không có tin, lỗi), *for any* kết quả khớp của tin và *for any* trạng thái "đã có trong kho trước đó", `MatchPolicy.Decide` cho: lưu vào kho khi và chỉ khi lần trích xuất thành công và có tin (kể cả khi kết quả khớp là `OutsideSearch`, `OutsideExperience` hoặc `Expired`), còn bài có kết quả `OutsideWindow` hoặc `TooOld` chưa từng được trích xuất nên không bao giờ được lưu; liên kết với tài khoản và tính vào N khi và chỉ khi kết quả khớp là `Matching`; biên nhận là `inserted` hoặc `updated` (theo trạng thái đã có trong kho) khi `Matching`, ngược lại là đúng một biên nhận ngoài tiêu chí. Biên nhận thỏa `ScrapeOutcomes.IsMatching` khi và chỉ khi tin được liên kết với tài khoản.

**Validates: Requirements 5.1, 5.2, 5.3, 5.5, 5.7, 12.6**
