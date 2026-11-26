using JobAggregator.BusinessLogic.Services.Scraping;
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Mappings;
using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.BusinessLogic.Services.Scrapers;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using JobAggregator.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.BusinessLogic.Services;

public sealed class JobCatalogService(AppDbContext db, IAmazonSQS sqs, IServiceProvider? serviceProvider)
{
    public async Task<ScrapedJobsPage> MyScrapedJobsAsync(string ownerId, int page, string? platform,
        string? keyword, CancellationToken ct)
    {
        const int pageSize = 20;
        page = Math.Clamp(page, 1, 10000);
        var query = from link in db.UserScrapedJobs.AsNoTracking()
                    join user in db.AppUsers on link.AppUserId equals user.Id
                    join job in db.JobPosts on link.JobPostId equals job.Id
                    where user.CognitoSub == ownerId
                    select new { link, job };

        if (!string.IsNullOrWhiteSpace(platform))
        {
            var source = platform.Trim().ToLowerInvariant();
            query = query.Where(row => row.job.Platform.ToLower() == source);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLowerInvariant();
            query = query.Where(row => row.job.Title.ToLower().Contains(term) ||
                (row.job.EmployerName ?? "").ToLower().Contains(term) ||
                (row.job.FacebookGroup != null && row.job.FacebookGroup.Name.ToLower().Contains(term)));
        }

        var rows = await query.OrderByDescending(row => row.link.LastSeenAt)
            .ThenByDescending(row => row.link.JobPostId)
            .Skip((page - 1) * pageSize).Take(pageSize + 1)
            .Select(row => new ScrapedJobItem(row.job.Id, row.job.Title, row.job.Platform.ToLower(),
                row.job.FacebookGroup == null ? null : row.job.FacebookGroup.Name,
                row.job.EmployerName, row.job.Location, row.job.SalaryInfo, row.job.SourceUrl,
                row.link.FirstSeenAt, row.link.LastSeenAt))
            .ToListAsync(ct);

        return new ScrapedJobsPage(rows.Take(pageSize).ToArray(), page, rows.Count > pageSize);
    }

    public async Task<RunHistoryResponse> HistoryAsync(string ownerId, int page = 1, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ownerId)) throw new ScrapeAccessException("Thiếu danh tính người dùng.");
        page = Math.Clamp(page, 1, 10000);
        // Personal history is always owner-scoped, including administrators.
        var rows = await db.ScrapeRuns.AsNoTracking()
            .Where(r => r.OwnerId == ownerId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * 20).Take(21)
            .Select(r => new RunHistoryItem {
                Id = r.Id, Platform = r.Platform,
                GroupName = r.FacebookGroup == null ? null : r.FacebookGroup.Name,
                CreatedAt = r.CreatedAt, CompletedAt = r.CompletedAt,
                Status = r.Status, Message = r.Message, RequestedLimit = r.RequestedLimit,
                FetchedCount = r.FetchedCount, InsertedCount = r.InsertedCount,
                UpdatedCount = r.UpdatedCount, FailedCount = r.FailedCount,
                CanRetry = r.RawDataKey != null && (r.Status == ScrapeRunStatus.Partial || r.Status == ScrapeRunStatus.Failed)
            }).ToListAsync(ct);
        return new RunHistoryResponse(rows.Take(20).ToArray(), page, rows.Count > 20);
    }

    public async Task<object> GroupsAsync(int page = 1)
    {
        page = Math.Clamp(page, 1, 10000);
        var rows = await db.FacebookGroups.AsNoTracking().OrderBy(g => g.Name).ThenBy(g => g.Id)
            .Skip((page - 1) * 20).Take(21).Select(g => new {
                g.Id, g.Name, g.CanonicalUrl, g.LastSuccessfulScrapedAt,
                JobCount = db.JobPosts.Count(j => j.FacebookGroupId == g.Id),
                LastFetchedCount = db.ScrapeRuns.Where(r => r.FacebookGroupId == g.Id && r.Status == ScrapeRunStatus.Complete)
                    .OrderByDescending(r => r.CompletedAt).Select(r => (int?)r.FetchedCount).FirstOrDefault()
            }).ToListAsync();
        return new { Groups = rows.Take(20), Page = page, HasMore = rows.Count > 20 };
    }

    public async Task<JobSearchResponse> ReadAsync(SearchCriteriaDto criteria)
    {
        var source = Source(criteria);
        var page = Math.Clamp(criteria.Page, 1, 10000);
        var size = Math.Clamp(criteria.PageSize, 1, 50);
        var query = JobSearchQuery.Apply(db.JobPosts.AsNoTracking(), source == "facebook" ? "" : criteria.Keyword ?? "", criteria.Location ?? "",
            criteria.JobType ?? "", null, new[] { source });
        if (source == "facebook")
        {
            if (!criteria.FacebookGroupId.HasValue)
                return new JobSearchResponse { RequestedCount = size, Page = page };
            query = query.Where(j => j.FacebookGroupId == criteria.FacebookGroupId)
                .Where(FacebookJobKeyword.Build(criteria.Keyword));
        }
        var rows = await query.Include(j => j.Locations).OrderByDescending(j => j.PostedDate).ThenBy(j => j.Id)
            .Skip((page - 1) * size).Take(size + 1).ToListAsync();
        return new JobSearchResponse { Jobs = rows.Take(size).Select(j => j.ToDto()).ToList(),
            RequestedCount = size, Page = page, HasMore = rows.Count > size, FacebookGroupId = criteria.FacebookGroupId };
    }

    public static string Source(SearchCriteriaDto criteria)
    {
        var sources = (criteria.Sources ?? Array.Empty<string>()).Select(s => s.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (sources.Length != 1 || (sources[0] != "facebook" && sources[0] != "vieclam24h"))
            throw new ArgumentException("Chọn đúng một nguồn Facebook hoặc Vieclam24h.");
        return sources[0];
    }

    public async Task<JobSearchResponse> StartAsync(SearchCriteriaDto criteria, string idempotencyKey, string ownerId, bool isAdmin)
    {
        if (!Guid.TryParse(idempotencyKey, out _)) throw new ArgumentException("Thiếu mã chống gửi lặp hợp lệ.");
        var source = Source(criteria);
        criteria.Keyword = (criteria.Keyword ?? "").Trim();
        if (source == "vieclam24h" && criteria.Keyword.Length == 0) throw new ArgumentException("Nhập từ khóa việc làm.");
        var cap = int.TryParse(Environment.GetEnvironmentVariable("SCRAPE_MAX_POSTS"), out var max) ? Math.Clamp(max, 1, 500) : 500;
        if (criteria.MaxJobs < 1 || criteria.MaxJobs > cap) throw new ArgumentException($"Giới hạn hiện tại: 1–{cap} bài/lượt.");
        criteria.Page = 1;
        criteria.ExcludedExternalIds = Array.Empty<string>();
        criteria.Location = string.IsNullOrWhiteSpace(criteria.Province) ? (criteria.Location ?? "").Trim()
            : string.IsNullOrWhiteSpace(criteria.District) ? criteria.Province.Trim() : $"{criteria.District.Trim()}, {criteria.Province.Trim()}";
        criteria.JobType = (criteria.JobType ?? "").Trim();
        criteria.Sources = new[] { source };
        
        var queue = Environment.GetEnvironmentVariable("SCRAPING_QUEUE_URL");
        if(string.IsNullOrWhiteSpace(queue) && serviceProvider == null)
            throw new InvalidOperationException("Dịch vụ cào chưa được cấu hình.");

        // Serialize admin scheduling across API instances; quota checks and insert are atomic.
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(763412901)");
        if (await db.AccountIdentities.AnyAsync(i => i.CognitoSub == ownerId))
            throw new ScrapeAccessException("Tài khoản vừa được liên kết. Hãy tải lại trang trước khi tiếp tục.");
        var previous = await db.ScrapeRuns.AsNoTracking().FirstOrDefaultAsync(r => r.OwnerId == ownerId && r.IdempotencyKey == idempotencyKey);
        if (previous != null) { await tx.CommitAsync(); return await StatusAsync(previous.Id,ownerId,isAdmin) ?? throw new InvalidOperationException(); }
        var now = DateTime.UtcNow;
        AppUser? requester = null;
        PlanPolicy? policy = null;
        if (!isAdmin)
        {
            requester = await db.AppUsers.SingleOrDefaultAsync(u => u.CognitoSub == ownerId);
            if(requester == null || requester.Status != AppUserStatus.Active) throw new ScrapeAccessException("Tài khoản không hợp lệ.");
            var subscription = await db.UserSubscriptions.AsNoTracking().SingleOrDefaultAsync(x=>x.AppUserId==requester.Id);
            policy = await db.PlanPolicies.AsNoTracking().SingleAsync(x=>x.Code=="Pro");
            if(!ProAccess.Active(subscription,now) || !policy.ScrapingEnabled) throw new ScrapeAccessException("Bạn cần gói Pro còn hiệu lực để cào dữ liệu.");
            if(criteria.MaxJobs > policy.PostsPerRun) throw new ScrapeAccessException($"Pro được cào tối đa {policy.PostsPerRun} bài/lượt.");
        }

        // Expire abandoned paid runs instead of holding the test UI forever. Never auto-recrawl.
        await db.ScrapeRuns.Where(r => r.OwnerId == ownerId && (r.Status == ScrapeRunStatus.Pending || r.Status == ScrapeRunStatus.Scraping || r.Status == ScrapeRunStatus.Processing)
            && (r.StartedAt ?? r.CreatedAt) < now.AddMinutes(-30))
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, ScrapeRunStatus.Failed)
                .SetProperty(r => r.CompletedAt, now).SetProperty(r => r.Message, "Lượt hết thời gian. Kiểm tra dữ liệu gốc hoặc Apify trước khi cào lại."));
        if (await db.ScrapeRuns.AnyAsync(r => r.OwnerId == ownerId && (r.Status == ScrapeRunStatus.Pending || r.Status == ScrapeRunStatus.Scraping || r.Status == ScrapeRunStatus.Processing)))
            throw new InvalidOperationException("Đang có lượt cào/xử lý. Chờ lượt hiện tại kết thúc trước khi cào tiếp.");
        string scope;
        if (source == "facebook")
        {
            FacebookGroup? group = null;
            if (criteria.FacebookGroupId.HasValue)
                group = await db.FacebookGroups.FindAsync(criteria.FacebookGroupId.Value)
                    ?? throw new ArgumentException("Nhóm không tồn tại.");
            if (group == null && string.IsNullOrWhiteSpace(criteria.FacebookGroupUrl)) throw new ArgumentException("Nhập URL nhóm Facebook.");
            var url = FacebookGroupScraper.NormalizeGroupUrl(group?.CanonicalUrl ?? criteria.FacebookGroupUrl);
            criteria.FacebookGroupUrl = url;
            _ = FacebookGroupScraper.BuildInput(FacebookScrapeInput.From(criteria), criteria.MaxJobs);
            var externalId = new Uri(url).Segments.Last().Trim('/');
            group ??= await db.FacebookGroups.FirstOrDefaultAsync(g => g.CanonicalUrl == url || (g.ExternalGroupId != null && g.ExternalGroupId == externalId));
            if (group == null)
            {
                var slug = new Uri(url).Segments.Last().Trim('/');
                group = new FacebookGroup { Id = Guid.NewGuid(), Name = slug, CanonicalUrl = url,
                    ExternalGroupId = slug.All(char.IsDigit) ? slug : null, CreatedAt = now };
                db.FacebookGroups.Add(group);
            }
            criteria.FacebookGroupId = group.Id;
            scope = "facebook:" + group.Id;
        }
        else
        {
            criteria.FacebookGroupId = null;
            scope = "vieclam24h:" + criteria.Keyword.ToLowerInvariant() + ":" + criteria.Location.ToLowerInvariant() + ":" + criteria.JobType.ToLowerInvariant();
        }
        if(source == "facebook" && requester != null && policy != null)
        {
            var day=ProAccess.Day(now);
            var groupId=criteria.FacebookGroupId!.Value;
            var used=db.FacebookGroupDailyUsages.Where(x=>x.AppUserId==requester.Id && x.UsageDay==day);
            var already=await used.AnyAsync(x=>x.FacebookGroupId==groupId);
            if(!ProAccess.WithinGroups(already,await used.CountAsync(),policy.FacebookGroupLimit))
                throw new ScrapeAccessException($"Đã dùng đủ {policy.FacebookGroupLimit} nhóm hôm nay. Hạn mức reset lúc 00:00 giờ Việt Nam.");
            if(!already) db.FacebookGroupDailyUsages.Add(new FacebookGroupDailyUsage {AppUserId=requester.Id,FacebookGroupId=groupId,UsageDay=day,CreatedAt=now});
        }
        criteria.RequestId = Guid.NewGuid();
        var run = new ScrapeRun { Id = criteria.RequestId.Value, Platform = source, FacebookGroupId = criteria.FacebookGroupId,
            OwnerId = ownerId, ScopeKey = scope, IdempotencyKey = idempotencyKey, CreatedAt = now,
            RequestedLimit = criteria.MaxJobs,
            CriteriaJson = source == "facebook"
                ? JsonSerializer.Serialize(FacebookScrapeInput.From(criteria))
                : JsonSerializer.Serialize(Vieclam24hScrapeInput.From(criteria)) };
        db.ScrapeRuns.Add(run);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        if (!string.IsNullOrWhiteSpace(queue))
        {
            try
            {
                await sqs.SendMessageAsync(new SendMessageRequest { QueueUrl = queue, MessageBody = JsonSerializer.Serialize(new ScrapeQueueMessage { RunId = run.Id }) });
            }
            catch
            {
                run.Status = ScrapeRunStatus.Failed; run.CompletedAt = DateTime.UtcNow;
                run.Message = "Không thể gửi yêu cầu cào. Chưa có kết quả mới.";
                await db.SaveChangesAsync();
            }
        }
        else if (serviceProvider != null)
        {
            // Chế độ Local: Chạy ngầm trực tiếp không cần SQS
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scopeService = serviceProvider.CreateScope();
                    var fetcher = scopeService.ServiceProvider.GetRequiredService<IDataFetcherService>();
                    await fetcher.ProcessScrapingRequestAsync(JsonSerializer.Serialize(new ScrapeQueueMessage { RunId = run.Id }));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Local Direct Scrape Error] {ex}");
                }
            });
        }
        else
        {
            run.Status = ScrapeRunStatus.Failed; run.CompletedAt = DateTime.UtcNow;
            run.Message = "Dịch vụ cào chưa được cấu hình.";
            await db.SaveChangesAsync();
        }

        return await StatusAsync(run.Id,ownerId,isAdmin) ?? throw new InvalidOperationException();
    }

    public async Task<JobSearchResponse> RetryAsync(Guid id, string ownerId, bool isAdmin)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(763412901)");
        if (await db.AccountIdentities.AnyAsync(i => i.CognitoSub == ownerId))
            throw new ScrapeAccessException("Tài khoản vừa được liên kết. Hãy tải lại trang trước khi tiếp tục.");
        var run = await db.ScrapeRuns.FindAsync(id) ?? throw new ArgumentException("Không tìm thấy lượt cào.");
        if (!isAdmin && run.OwnerId != ownerId) throw new ScrapeAccessException("Không có quyền truy cập lượt cào.");
        if (run.RawDataKey == null) throw new InvalidOperationException("Chưa có dữ liệu gốc để xử lý lại.");
        if (run.Status is not (ScrapeRunStatus.Partial or ScrapeRunStatus.Failed)) throw new InvalidOperationException("Chỉ xử lý lại lượt đã kết thúc với lỗi.");
        if (await db.ScrapeRuns.AnyAsync(r => r.OwnerId == run.OwnerId && (r.Status == ScrapeRunStatus.Pending || r.Status == ScrapeRunStatus.Scraping || r.Status == ScrapeRunStatus.Processing)))
            throw new InvalidOperationException("Đang có lượt khác chạy.");
        run.Status = ScrapeRunStatus.Processing; run.CompletedAt = null; run.StartedAt = DateTime.UtcNow; run.Message = "Đang xử lý lại dữ liệu đã lưu; không gọi Apify.";
        await db.SaveChangesAsync(); await tx.CommitAsync();
        var message = JsonSerializer.Serialize(new ScrapeQueueMessage
        {
            RunId = run.Id, RawDataKey = run.RawDataKey, ScrapedAt = run.CreatedAt
        });

        var queue = Environment.GetEnvironmentVariable("AI_PROCESSING_QUEUE_URL");
        if (!string.IsNullOrWhiteSpace(queue))
        {
            try
            {
                await sqs.SendMessageAsync(new SendMessageRequest { QueueUrl = queue, MessageBody = message });
            }
            catch { run.Status = ScrapeRunStatus.Failed; run.CompletedAt = DateTime.UtcNow; run.Message = "Không thể gửi yêu cầu xử lý lại."; await db.SaveChangesAsync(); }
        }
        else if (serviceProvider != null)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scopeService = serviceProvider.CreateScope();
                    var processor = scopeService.ServiceProvider.GetRequiredService<ScrapeProcessingService>();
                    await processor.ProcessAsync(message);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Local Direct Retry Error] {ex}");
                }
            });
        }

        return await StatusAsync(id,ownerId,isAdmin) ?? throw new InvalidOperationException();
    }

    public async Task<JobSearchResponse?> StatusAsync(Guid id, string ownerId, bool isAdmin)
    {
        var run = await db.ScrapeRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && (isAdmin || r.OwnerId == ownerId));
        if (run == null) return null;
        var criteria = JsonSerializer.Deserialize<SearchCriteriaDto>(run.CriteriaJson) ?? new SearchCriteriaDto();
        criteria.Sources = [run.Platform];
        criteria.FacebookGroupId = run.FacebookGroupId ?? criteria.FacebookGroupId;
        if (run.Platform == "facebook") criteria.Keyword = criteria.FacebookSearchKeyword ?? "";
        var response = await ReadAsync(criteria);
        response.CanRetry = run.RawDataKey != null && run.Status is ScrapeRunStatus.Partial or ScrapeRunStatus.Failed;
        response.RequestId = id; response.Status = run.Status; response.Message = run.Message;
        response.FetchedCount = run.FetchedCount; response.InsertedCount = run.InsertedCount;
        response.UpdatedCount = run.UpdatedCount; response.UnchangedCount = run.UnchangedCount;
        response.RejectedCount = run.RejectedCount; response.FailedCount = run.FailedCount;
        return response;
    }
}
