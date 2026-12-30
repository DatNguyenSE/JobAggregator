using Amazon.SQS;
using JobAggregator.Application.Catalog;
using JobAggregator.Application.Scraping;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Infrastructure.Persistence.Repositories;
using JobAggregator.Infrastructure.Messaging;

/// <summary>
/// Builds the services on one DbContext, wired the way the application's container wires them: every repository
/// and the unit of work share that context.
/// </summary>
static class CatalogServices
{
    public static JobSearchService Search(AppDbContext db) => new(new JobPostRepository(db), Statuses(db));

    public static JobUserStatusService Statuses(AppDbContext db) =>
        new(new AccountRepository(db), new JobPostRepository(db), new UserJobRepository(db));

    public static FacebookGroupService Groups(AppDbContext db) =>
        new(new FacebookGroupRepository(db), new ScrapeQuotaRepository(db), new EfUnitOfWork(db));

    public static ScrapeHistoryService History(AppDbContext db) => new(new ScrapeRunRepository(db), new UserJobRepository(db));

    public static ScrapeRunFinisher Finisher(AppDbContext db) =>
        new(new ScrapeRunRepository(db), new FacebookGroupRepository(db), new EfUnitOfWork(db));

    /// <param name="provider">Only for a run without a queue: the fetch step then runs in this process.</param>
    public static ScrapeRunService Runs(AppDbContext db, IAmazonSQS sqs, IServiceProvider? provider = null) =>
        new(new ScrapeRunRepository(db), new AccountRepository(db), new PlanPolicyRepository(db),
            new ScrapeQuotaRepository(db), new CatalogSettingsRepository(db), new EfUnitOfWork(db), new SqsMessageQueue(sqs), Search(db), Groups(db),
            provider);
}
