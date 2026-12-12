using JobAggregator.BusinessLogic.Services.Scraping;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Linq;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.DataAccess.Locations;

namespace JobAggregator.BusinessLogic.Services.Scrapers
{
    public class ViecLam24hScraper
    {
        private static (int provinceId, string districtUrlPath) FindLocationInfo(string location)
        {
            if (string.IsNullOrWhiteSpace(location)) return (0, "");

            // location có thể là:
            //   "An Giang"               -> chỉ tỉnh -> dùng /viec-lam-an-giang-p129.html
            //   "Châu Đốc, An Giang"     -> quận, tỉnh -> dùng /viec-lam-thi-xa-chau-doc-an-giang-d2.html

            var parts = location.Split(',');
            string provincePart = parts.Length >= 2 ? parts[1].Trim() : parts[0].Trim();
            string districtPart = parts.Length >= 2 ? parts[0].Trim() : "";

            // Tìm province ID
            int provinceId = 0;
            if (LocationCatalog.Vieclam24hProvinceIds.TryGetValue(provincePart, out var pid))
                provinceId = pid;
            else
            {
                var cleanProvince = Regex.Replace(provincePart, @"^(?:Thành phố|Tỉnh|TP\.?)\s*", "", RegexOptions.IgnoreCase).Trim();
                if (LocationCatalog.Vieclam24hProvinceIds.TryGetValue(cleanProvince, out var cpid))
                    provinceId = cpid;
                else
                {
                    foreach (var kv in LocationCatalog.Vieclam24hProvinceIds)
                    {
                        if (provincePart.Contains(kv.Key, System.StringComparison.OrdinalIgnoreCase) ||
                            kv.Key.Contains(provincePart, System.StringComparison.OrdinalIgnoreCase) ||
                            cleanProvince.Contains(kv.Key, System.StringComparison.OrdinalIgnoreCase))
                        { provinceId = kv.Value; break; }
                    }
                }
            }

            // A district name can belong to several provinces. Match both parts.
            string districtUrlPath = "";
            if (!string.IsNullOrEmpty(districtPart))
            {
                var districtName = Regex.Replace(districtPart, @"^(?:Thành phố|Thị xã|Huyện|Quận)\s+", "", RegexOptions.IgnoreCase).Trim();
                // The district inside the chosen province wins; a bare name falls back to the first province that has it.
                if (LocationCatalog.FindDistrict(provinceId, districtPart, districtName) is { } found)
                    districtUrlPath = LocationCatalog.Vieclam24hDistrictPath(found.Province, found.District);

                if (string.IsNullOrEmpty(districtUrlPath))
                {
                    Console.WriteLine($"[ViecLam24hScraper] Không tìm thấy URL định tuyến cho quận/huyện '{districtPart}', tự động chuyển sang cào theo tỉnh (provinceId={provinceId}).");
                }
            }

            if (provinceId == 0)
            {
                Console.WriteLine($"[ViecLam24hScraper] Không xác định được ID tỉnh/thành phố '{provincePart}', chuyển sang tìm kiếm từ khóa toàn quốc.");
            }

            return (provinceId, districtUrlPath);
        }

        // BƯỚC 1: Tải HTML và đọc mảng items trong __NEXT_DATA__; yield từng bài cho hàm cào.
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

        private static async IAsyncEnumerable<JsonElement> ReadSearchItemsAsync(HttpClient client, string targetUrl, Vieclam24hSelector selector)
        {
            var marker = LocationMarker(targetUrl);
            var seen = new HashSet<string>();
            // Stop on empty/repeated pages; the selector caps pages to fit the Lambda execution budget.
            for (int page = 1; selector.BeginPage(); page++)
            {
                var html = await client.GetStringAsync(page == 1 ? targetUrl : $"{targetUrl}&page={page}");
                var match = Regex.Match(html, @"<script id=""__NEXT_DATA__"" type=""application/json"">(.+?)</script>", RegexOptions.Singleline);
                if (!match.Success) throw new InvalidOperationException("ViecLam24h thiếu __NEXT_DATA__.");
                if (page == 1 && marker != null && !PageMatchesLocation(html, marker))
                    Console.WriteLine($"[ViecLam24hScraper] CẢNH BÁO: trang trả về không phải khu vực đã yêu cầu ({marker}). Có thể Vieclam24h đã đổi mã tỉnh/quận. URL: {targetUrl}");
                using var doc = JsonDocument.Parse(match.Groups[1].Value);
                if (!doc.RootElement.TryGetProperty("props", out var props) ||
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

        // BƯỚC 2: Tạo URL theo tỉnh/quận, đọc từng bài và chuẩn hóa thành JobPostDto.
        public async Task<string> ScrapeJobsAsJsonAsync(Vieclam24hScrapeInput criteria, int maxJobs)
        {
            var keyword = criteria.Keyword ?? "";
            var location = criteria.Location ?? "";
            Console.WriteLine($"[ViecLam24hScraper] Bắt đầu cào trực tiếp cho từ khóa: {keyword}, địa điểm: {location}");
            
            try
            {
                if (string.Equals(criteria.JobType, "string", StringComparison.OrdinalIgnoreCase))
                {
                    criteria = criteria with { JobType = string.Empty };
                }

                using var handler = new HttpClientHandler { AllowAutoRedirect = true };
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
                client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                
                // Xây URL đúng cấu trúc ViecLam24h
                string targetUrl;
                var (provinceId, districtUrlPath) = FindLocationInfo(location);

                if (!string.IsNullOrEmpty(districtUrlPath))
                {
                    // Có quận/huyện: /viec-lam-thi-xa-chau-doc-an-giang-d2.html?q=sale
                    targetUrl = $"https://vieclam24h.vn/{districtUrlPath}?q={Uri.EscapeDataString(keyword)}";
                    Console.WriteLine($"[ViecLam24hScraper] Cào theo quận/huyện: {targetUrl}");
                }
                else if (provinceId > 0)
                {
                    // Chỉ có tỉnh: /viec-lam-an-giang-p129.html?q=sale
                    targetUrl = $"https://vieclam24h.vn/{LocationCatalog.Vieclam24hProvincePath(provinceId)}?q={Uri.EscapeDataString(keyword)}";
                    Console.WriteLine($"[ViecLam24hScraper] Cào theo tỉnh ID {provinceId}: {targetUrl}");
                }
                else
                {
                    // Không có địa điểm
                    targetUrl = $"https://vieclam24h.vn/tim-kiem-viec-lam-nhanh?q={Uri.EscapeDataString(keyword)}";
                    Console.WriteLine($"[ViecLam24hScraper] Cào toàn quốc: {targetUrl}");
                }

                        var jobs = new List<JobPostDto>();
                        var selector = new Vieclam24hSelector(maxJobs, DateTime.UtcNow, criteria.ExperienceLevels, criteria.SeniorityLevels);
                        
                        await foreach (var item in ReadSearchItemsAsync(client, targetUrl, selector))
                        {
                            var externalId = "vieclam24h_" + item.GetProperty("id").GetRawText();
                            if (criteria.ExcludedExternalIds.Contains(externalId)) continue;

                            // Facts from the list item decide whether the detail page is worth fetching.
                            DateTime? listExpiresAt = item.TryGetProperty("resume_apply_expired", out var listExpired) &&
                                listExpired.ValueKind == JsonValueKind.Number && listExpired.TryGetInt64(out var listExpiredSeconds)
                                ? JobExpiry.FromUnixSeconds(listExpiredSeconds) : null;
                            string? experienceLevel = item.TryGetProperty("experience_range", out var listExp) &&
                                listExp.ValueKind == JsonValueKind.Number && listExp.TryGetInt32(out var listExpCode)
                                ? ExperienceLevels.FromVieclam24hCode(listExpCode) : null;
                            string? seniorityLevel = item.TryGetProperty("working_method", out var listWm) &&
                                listWm.ValueKind == JsonValueKind.Number && listWm.TryGetInt32(out var listWmCode)
                                ? SeniorityLevels.FromVieclam24hWorkMethod(listWmCode) : null;
                            var decision = selector.Offer(new Vieclam24hItemFacts(externalId, listExpiresAt, experienceLevel, seniorityLevel));
                            if (decision == Vieclam24hDecision.Stop) break;
                            if (decision != Vieclam24hDecision.Take) continue;
                            
                            string title = item.TryGetProperty("title", out var t) ? (t.GetString() ?? "") : "";
                            string employer = item.TryGetProperty("employer_info", out var emp) && emp.TryGetProperty("name", out var empName) ? (empName.GetString() ?? "") : "";
                            
                            string minSalary = item.TryGetProperty("salary_min", out var min) ? min.GetRawText() : "";
                            string maxSalary = item.TryGetProperty("salary_max", out var max) ? max.GetRawText() : "";
                            string salaryInfo = $"{minSalary} - {maxSalary} VNĐ";
                            
                            string fallbackAddress = item.TryGetProperty("contact_address", out var addr) ? (addr.GetString() ?? "") : "";
                            var parsedLocations = new List<JobLocationDto>();
                            
                            // 1. Trích xuất danh sách địa điểm (nếu có nhiều nơi làm việc)
                            if (item.TryGetProperty("places", out var placesProp) && (placesProp.ValueKind == JsonValueKind.String || placesProp.ValueKind == JsonValueKind.Array))
                            {
                                try 
                                {
                                    using var placesDoc = JsonDocument.Parse(placesProp.ValueKind == JsonValueKind.String ? placesProp.GetString() ?? "[]" : placesProp.GetRawText());
                                    foreach (var place in placesDoc.RootElement.EnumerateArray())
                                    {
                                        string? provName = null;
                                        string? distName = null;
                                        string? exactAddr = null;
                                        
                                        if (place.TryGetProperty("province_id", out var provIdProp) && int.TryParse(provIdProp.ToString(), out int pId))
                                        {
                                            if (LocationCatalog.ProvinceNameById.TryGetValue(pId, out var pName)) provName = pName;
                                        }
                                        if (place.TryGetProperty("district_id", out var distIdProp) && int.TryParse(distIdProp.ToString(), out int dId))
                                        {
                                            if (LocationCatalog.DistrictNameById.TryGetValue(dId, out var dName)) distName = dName;
                                        }
                                        if (place.TryGetProperty("address", out var placeAddr))
                                        {
                                            exactAddr = placeAddr.GetString();
                                        }
                                        
                                        if (provName != null || exactAddr != null)
                                        {
                                            parsedLocations.Add(new JobLocationDto 
                                            {
                                                Province = provName,
                                                District = distName,
                                                ExactAddress = exactAddr
                                            });
                                        }
                                    }
                                } 
                                catch { }
                            }
                            
                            // Nếu API không trả về mảng places hợp lệ, dùng địa chỉ gộp
                            if (parsedLocations.Count == 0 && !string.IsNullOrWhiteSpace(fallbackAddress))
                            {
                                parsedLocations.Add(new JobLocationDto { ExactAddress = fallbackAddress });
                            }

                            // 2. Trích xuất Ngày Đăng (published_at, approved_at, hoặc refresh_at)
                            string postedDateStr = "";
                            if (item.TryGetProperty("published_at", out var publishedAt) && publishedAt.ValueKind == JsonValueKind.Number && publishedAt.TryGetInt64(out long unixTimePub))
                            {
                                var dt = DateTimeOffset.FromUnixTimeSeconds(unixTimePub).UtcDateTime;
                                postedDateStr = dt.ToString("yyyy-MM-dd");
                            }
                            else if (item.TryGetProperty("approved_at", out var approvedAt) && approvedAt.ValueKind == JsonValueKind.Number && approvedAt.TryGetInt64(out long unixTimeApp))
                            {
                                var dt = DateTimeOffset.FromUnixTimeSeconds(unixTimeApp).UtcDateTime;
                                postedDateStr = dt.ToString("yyyy-MM-dd");
                            }
                            else if (item.TryGetProperty("refresh_at", out var refreshAt) && refreshAt.ValueKind == JsonValueKind.Number && refreshAt.TryGetInt64(out long unixTime))
                            {
                                var dt = DateTimeOffset.FromUnixTimeSeconds(unixTime).UtcDateTime;
                                postedDateStr = dt.ToString("yyyy-MM-dd");
                            }

                            // 3. Trích xuất Yêu cầu công việc (từ other_requirement hoặc job_requirement)
                            string rawRequirement = "";
                            if (item.TryGetProperty("other_requirement", out var otherReq) && otherReq.ValueKind == JsonValueKind.String)
                            {
                                rawRequirement = otherReq.GetString() ?? "";
                            }
                            if (string.IsNullOrWhiteSpace(rawRequirement) && item.TryGetProperty("job_requirement", out var jobReq) && jobReq.ValueKind == JsonValueKind.String)
                            {
                                rawRequirement = jobReq.GetString() ?? "";
                            }
                            
                            // Loại bỏ thẻ HTML (nếu có)
                            string cleanRequirement = HtmlText.ToPlainText(rawRequirement);

                            string urlSlug = item.TryGetProperty("title_slug", out var slug) ? (slug.GetString() ?? "") : "";
                            string id = item.TryGetProperty("id", out var idProp) ? idProp.GetRawText() : "";
                            
                            string catId = "1";
                            if (item.TryGetProperty("occupation_ids_main", out var catArray) && catArray.GetArrayLength() > 0) {
                                catId = catArray[0].GetRawText();
                            }
                            string provId = "1";
                            if (item.TryGetProperty("province_ids", out var provArray) && provArray.GetArrayLength() > 0) {
                                provId = provArray[0].GetRawText();
                            }
                            
                            string sourceUrl = $"https://vieclam24h.vn/viec-lam/{urlSlug}-c{catId}p{provId}id{id}.html";
                            
                            // --- THÔNG TIN CHUNG ---
                            string genderStr = "Không yêu cầu";
                            if (item.TryGetProperty("gender", out var genderProp)) {
                                if (genderProp.GetRawText() == "1") genderStr = "Nam";
                                else if (genderProp.GetRawText() == "2") genderStr = "Nữ";
                            }

                            int? vacancyInt = null;
                            if (item.TryGetProperty("vacancy_quantity", out var vacProp) && vacProp.ValueKind == JsonValueKind.Number && vacProp.TryGetInt32(out int v)) {
                                vacancyInt = v;
                            }

                            string formatStr = "Toàn thời gian";
                            if (item.TryGetProperty("working_method", out var wmProp)) {
                                if (wmProp.GetRawText() == "2") formatStr = "Bán thời gian";
                                else if (wmProp.GetRawText() == "3") formatStr = "Thực tập";
                            }

                            string ageStr = "Không yêu cầu";
                            if (item.TryGetProperty("age_range", out var ageProp)) {
                                if (ageProp.GetRawText() != "0") ageStr = "Có giới hạn độ tuổi"; // Có thể fetch chi tiết để lấy đoạn "22 - 40 tuổi"
                            }

                            string expStr = "Không yêu cầu";
                            if (item.TryGetProperty("experience_range", out var expProp)) {
                                string expCode = expProp.GetRawText();
                                if (expCode == "1") expStr = "Chưa có kinh nghiệm";
                                else if (expCode == "2") expStr = "Dưới 1 năm";
                                else if (expCode == "3") expStr = "1 năm";
                                else if (expCode == "4") expStr = "2 năm";
                                else if (expCode == "5") expStr = "3 năm";
                                else if (expCode == "6") expStr = "4 năm";
                                else if (expCode == "7") expStr = "5 năm";
                            }

                            // -- FETCH DETAIL PAGE FOR DESCRIPTION AND FULL ADDRESS --
                            string jobInfoStr = "";
                            try
                            {
                                var detailHtml = await client.GetStringAsync(sourceUrl);
                                var detailMatch = System.Text.RegularExpressions.Regex.Match(detailHtml, @"<script id=""__NEXT_DATA__"" type=""application/json"">(.+?)</script>", System.Text.RegularExpressions.RegexOptions.Singleline);
                                if (detailMatch.Success)
                                {
                                    var detailJson = detailMatch.Groups[1].Value;
                                    using (var detailDoc = JsonDocument.Parse(detailJson))
                                    {
                                        if (detailDoc.RootElement.TryGetProperty("props", out var dProps) &&
                                            dProps.TryGetProperty("initialState", out var dInitialState) &&
                                            dInitialState.TryGetProperty("api", out var dApi))
                                        {
                                            JsonElement dData = default;
                                            bool found = false;
                                            
                                            // ViecLam24h stores job detail in either jobDetailHiddenContact or getJobDetail
                                            if (dApi.TryGetProperty("jobDetailHiddenContact", out var dJobHidden) && dJobHidden.TryGetProperty("data", out dData))
                                            {
                                                found = true;
                                            }
                                            else if (dApi.TryGetProperty("getJobDetail", out var dGetJob) && dGetJob.TryGetProperty("data", out dData))
                                            {
                                                found = true;
                                            }

                                            if (found)
                                            {
                                                if (dData.TryGetProperty("description", out var desc))
                                                {
                                                    jobInfoStr = HtmlText.ToPlainText(desc.GetString());
                                                }
                                                // Override specific address if a fuller one is available in detail page
                                                if (dData.TryGetProperty("contact_address", out var detailAddress) && !string.IsNullOrEmpty(detailAddress.GetString()))
                                                {
                                                    if (parsedLocations.Count == 1 && parsedLocations[0].Province == null) 
                                                    {
                                                        parsedLocations[0].ExactAddress = detailAddress.GetString();
                                                    }
                                                }
                                                // Extract age_range if present
                                                if (dData.TryGetProperty("age_range", out var dAge) && dAge.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(dAge.GetString())) {
                                                    ageStr = dAge.GetString();
                                                }
                                            }
                                        }
                                    }
                                }
                            } catch { }

                            // Occupation labels come from the shared catalog; ids it does not know are skipped.
                            var occupationNames = new List<string>();
                            if (item.TryGetProperty("occupation_ids_main", out var occupationIds) && occupationIds.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var occupationId in occupationIds.EnumerateArray())
                                {
                                    if (occupationId.TryGetInt32(out var occupationKey) && OccupationCatalog.TryName(occupationKey) is { } occupationName)
                                        occupationNames.Add(occupationName);
                                }
                            }

                            // The employer's industry is published as a smart tag; Vieclam24h has no separate field for it.
                            string? industry = null;
                            if (item.TryGetProperty("smart_tags", out var smartTags) && smartTags.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var tag in smartTags.EnumerateArray())
                                {
                                    if (tag.TryGetProperty("category", out var tagCategory) && tagCategory.GetString() == "Industry" &&
                                        tag.TryGetProperty("name", out var tagName))
                                    {
                                        industry = tagName.GetString();
                                        break;
                                    }
                                }
                            }

                            // resume_apply_expired is the application deadline as Unix seconds.
                            DateTime? expiresAt = item.TryGetProperty("resume_apply_expired", out var resumeExpired) &&
                                resumeExpired.ValueKind == JsonValueKind.Number && resumeExpired.TryGetInt64(out var expiredSeconds)
                                ? JobExpiry.FromUnixSeconds(expiredSeconds) : null;
                            // employer_info.logo is a CDN URL, or null when the employer never uploaded one.
                            string? employerLogo = item.TryGetProperty("employer_info", out var employerInfo) &&
                                employerInfo.TryGetProperty("logo", out var logoProp) && logoProp.ValueKind == JsonValueKind.String
                                ? EmployerLogo.Sanitize(logoProp.GetString()) : null;
                            var job = new JobPostDto
                            {
                                Title = title,
                                EmployerName = employer,
                                EmployerLogoUrl = employerLogo,
                                SalaryInfo = salaryInfo,
                                Locations = parsedLocations,
                                Requirements = cleanRequirement,
                                Location = string.Join("; ", parsedLocations.Select(l => string.Join(", ", new[] { l.District, l.Province }.Where(v => !string.IsNullOrWhiteSpace(v))))),
                                Platform = "ViecLam24h",
                                ExternalId = $"vieclam24h_{id}",
                                SourceUrl = sourceUrl,
                                PostedDate = postedDateStr,
                                JobInfo = jobInfoStr,
                                Gender = genderStr,
                                Vacancies = vacancyInt,
                                WorkingFormat = formatStr,
                                AgeRequirement = ageStr,
                                Experience = expStr,
                                Occupations = OccupationCatalog.Normalize(occupationNames),
                                Industry = industry,
                                ExpiresAt = expiresAt,
                                ExperienceLevel = experienceLevel,
                                SeniorityLevel = seniorityLevel
                            };
                            var candidate = JobAggregator.BusinessLogic.Mappings.JobPostMappingExtensions.ToEntity(job, Guid.Empty);
                            candidate.SearchKeyword = new JobAggregator.DataAccess.Entities.SearchKeyword { Keyword = criteria.Keyword };
                            if (!JobAggregator.DataAccess.Repositories.JobSearchQuery.Apply(new[] { candidate }.AsQueryable(),
                                criteria.Keyword, criteria.Location, criteria.JobType, null, null).Any())
                            {
                                selector.Release();
                                continue;
                            }
                            jobs.Add(job);
                        }
                        
                        // Đóng gói danh sách DTO và thống kê đọc thành chuỗi JSON để gửi qua SQS; chưa ghi database.
                        return JsonSerializer.Serialize(new
                        {
                            Kind = "vieclam24h-jobs",
                            Jobs = jobs,
                            ItemsRead = selector.ItemsRead,
                            SkippedExpired = selector.SkippedExpired,
                            SkippedExperience = selector.SkippedExperience,
                            SkippedOutOfCriteria = selector.SkippedOutOfCriteria,
                            PagesRead = selector.PagesRead,
                            Hint = selector.StopHint
                        });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ViecLam24hScraper] Lỗi: {ex}");
                throw;
            }

        }
    }
}
