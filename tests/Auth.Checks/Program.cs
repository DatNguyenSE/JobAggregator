using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using JobAggregator.Presentation.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

const string issuer = "https://cognito-idp.ap-southeast-1.amazonaws.com/test-pool";
const string clientId = "test-client";
using var rsa = RSA.Create(2048);
var key = new RsaSecurityKey(rsa) { KeyId = "test-key" };
var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.WebHost.UseTestServer();
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> {
    ["Cognito:Issuer"] = issuer, ["Cognito:ClientId"] = clientId
});
builder.Services.AddCognitoAuthentication(builder.Configuration);
builder.Services.AddBrowserCors(builder.Configuration);
builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options => {
    var metadata = new OpenIdConnectConfiguration { Issuer = issuer };
    metadata.SigningKeys.Add(key);
    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(metadata);
});
await using var app = builder.Build();
app.UseRouting();
app.UseCors(BrowserCors.PolicyName);
app.UseAuthentication(); app.UseAuthorization();
app.MapGet("/private", () => "ok").RequireAuthorization();
app.MapPost("/admin", () => "ok").RequireAuthorization("Admin");
// Shaped like PUT /api/jobs/{id}/status: any signed-in user, no admin role.
app.MapPut("/jobs/{id:guid}/status", (Guid id) => "ok").RequireAuthorization();
await app.StartAsync();
using var http = app.GetTestClient();
string Token(string use = "access", string appId = clientId, string iss = issuer,
    bool admin = false, bool expired = false, bool noSub = false, SecurityKey? signingKey = null)
{
    var claims = new List<Claim> { new("token_use", use), new("client_id", appId) };
    if (!noSub) claims.Add(new("sub", "660da141-173e-46f0-b2d6-3752f2c1c680"));
    if (admin) claims.Add(new("cognito:groups", "Admin"));
    return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(iss, "ignored-id-audience", claims,
        DateTime.UtcNow.AddHours(-2), expired ? DateTime.UtcNow.AddMinutes(-2) : DateTime.UtcNow.AddMinutes(5),
        new SigningCredentials(signingKey ?? key, SecurityAlgorithms.RsaSha256)));
}
var checks = 0;
async Task Check(string name, string? token, string path, HttpStatusCode expected)
{
    using var request = new HttpRequestMessage(path == "/admin" ? HttpMethod.Post : HttpMethod.Get, path);
    if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    using var result = await http.SendAsync(request);
    if (result.StatusCode != expected) throw new Exception($"{name}: {result.StatusCode}, expected {expected}");
    checks++;
}
await Check("anonymous denied", null, "/private", HttpStatusCode.Unauthorized);
await Check("access accepted", Token(), "/private", HttpStatusCode.OK);
await Check("ID token denied", Token(use: "id"), "/private", HttpStatusCode.Unauthorized);
await Check("other app denied", Token(appId: "other"), "/private", HttpStatusCode.Unauthorized);
await Check("other pool denied", Token(iss: "https://other.example"), "/private", HttpStatusCode.Unauthorized);
await Check("expired denied", Token(expired: true), "/private", HttpStatusCode.Unauthorized);
await Check("missing subject denied", Token(noSub: true), "/private", HttpStatusCode.Unauthorized);
await Check("user cannot scrape", Token(), "/admin", HttpStatusCode.Forbidden);
await Check("admin accepted", Token(admin: true), "/admin", HttpStatusCode.OK);
using var otherRsa = RSA.Create(2048);
await Check("forged signature denied", Token(signingKey: new RsaSecurityKey(otherRsa) { KeyId = "test-key" }), "/private", HttpStatusCode.Unauthorized);
async Task Preflight(string origin, bool allowed)
{
    using var request = new HttpRequestMessage(HttpMethod.Options, "/admin");
    request.Headers.Add("Origin", origin);
    request.Headers.Add("Access-Control-Request-Method", "POST");
    request.Headers.Add("Access-Control-Request-Headers", "authorization,idempotency-key,content-type");
    using var response = await http.SendAsync(request);
    var accepted = response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values)
        && values.Single() == origin;
    if (accepted != allowed) throw new Exception($"Unexpected CORS result for {origin}");
    if (allowed && response.StatusCode != HttpStatusCode.NoContent)
        throw new Exception("Browser preflight must work without a token.");
    if (allowed && (!response.Headers.TryGetValues("Access-Control-Allow-Headers", out var headers)
        || !string.Join(",", headers).Contains("idempotency-key", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("CORS must allow scrape idempotency header.");
    checks++;
}
await Preflight("http://localhost:4200", true);
await Preflight("https://untrusted.example", false);
await Preflight("http://localhost:4201", false);
async Task MarkJob(string name, string? token, HttpStatusCode expected)
{
    using var request = new HttpRequestMessage(HttpMethod.Put, $"/jobs/{Guid.NewGuid()}/status")
    { Content = new StringContent("{\"status\":\"applied\"}", System.Text.Encoding.UTF8, "application/json") };
    if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    using var result = await http.SendAsync(request);
    if (result.StatusCode != expected) throw new Exception($"{name}: {result.StatusCode}, expected {expected}");
    checks++;
}
await MarkJob("anonymous cannot mark a job", null, HttpStatusCode.Unauthorized);
await MarkJob("ID token cannot mark a job", Token(use: "id"), HttpStatusCode.Unauthorized);
await MarkJob("signed-in user without admin role can mark a job", Token(), HttpStatusCode.OK);
using (var request = new HttpRequestMessage(HttpMethod.Options, $"/jobs/{Guid.NewGuid()}/status"))
{
    request.Headers.Add("Origin", "http://localhost:4200");
    request.Headers.Add("Access-Control-Request-Method", "PUT");
    request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
    using var response = await http.SendAsync(request);
    if (response.StatusCode != HttpStatusCode.NoContent
        || !response.Headers.TryGetValues("Access-Control-Allow-Methods", out var methods)
        || !string.Join(",", methods).Contains("PUT", StringComparison.OrdinalIgnoreCase))
        throw new Exception("Browser preflight must allow PUT for marking a job.");
    checks++;
}
using (var request = new HttpRequestMessage(HttpMethod.Get, "/private"))
{
    request.Headers.Add("Origin", "http://localhost:4200");
    using var response = await http.SendAsync(request);
    if (response.StatusCode != HttpStatusCode.Unauthorized
        || !response.Headers.Contains("Access-Control-Allow-Origin"))
        throw new Exception("Browser must receive readable 401 responses.");
    checks++;
}
// Origin verification: behind CloudFront the API answers only requests that carry the shared header.
{
    var originBuilder = WebApplication.CreateBuilder();
    originBuilder.Logging.ClearProviders();
    originBuilder.WebHost.UseTestServer();
    originBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> {
        [JobAggregator.Presentation.Auth.OriginVerification.ConfigurationKey] = "origin-secret"
    });
    await using var originApp = originBuilder.Build();
    originApp.UseOriginVerification(originApp.Configuration);
    originApp.MapGet("/ping", () => "pong");
    await originApp.StartAsync();
    using var originHttp = originApp.GetTestClient();
    async Task Origin(string name, string? header, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ping");
        if (header is not null) request.Headers.Add(JobAggregator.Presentation.Auth.OriginVerification.HeaderName, header);
        using var response = await originHttp.SendAsync(request);
        if (response.StatusCode != expected) throw new Exception($"{name}: expected {expected}, got {response.StatusCode}.");
        checks++;
    }
    await Origin("request without the CloudFront header is refused", null, HttpStatusCode.Forbidden);
    await Origin("request with a wrong header is refused", "guess", HttpStatusCode.Forbidden);
    await Origin("request through CloudFront passes", "origin-secret", HttpStatusCode.OK);
}
// Runtime secrets: secret JSON is mapped to configuration keys; nothing is read when no variable is set.
{
    var secrets = new Dictionary<string, string>
    {
        ["db"] = """{"host":"db.internal","port":5432,"dbname":"jobaggregator","username":"jobagg_app","password":"p@ss"}""",
        ["apify"] = """{"APIFY_API_KEY":"apify-token"}""",
        ["gmail"] = """{"client_id":"id","client_secret":"secret"}""",
    };
    var environment = new Dictionary<string, string?>
    {
        [JobAggregator.Presentation.Configuration.RuntimeSecrets.DatabaseSecretVariable] = "db",
        [JobAggregator.Presentation.Configuration.RuntimeSecrets.ApifySecretVariable] = "apify",
        [JobAggregator.Presentation.Configuration.RuntimeSecrets.GmailSecretVariable] = "gmail",
    };
    var loaded = JobAggregator.Presentation.Configuration.RuntimeSecrets.Load(name => environment.GetValueOrDefault(name), id => secrets[id]);
    var connection = new Npgsql.NpgsqlConnectionStringBuilder(loaded["DB_CONNECTION_STRING"]);
    if (connection.Host != "db.internal" || connection.Database != "jobaggregator" || connection.Username != "jobagg_app" ||
        connection.Password != "p@ss" || connection.SslMode != Npgsql.SslMode.Require || connection.MaxPoolSize != 5)
        throw new Exception("An RDS-format secret must become a TLS connection string with a small pool.");
    checks++;
    if (loaded["APIFY_API_KEY"] != "apify-token" || loaded["Gmail:ClientId"] != "id" || loaded["Gmail:ClientSecret"] != "secret" ||
        loaded.ContainsKey(JobAggregator.Presentation.Auth.OriginVerification.ConfigurationKey))
        throw new Exception("Each configured secret maps to its configuration keys, and only those.");
    checks++;
    using var legacy = System.Text.Json.JsonDocument.Parse("""{"DB_CONNECTION_STRING":"Host=old;Database=x"}""");
    if (JobAggregator.Presentation.Configuration.RuntimeSecrets.DatabaseConnectionString(legacy.RootElement) != "Host=old;Database=x")
        throw new Exception("A legacy secret keeps its full connection string.");
    checks++;
    if (JobAggregator.Presentation.Configuration.RuntimeSecrets.Load(_ => null, _ => throw new Exception("must not read")).Count != 0)
        throw new Exception("Without secret variables nothing is read from Secrets Manager.");
    checks++;
}
Console.WriteLine($"PASS: {checks} JWT, authorization, CORS, origin and runtime secret checks. No AWS or database calls.");
