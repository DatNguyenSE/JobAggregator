using JobAggregator.Application;
using JobAggregator.Application.Accounts;
using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure;
using JobAggregator.Presentation;
using JobAggregator.Presentation.Apply;
using JobAggregator.Presentation.Auth;
using JobAggregator.Presentation.Configuration;
using JobAggregator.Presentation.Http;
using JobAggregator.Presentation.Jobs;
using JobAggregator.Presentation.Swagger;
using JobAggregator.Presentation.Telemetry;

// The AI Processor on Fargate (prod) runs this assembly with one argument; the Lambda functions pass none.
if (args is [ProcessingWorker.Command])
{
    Environment.ExitCode = await ProcessingWorker.RunAsync(Environment.GetEnvironmentVariable, Console.Out);
    return;
}

var builder = WebApplication.CreateBuilder(args);

// On AWS: database, Apify, Gmail and origin secrets read from Secrets Manager at start (ARNs in environment variables).
builder.Configuration.AddRuntimeSecrets();
// Traces and logs over OTLP (Grafana Tempo and Loki). Registers nothing unless OTEL_EXPORTER_OTLP_ENDPOINT is set.
builder.Services.AddTelemetry(builder.Configuration, serviceName: "job-aggregator-api", webApi: true);
builder.Services.AddAWSLambdaHosting(LambdaEventSource.RestApi);
builder.Services.AddBrowserCors(builder.Configuration);
// Composition root: the use cases (Application) and what they run on (Infrastructure: PostgreSQL, AWS, the
// scrape sources, Google).
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCognitoAuthentication(builder.Configuration);
// The account services reach Cognito only through these two interfaces of the business logic.
builder.Services.AddScoped<IIdentityDirectory, CognitoIdentityDirectory>();
builder.Services.AddSingleton<ILoginProofValidator, IdentityProofValidator>();
builder.Services.AddApiDocumentation();

// Apply by email: the Google OAuth client (section Gmail). A developer machine without KMS or a CV bucket protects
// Gmail tokens with a local key and keeps CVs on disk; on AWS neither fallback is registered.
builder.Services.AddSingleton(builder.Configuration.GetSection("Gmail").Get<GmailOptions>() ?? new GmailOptions());
if (DevelopmentTokenProtector.IsNeeded(builder.Environment))
{
    builder.Services.AddDataProtection();
    builder.Services.AddScoped<ITokenProtector, DevelopmentTokenProtector>();
}
if (LocalCvStorage.IsNeeded(builder.Environment))
{
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICvStorage, LocalCvStorage>();
}

var app = builder.Build();

// The order matters: errors, then the CloudFront check and CORS, then who the caller is, then whether the
// account may still be used.
app.UseApiExceptionHandler();
// Behind CloudFront: refuse requests that did not come through it (no-op when no origin secret is configured).
app.UseOriginVerification(app.Configuration);
app.UseCors(BrowserCors.PolicyName);
if (app.Environment.IsDevelopment())
{
    app.UseApiDocumentation();
    app.UseDevelopmentAuth();
}
app.UseAuthentication();
app.UseAccountIdentity();
app.UseAuthorization();
app.UseAccountStatus();

app.MapPlanAdmin();
app.MapCatalogSettingsAdmin();
app.MapCurrentUser();
app.MapAccountSecurity();
app.MapUserProfile();
app.MapApplyByEmail();
app.MapJobEndpoints();
app.MapDevelopmentEndpoints();

app.Run();
