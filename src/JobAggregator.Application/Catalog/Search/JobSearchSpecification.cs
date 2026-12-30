using System.Linq.Expressions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Catalog.Search;

/// <summary>
/// A search of the job catalog, as data (Specification pattern): the conditions a job must meet and the caller's
/// own marks it must or must not have. The rules that build it (keyword, area, levels, occupations, skills) live in
/// the Application layer; <c>IJobPostRepository</c> only runs it, newest posting first.
/// </summary>
public sealed class JobSearchSpecification
{
    public JobSearchSpecification(IEnumerable<Expression<Func<JobPost, bool>>>? filters = null) =>
        Filters = filters?.ToList() ?? [];

    /// <summary>Conditions that must all hold. Each is a plain expression that a database query can run.</summary>
    public List<Expression<Func<JobPost, bool>>> Filters { get; }

    /// <summary>The caller's own marks the job must (or must not) have; null for no such condition.</summary>
    public UserMarkFilter? Marks { get; set; }

    public JobSearchSpecification Where(Expression<Func<JobPost, bool>> filter)
    {
        Filters.Add(filter);
        return this;
    }
}

/// <summary>
/// Which of the caller's marks a job may carry: one of <paramref name="Marks"/>, or none when
/// <paramref name="Unmarked"/>. Without an account (<paramref name="AccountId"/> null) no job is marked, so only
/// "unmarked" can match.
/// </summary>
public sealed record UserMarkFilter(Guid? AccountId, IReadOnlyList<string> Marks, bool Unmarked);
