using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.BusinessLogic.Services.Scraping;
using JobAggregator.DataAccess.Entities;
using JobAggregator.DataAccess.Repositories;

namespace JobAggregator.BusinessLogic.Services;

public class JobSearchService : IJobSearchService
{
    private readonly IJobRepository _repository;
    private readonly JobCatalogService _catalog;
    private readonly JobAggregator.DataAccess.Data.AppDbContext _db;
    public JobSearchService(IJobRepository repository, JobCatalogService catalog, JobAggregator.DataAccess.Data.AppDbContext db)
    { _repository = repository; _catalog = catalog; _db = db; }

    public Task<JobSearchResponse> SearchJobsAsync(SearchCriteriaDto criteria) => _catalog.ReadAsync(criteria);
    public Task<JobSearchResponse?> GetStatusAsync(Guid requestId) => _catalog.StatusAsync(requestId, "worker", true);

    public async Task FinishAsync(Guid? requestId, string? error = null, int? sourceItemCount = null)
    {
        // AIProcessorFunction gọi khi đã xử lý xong mọi nguồn để frontend dừng trạng thái chờ.
        if (!requestId.HasValue) return;
        var request = await _repository.GetRequestAsync(requestId.Value);
        if (request == null) return;
        request.CompletedAt = DateTime.UtcNow;
        var outcomes = request.Platform == "facebook"
            ? ScrapeCatalogWriter.ReadReceipts(request).Values.ToArray()
            : [];
        var outsideSearch = outcomes.Count(outcome => outcome == FacebookScrapeWorkflow.OutsideSearch);
        var handled = request.InsertedCount + request.UpdatedCount + request.UnchangedCount + request.RejectedCount + outsideSearch;
        request.Status = error == null && request.FailedCount == 0 ? ScrapeRunStatus.Complete
            : handled > 0 ? ScrapeRunStatus.Partial : ScrapeRunStatus.Failed;
        request.Message = error ?? BuildSummary(request, sourceItemCount, outsideSearch, outcomes);
        if (request.Status == ScrapeRunStatus.Complete && request.FacebookGroupId.HasValue)
        {
            var group = await _db.FacebookGroups.FindAsync(request.FacebookGroupId.Value);
            if (group != null) group.LastSuccessfulScrapedAt = request.CompletedAt;
        }
        await _repository.SaveChangesAsync();
    }

    private static string BuildSummary(ScrapeRun run, int? sourceItemCount, int outsideSearch, string[] receipts)
    {
        var outcomes = $"{run.InsertedCount} mới, {run.UpdatedCount} cập nhật, {run.UnchangedCount} không đổi, " +
            $"{run.RejectedCount} không tuyển dụng, {run.FailedCount} lỗi.";
        if (run.Platform != "facebook")
        {
            var limit = run.RequestedLimit > 0 && run.FetchedCount >= run.RequestedLimit
                ? " Đã chạm giới hạn; nguồn có thể còn bài chưa lấy."
                : "";
            return $"Lấy {run.FetchedCount} bài: {outcomes}{limit}";
        }

        var received = sourceItemCount ?? run.FetchedCount;
        var skipped = Math.Max(0, received - run.FetchedCount);
        var counts = sourceItemCount is not null
            ? $"Apify trả {received}/{run.RequestedLimit} mục. Đưa vào xử lý {run.FetchedCount} bài."
            : $"Đưa vào xử lý {run.FetchedCount} bài.";
        if (skipped > 0) counts += $" Bỏ qua {skipped} mục rỗng, trùng hoặc thiếu dữ liệu.";
        if (outsideSearch > 0) counts += $" {outsideSearch} tin tuyển dụng ngoài từ khóa.";
        var failureDetails = receipts.Where(FacebookPostFailure.IsFailure)
            .GroupBy(FacebookPostFailure.Describe)
            .Select(group => $"{group.Count()} bài gặp lỗi vì {group.Key}");
        var details = string.Join(", ", failureDetails);
        return details.Length > 0 ? $"{counts} {outcomes} Chi tiết lỗi gồm {details}." : $"{counts} {outcomes}";
    }
}
