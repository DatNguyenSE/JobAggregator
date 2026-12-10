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
        var isFacebook = request.Platform == "facebook";
        var receipts = isFacebook ? ScrapeCatalogWriter.ReadReceipts(request) : new Dictionary<string, string>();
        var matched = request.InsertedCount + request.UpdatedCount + request.UnchangedCount;
        var handled = receipts.Values.Count(ScrapeOutcomes.IsTerminal);
        if (!isFacebook && handled == 0) handled = matched;
        var decision = ScrapeFinish.Decide(new ScrapeFinish.Input(
            request.RequestedLimit, matched, request.FailedCount, handled, request.StopReason, error));
        request.Status = decision.Status;
        request.StopReason = decision.StopReason;
        request.Message = error ?? BuildSummary(request, sourceItemCount, receipts, decision.StopReason);
        if (request.Status == ScrapeRunStatus.Complete && request.FacebookGroupId.HasValue)
        {
            var group = await _db.FacebookGroups.FindAsync(request.FacebookGroupId.Value);
            if (group != null) group.LastSuccessfulScrapedAt = request.CompletedAt;
        }
        await _repository.SaveChangesAsync();
    }

    private static string StopText(string reason) => reason switch
    {
        "target_reached" => "Đã đạt số lượng yêu cầu.",
        "source_exhausted" => "Nguồn đã hết bài để xét.",
        "read_cap_reached" => "Đã chạm giới hạn số bài được đọc.",
        "time_limit_reached" => "Dừng do hết thời gian xử lý.",
        _ => ""
    };

    private static string ReadStatsText(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "";
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return "";
            int Get(string name) => doc.RootElement.TryGetProperty(name, out var v)
                && v.ValueKind == System.Text.Json.JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;
            var read = Get("ItemsRead");
            var expired = Get("SkippedExpired");
            var experience = Get("SkippedExperience");
            var outOfCriteria = Get("SkippedOutOfCriteria");
            var skipped = new List<string>();
            if (outOfCriteria > 0) skipped.Add($"{outOfCriteria} tin không khớp từ khóa hoặc địa điểm");
            if (expired > 0) skipped.Add($"{expired} tin hết hạn");
            if (experience > 0) skipped.Add($"{experience} tin không đúng kinh nghiệm hoặc cấp bậc");
            var parts = new List<string>();
            if (read > 0) parts.Add($"Đã đọc {read} tin");
            if (skipped.Count > 0)
                parts.Add((read > 0 ? "bỏ " : "Bỏ ") + string.Join(" và ", skipped));
            return parts.Count == 0 ? "" : string.Join(", ", parts) + ".";
        }
        catch (System.Text.Json.JsonException)
        {
            return "";
        }
    }

    private static string BuildSummary(ScrapeRun run, int? sourceItemCount, IReadOnlyDictionary<string, string> receipts, string stopReason)
    {
        var matched = run.InsertedCount + run.UpdatedCount + run.UnchangedCount;
        var target = run.RequestedLimit;
        var head = target > 0 && matched >= target
            ? $"Đủ {matched}/{target} tin phù hợp."
            : $"Chỉ có {matched}/{target} tin phù hợp.";
        var outcomes = $"{run.InsertedCount} mới, {run.UpdatedCount} cập nhật, {run.UnchangedCount} không đổi.";
        if (run.Platform != "facebook")
        {
            var parts = new List<string> { head };
            var breakdown = new List<string>();
            if (run.InsertedCount > 0) breakdown.Add($"{run.InsertedCount} mới");
            if (run.UpdatedCount > 0) breakdown.Add($"{run.UpdatedCount} cập nhật");
            if (run.UnchangedCount > 0) breakdown.Add($"{run.UnchangedCount} không đổi");
            if (breakdown.Count > 0) parts.Add(string.Join(", ", breakdown) + ".");
            var problems = new List<string>();
            if (run.RejectedCount > 0) problems.Add($"{run.RejectedCount} không tuyển dụng");
            if (run.FailedCount > 0) problems.Add($"{run.FailedCount} lỗi");
            if (problems.Count > 0) parts.Add(string.Join(", ", problems) + ".");
            var stats = ReadStatsText(run.ReadStatsJson);
            if (stats.Length > 0) parts.Add(stats);
            // Khi đã đủ số lượng, phần đầu câu đã nói rõ nên không nhắc lại lý do dừng.
            var stop = stopReason == "target_reached" ? "" : StopText(stopReason);
            if (stop.Length > 0) parts.Add(stop);
            return string.Join(" ", parts);
        }

        var read = sourceItemCount ?? run.FetchedCount;
        var progress = ScrapeOutcomeSummary.From(receipts, target, read);
        var b = progress.Breakdown;
        var text = $"{head} Đã đọc {read} bài, đã xét {progress.ExaminedCount} bài: {outcomes}";
        var stopText = StopText(stopReason);
        if (stopText.Length > 0) text += " " + stopText;
        var dropped = new List<string>();
        void Add(int n, string label) { if (n > 0) dropped.Add($"{n} {label}"); }
        Add(b.NotRecruitment, "không phải tin tuyển dụng");
        Add(b.OutsideKeyword, "ngoài từ khóa");
        Add(b.TooOld, "quá tuổi tối đa");
        Add(b.OutsideWindow, "ngoài cửa sổ ngày");
        Add(b.OutsideExperience, "ngoài kinh nghiệm hoặc cấp bậc");
        Add(b.Expired, "đã hết hạn");
        Add(b.Failed, "lỗi");
        if (dropped.Count > 0) text += $" Loại bỏ: {string.Join(", ", dropped)}.";
        var failureDetails = receipts.Values.Where(FacebookPostFailure.IsFailure)
            .GroupBy(FacebookPostFailure.Describe)
            .Select(group => $"{group.Count()} bài gặp lỗi vì {group.Key}");
        var details = string.Join(", ", failureDetails);
        if (details.Length > 0) text += $" Chi tiết lỗi gồm {details}.";
        if (b.Expired + b.OutsideKeyword + b.OutsideExperience > 0)
            text += " Một số tin ngoài tiêu chí đã nằm trong kho, bạn có thể tìm trong kho tin.";
        return text;
    }
}
