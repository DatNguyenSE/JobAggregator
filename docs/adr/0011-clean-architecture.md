# 0011. Clean Architecture: Domain, Application, Infrastructure, Presentation

Trạng thái: đã chấp nhận (2026-12-30). Sửa lại phần persistence: repository theo aggregate thay cho `IAppDbContext` (xem "Lịch sử").

## Bối cảnh
Backend có ba project xếp lớp: `Presentation → BusinessLogic → DataAccess`. Lớp nghiệp vụ phụ thuộc thẳng vào hạ tầng:

- Service nhận `AppDbContext` (EF Core với Npgsql), mở transaction và chạy SQL của PostgreSQL ngay trong use case.
- Service gọi thẳng AWS SDK: `IAmazonSQS`, `IAmazonS3`, `IAmazonBedrockRuntime`, KMS, EventBridge Scheduler.
- Lớp nghiệp vụ chứa luôn các client HTTP ra ngoài (Apify, trang Vieclam24h, Google OAuth, Gmail, tải ảnh Facebook) và thư viện xử lý ảnh.
- API gọi thẳng class service, không qua interface.

Hệ quả: muốn kiểm tra một quy tắc nghiệp vụ phải dựng PostgreSQL và giả lập cả client AWS; đổi một dịch vụ ngoài phải sửa trong use case; người đọc không tách được "hệ thống làm gì" khỏi "chạy trên gì".

## Phương án
| Phương án | Nhận xét |
|---|---|
| Giữ 3 lớp | Không tốn công. Nghiệp vụ vẫn dính AWS và PostgreSQL |
| Chỉ tách AWS và HTTP ra project hạ tầng, giữ `AppDbContext` trong service | Ít sửa. Nghiệp vụ vẫn biết database cụ thể và chạy SQL thô |
| Clean Architecture, use case truy vấn LINQ qua `IAppDbContext` (lộ `DbSet<T>`) + Unit of Work | Ít code. Application vẫn phải tham chiếu EF Core; truy vấn nằm rải trong use case |
| Clean Architecture, repository theo aggregate + Unit of Work, interface cho mỗi use case | Application không biết EF Core. Nhiều code hơn: mỗi truy vấn thành một phương thức repository có tên |
| CQRS (handler cho mỗi lệnh, MediatR) | Tách đọc và ghi rõ nhất. Quá nặng cho số use case hiện có |

## Quyết định
Chọn phương án thứ tư.

```
src/
  JobAggregator.Domain          Entity và hằng số nghiệp vụ. Không tham chiếu gì.
  JobAggregator.Application     Use case theo tính năng, DTO, quy tắc, và các port (Abstractions/). Chỉ tham chiếu Domain.
  JobAggregator.Infrastructure  EF Core + PostgreSQL, AWS, các nguồn cào, Google. Cài đặt các port.
  JobAggregator.Presentation    API, Lambda handler, Fargate worker. Ghép mọi thứ lại (composition root).
```

Chiều phụ thuộc: `Presentation → Infrastructure → Application → Domain`. Application không tham chiếu Infrastructure, nên không thể gọi ngược ra hạ tầng.

**Application theo tính năng.** Mỗi thư mục là một namespace:

| Thư mục | Nội dung |
|---|---|
| `Accounts/` | Đăng nhập, liên kết Google, quyền truy cập, hồ sơ tìm việc |
| `Admin/` | Danh sách tài khoản, đổi trạng thái và gói, hạn mức Pro, cài đặt kho tin, trang tổng quan |
| `ApplyByEmail/` | CV, mẫu thư, quyền Gmail, gửi thư ứng tuyển |
| `Catalog/` | Tìm kiếm kho tin, đánh dấu tin, cache nhãn nghề; `Search/` (specification, bộ lọc), `Matching/` (kinh nghiệm, ca, lương, kỹ năng) |
| `Scraping/` | Bắt đầu, xử lý lại, theo dõi lượt cào, lịch sử, nhóm Facebook; `Fetching/` (bước lấy dữ liệu), `Processing/` (bước xử lý, workflow từng nguồn) |
| `Common/` | Phân trang, giờ Việt Nam, lỗi dùng chung |
| `Abstractions/` | Các port: `Persistence/` (repository, unit of work), `Messaging/`, `Storage/`, `Ai/`, `Google/`, `Scraping/`, `Security/`, `Scheduling/` |

**Use case qua interface.** Mỗi service mà API hoặc worker gọi có một interface cùng file (`IScrapeRunService`, `IJobSearchService`, `IAdminUserService`...) và chỉ được đăng ký bằng interface đó. Class nội bộ của một use case (`ScrapeCatalogWriter`, workflow từng nguồn, `IdentityStatusSync`, các quy tắc thuần) không cần interface.

**Persistence.**
- Một repository cho mỗi aggregate, interface ở `Application/Abstractions/Persistence`, cài đặt ở `Infrastructure/Persistence/Repositories`:

  | Repository | Bảng |
  |---|---|
  | `IAccountRepository` | AppUsers, AccountIdentities, UserSubscriptions, UserProfiles, IdentitySyncStates, AccountLinkRequests |
  | `IPlanPolicyRepository`, `ICatalogSettingsRepository`, `IAdminAuditRepository` | PlanPolicies, CatalogSettings, AdminAudits |
  | `IScrapeRunRepository`, `IScrapeQuotaRepository`, `IFacebookGroupRepository` | ScrapeRuns, FacebookGroupDailyUsages, FacebookGroups |
  | `IJobPostRepository`, `INonJobVerdictRepository`, `IUserJobRepository` | JobPosts, JobLocations, SearchKeywords, NonJobVerdicts, UserJobStatuses, UserScrapedJobs |
  | `ICvRepository`, `IApplyTemplateRepository`, `IGmailConnectionRepository`, `IApplicationEmailRepository` | UserCvs, UserApplyTemplates, UserGmailConnections, GmailOAuthStates, ApplicationEmails |

- Repository không tự lưu. Phương thức `...ForUpdateAsync` trả entity được theo dõi; use case sửa rồi gọi `IUnitOfWork.SaveChangesAsync` một lần. Các phương thức ghi "ngay" (upsert, `ExecuteUpdate`) ghi rõ trong tài liệu của chúng.
- `IUnitOfWork` (cài đặt `EfUnitOfWork`) lưu, mở transaction và giữ các khóa: khóa trong transaction (`LockScrapeOwnershipAsync`, `LockAccountAsync`) và khóa theo lượt cào (`AcquireRunLockAsync`). Lỗi của EF thành `ConcurrencyConflictException` và `PersistenceException`, nên use case không bắt lỗi của EF.
- Mỗi scope DI có một `AppDbContext`; unit of work và mọi repository của scope dùng chung nó.
- Tìm kiếm kho tin là một `JobSearchSpecification`: danh sách điều kiện (biểu thức LINQ trên entity) và bộ lọc đánh dấu của người dùng. Quy tắc dựng điều kiện ở Application (`JobSearchQuery`, `Catalog/Matching`); repository chỉ chạy nó. Lọc ca và lương đọc văn bản tự do nên chạy trong bộ nhớ trên tối đa 2000 tin mới nhất.
- SQL riêng của PostgreSQL (upsert `INSERT ... ON CONFLICT`, `unnest`, `AT TIME ZONE`, advisory lock) chỉ nằm trong repository.

**Dịch vụ ngoài.** Mỗi dịch vụ là một interface ở `Application/Abstractions`, cài đặt ở Infrastructure:

| Port | Cài đặt |
|---|---|
| `IMessageQueue` | `SqsMessageQueue` (kèm trace W3C trong message attribute) |
| `IRawDataStorage`, `ICvStorage` | `S3StorageService`, `S3CvStorage` |
| `ILanguageModel` | `BedrockLanguageModel` (Nova Lite); lỗi Bedrock thành `LanguageModelRequestException` giữ nguyên mã lỗi |
| `ITokenProtector` | `KmsTokenProtector` |
| `IStaleRunSweepSchedule` | `StaleRunSweepSchedule` (EventBridge Scheduler) |
| `IPlatformFetcher`, `IImageLoader`, `IGroupNameResolver` | `FacebookFetcher` (Apify), `Vieclam24hFetcher`, `FacebookImageLoader` (ImageSharp), `FacebookGroupNameResolver` |
| `IGoogleOAuthClient`, `IApplyMailSender` | `GoogleOAuthClient`, `GmailApplySender` |
| `IIdentityDirectory`, `ILoginProofValidator` | Ở Presentation (Cognito), vì chỉ API dùng |

Quy tắc thuần vẫn ở Application dù gắn với một nguồn: chuẩn hóa URL nhóm và đầu vào của lượt cào Facebook (`FacebookGroupInput`), đọc tên nhóm từ thẻ title (`GroupNameResolver`), danh mục tỉnh và quận (`LocationCatalog`).

DI: `AddApplication()` đăng ký use case, `AddInfrastructure(configuration)` đăng ký port. Function lấy dữ liệu (ngoài VPC, không database) chỉ dùng `AddApplicationFetchServices()` và `AddFetchInfrastructure()`.

## Hệ quả
- `JobAggregator.Application.csproj` chỉ còn Domain và `Microsoft.Extensions.Caching.Hybrid`. Không còn EF Core, AWS SDK, Npgsql, HtmlAgilityPack, ImageSharp.
- `tests/JobAggregator.UnitTests/Architecture/LayerDependencyTests.cs` chặn việc phá quy tắc: Domain không tham chiếu gì; Application chỉ tham chiếu Domain và không có thư viện hạ tầng; Infrastructure không tham chiếu API; mỗi use case chỉ được đăng ký bằng interface; API không nhận class use case làm tham số.
- Use case kiểm tra được bằng bản giả của repository và port. Các kiểm thử tích hợp hiện có vẫn chạy trên PostgreSQL thật vì chúng kiểm cả SQL.
- Đổi SQS, Bedrock, S3 hay cả database chỉ sửa Infrastructure.
- Thêm một truy vấn nghĩa là thêm một phương thức repository có tên; không viết LINQ trên bảng trong use case.
- Domain là entity thuần, chưa có hành vi (anemic model). Quy tắc nằm trong service của Application. Chuyển quy tắc vào entity là bước sau, không cần cho cấu trúc này.
- Không đổi hành vi, schema hay API. Không cần migration mới.

## Lịch sử
Bản đầu của quyết định này chọn phương án thứ ba (`IAppDbContext`). Application khi đó vẫn tham chiếu `Microsoft.EntityFrameworkCore` để có `ToListAsync`, `Include`, `ExecuteUpdateAsync`, và API gọi thẳng class service. Đã đổi sang phương án thứ tư để Application không còn biết EF Core và mọi lời gọi từ API đi qua interface.
