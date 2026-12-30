using System.Text.Json;
using JobAggregator.Application.Diagnostics;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Accounts;
using JobAggregator.Application.Catalog;
using JobAggregator.Application.Catalog.Matching;
using JobAggregator.Application.Catalog.Search;
using JobAggregator.Application.Common;
using JobAggregator.Application.Scraping.Fetching;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Application.Scraping;

/// <summary>
/// A scrape run from the API's side: starting one (plan, quota and idempotency checks), processing a failed one
/// again, reading its progress and results, and closing runs that were abandoned.
/// </summary>
public interface IScrapeRunService
{
    /// <summary>
    /// Accepts a new run: validates the criteria, checks the plan and the daily group quota, saves the run and hands
    /// it to the fetch step. Sending the same idempotency key again returns the run that was already created.
    /// </summary>
    /// <exception cref="ScrapeValidationException">The criteria are wrong.</exception>
    /// <exception cref="ScrapeAccessException">The plan or the quota does not allow this run.</exception>
    /// <exception cref="ScrapeConflictException">The owner already has a run in progress.</exception>
    Task<JobSearchResponse> StartAsync(SearchCriteriaDto criteria, string idempotencyKey, string ownerId, bool isAdmin);

    /// <summary>
    /// Processes the stored raw data of a failed or partial run again. The source is not read again, so no group
    /// slot is used, and only the items without a final receipt are examined.
    /// </summary>
    /// <exception cref="ScrapeValidationException">The run does not exist.</exception>
    /// <exception cref="ScrapeAccessException">The run belongs to another account.</exception>
    /// <exception cref="ScrapeConflictException">The run cannot be processed again in its current state.</exception>
    Task<JobSearchResponse> RetryAsync(Guid id, string ownerId, bool isAdmin);

    /// <summary>
    /// A run's state, counters and the jobs it matched, or null when the run does not exist or belongs to another
    /// account (an administrator reads every run).
    /// </summary>
    Task<JobSearchResponse?> StatusAsync(Guid id, string ownerId, bool isAdmin);

    /// <summary>
    /// Fails runs still pending, scraping or processing <see cref="ScrapeRunService.StaleRunMinutes"/> after they
    /// started: a function that crashed or timed out never closes its run. Every owner's runs (<paramref name="ownerId"/>
    /// null) when a new run starts and from the sweep; one owner's runs otherwise. Returns how many runs were closed.
    /// </summary>
    Task<int> CloseStaleRunsAsync(string? ownerId, DateTime now);

    /// <summary>Whether a run is still pending, scraping or processing; the sweep then moves its schedule again.</summary>
    Task<bool> HasActiveRunsAsync();
}

/// <inheritdoc cref="IScrapeRunService"/>
/// <param name="serviceProvider">
/// Only used without a scraping queue (a developer machine): the fetch step then runs in this process.
/// </param>
public sealed class ScrapeRunService(IScrapeRunRepository runs, IAccountRepository accounts, IPlanPolicyRepository policies,
    IScrapeQuotaRepository quotas, ICatalogSettingsRepository settings, IUnitOfWork unitOfWork, IMessageQueue messages,
    IJobSearchService search,
    IFacebookGroupService groups, IServiceProvider? serviceProvider, IStaleRunSweepSchedule? sweepSchedule = null,
    ILogger<ScrapeRunService>? logger = null) : IScrapeRunService
{
    private readonly ILogger _logger = logger ?? NullLogger<ScrapeRunService>.Instance;

    /// <summary>
    /// Hard ceiling of jobs per run for every account, administrators included. SCRAPE_MAX_POSTS can lower it
    /// for an environment; a plan's own limit (PlanPolicy.PostsPerRun) applies on top for non-administrators.
    /// </summary>
    public const int MaxJobsPerRun = ReadCap.Ceiling;
    public const string MaxJobsVariable = "SCRAPE_MAX_POSTS";

    /// <summary>
    /// A run still pending, scraping or processing this long after it started is closed as failed when its owner
    /// starts another. It must exceed the slowest healthy run: the fetch step (5 minutes at most) followed by the
    /// processing step (15 minute function limit).
    /// </summary>
    public const int StaleRunMinutes = 20;

    /// <summary>
    /// Raw scrape data (<c>raw-jobs/</c> in RawDataBucket) is deleted this many days after upload by the bucket's
    /// lifecycle rule in template.yaml. An older run can no longer be processed again, so it is not offered a retry.
    /// </summary>
    public const int RawDataRetentionDays = 30;

    /// <summary>A run created before this moment has lost its raw data.</summary>
    internal static DateTime RetryCutoff => DateTime.UtcNow.AddDays(-RawDataRetentionDays);

    /// <summary>
    /// How many times one run may be processed again. Each time calls the model again for every post without a
    /// final result, so a post that always fails cannot be retried without end.
    /// </summary>
    public const int MaxRetries = 3;

    private const string NotConfiguredMessage = "Dịch vụ cào chưa được cấu hình.";
    private const string LinkedIdentityMessage = "Tài khoản vừa được liên kết. Hãy tải lại trang trước khi tiếp tục.";
    private const string StaleRunMessage = "Lượt hết thời gian. Kiểm tra dữ liệu gốc hoặc Apify trước khi cào lại.";

    public async Task<JobSearchResponse> StartAsync(SearchCriteriaDto criteria, string idempotencyKey, string ownerId, bool isAdmin)
    {
        if (!Guid.TryParse(idempotencyKey, out _)) throw new ScrapeValidationException("Thiếu mã chống gửi lặp hợp lệ.");
        var source = CriteriaSources.ForScrape(criteria);
        criteria.Keyword = (criteria.Keyword ?? "").Trim();
        if (source == Platforms.Vieclam24h && criteria.Keyword.Length == 0)
            throw new ScrapeValidationException("Nhập từ khóa việc làm.");
        var cap = MaxJobsCap();
        if (criteria.MaxJobs < 1 || criteria.MaxJobs > cap)
            throw new ScrapeValidationException($"Giới hạn hiện tại: 1–{cap} bài/lượt.");
        criteria.Page = 1;
        criteria.ExcludedExternalIds = [];
        criteria.Location = string.IsNullOrWhiteSpace(criteria.Province) ? (criteria.Location ?? "").Trim()
            : string.IsNullOrWhiteSpace(criteria.District) ? criteria.Province.Trim() : $"{criteria.District.Trim()}, {criteria.Province.Trim()}";
        criteria.JobType = (criteria.JobType ?? "").Trim();
        criteria.Sources = [source];
        criteria.ExperienceLevels = NormalizeLevels(criteria.ExperienceLevels, ExperienceLevels.Normalize, "kinh nghiệm");
        criteria.SeniorityLevels = NormalizeLevels(criteria.SeniorityLevels, SeniorityLevels.Normalize, "cấp bậc");
        var facebookInput = source == Platforms.Facebook ? await BuildFacebookInputAsync(criteria) : null;

        var queue = Environment.GetEnvironmentVariable(ScrapeQueues.ScrapingQueueVariable);
        var queued = !string.IsNullOrWhiteSpace(queue);
        if (!queued && serviceProvider == null)
            throw new InvalidOperationException(NotConfiguredMessage);

        // One lock for every start, on every API instance: the quota check, the "one run at a time" check and the
        // insert below are atomic.
        await using var tx = await unitOfWork.BeginTransactionAsync();
        await tx.LockScrapeOwnershipAsync();
        if (await accounts.IsLinkedSignInAsync(ownerId))
            throw new ScrapeAccessException(LinkedIdentityMessage);
        var previous = await runs.FindByIdempotencyKeyAsync(ownerId, idempotencyKey);
        if (previous != null)
        {
            await tx.CommitAsync();
            return await RequireStatusAsync(previous.Id, ownerId, isAdmin);
        }

        var now = DateTime.UtcNow;
        var access = await RequireScrapeAccessAsync(ownerId, isAdmin, now);
        var requester = access?.Requester;
        var policy = access?.Policy;
        if (policy is not null && criteria.MaxJobs > policy.PostsPerRun)
            throw new ScrapeAccessException($"Pro được cào tối đa {policy.PostsPerRun} bài/lượt.");

        // Close abandoned runs of every owner before the "one run at a time" check. Each new run moves the shared
        // sweep an hour later (StaleRunSweepSchedule), so a busy hour must not keep stuck runs open. Never re-crawls.
        await CloseStaleRunsAsync(null, now);
        if (await HasActiveRunAsync(ownerId))
            throw new ScrapeConflictException("Đang có lượt cào/xử lý. Chờ lượt hiện tại kết thúc trước khi cào tiếp.");
        if (policy is not null) await RequireDailyJobsAsync(ownerId, policy, source, criteria.MaxJobs, now);

        string scope;
        FacebookGroup? group = null;
        if (facebookInput is not null)
        {
            group = await groups.FindOrAddAsync(criteria, facebookInput, now);
            criteria.FacebookGroupId = group.Id;
            scope = $"{Platforms.Facebook}:{group.Id}";
            if (requester != null && policy != null) await groups.ReserveDailySlotAsync(requester, policy, group.Id, now);
        }
        else
        {
            criteria.FacebookGroupId = null;
            scope = $"{Platforms.Vieclam24h}:{criteria.Keyword.ToLowerInvariant()}:{criteria.Location.ToLowerInvariant()}:{criteria.JobType.ToLowerInvariant()}";
        }

        criteria.RequestId = Guid.NewGuid();
        var run = new ScrapeRun
        {
            Id = criteria.RequestId.Value, Platform = source, FacebookGroupId = criteria.FacebookGroupId,
            OwnerId = ownerId, ScopeKey = scope, IdempotencyKey = idempotencyKey, CreatedAt = now,
            // With a queue the fetch step has no database, so this run is marked scraping here. Local runs keep the
            // pending state that the in-process fetcher claims.
            Status = queued ? ScrapeRunStatus.Scraping : ScrapeRunStatus.Pending,
            StartedAt = queued ? now : null,
            RequestedLimit = criteria.MaxJobs,
            CriteriaJson = facebookInput is not null
                ? JsonSerializer.Serialize(facebookInput with { FacebookGroupUrl = criteria.FacebookGroupUrl })
                : JsonSerializer.Serialize(Vieclam24hScrapeInput.From(criteria))
        };
        runs.Add(run);
        await unitOfWork.SaveChangesAsync();
        await tx.CommitAsync();

        if (queued)
        {
            var message = JsonSerializer.Serialize(new ScrapeQueueMessage
            {
                RunId = run.Id, Platform = run.Platform, CriteriaJson = run.CriteriaJson
            });
            await QueueOrFailAsync(run, queue!, message, "Không thể gửi yêu cầu cào. Chưa có kết quả mới.");
        }
        else
        {
            var body = JsonSerializer.Serialize(new ScrapeQueueMessage { RunId = run.Id });
            RunInProcess(run.Id, ScrapeTelemetry.FetchStep, services => services.GetRequiredService<IDataFetcherService>().ProcessScrapingRequestAsync(body));
        }

        if (group is not null) await groups.ResolveNameAsync(group);
        return await RequireStatusAsync(run.Id, ownerId, isAdmin);
    }

    /// <summary>The largest number of jobs one run may ask for in this environment.</summary>
    private static int MaxJobsCap() =>
        int.TryParse(Environment.GetEnvironmentVariable(MaxJobsVariable), out var max)
            ? Math.Clamp(max, 1, MaxJobsPerRun)
            : MaxJobsPerRun;

    private static string[] NormalizeLevels(string[]? values, Func<string?, string?> normalize, string label)
    {
        var result = new List<string>();
        foreach (var value in values ?? [])
        {
            var canonical = normalize(value) ?? throw new ScrapeValidationException($"Mức {label} không hợp lệ: {value}.");
            if (!result.Contains(canonical)) result.Add(canonical);
        }
        return result.ToArray();
    }

    /// <summary>
    /// Validates the Facebook part of the criteria and fixes the run's cut-off dates now, so a retry uses the same
    /// ones. Keyword mode searches inside the group and ignores order and date; feed mode reads the group in the
    /// chosen order, and only the chronological order takes a number of days.
    /// </summary>
    private async Task<FacebookScrapeInput> BuildFacebookInputAsync(SearchCriteriaDto criteria)
    {
        var keywordMode = !string.IsNullOrWhiteSpace(criteria.FacebookSearchKeyword);
        DateTime? freshnessCutoff = null;
        if (keywordMode)
        {
            criteria.FacebookViewOption = null;
            criteria.FacebookFreshnessDays = null;
            criteria.FacebookOnlyPostsNewerThan = null;
        }
        else
        {
            var order = string.IsNullOrWhiteSpace(criteria.FacebookViewOption) ? FreshnessPolicy.ChronologicalOrder : criteria.FacebookViewOption;
            if (!FacebookGroupInput.ViewOptions.Contains(order))
                throw new ScrapeValidationException("Thứ tự sắp xếp bài Facebook không hợp lệ.");
            criteria.FacebookViewOption = order;
            if (order == FreshnessPolicy.ChronologicalOrder)
            {
                if (!FreshnessPolicy.IsValidDays(criteria.FacebookFreshnessDays))
                    throw new ScrapeValidationException($"Số ngày phải từ {FreshnessPolicy.MinDays} đến {FreshnessPolicy.MaxDays}.");
                freshnessCutoff = FreshnessPolicy.CutoffFor(true, order, criteria.FacebookFreshnessDays, DateTime.UtcNow);
                criteria.FacebookFreshnessDays ??= FreshnessPolicy.DefaultDays;
                criteria.FacebookOnlyPostsNewerThan = freshnessCutoff!.Value.ToString("yyyy-MM-dd");
            }
            else
            {
                criteria.FacebookFreshnessDays = null;
                criteria.FacebookOnlyPostsNewerThan = null;
            }
        }

        // The table holds at most one row (CK_CatalogSettings_Singleton); before the first save there is none.
        var maxPostAgeDays = (await settings.FindAsync())?.MaxPostAgeDays ?? CatalogSettings.DefaultMaxPostAgeDaysValue;
        return FacebookScrapeInput.From(criteria) with
        {
            FreshnessCutoff = freshnessCutoff,
            MaxAgeCutoff = FreshnessPolicy.MaxAgeCutoffFor(DateTime.UtcNow, maxPostAgeDays),
            ReadCap = ReadCap.For(criteria.MaxJobs, ReadCap.MultiplierFromEnvironment())
        };
    }

    public async Task<JobSearchResponse> RetryAsync(Guid id, string ownerId, bool isAdmin)
    {
        var queue = Environment.GetEnvironmentVariable(ScrapeQueues.ProcessingQueueVariable);
        var queued = !string.IsNullOrWhiteSpace(queue);
        // Checked before the run is touched, so a misconfigured environment never leaves a run stuck in "processing".
        if (!queued && serviceProvider == null)
            throw new InvalidOperationException(NotConfiguredMessage);

        await using var tx = await unitOfWork.BeginTransactionAsync();
        await tx.LockScrapeOwnershipAsync();
        if (await accounts.IsLinkedSignInAsync(ownerId))
            throw new ScrapeAccessException(LinkedIdentityMessage);
        var run = await runs.FindForUpdateAsync(id) ?? throw new ScrapeValidationException("Không tìm thấy lượt cào.");
        if (!isAdmin && run.OwnerId != ownerId) throw new ScrapeAccessException("Không có quyền truy cập lượt cào.");
        // Processing again calls the model again, so it needs the same right to scrape as a new run (SCRAPE-01, ADMIN-03).
        await RequireScrapeAccessAsync(ownerId, isAdmin, DateTime.UtcNow);
        if (run.RawDataKey == null) throw new ScrapeConflictException("Chưa có dữ liệu gốc để xử lý lại.");
        if (run.CreatedAt < RetryCutoff)
            throw new ScrapeConflictException($"Dữ liệu gốc chỉ được giữ {RawDataRetentionDays} ngày nên không thể xử lý lại lượt này.");
        if (run.Status is not (ScrapeRunStatus.Partial or ScrapeRunStatus.Failed))
            throw new ScrapeConflictException("Chỉ xử lý lại lượt đã kết thúc với lỗi.");
        if (run.RetryCount >= MaxRetries)
            throw new ScrapeConflictException($"Lượt này đã được xử lý lại {MaxRetries} lần. Hãy tạo lượt cào mới.");
        if (await HasActiveRunAsync(run.OwnerId))
            throw new ScrapeConflictException("Đang có lượt khác chạy.");

        run.RetryCount++;
        run.Status = ScrapeRunStatus.Processing;
        run.CompletedAt = null;
        run.StartedAt = DateTime.UtcNow;
        run.Message = $"Đang xử lý lại dữ liệu đã lưu (lần {run.RetryCount}/{MaxRetries}); không gọi Apify.";
        await unitOfWork.SaveChangesAsync();
        await tx.CommitAsync();

        var message = JsonSerializer.Serialize(new ScrapeQueueMessage
        {
            RunId = run.Id, RawDataKey = run.RawDataKey, ScrapedAt = run.CreatedAt
        });
        if (queued)
        {
            // A retry the queue refused never ran, so it does not use up one of the owner's attempts.
            if (!await QueueOrFailAsync(run, queue!, message, "Không thể gửi yêu cầu xử lý lại."))
            {
                run.RetryCount--;
                await unitOfWork.SaveChangesAsync();
            }
        }
        else
            RunInProcess(run.Id, ScrapeTelemetry.ProcessStep, services => services.GetRequiredService<IScrapeProcessingService>().ProcessAsync(message));

        return await RequireStatusAsync(id, ownerId, isAdmin);
    }

    public async Task<JobSearchResponse?> StatusAsync(Guid id, string ownerId, bool isAdmin)
    {
        var run = await runs.FindVisibleAsync(id, ownerId, isAdmin);
        if (run == null) return null;
        var isFacebook = run.Platform == Platforms.Facebook;
        var criteria = JsonSerializer.Deserialize<SearchCriteriaDto>(run.CriteriaJson) ?? new SearchCriteriaDto();
        criteria.Sources = [run.Platform];
        criteria.FacebookGroupId = run.FacebookGroupId ?? criteria.FacebookGroupId;
        if (isFacebook) criteria.Keyword = criteria.FacebookSearchKeyword ?? "";
        // A run's results are never narrowed by the caller's marks; the marks are only shown.
        criteria.UserStatuses = [];
        var response = await search.SearchAsync(criteria, ownerId);
        response.CanRetry = run.RawDataKey != null && run.CreatedAt >= RetryCutoff && run.RetryCount < MaxRetries
            && run.Status is ScrapeRunStatus.Partial or ScrapeRunStatus.Failed;
        response.RequestId = id;
        response.Status = run.Status;
        response.Message = run.Message;
        response.FetchedCount = run.FetchedCount;
        response.InsertedCount = run.InsertedCount;
        response.UpdatedCount = run.UpdatedCount;
        response.UnchangedCount = run.UnchangedCount;
        response.RejectedCount = run.RejectedCount;
        response.FailedCount = run.FailedCount;

        var (itemsRead, skippedExpired, skippedExperience) = ParseReadStats(run.ReadStatsJson);
        var readCount = !isFacebook && itemsRead.HasValue ? itemsRead.Value : run.FetchedCount;
        var receipts = string.IsNullOrWhiteSpace(run.ProcessingResultsJson)
            ? new Dictionary<string, string>()
            : ScrapeCatalogWriter.ReadReceipts(run);
        var progress = ScrapeOutcomeSummary.From(receipts, run.RequestedLimit, readCount);
        var breakdown = progress.Breakdown;
        if (!isFacebook)
            breakdown = breakdown with
            {
                Expired = breakdown.Expired + skippedExpired,
                OutsideExperience = breakdown.OutsideExperience + skippedExperience
            };
        response.TargetCount = progress.TargetCount;
        response.MatchedCount = progress.MatchedCount;
        response.ExaminedCount = progress.ExaminedCount;
        response.ReadCount = progress.ReadCount;
        response.Breakdown = breakdown;
        response.StopReason = run.StopReason;

        // The jobs this run matched, in the order the worker found them (receipts keep insertion order).
        var matchedIds = receipts.Where(entry => ScrapeOutcomes.IsMatching(entry.Value)).Select(entry => entry.Key).ToList();
        if (matchedIds.Count > 0)
            response.RunJobs = await search.GetByExternalIdsAsync(run.Platform, matchedIds, ownerId);
        return response;
    }

    private async Task<JobSearchResponse> RequireStatusAsync(Guid runId, string ownerId, bool isAdmin) =>
        await StatusAsync(runId, ownerId, isAdmin)
        ?? throw new InvalidOperationException($"Run {runId} was saved but could not be read back.");

    private static (int? ItemsRead, int SkippedExpired, int SkippedExperience) ParseReadStats(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return (null, 0, 0);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, 0, 0);
            int? Get(string name) => doc.RootElement.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number
                && p.TryGetInt32(out var v) && v >= 0 ? v : null;
            return (Get("ItemsRead"), Get("SkippedExpired") ?? 0, Get("SkippedExperience") ?? 0);
        }
        catch (JsonException) { return (null, 0, 0); }
    }

    public Task<int> CloseStaleRunsAsync(string? ownerId, DateTime now) =>
        runs.CloseStaleAsync(ownerId, now.AddMinutes(-StaleRunMinutes), now, StaleRunMessage);

    public Task<bool> HasActiveRunsAsync() => runs.AnyActiveAsync();

    /// <summary>One owner may have a single run in progress, whatever its source.</summary>
    private Task<bool> HasActiveRunAsync(string? ownerId) => runs.HasActiveRunAsync(ownerId);

    /// <summary>
    /// Sends a saved run to a queue. If the queue refuses it, the run is closed as failed instead of looking in
    /// progress. Returns whether the queue accepted it.
    /// </summary>
    private async Task<bool> QueueOrFailAsync(ScrapeRun run, string queue, string message, string failureMessage)
    {
        try
        {
            await messages.SendAsync(queue, message);
        }
        catch (Exception error)
        {
            _logger.LogError(error, "Run {RunId}: the queue did not accept the message", run.Id);
            await FailAsync(run, failureMessage);
            return false;
        }
        await PushBackSweepAsync();
        return true;
    }

    /// <summary>The account that starts or retries a run, and the plan that allows it. Null for an administrator.</summary>
    private sealed record ScrapeAccess(AppUser Requester, PlanPolicy Policy);

    /// <summary>
    /// Whether the caller may make the system read a source or call the model now: an active account with an
    /// active Pro plan, while the administrator has not paused scraping. Administrators always may, and are not
    /// paused (ADMIN-03). Used for new runs and for "Xử lý lại", which also costs a model call per post.
    /// </summary>
    /// <exception cref="ScrapeAccessException">The caller may not scrape now.</exception>
    private async Task<ScrapeAccess?> RequireScrapeAccessAsync(string ownerId, bool isAdmin, DateTime now)
    {
        if (isAdmin) return null;
        var requester = await accounts.FindBySubAsync(ownerId);
        if (requester == null || requester.Status != AppUserStatus.Active)
            throw new ScrapeAccessException("Tài khoản không hợp lệ.");
        var subscription = await accounts.FindSubscriptionAsync(requester.Id);
        var policy = await policies.GetAsync(PlanCodes.Pro);
        if (!ProAccess.Active(subscription, now))
            throw new ScrapeAccessException("Bạn cần gói Pro còn hiệu lực để cào dữ liệu.");
        if (!policy.ScrapingEnabled)
            throw new ScrapeAccessException("Quản trị viên đang tạm tắt việc cào dữ liệu. Vui lòng thử lại sau.");
        return new ScrapeAccess(requester, policy);
    }

    /// <summary>
    /// The daily job quota of a source (QUOTA-07): the jobs asked for by the owner's runs of today that still count
    /// (<see cref="ScrapeRun.CountsTowardQuota"/>), plus this run, must stay within the plan's limit. Processing a
    /// run again asks for no new jobs, and administrators have no such limit.
    /// </summary>
    /// <exception cref="ScrapeAccessException">This run would go over today's limit.</exception>
    private async Task RequireDailyJobsAsync(string ownerId, PlanPolicy policy, string source, int requested, DateTime now)
    {
        var limit = policy.JobsPerDay(source);
        var used = await quotas.RequestedJobsAsync(ownerId, source, ProAccess.DayOf(now));
        if (ProAccess.WithinDailyJobs(used, requested, limit)) return;
        var label = source == Platforms.Facebook ? "Facebook" : "Vieclam24h";
        var left = Math.Max(0, limit - used);
        throw new ScrapeAccessException(left == 0
            ? $"Đã dùng hết {limit} tin {label} hôm nay. Hạn mức reset lúc 00:00 giờ Việt Nam."
            : $"Hôm nay chỉ còn {left}/{limit} tin {label}. Giảm số tin của lượt này hoặc chờ đến 00:00 giờ Việt Nam.");
    }

    private async Task FailAsync(ScrapeRun run, string message)
    {
        run.Status = ScrapeRunStatus.Failed;
        run.CompletedAt = DateTime.UtcNow;
        run.Message = message;
        await unitOfWork.SaveChangesAsync();
    }

    /// <summary>Moves the shared stale-run sweep to an hour from now. A failure is logged; it never fails the run.</summary>
    private async Task PushBackSweepAsync()
    {
        if (sweepSchedule is null) return;
        try
        {
            await sweepSchedule.PushBackAsync(DateTime.UtcNow);
        }
        catch (Exception error)
        {
            // The sweep is a safety net: the run itself is already queued and must not fail because of it.
            _logger.LogWarning(error, "The stale-run sweep schedule could not be moved");
        }
    }

    /// <summary>
    /// Developer machine only (no queue): runs a step of the run in this process after the request returns. The
    /// scope is created now, because the request's own scope ends with the response.
    /// </summary>
    private void RunInProcess(Guid runId, string stepName, Func<IServiceProvider, Task> step)
    {
        var scope = serviceProvider!.CreateScope();
        _ = Task.Run(async () =>
        {
            using (scope)
            using (var activity = ScrapeTelemetry.StartStep(stepName, runId.ToString()))
            {
                try
                {
                    await step(scope.ServiceProvider);
                }
                catch (Exception error)
                {
                    // Nobody awaits this task: an error that the step did not record on the run is at least logged.
                    ScrapeTelemetry.Fail(activity, error);
                    _logger.LogError(error, "Run {RunId}: the in-process step failed", runId);
                }
            }
        });
    }
}
