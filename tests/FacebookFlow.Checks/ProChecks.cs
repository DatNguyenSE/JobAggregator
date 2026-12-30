using Amazon;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Accounts;
using JobAggregator.Application.Common;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

static class ProChecks
{
    static readonly DbContextOptions<AppDbContext> Options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=127.0.0.1;Port=55439;Database=postgres;Username=catalog_test").Options;
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;Console.WriteLine("PASS "+label);}
    static SearchCriteriaDto Input(Guid group,int count=20)=>new(){Sources=new[]{"facebook"},FacebookGroupId=group,MaxJobs=count};
    static async Task<bool> Denied(Func<Task> action){try{await action();return false;}catch(ScrapeAccessException){return true;}}
    public static async Task RunAsync()
    {
        Environment.SetEnvironmentVariable("SCRAPING_QUEUE_URL","https://example.invalid/pro");
        Environment.SetEnvironmentVariable("AI_PROCESSING_QUEUE_URL","https://example.invalid/ai");
        await using var db=new AppDbContext(Options);await db.Database.MigrateAsync();
        var now=DateTime.UtcNow;var user=new AppUser {CognitoSub=Guid.NewGuid().ToString()};
        var free=new AppUser {CognitoSub=Guid.NewGuid().ToString()};db.AddRange(user,free);
        db.UserSubscriptions.Add(new(){AppUserId=user.Id,PlanCode="Pro",ExpiresAt=now.AddDays(2)});
        var groups=Enumerable.Range(0,6).Select(_=>new FacebookGroup{Id=Guid.NewGuid(),Name="test",CanonicalUrl="https://www.facebook.com/groups/"+Guid.NewGuid()+"/",CreatedAt=now}).ToArray();db.AddRange(groups);await db.SaveChangesAsync();
        // These checks are about the group quota: the daily job quota (QUOTA-07) is raised so it never decides first.
        await db.PlanPolicies.Where(x=>x.Code=="Pro").ExecuteUpdateAsync(u=>u.SetProperty(x=>x.FacebookJobsPerDay,10000));
        var sqs=new FakeSqs();var runService=CatalogServices.Runs(db, sqs);
        Check(await Denied(()=>runService.StartAsync(Input(groups[0].Id),Guid.NewGuid().ToString(),free.CognitoSub,false)),"Free cannot crawl");
        Check(await Denied(()=>runService.StartAsync(Input(groups[0].Id,21),Guid.NewGuid().ToString(),user.CognitoSub,false)),"Reject 21 posts before queue");
        Check(!await db.FacebookGroupDailyUsages.AnyAsync(x=>x.AppUserId==user.Id),"Invalid request consumes no group");
        Check(await Denied(()=>runService.StartAsync(new(){Sources=new[]{"vieclam24h"},Keyword="sale",MaxJobs=1},Guid.NewGuid().ToString(),free.CognitoSub,false)),"Free cannot crawl Vieclam24h");
        Guid runId=Guid.Empty;
        for(var i=0;i<4;i++){
            var key=Guid.NewGuid().ToString();var result=await runService.StartAsync(Input(groups[i].Id),key,user.CognitoSub,false);runId=result.RequestId!.Value;
            if(i==0){var again=await runService.StartAsync(Input(groups[i].Id),key,user.CognitoSub,false);Check(again.RequestId==runId && sqs.Sends==1,"Same idempotency key does not queue twice");}
            await db.ScrapeRuns.Where(x=>x.Id==runId).ExecuteUpdateAsync(u=>u.SetProperty(x=>x.Status,"complete"));
        }
        Check(await db.FacebookGroupDailyUsages.CountAsync(x=>x.AppUserId==user.Id)==4,"Four distinct group slots");
        Check(await Denied(()=>runService.StartAsync(Input(groups[4].Id),Guid.NewGuid().ToString(),user.CognitoSub,false)),"Fifth group rejected");
        var repeat=await runService.StartAsync(Input(groups[0].Id),Guid.NewGuid().ToString(),user.CognitoSub,false);
        Check(await db.FacebookGroupDailyUsages.CountAsync(x=>x.AppUserId==user.Id)==4,"Same group uses no new slot");
        Check(await runService.StatusAsync(runId,free.CognitoSub,false)==null,"Other user's status hidden");
        Check(await Denied(()=>runService.RetryAsync(runId,free.CognitoSub,false)),"Other user's retry denied");
        Check(await runService.StatusAsync(runId,user.CognitoSub,false)!=null,"Owner reads status");
        Check(await runService.StatusAsync(runId,"admin",true)!=null,"Admin reads status");
        var boundary=new DateTime(2026,9,19,17,0,0,DateTimeKind.Utc);
        Check(ProAccess.Day(boundary.AddTicks(-1))==new DateOnly(2026,9,19)&&ProAccess.Day(boundary)==new DateOnly(2026,9,20),"Vietnam midnight boundary");
        Check(ProAccess.ResetAt(boundary.AddTicks(-1))==boundary,"Reset instant is UTC+7 midnight");
        Check(!ProAccess.Active(new(){PlanCode="Pro",ExpiresAt=now},now),"Expiry exclusive");
        await db.ScrapeRuns.Where(x=>x.OwnerId==user.CognitoSub).ExecuteUpdateAsync(u=>u.SetProperty(x=>x.Status,"complete"));
        await db.FacebookGroupDailyUsages.Where(x=>x.AppUserId==user.Id&&x.FacebookGroupId==groups[3].Id).ExecuteDeleteAsync();
        async Task<bool> Concurrent(Guid group){await using var context=new AppDbContext(Options);try{await CatalogServices.Runs(context, sqs).StartAsync(Input(group),Guid.NewGuid().ToString(),user.CognitoSub,false);return true;}catch(InvalidOperationException){return false;}catch(ScrapeAccessException){return false;}}
        var results=await Task.WhenAll(Concurrent(groups[4].Id),Concurrent(groups[5].Id));
        Check(results.Count(x=>x)==1&&await db.FacebookGroupDailyUsages.CountAsync(x=>x.AppUserId==user.Id)==4,"Concurrent last-slot requests cannot exceed quota");
        await db.ScrapeRuns.Where(x=>x.OwnerId==user.CognitoSub).ExecuteUpdateAsync(u=>u.SetProperty(x=>x.Status,"complete"));
        await db.UserSubscriptions.Where(x=>x.AppUserId==user.Id).ExecuteUpdateAsync(u=>u.SetProperty(x=>x.ExpiresAt,DateTime.UtcNow.AddMinutes(-1)));
        Check(await Denied(()=>runService.StartAsync(Input(groups[0].Id),Guid.NewGuid().ToString(),user.CognitoSub,false)),"Expired Pro rejected at scheduling");
        await db.UserSubscriptions.Where(x=>x.AppUserId==user.Id).ExecuteUpdateAsync(u=>u.SetProperty(x=>x.ExpiresAt,DateTime.UtcNow.AddDays(1)));
        await db.PlanPolicies.Where(x=>x.Code=="Pro").ExecuteUpdateAsync(u=>u.SetProperty(x=>x.PostsPerRun,5));
        Check(await Denied(()=>runService.StartAsync(Input(groups[0].Id,6),Guid.NewGuid().ToString(),user.CognitoSub,false)),"Updated policy applies without deploy");
        await db.PlanPolicies.Where(x=>x.Code=="Pro").ExecuteUpdateAsync(u=>u.SetProperty(x=>x.PostsPerRun,20));
        await db.FacebookGroupDailyUsages.Where(x=>x.AppUserId==user.Id).ExecuteUpdateAsync(u=>u.SetProperty(x=>x.UsageDay,ProAccess.Day(now).AddDays(-1)));
        var tomorrow=await runService.StartAsync(Input(groups[4].Id),Guid.NewGuid().ToString(),user.CognitoSub,false);
        Check(tomorrow.RequestId.HasValue && await db.FacebookGroupDailyUsages.CountAsync(x=>x.AppUserId==user.Id&&x.UsageDay==ProAccess.Day(now))==1,"Previous day's slots do not count today");
        await db.PlanPolicies.Where(x=>x.Code=="Pro").ExecuteUpdateAsync(u=>u.SetProperty(x=>x.FacebookJobsPerDay,100));
        Console.WriteLine($"PASS: {checks} Pro PostgreSQL checks; fake SQS, no Apify/AI calls.");
    }
    sealed class FakeSqs():AmazonSQSClient(new AnonymousAWSCredentials(),RegionEndpoint.APSoutheast1){public int Sends;public override Task<SendMessageResponse> SendMessageAsync(SendMessageRequest request,CancellationToken cancellationToken=default){Interlocked.Increment(ref Sends);return Task.FromResult(new SendMessageResponse());}}
}
