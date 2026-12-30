using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Mappings;
using JobAggregator.Application.Catalog;
using JobAggregator.Application.Catalog.Matching;
using JobAggregator.Application.Catalog.Search;
using JobAggregator.Application.Common;
using JobAggregator.Application.Scraping;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Locations;
using JobAggregator.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Infrastructure.Scraping;

/// <summary>
/// Reads Vieclam24h search results. The site is a Next.js app: every page carries its data as JSON in a
/// <c>__NEXT_DATA__</c> script, so the scraper reads that JSON instead of parsing the HTML around it.
/// A list page gives the facts that decide whether a job is wanted (deadline, experience, seniority);
/// only a wanted job costs a request for its detail page. Nothing is written to the database here.
/// </summary>
public sealed class ViecLam24hScraper
{
    private const string SiteUrl = "https://vieclam24h.vn/";
    private const string NationwideSearchPath = "tim-kiem-viec-lam-nhanh";

    private const string ExternalIdPrefix = "vieclam24h_";
    private const string PayloadKind = "vieclam24h-jobs";

    // The site answers a default .NET client with an error page, so the scraper presents itself as a desktop browser.
    private const string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(25);

    /// <summary>Text stored when the source states no gender, age or experience requirement.</summary>
    private const string NotRequired = "Không yêu cầu";
    private const string DateFormat = "yyyy-MM-dd";

    private static readonly Regex NextData = new(
        @"<script id=""__NEXT_DATA__"" type=""application/json"">(.+?)</script>",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private readonly ILogger _logger;
    private readonly HttpClient? _client;

    /// <param name="client">A client to use instead of the scraper's own (tests); it is not disposed here.</param>
    public ViecLam24hScraper(ILogger<ViecLam24hScraper>? logger = null, HttpClient? client = null)
    {
        _logger = logger ?? NullLogger<ViecLam24hScraper>.Instance;
        _client = client;
    }

    /// <summary>
    /// Reads list pages until <paramref name="maxJobs"/> wanted jobs are found or the selector stops, and returns
    /// the jobs with the read statistics as JSON (the payload <c>Vieclam24hScrapeWorkflow</c> processes).
    /// </summary>
    public async Task<string> ScrapeJobsAsJsonAsync(Vieclam24hScrapeInput criteria, int maxJobs)
    {
        // "string" is the sample value Swagger sends for an untouched text field; it is not a job type.
        if (string.Equals(criteria.JobType, "string", StringComparison.OrdinalIgnoreCase))
            criteria = criteria with { JobType = string.Empty };

        var keyword = criteria.Keyword ?? "";
        var targetUrl = BuildSearchUrl(keyword, criteria.Location ?? "");
        _logger.LogInformation("Vieclam24h scrape started for keyword {Keyword} at {Url}", keyword, targetUrl);

        var client = _client ?? CreateClient();
        try
        {
            var jobs = new List<JobPostDto>();
            var selector = new Vieclam24hSelector(maxJobs, DateTime.UtcNow, criteria.ExperienceLevels, criteria.SeniorityLevels);
            await foreach (var item in ReadSearchItemsAsync(client, targetUrl, selector))
            {
                var externalId = ExternalIdPrefix + item.GetProperty("id").GetRawText();
                if (criteria.ExcludedExternalIds.Contains(externalId)) continue;

                // Facts from the list item decide whether the detail page is worth fetching.
                var facts = ReadFacts(item, externalId);
                var decision = selector.Offer(facts);
                if (decision == Vieclam24hDecision.Stop) break;
                if (decision != Vieclam24hDecision.Take) continue;

                var job = ReadListItem(item, facts);
                await AddDetailAsync(client, job);
                if (!MatchesCriteria(job, criteria))
                {
                    // Taken on its list facts, but the full job does not match: give the slot back and keep reading.
                    selector.Release();
                    continue;
                }
                jobs.Add(job);
            }

            return JsonSerializer.Serialize(new
            {
                Kind = PayloadKind,
                Jobs = jobs,
                selector.ItemsRead,
                selector.SkippedExpired,
                selector.SkippedExperience,
                selector.SkippedOutOfCriteria,
                selector.PagesRead,
                Hint = selector.StopHint
            });
        }
        finally
        {
            if (_client is null) client.Dispose();
        }
    }

    /// <summary>The "-d237.html" / "-p73.html" id a list URL asks for, or null for the nationwide search.</summary>
    public static string? LocationMarker(string url) =>
        Regex.Match(url, @"-([dp]\d+)\.html", RegexOptions.IgnoreCase) is { Success: true } m
            ? "-" + m.Groups[1].Value.ToLowerInvariant() + ".html" : null;

    /// <summary>
    /// True when the page is the area that was asked for: its canonical link ends with the same id.
    /// Vieclam24h reads only that id, and an unknown id still returns 200 with another page and no canonical
    /// link, so without this check a wrong id would scrape the wrong area with no error.
    /// </summary>
    public static bool PageMatchesLocation(string html, string marker)
    {
        var canonical = Regex.Match(html, @"<link[^>]+rel=""canonical""[^>]+href=""([^""]+)""", RegexOptions.IgnoreCase);
        if (!canonical.Success) canonical = Regex.Match(html, @"<link[^>]+href=""([^""]+)""[^>]+rel=""canonical""", RegexOptions.IgnoreCase);
        return canonical.Success && canonical.Groups[1].Value.Split('?')[0].EndsWith(marker, StringComparison.OrdinalIgnoreCase);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = RequestTimeout };
        client.DefaultRequestHeaders.Add("User-Agent", BrowserUserAgent);
        return client;
    }

    // ── Search URL ───────────────────────────────────────────────────────────

    /// <summary>
    /// The list URL of an area: a district page (/viec-lam-thi-xa-chau-doc-an-giang-d2.html), a province page
    /// (/viec-lam-an-giang-p129.html), or the nationwide search when the location is empty or unknown.
    /// </summary>
    private string BuildSearchUrl(string keyword, string location)
    {
        var (provinceId, districtPath) = FindLocation(location);
        var path = !string.IsNullOrEmpty(districtPath) ? districtPath
            : provinceId > 0 ? LocationCatalog.Vieclam24hProvincePath(provinceId)
            : NationwideSearchPath;
        return $"{SiteUrl}{path}?q={Uri.EscapeDataString(keyword)}";
    }

    /// <summary>
    /// The site's province id and, when a district is given and known, its URL path.
    /// <paramref name="location"/> is "Province" or "District, Province".
    /// </summary>
    private (int ProvinceId, string DistrictPath) FindLocation(string location)
    {
        if (string.IsNullOrWhiteSpace(location)) return (0, "");

        var parts = location.Split(',');
        var provincePart = parts.Length >= 2 ? parts[1].Trim() : parts[0].Trim();
        var districtPart = parts.Length >= 2 ? parts[0].Trim() : "";

        var provinceId = FindProvinceId(provincePart);
        if (provinceId == 0)
            _logger.LogWarning("Vieclam24h: unknown province {Province}; searching nationwide", provincePart);

        var districtPath = "";
        if (!string.IsNullOrEmpty(districtPart))
        {
            var districtName = Regex.Replace(districtPart, @"^(?:Thành phố|Thị xã|Huyện|Quận)\s+", "", RegexOptions.IgnoreCase).Trim();
            // The district inside the chosen province wins; a bare name falls back to the first province that has it.
            if (LocationCatalog.FindDistrict(provinceId, districtPart, districtName) is { } found)
                districtPath = LocationCatalog.Vieclam24hDistrictPath(found.Province, found.District);
            if (string.IsNullOrEmpty(districtPath))
                _logger.LogWarning("Vieclam24h: no page for district {District}; searching the whole province {ProvinceId}",
                    districtPart, provinceId);
        }
        return (provinceId, districtPath);
    }

    /// <summary>Exact name first, then the name without its "Tỉnh"/"Thành phố" prefix, then a loose match. 0 when unknown.</summary>
    private static int FindProvinceId(string province)
    {
        if (LocationCatalog.Vieclam24hProvinceIds.TryGetValue(province, out var exact)) return exact;

        var bare = Regex.Replace(province, @"^(?:Thành phố|Tỉnh|TP\.?)\s*", "", RegexOptions.IgnoreCase).Trim();
        if (LocationCatalog.Vieclam24hProvinceIds.TryGetValue(bare, out var withoutPrefix)) return withoutPrefix;

        foreach (var (name, id) in LocationCatalog.Vieclam24hProvinceIds)
        {
            if (province.Contains(name, StringComparison.OrdinalIgnoreCase) ||
                name.Contains(province, StringComparison.OrdinalIgnoreCase) ||
                bare.Contains(name, StringComparison.OrdinalIgnoreCase))
                return id;
        }
        return 0;
    }

    // ── List pages ───────────────────────────────────────────────────────────

    /// <summary>The items of each list page, in order, without repeats. Stops when a page adds nothing new.</summary>
    private async IAsyncEnumerable<JsonElement> ReadSearchItemsAsync(HttpClient client, string targetUrl, Vieclam24hSelector selector)
    {
        var marker = LocationMarker(targetUrl);
        var seen = new HashSet<string>();
        // The selector caps the number of pages so one run fits the time budget of the fetch function.
        for (var page = 1; selector.BeginPage(); page++)
        {
            var html = await client.GetStringAsync(page == 1 ? targetUrl : $"{targetUrl}&page={page}");
            var match = NextData.Match(html);
            if (!match.Success) throw new InvalidOperationException("ViecLam24h thiếu __NEXT_DATA__.");
            if (page == 1 && marker != null && !PageMatchesLocation(html, marker))
                _logger.LogWarning(
                    "Vieclam24h returned a page that is not the requested area ({Marker}); its province or district ids may have changed. URL: {Url}",
                    marker, targetUrl);

            using var document = JsonDocument.Parse(match.Groups[1].Value);
            if (!document.RootElement.TryGetProperty("props", out var props) ||
                !props.TryGetProperty("initialState", out var state) || !state.TryGetProperty("api", out var api) ||
                !api.TryGetProperty("getJobList", out var list) || !list.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("ViecLam24h thay đổi cấu trúc danh sách công việc.");

            var added = 0;
            foreach (var item in items.EnumerateArray())
            {
                if (!item.TryGetProperty("id", out var id) || !seen.Add(id.ToString())) continue;
                added++;
                yield return item.Clone();
            }
            if (added == 0)
            {
                selector.MarkSourceExhausted();
                yield break;
            }
        }
    }

    private static Vieclam24hItemFacts ReadFacts(JsonElement item, string externalId)
    {
        // resume_apply_expired is the application deadline as Unix seconds.
        DateTime? expiresAt = Long(item, "resume_apply_expired") is { } seconds ? JobExpiry.FromUnixSeconds(seconds) : null;
        var experienceLevel = Int(item, "experience_range") is { } experienceCode
            ? ExperienceLevels.FromVieclam24hCode(experienceCode) : null;
        var seniorityLevel = Int(item, "working_method") is { } workMethod
            ? SeniorityLevels.FromVieclam24hWorkMethod(workMethod) : null;
        return new Vieclam24hItemFacts(externalId, expiresAt, experienceLevel, seniorityLevel);
    }

    /// <summary>Everything a list item says about a job. The description comes later, from the detail page.</summary>
    private static JobPostDto ReadListItem(JsonElement item, Vieclam24hItemFacts facts)
    {
        var employer = Object(item, "employer_info");
        var locations = ReadLocations(item);
        return new JobPostDto
        {
            Title = Text(item, "title"),
            EmployerName = employer is { } info ? Text(info, "name") : "",
            // employer_info.logo is a CDN URL, or null when the employer never uploaded one.
            EmployerLogoUrl = employer is { } logoOwner && logoOwner.TryGetProperty("logo", out var logo) &&
                logo.ValueKind == JsonValueKind.String ? EmployerLogo.Sanitize(logo.GetString()) : null,
            SalaryInfo = $"{Raw(item, "salary_min")} - {Raw(item, "salary_max")} VNĐ",
            Locations = locations,
            Location = string.Join("; ", locations.Select(location =>
                string.Join(", ", new[] { location.District, location.Province }.Where(part => !string.IsNullOrWhiteSpace(part))))),
            Requirements = HtmlText.ToPlainText(ReadRequirement(item)),
            Platform = Platforms.Vieclam24h,
            ExternalId = facts.ExternalId,
            SourceUrl = BuildDetailUrl(item),
            PostedDate = ReadPostedDate(item),
            Gender = Raw(item, "gender") switch { "1" => "Nam", "2" => "Nữ", _ => NotRequired },
            Vacancies = Int(item, "vacancy_quantity"),
            WorkingFormat = Raw(item, "working_method") switch { "2" => "Bán thời gian", "3" => "Thực tập", _ => "Toàn thời gian" },
            // The list only says whether there is an age limit; the detail page carries the range itself.
            AgeRequirement = item.TryGetProperty("age_range", out var age) && age.GetRawText() != "0"
                ? "Có giới hạn độ tuổi" : NotRequired,
            Experience = ExperienceText(Raw(item, "experience_range")),
            Occupations = OccupationCatalog.Normalize(ReadOccupations(item)),
            Industry = ReadIndustry(item),
            ExpiresAt = facts.ExpiresAtUtc,
            ExperienceLevel = facts.ExperienceLevel,
            SeniorityLevel = facts.SeniorityLevel
        };
    }

    /// <summary>The work places of a job: the structured "places" list, or the single contact address.</summary>
    private static List<JobLocationDto> ReadLocations(JsonElement item)
    {
        var locations = new List<JobLocationDto>();
        // "places" is an array, or a string that holds the same array as JSON.
        if (item.TryGetProperty("places", out var places) && places.ValueKind is JsonValueKind.String or JsonValueKind.Array)
        {
            try
            {
                using var document = JsonDocument.Parse(places.ValueKind == JsonValueKind.String ? places.GetString() ?? "[]" : places.GetRawText());
                foreach (var place in document.RootElement.EnumerateArray())
                {
                    var province = place.TryGetProperty("province_id", out var provinceId) && int.TryParse(provinceId.ToString(), out var p)
                        ? LocationCatalog.ProvinceNameById.GetValueOrDefault(p) : null;
                    var district = place.TryGetProperty("district_id", out var districtId) && int.TryParse(districtId.ToString(), out var d)
                        ? LocationCatalog.DistrictNameById.GetValueOrDefault(d) : null;
                    var address = place.TryGetProperty("address", out var exact) ? exact.GetString() : null;
                    if (province != null || address != null)
                        locations.Add(new JobLocationDto { Province = province, District = district, ExactAddress = address });
                }
            }
            catch (Exception error) when (error is JsonException or InvalidOperationException)
            {
                // A malformed "places" value: the places read so far are kept, then the contact address applies.
            }
        }

        var fallbackAddress = Text(item, "contact_address");
        if (locations.Count == 0 && !string.IsNullOrWhiteSpace(fallbackAddress))
            locations.Add(new JobLocationDto { ExactAddress = fallbackAddress });
        return locations;
    }

    /// <summary>yyyy-MM-dd of the first timestamp the item carries: published, approved, then refreshed. Empty when none.</summary>
    private static string ReadPostedDate(JsonElement item)
    {
        foreach (var name in new[] { "published_at", "approved_at", "refresh_at" })
        {
            if (Long(item, name) is { } unixSeconds)
                return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime.ToString(DateFormat, CultureInfo.InvariantCulture);
        }
        return "";
    }

    /// <summary>The requirement HTML: other_requirement, or job_requirement when that one is empty.</summary>
    private static string ReadRequirement(JsonElement item)
    {
        var requirement = item.TryGetProperty("other_requirement", out var other) && other.ValueKind == JsonValueKind.String
            ? other.GetString() ?? "" : "";
        if (string.IsNullOrWhiteSpace(requirement) &&
            item.TryGetProperty("job_requirement", out var job) && job.ValueKind == JsonValueKind.String)
            requirement = job.GetString() ?? "";
        return requirement;
    }

    /// <summary>The public URL of a job: /viec-lam/{slug}-c{occupation}p{province}id{id}.html.</summary>
    private static string BuildDetailUrl(JsonElement item)
    {
        var occupation = FirstRaw(item, "occupation_ids_main") ?? "1";
        var province = FirstRaw(item, "province_ids") ?? "1";
        return $"{SiteUrl}viec-lam/{Text(item, "title_slug")}-c{occupation}p{province}id{Raw(item, "id")}.html";
    }

    /// <summary>Occupation labels of the shared catalog; ids the catalog does not know are skipped.</summary>
    private static List<string> ReadOccupations(JsonElement item)
    {
        var names = new List<string>();
        if (!item.TryGetProperty("occupation_ids_main", out var ids) || ids.ValueKind != JsonValueKind.Array) return names;
        foreach (var id in ids.EnumerateArray())
        {
            if (id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var key) && OccupationCatalog.TryName(key) is { } name)
                names.Add(name);
        }
        return names;
    }

    /// <summary>The employer's industry is published as a smart tag; Vieclam24h has no separate field for it.</summary>
    private static string? ReadIndustry(JsonElement item)
    {
        if (!item.TryGetProperty("smart_tags", out var tags) || tags.ValueKind != JsonValueKind.Array) return null;
        foreach (var tag in tags.EnumerateArray())
        {
            if (tag.ValueKind == JsonValueKind.Object &&
                tag.TryGetProperty("category", out var category) && category.ValueKind == JsonValueKind.String &&
                category.GetString() == "Industry" && tag.TryGetProperty("name", out var name))
                return name.ValueKind == JsonValueKind.String ? name.GetString() : null;
        }
        return null;
    }

    /// <summary>The site's experience_range code as the text shown on a job (also read back by ExperienceLevels).</summary>
    private static string ExperienceText(string code) => code switch
    {
        "1" => "Chưa có kinh nghiệm",
        "2" => "Dưới 1 năm",
        "3" => "1 năm",
        "4" => "2 năm",
        "5" => "3 năm",
        "6" => "4 năm",
        "7" => "5 năm",
        _ => NotRequired
    };

    // ── Detail page ──────────────────────────────────────────────────────────

    /// <summary>
    /// Adds what only the detail page has: the description, a fuller address and the age range. Best effort: the
    /// list item is already a usable job, so any failure here leaves it as it is.
    /// </summary>
    private async Task AddDetailAsync(HttpClient client, JobPostDto job)
    {
        try
        {
            var html = await client.GetStringAsync(job.SourceUrl);
            var match = NextData.Match(html);
            if (!match.Success) return;
            using var document = JsonDocument.Parse(match.Groups[1].Value);
            if (!TryFindDetail(document.RootElement, out var detail)) return;

            if (detail.TryGetProperty("description", out var description))
                job.JobInfo = HtmlText.ToPlainText(description.GetString());
            // A job with one unstructured address gets the fuller one from the detail page.
            if (detail.TryGetProperty("contact_address", out var address) && !string.IsNullOrEmpty(address.GetString()) &&
                job.Locations is [{ Province: null } only])
                only.ExactAddress = address.GetString();
            if (detail.TryGetProperty("age_range", out var age) && age.ValueKind == JsonValueKind.String &&
                !string.IsNullOrEmpty(age.GetString()))
                job.AgeRequirement = age.GetString()!;
        }
        catch (Exception error)
        {
            _logger.LogDebug("Vieclam24h: the detail page of {ExternalId} was not read ({ErrorType})",
                job.ExternalId, error.GetType().Name);
        }
    }

    /// <summary>The job detail lives under jobDetailHiddenContact or getJobDetail, depending on the page.</summary>
    private static bool TryFindDetail(JsonElement root, out JsonElement detail)
    {
        detail = default;
        if (!root.TryGetProperty("props", out var props) || !props.TryGetProperty("initialState", out var state) ||
            !state.TryGetProperty("api", out var api))
            return false;
        return (api.TryGetProperty("jobDetailHiddenContact", out var hidden) && hidden.TryGetProperty("data", out detail))
            || (api.TryGetProperty("getJobDetail", out var open) && open.TryGetProperty("data", out detail));
    }

    /// <summary>
    /// The site's search is loose, so the job is checked against the run's own criteria with the same rule the
    /// stored-job search uses (<see cref="JobSearchQuery"/>): keyword, area and job type.
    /// </summary>
    private static bool MatchesCriteria(JobPostDto job, Vieclam24hScrapeInput criteria)
    {
        var candidate = job.ToEntity(Guid.Empty);
        candidate.SearchKeyword = new SearchKeyword { Keyword = criteria.Keyword };
        return JobSearchQuery.Apply(new[] { candidate }.AsQueryable(),
            criteria.Keyword, criteria.Location, criteria.JobType, null, null).Any();
    }

    // ── JSON helpers ─────────────────────────────────────────────────────────

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";

    /// <summary>The value exactly as written in the JSON (a number keeps its digits), or "" when absent.</summary>
    private static string Raw(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetRawText() : "";

    private static int? Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number : null;

    private static long? Long(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number : null;

    private static JsonElement? Object(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    /// <summary>The first element of an array property as written in the JSON, or null when there is none.</summary>
    private static string? FirstRaw(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0
            ? value[0].GetRawText() : null;
}
