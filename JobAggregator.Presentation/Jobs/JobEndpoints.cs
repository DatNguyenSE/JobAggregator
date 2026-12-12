using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Services;

namespace JobAggregator.Presentation.Jobs;

internal static class JobEndpoints
{
    public static void MapJobEndpoints(this WebApplication app)
    {
        var vl24 = app.MapGroup("/api/jobs")
            .WithTags("Jobs - Vieclam24h");

        vl24.MapPost("/scrape/vieclam24h", (Vieclam24hScrapeDto dto, HttpContext context, JobCatalogService catalog) =>
            StartAsync(dto.ToSearchCriteria(), context, catalog))
        .RequireAuthorization()
        .WithSummary("Kích hoạt phiên cào việc làm từ Vieclam24h")
        .WithDescription("Khởi chạy tác vụ thu thập dữ liệu việc làm từ Vieclam24h theo từ khóa và địa điểm (chỉ nhận các trường của Vieclam24h).");

        vl24.MapPost("/search/vieclam24h", (Vieclam24hSearchDto dto, HttpContext context, JobCatalogService catalog) =>
            ReadAsync(dto.ToSearchCriteria(), context, catalog))
        .RequireAuthorization()
        .WithSummary("Tìm kiếm tin việc làm Vieclam24h đã lưu")
        .WithDescription("Tra cứu dữ liệu việc làm đã thu thập từ trước từ nguồn Vieclam24h theo từ khóa và khu vực.");

        var fb = app.MapGroup("/api/jobs")
            .WithTags("Jobs - Facebook");

        fb.MapPost("/scrape/facebook", (FacebookScrapeDto dto, HttpContext context, JobCatalogService catalog) =>
            StartAsync(dto.ToSearchCriteria(), context, catalog))
        .RequireAuthorization()
        .WithSummary("Kích hoạt phiên cào việc làm từ Nhóm Facebook")
        .WithDescription("Khởi chạy tác vụ thu thập bài viết tuyển dụng từ nhóm Facebook chỉ định (chỉ nhận các trường của Facebook).");

        fb.MapPost("/search/facebook", (FacebookSearchDto dto, HttpContext context, JobCatalogService catalog) =>
            ReadAsync(dto.ToSearchCriteria(), context, catalog))
        .RequireAuthorization()
        .WithSummary("Tìm kiếm bài đăng tuyển dụng Facebook đã lưu")
        .WithDescription("Tra cứu các bài đăng tuyển dụng đã cào từ nhóm Facebook trong cơ sở dữ liệu.");

        fb.MapGet("/facebook-groups", async (int? page, string? province, JobCatalogService catalog) => 
            Results.Ok(await catalog.GroupsAsync(page ?? 1, province)))
            .RequireAuthorization()
            .WithSummary("Danh sách nhóm Facebook khả dụng")
            .WithDescription("Lấy danh sách các nhóm Facebook được cấu hình trong hệ thống để quét tin tuyển dụng.");

        var tracking = app.MapGroup("/api/jobs")
            .WithTags("Jobs - Tracking & History");

        tracking.MapGet("/my-scraped-jobs", async (int? page, string? platform, string? keyword,
            HttpContext context, JobCatalogService catalog) =>
            Results.Ok(await catalog.MyScrapedJobsAsync(context.User.FindFirst("sub")!.Value,
                page ?? 1, platform, keyword, context.RequestAborted)))
            .RequireAuthorization()
            .WithSummary("Tin đã cào của tài khoản hiện tại");

        tracking.MapGet("/occupations", async (string source, int? take, bool? includeExpired,
            JobCatalogService catalog, CancellationToken ct) =>
        {
            try { return Results.Ok(await catalog.TopOccupationsAsync(source, take ?? 12, includeExpired ?? false, ct)); }
            catch (ArgumentException error) { return Results.BadRequest(new { message = error.Message }); }
        })
            .RequireAuthorization()
            .WithSummary("Nhãn nghề phổ biến nhất của một nguồn")
            .WithDescription("Danh sách nhãn nghề kèm số tin đã lưu, dùng làm bộ lọc ở trang chủ. Mặc định bỏ qua tin đã hết hạn.");

        tracking.MapGet("/{id:guid}", async (Guid id, HttpContext context, JobCatalogService catalog, CancellationToken ct) =>
        {
            var job = await catalog.GetJobAsync(id, ct, context.User.FindFirst("sub")?.Value);
            return job is null ? Results.NotFound() : Results.Ok(job);
        })
            .RequireAuthorization()
            .WithSummary("Chi tiết một tin việc làm đã lưu")
            .WithDescription("Trả đầy đủ các trường của một tin theo mã, dùng cho trang chi tiết, kèm trạng thái ứng tuyển của chính người gọi (userStatus).");

        tracking.MapPut("/{id:guid}/status", async (Guid id, JobStatusInput input, HttpContext context,
            JobUserStatusService statuses, CancellationToken ct) =>
        {
            var result = await statuses.SetAsync(context.User.FindFirst("sub")?.Value ?? "", id, input.Status, ct);
            return result switch
            {
                JobStatusChange.Saved or JobStatusChange.Cleared =>
                    Results.Ok(new { jobId = id, status = result == JobStatusChange.Saved ? input.Status!.Trim().ToLowerInvariant() : null }),
                JobStatusChange.InvalidStatus => Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["status"] = ["Trạng thái phải là applied, rejected hoặc null."] }),
                JobStatusChange.JobNotFound => Results.NotFound(),
                _ => Results.Forbid()
            };
        })
            .RequireAuthorization()
            .WithSummary("Đánh dấu đã ứng tuyển hoặc đã từ chối")
            .WithDescription("Đặt trạng thái của chính người gọi cho một tin: applied, rejected, hoặc null để bỏ đánh dấu.");
        tracking.MapGet("/usage", async (int? days, HttpContext context, JobCatalogService catalog) =>
            Results.Ok(await catalog.UsageAsync(context.User.FindFirst("sub")!.Value, days ?? 30, context.RequestAborted)))
            .RequireAuthorization()
            .WithSummary("Lịch sử sử dụng hạn mức cào theo ngày")
            .WithDescription("Các lượt cào của tài khoản hiện tại trong N ngày gần nhất (giờ Việt Nam), kèm lượt nào đã dùng một suất nhóm Facebook.");
        tracking.MapGet("/runs/stats", async (int? days, HttpContext context, JobCatalogService catalog) =>
            Results.Ok(await catalog.RunStatsAsync(context.User.FindFirst("sub")!.Value, days ?? 30, context.RequestAborted)))
            .RequireAuthorization()
            .WithSummary("Thống kê các lượt cào của tài khoản hiện tại")
            .WithDescription("Tổng số lượt, tin mới, tin phù hợp, số liệu theo ngày (giờ Việt Nam) và theo nguồn, nhóm, từ khóa, lý do dừng trong N ngày gần nhất (1 đến 90).");
        tracking.MapGet("/runs", async (int? page, HttpContext context, JobCatalogService catalog) =>
            Results.Ok(await catalog.HistoryAsync(context.User.FindFirst("sub")!.Value, page ?? 1, context.RequestAborted)))
            .RequireAuthorization()
            .WithSummary("Lịch sử các phiên quét tin tuyển dụng")
            .WithDescription("Lấy danh sách các đợt cào việc làm đã thực hiện của người dùng hiện tại theo phân trang.");

        tracking.MapGet("/search/{requestId:guid}", async (Guid requestId, HttpContext context, JobCatalogService catalog) =>
        {
            var result = await catalog.StatusAsync(requestId, context.User.FindFirst("sub")!.Value, context.User.IsInRole("Admin"));
            return result == null ? Results.NotFound() : Results.Ok(result);
        })
        .RequireAuthorization()
        .WithSummary("Kiểm tra trạng thái phiên quét tin")
        .WithDescription("Lấy thông tin tiến độ xử lý và kết quả của một phiên quét tin theo Request ID.");

        tracking.MapPost("/scrape/{id:guid}/retry", async (Guid id, HttpContext context, JobCatalogService catalog) =>
        {
            try { return Results.Ok(await catalog.RetryAsync(id, context.User.FindFirst("sub")!.Value, context.User.IsInRole("Admin"))); }
            catch (ScrapeAccessException ex) { return AccessDenied(ex); }
            catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        })
        .RequireAuthorization()
        .WithSummary("Thử lại phiên quét tin bị lỗi")
        .WithDescription("Kích hoạt chạy lại cho phiên quét tuyển dụng đã bị thất bại.");

        // Keep the shared routes for existing clients.
        tracking.MapPost("/scrape", (SearchCriteriaDto criteria, HttpContext context, JobCatalogService catalog) =>
            StartAsync(criteria, context, catalog))
        .RequireAuthorization()
        .WithSummary("Kích hoạt phiên cào (Tương thích ngược)")
        .WithDescription("Endpoint cào dữ liệu dùng chung DTO (Legacy).");

        tracking.MapPost("/search", (SearchCriteriaDto criteria, HttpContext context, JobCatalogService catalog) =>
            ReadAsync(criteria, context, catalog))
        .RequireAuthorization()
        .WithSummary("Tìm kiếm tin tuyển dụng (Tương thích ngược)")
        .WithDescription("Endpoint tìm kiếm dữ liệu dùng chung DTO (Legacy).");
    }

    private static async Task<IResult> StartAsync(SearchCriteriaDto criteria, HttpContext context, JobCatalogService catalog)
    {
        try
        {
            var key = context.Request.Headers["Idempotency-Key"].ToString();
            if (string.IsNullOrWhiteSpace(key))
            {
                key = Guid.NewGuid().ToString();
            }

            return Results.Ok(await catalog.StartAsync(criteria, key, context.User.FindFirst("sub")!.Value,
                context.User.IsInRole("Admin")));
        }
        catch (ScrapeAccessException error)
        {
            return AccessDenied(error);
        }
        catch (ArgumentException error)
        {
            return Results.BadRequest(new { message = error.Message });
        }
        catch (InvalidOperationException error)
        {
            return Results.Conflict(new { message = error.Message });
        }
    }

    internal sealed record JobStatusInput(string? Status);

    private static async Task<IResult> ReadAsync(SearchCriteriaDto criteria, HttpContext context, JobCatalogService catalog)
    {
        try
        {
            return Results.Ok(await catalog.ReadAsync(criteria, context.User.FindFirst("sub")?.Value));
        }
        catch (ScrapeAccessException error)
        {
            return AccessDenied(error);
        }
        catch (ArgumentException error)
        {
            return Results.BadRequest(new { message = error.Message });
        }
    }

    private static IResult AccessDenied(ScrapeAccessException error) =>
        Results.Json(new { code = "scrape_access_denied", message = error.Message }, statusCode: StatusCodes.Status403Forbidden);
}
