using System.Linq.Expressions;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.DataAccess.Repositories;

public static class FacebookJobKeyword
{
    private static readonly string[] CoffeeTerms = ["coffee", "coffe", "cà phê", "ca phe", "cafe", "café", "barista"];

    public static Expression<Func<JobPost, bool>> Build(string? keyword)
    {
        var term = keyword?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(term)) return job => true;

        if (CoffeeTerms.Contains(term))
        {
            // The role may be "Phục vụ" or "Pha chế" while the cafe is named separately.
            return job => CoffeeTerms.Any(alias =>
                job.Title.ToLower().Contains(alias) ||
                job.Roles.Any(role => role.ToLower().Contains(alias)) ||
                (job.EmployerName ?? "").ToLower().Contains(alias) ||
                (job.JobInfo ?? "").ToLower().Contains(alias));
        }

        return job => job.Title.ToLower().Contains(term) || job.Roles.Any(role => role.ToLower().Contains(term))
            || (job.EmployerName ?? "").ToLower().Contains(term);
    }
}
