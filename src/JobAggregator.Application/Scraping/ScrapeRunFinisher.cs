using System.Text.Json;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Scraping;

/// <summary>
/// Closes a run once its processing step is done: decides the final status and stop reason
/// (<see cref="ScrapeFinish"/>) and writes the summary the owner reads in the history.
/// </summary>
public sealed class ScrapeRunFinisher(IScrapeRunRepository runs, IFacebookGroupRepository groups, IUnitOfWork unitOfWork)
    : IScrapeRunFinisher
{
    public async Task FinishAsync(Guid? requestId, string? error = null, int? sourceItemCount = null)
    {
        if (!requestId.HasValue) return;
        var run = await runs.FindForUpdateAsync(requestId.Value);
        if (run == null) return;

        run.CompletedAt = DateTime.UtcNow;
        var isFacebook = run.Platform == Platforms.Facebook;
        var receipts = isFacebook ? ScrapeCatalogWriter.ReadReceipts(run) : new Dictionary<string, string>();
        var matched = run.InsertedCount + run.UpdatedCount + run.UnchangedCount;
        var handled = receipts.Values.Count(ScrapeOutcomes.IsTerminal);
        // Vieclam24h keeps no terminal receipts for skipped items, so its saved jobs count as handled.
        if (!isFacebook && handled == 0) handled = matched;

        var decision = ScrapeFinish.Decide(new ScrapeFinish.Input(
            run.RequestedLimit, matched, run.FailedCount, handled, run.StopReason, error));
        run.Status = decision.Status;
        run.StopReason = decision.StopReason;
        run.Message = error ?? BuildSummary(run, sourceItemCount, receipts, decision.StopReason);

        if (run.Status == ScrapeRunStatus.Complete && run.FacebookGroupId.HasValue)
        {
            var group = await groups.FindForUpdateAsync(run.FacebookGroupId.Value);
            if (group != null) group.LastSuccessfulScrapedAt = run.CompletedAt;
        }
        await unitOfWork.SaveChangesAsync();
    }

    private static string StopText(string reason) => reason switch
    {
        StopReasons.TargetReached => "Đã đạt số lượng yêu cầu.",
        StopReasons.SourceExhausted => "Nguồn đã hết bài để xét.",
        StopReasons.ReadCapReached => "Đã chạm giới hạn số bài được đọc.",
        StopReasons.TimeLimitReached => "Dừng do hết thời gian xử lý.",
        _ => ""
    };

    private static string BuildSummary(ScrapeRun run, int? sourceItemCount, IReadOnlyDictionary<string, string> receipts,
        string stopReason)
    {
        var matched = run.InsertedCount + run.UpdatedCount + run.UnchangedCount;
        var target = run.RequestedLimit;
        var head = target > 0 && matched >= target
            ? $"Đủ {matched}/{target} tin phù hợp."
            : $"Chỉ có {matched}/{target} tin phù hợp.";
        return run.Platform == Platforms.Facebook
            ? FacebookSummary(run, head, sourceItemCount, receipts, stopReason)
            : Vieclam24hSummary(run, head, stopReason);
    }

    private static string Vieclam24hSummary(ScrapeRun run, string head, string stopReason)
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
        // When the target was reached the first sentence already says so.
        var stop = stopReason == StopReasons.TargetReached ? "" : StopText(stopReason);
        if (stop.Length > 0) parts.Add(stop);
        return string.Join(" ", parts);
    }

    private static string FacebookSummary(ScrapeRun run, string head, int? sourceItemCount,
        IReadOnlyDictionary<string, string> receipts, string stopReason)
    {
        var read = sourceItemCount ?? run.FetchedCount;
        var progress = ScrapeOutcomeSummary.From(receipts, run.RequestedLimit, read);
        var breakdown = progress.Breakdown;
        var outcomes = $"{run.InsertedCount} mới, {run.UpdatedCount} cập nhật, {run.UnchangedCount} không đổi.";
        var text = $"{head} Đã đọc {read} bài, đã xét {progress.ExaminedCount} bài: {outcomes}";
        var stopText = StopText(stopReason);
        if (stopText.Length > 0) text += " " + stopText;

        var dropped = new List<string>();
        void Add(int count, string label) { if (count > 0) dropped.Add($"{count} {label}"); }
        Add(breakdown.NotRecruitment, "không phải tin tuyển dụng");
        Add(breakdown.OutsideKeyword, "ngoài từ khóa");
        Add(breakdown.TooOld, "quá tuổi tối đa");
        Add(breakdown.OutsideWindow, "ngoài cửa sổ ngày");
        Add(breakdown.OutsideExperience, "ngoài kinh nghiệm hoặc cấp bậc");
        Add(breakdown.Expired, "đã hết hạn");
        Add(breakdown.Failed, "lỗi");
        if (dropped.Count > 0) text += $" Loại bỏ: {string.Join(", ", dropped)}.";

        var failureDetails = receipts.Values.Where(FacebookPostFailure.IsFailure)
            .GroupBy(FacebookPostFailure.Describe)
            .Select(group => $"{group.Count()} bài gặp lỗi vì {group.Key}");
        var details = string.Join(", ", failureDetails);
        if (details.Length > 0) text += $" Chi tiết lỗi gồm {details}.";
        if (breakdown.Expired + breakdown.OutsideKeyword + breakdown.OutsideExperience > 0)
            text += " Một số tin ngoài tiêu chí đã nằm trong kho, bạn có thể tìm trong kho tin.";
        return text;
    }

    /// <summary>"Đã đọc N tin, bỏ ..." from the read statistics of a Vieclam24h run; empty when there are none.</summary>
    private static string ReadStatsText(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "";
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return "";
            int Get(string name) => document.RootElement.TryGetProperty(name, out var value)
                && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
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
        catch (JsonException)
        {
            return "";
        }
    }
}
