namespace JobAggregator.Application.Common;

/// <summary>
/// Paging of the plain lists (run history, Facebook groups, "my scraped jobs", admin users): a fixed page size and
/// a bounded page number. Each list reads one extra row to know whether a next page exists.
/// </summary>
internal static class ListPaging
{
    public const int PageSize = 20;
    public const int MaxPage = 10000;

    /// <summary>A page number a client sent, forced into 1..<see cref="MaxPage"/>.</summary>
    public static int Clamp(int page) => Math.Clamp(page, 1, MaxPage);
}
