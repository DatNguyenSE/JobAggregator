using System.Linq.Expressions;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Matching;

/// <summary>"Nghề mong muốn": a job matches when it carries any of the chosen occupation labels.</summary>
public static class OccupationMatch
{
    public static Expression<Func<JobPost, bool>> Predicate(IReadOnlyCollection<string> labels)
    {
        var wanted = labels.ToArray();
        return j => j.Occupations.Any(label => wanted.Contains(label));
    }
}
