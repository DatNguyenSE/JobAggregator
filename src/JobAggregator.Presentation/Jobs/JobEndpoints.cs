using JobAggregator.Application.DTOs;
using JobAggregator.Application.Catalog;
using JobAggregator.Application.Scraping;
using JobAggregator.Presentation.Auth;
using JobAggregator.Presentation.Http;
using JobAggregator.Presentation.Swagger;

namespace JobAggregator.Presentation.Jobs;

/// <summary>
/// Stored-job search, scrape runs and their history. Every route needs a signed-in account; who may scrape
/// (an active Pro plan, or an administrator) and every other business rule is decided in the services:
/// <see cref="ScrapeRunService"/> (start, retry, status), <see cref="JobSearchService"/> (stored jobs),
/// <see cref="ScrapeHistoryService"/> (the caller's own runs) and <see cref="FacebookGroupService"/> (groups).
/// The errors those services raise on purpose become responses in <see cref="ScrapeErrorFilter"/>.
/// </summary>
internal static class JobEndpoints
{
    private const int DefaultReportDays = 30;
    private const int DefaultOccupationCount = 12;

    internal sealed record JobStatusInput(string? Status);

    public static void MapJobEndpoints(this WebApplication app)
    {
        var jobs = app.MapGroup("/api/jobs").RequireAuthorization().AddEndpointFilter<ScrapeErrorFilter>();
        MapVieclam24h(jobs.MapGroup("").WithTags(ApiTags.Vieclam24h));
        MapFacebook(jobs.MapGroup("").WithTags(ApiTags.Facebook));
        MapTracking(jobs.MapGroup("").WithTags(ApiTags.Tracking));
    }

    private static void MapVieclam24h(RouteGroupBuilder group)
    {
        group.MapPost("/scrape/vieclam24h", (Vieclam24hScrapeDto dto, HttpContext context, IScrapeRunService runs) =>
                StartAsync(dto.ToSearchCriteria(), context, runs))
            .WithSummary("Kích hoạt phiên cào việc làm từ Vieclam24h")
            .WithDescription("Khởi chạy tác vụ thu thập dữ liệu việc làm từ Vieclam24h theo từ khóa và địa điểm (chỉ nhận các trường của Vieclam24h).");

        group.MapPost("/search/vieclam24h", (Vieclam24hSearchDto dto, HttpContext context, IJobSearchService search) =>
                SearchAsync(dto.ToSearchCriteria(), context, search))
            .WithSummary("Tìm kiếm tin việc làm Vieclam24h đã lưu")
            .WithDescription("Tra cứu dữ liệu việc làm đã thu thập từ trước từ nguồn Vieclam24h theo từ khóa và khu vực.");
    }

    private static void MapFacebook(RouteGroupBuilder group)
    {
        group.MapPost("/scrape/facebook", (FacebookScrapeDto dto, HttpContext context, IScrapeRunService runs) =>
                StartAsync(dto.ToSearchCriteria(), context, runs))
            .WithSummary("Kích hoạt phiên cào việc làm từ Nhóm Facebook")
            .WithDescription("Khởi chạy tác vụ thu thập bài viết tuyển dụng từ nhóm Facebook chỉ định (chỉ nhận các trường của Facebook).");

        group.MapPost("/search/facebook", (FacebookSearchDto dto, HttpContext context, IJobSearchService search) =>
                SearchAsync(dto.ToSearchCriteria(), context, search))
            .WithSummary("Tìm kiếm bài đăng tuyển dụng Facebook đã lưu")
            .WithDescription("Tra cứu các bài đăng tuyển dụng đã cào từ nhóm Facebook trong cơ sở dữ liệu.");

        group.MapGet("/facebook-groups", async (int? page, string? province, IFacebookGroupService groups, CancellationToken ct) =>
                Results.Ok(await groups.ListAsync(page ?? 1, province, ct)))
            .WithSummary("Danh sách nhóm Facebook khả dụng")
            .WithDescription("Lấy danh sách các nhóm Facebook được cấu hình trong hệ thống để quét tin tuyển dụng.");
    }

    private static void MapTracking(RouteGroupBuilder group)
    {
        // The source is chosen in the body ("sources"). The home page uses these two routes to read every source at once.
        group.MapPost("/scrape", (SearchCriteriaDto criteria, HttpContext context, IScrapeRunService runs) =>
                StartAsync(criteria, context, runs))
            .WithSummary("Kích hoạt phiên cào, chọn nguồn bằng trường sources")
            .WithDescription("Dùng chung một DTO cho mọi nguồn. Mỗi lượt cào chỉ nhận đúng một nguồn.");

        group.MapPost("/search", (SearchCriteriaDto criteria, HttpContext context, IJobSearchService search) =>
                SearchAsync(criteria, context, search))
            .WithSummary("Tìm kiếm tin đã lưu trên một hoặc mọi nguồn")
            .WithDescription("Không nêu nguồn, hoặc nêu cả hai, là tìm trên mọi nguồn. Chỉ đọc kho tin, không tạo lượt cào.");

        group.MapGet("/search/{requestId:guid}", async (Guid requestId, HttpContext context, IScrapeRunService runs) =>
            {
                var result = await runs.StatusAsync(requestId, context.User.Sub(), context.User.IsAdmin());
                return result == null ? Results.NotFound() : Results.Ok(result);
            })
            .WithSummary("Kiểm tra trạng thái phiên quét tin")
            .WithDescription("Lấy thông tin tiến độ xử lý và kết quả của một phiên quét tin theo Request ID.");

        group.MapPost("/scrape/{id:guid}/retry", async (Guid id, HttpContext context, IScrapeRunService runs) =>
                Results.Ok(await runs.RetryAsync(id, context.User.Sub(), context.User.IsAdmin())))
            .WithSummary("Xử lý lại phiên quét tin bị lỗi")
            .WithDescription("Đọc lại dữ liệu gốc đã lưu của một lượt lỗi hoặc hoàn tất một phần; không cào lại từ nguồn.");

        group.MapGet("/runs", async (int? page, HttpContext context, IScrapeHistoryService history) =>
                Results.Ok(await history.RunsAsync(context.User.Sub(), page ?? 1, context.RequestAborted)))
            .WithSummary("Lịch sử các phiên quét tin tuyển dụng")
            .WithDescription("Lấy danh sách các đợt cào việc làm đã thực hiện của người dùng hiện tại theo phân trang.");

        group.MapGet("/runs/stats", async (int? days, HttpContext context, IScrapeHistoryService history) =>
                Results.Ok(await history.RunStatsAsync(context.User.Sub(), days ?? DefaultReportDays, context.RequestAborted)))
            .WithSummary("Thống kê các lượt cào của tài khoản hiện tại")
            .WithDescription("Tổng số lượt, tin mới, tin phù hợp, số liệu theo ngày (giờ Việt Nam) và theo nguồn, nhóm, từ khóa, lý do dừng trong N ngày gần nhất (1 đến 90).");

        group.MapGet("/usage", async (int? days, HttpContext context, IScrapeHistoryService history) =>
                Results.Ok(await history.UsageAsync(context.User.Sub(), days ?? DefaultReportDays, context.RequestAborted)))
            .WithSummary("Lịch sử sử dụng hạn mức cào theo ngày")
            .WithDescription("Các lượt cào của tài khoản hiện tại trong N ngày gần nhất (giờ Việt Nam), kèm lượt nào đã dùng một suất nhóm Facebook.");

        group.MapGet("/my-scraped-jobs", async (int? page, string? platform, string? keyword,
                HttpContext context, IScrapeHistoryService history) =>
                Results.Ok(await history.MyScrapedJobsAsync(context.User.Sub(), page ?? 1, platform, keyword, context.RequestAborted)))
            .WithSummary("Tin đã cào của tài khoản hiện tại");

        // The same for every account, so it is answered from CatalogCache instead of counting the jobs each time.
        group.MapGet("/occupations", async (string source, int? take, bool? includeExpired,
                ICatalogCache cache, CancellationToken ct) =>
                Results.Ok(await cache.TopOccupationsAsync(source, take ?? DefaultOccupationCount, includeExpired ?? false, ct)))
            .WithSummary("Nhãn nghề phổ biến nhất của một nguồn")
            .WithDescription("Danh sách nhãn nghề kèm số tin đã lưu, dùng làm bộ lọc ở trang chủ. Mặc định bỏ qua tin đã hết hạn.");

        group.MapGet("/{id:guid}", async (Guid id, HttpContext context, IJobSearchService search, CancellationToken ct) =>
            {
                var job = await search.GetJobAsync(id, ct, context.User.Sub());
                return job is null ? Results.NotFound() : Results.Ok(job);
            })
            .WithSummary("Chi tiết một tin việc làm đã lưu")
            .WithDescription("Trả đầy đủ các trường của một tin theo mã, dùng cho trang chi tiết, kèm trạng thái ứng tuyển của chính người gọi (userStatus).");

        group.MapPut("/{id:guid}/status", async (Guid id, JobStatusInput input, HttpContext context,
                IJobUserStatusService statuses, CancellationToken ct) =>
            {
                var result = await statuses.SetAsync(context.User.Sub(), id, input.Status, ct);
                return result switch
                {
                    JobStatusChange.Saved => Results.Ok(new { jobId = id, status = input.Status!.Trim().ToLowerInvariant() }),
                    JobStatusChange.Cleared => Results.Ok(new { jobId = id, status = (string?)null }),
                    JobStatusChange.InvalidStatus => Results.ValidationProblem(new Dictionary<string, string[]>
                        { ["status"] = ["Trạng thái phải là applied, rejected hoặc null."] }),
                    JobStatusChange.JobNotFound => Results.NotFound(),
                    _ => Results.Forbid()
                };
            })
            .WithSummary("Đánh dấu đã ứng tuyển hoặc đã từ chối")
            .WithDescription("Đặt trạng thái của chính người gọi cho một tin: applied, rejected, hoặc null để bỏ đánh dấu.");
    }

    private static async Task<IResult> StartAsync(SearchCriteriaDto criteria, HttpContext context, IScrapeRunService runs)
    {
        // A client that sends no key still gets its run; only a repeated request is then not recognized.
        var key = context.Request.Headers[BrowserCors.IdempotencyKeyHeader].ToString();
        if (string.IsNullOrWhiteSpace(key)) key = Guid.NewGuid().ToString();
        return Results.Ok(await runs.StartAsync(criteria, key, context.User.Sub(), context.User.IsAdmin()));
    }

    private static async Task<IResult> SearchAsync(SearchCriteriaDto criteria, HttpContext context, IJobSearchService search) =>
        Results.Ok(await search.SearchAsync(criteria, context.User.Sub()));
}
