using System.Text.Json;
using System.Text.Json.Serialization;
namespace JobAggregator.Application.Locations;

public sealed record District(string Name, int Vieclam24hId);

public sealed record Province(string Name, int Vieclam24hId, string[] Aliases, string[] GroupNameAliases,
    string? MergedInto2025, District[] Districts);

/// <summary>
/// The one list of provinces and districts (locations.json, embedded in this assembly). Used for Vieclam24h ids and
/// URLs, matching addresses when filtering, and guessing a Facebook group's province. The frontend list
/// (job-aggregator-ui/src/app/features/jobs/data/locations.ts) is generated from the same file: npm run gen:locations.
/// </summary>
public static class LocationCatalog
{
    private sealed record FileShape(Province[] Provinces);

    public static readonly IReadOnlyList<Province> Provinces = Load();

    // ── Vieclam24h ───────────────────────────────────────────────────────────
    /// <summary>Province name or alias to Vieclam24h id (case-insensitive), in catalog order.</summary>
    public static readonly IReadOnlyDictionary<string, int> Vieclam24hProvinceIds = BuildProvinceIds();
    public static readonly IReadOnlyDictionary<int, string> ProvinceNameById =
        Provinces.ToDictionary(p => p.Vieclam24hId, p => p.Name);
    public static readonly IReadOnlyDictionary<int, string> DistrictNameById =
        Provinces.SelectMany(p => p.Districts).ToDictionary(d => d.Vieclam24hId, d => d.Name);

    /// <summary>
    /// A district by name (case-insensitive). The one inside the given province wins, since a name can exist in
    /// several provinces; otherwise the first in catalog order. Null when no district has that name.
    /// </summary>
    public static (Province Province, District District)? FindDistrict(int provinceId, params string[] names)
    {
        bool Named(District d) => names.Any(n => string.Equals(d.Name, n?.Trim(), StringComparison.OrdinalIgnoreCase));
        var inProvince = Provinces.Where(p => p.Vieclam24hId == provinceId)
            .SelectMany(p => p.Districts.Where(Named).Select(d => (p, d))).FirstOrDefault();
        if (inProvince.d != null) return inProvince;
        var any = Provinces.SelectMany(p => p.Districts.Where(Named).Select(d => (p, d))).FirstOrDefault();
        return any.d != null ? any : null;
    }

    /// <summary>
    /// Vieclam24h list pages. The site reads only the trailing id ("-d237", "-p73"); the words before it are for
    /// people and can be anything, so they are built from the names here.
    /// </summary>
    public static string Vieclam24hDistrictPath(Province province, District district) =>
        $"viec-lam-{Slug(district.Name)}-{Slug(province.Name)}-d{district.Vieclam24hId}.html";

    public static string Vieclam24hProvincePath(int provinceId) =>
        $"viec-lam-{Slug(ProvinceNameById.GetValueOrDefault(provinceId) ?? "")}-p{provinceId}.html";

    /// <summary>"Đống Đa" -> "dong-da".</summary>
    public static string Slug(string name)
    {
        var plain = new string(name.Replace('đ', 'd').Replace('Đ', 'D').Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        return System.Text.RegularExpressions.Regex.Replace(plain.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
    }

    // ── Matching ─────────────────────────────────────────────────────────────
    /// <summary>The province for a name or alias ("Tỉnh X", "Thành phố X" and "Huế" included), or null.</summary>
    public static Province? Find(string? name)
    {
        var key = Clean(name);
        return key.Length == 0 ? null : ByName.GetValueOrDefault(key);
    }

    /// <summary>
    /// Lower-case ways to write a province, for matching stored values: its name and aliases, plus "tỉnh X" and
    /// "thành phố X". An unknown name gives itself and the two prefixed forms.
    /// </summary>
    public static string[] MatchNames(string province)
    {
        var name = province.Trim().ToLowerInvariant();
        var known = Find(province);
        if (known == null) return [name, "tỉnh " + name, "thành phố " + name];
        var own = known.Name.ToLowerInvariant();
        return new[] { own }.Concat(known.Aliases.Select(a => a.ToLowerInvariant()))
            .Concat(["tỉnh " + own, "thành phố " + own]).Distinct().ToArray();
    }

    /// <summary>
    /// The province plus old provinces merged into it in 2025 (Nghị quyết 202/2025/QH15). Choosing an old,
    /// absorbed province gives only that old area.
    /// </summary>
    public static string[] Area(string province)
    {
        var known = Find(province);
        if (known == null) return [province.Trim().ToLowerInvariant()];
        return Provinces.Where(p => p == known || p.MergedInto2025 == known.Name)
            .Select(p => p.Name.ToLowerInvariant()).ToArray();
    }

    /// <summary>The new province an old one was merged into, or null.</summary>
    public static string? Parent(string province) => Find(province)?.MergedInto2025?.ToLowerInvariant();

    /// <summary>
    /// Match names of every other province. A location tagged with one of them is somewhere else, so its address
    /// text is not searched for place names (a street called "Hai Bà Trưng" in Đà Nẵng is not Hà Nội).
    /// </summary>
    public static string[] OtherProvinces(string province)
    {
        var own = Area(province).Append(Parent(province)).OfType<string>().SelectMany(MatchNames).ToHashSet();
        return Provinces.SelectMany(p => MatchNames(p.Name)).Where(n => !own.Contains(n)).Distinct().ToArray();
    }

    /// <summary>Lower-case words that point to the area in free text: province names (with aliases) and its places.</summary>
    public static string[] Terms(string province)
    {
        var terms = new List<string>();
        foreach (var area in Area(province))
        {
            terms.AddRange(MatchNames(area));
            if (Places.TryGetValue(area, out var places)) terms.AddRange(places);
        }
        // "tỉnh x" / "thành phố x" contain "x", so the bare names are enough for a contains-match.
        return terms.Where(t => !t.StartsWith("tỉnh ") && !t.StartsWith("thành phố ")).Distinct().ToArray();
    }

    /// <summary>
    /// Lower-case province name to district names that belong to that province only (so "Châu Thành", used in
    /// many provinces, is left out), at least 4 letters, and not part of another province's name.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Places = BuildPlaces();

    // ── Building ─────────────────────────────────────────────────────────────
    private static readonly Dictionary<string, Province> ByName = BuildByName();

    private static Province[] Load()
    {
        using var stream = typeof(LocationCatalog).Assembly.GetManifestResourceStream("JobAggregator.Application.Locations.locations.json")
            ?? throw new InvalidOperationException("locations.json is not embedded.");
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
        var file = JsonSerializer.Deserialize<FileShape>(stream, options) ?? throw new InvalidOperationException("locations.json is empty.");
        return file.Provinces.Select(p => p with
        {
            Aliases = p.Aliases ?? [],
            GroupNameAliases = p.GroupNameAliases ?? [],
            Districts = p.Districts ?? [],
        }).ToArray();
    }

    private static Dictionary<string, int> BuildProvinceIds()
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Provinces)
            foreach (var name in p.Aliases.Prepend(p.Name)) result.TryAdd(name, p.Vieclam24hId);
        return result;
    }

    private static Dictionary<string, Province> BuildByName()
    {
        var result = new Dictionary<string, Province>();
        foreach (var p in Provinces)
            foreach (var name in p.Aliases.Prepend(p.Name)) result.TryAdd(Clean(name), p);
        return result;
    }

    private static Dictionary<string, string[]> BuildPlaces()
    {
        var provinceNames = Provinces.Select(p => p.Name.ToLowerInvariant()).ToArray();
        var owners = Provinces.SelectMany(p => p.Districts.Select(d => (Name: d.Name.Trim().ToLowerInvariant(), Province: p.Name)))
            .GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.Select(x => x.Province).Distinct().Count());
        var result = new Dictionary<string, string[]>();
        foreach (var p in Provinces.Where(p => p.Districts.Length > 0))
        {
            var own = p.Name.ToLowerInvariant();
            result[own] = p.Districts.Select(d => d.Name.Trim().ToLowerInvariant())
                .Where(n => owners[n] == 1 && n.Length >= 4 && n != own
                    && !provinceNames.Any(other => other != own && (other.Contains(n) || n.Contains(other))))
                .Distinct().ToArray();
        }
        return result;
    }

    private static string Clean(string? name)
    {
        var key = (name ?? "").Trim().ToLowerInvariant();
        foreach (var prefix in new[] { "tỉnh ", "thành phố " })
            if (key.StartsWith(prefix) && key.Length > prefix.Length) key = key[prefix.Length..].Trim();
        return key;
    }
}
