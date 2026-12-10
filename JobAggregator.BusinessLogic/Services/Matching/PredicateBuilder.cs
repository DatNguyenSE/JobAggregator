using System.Linq.Expressions;

namespace JobAggregator.BusinessLogic.Services.Matching;

/// <summary>Combines predicates that EF Core can still translate to SQL (no Expression.Invoke).</summary>
public static class PredicateBuilder
{
    /// <summary>A predicate that is true when any of the parts is true. No parts means false.</summary>
    public static Expression<Func<T, bool>> AnyOf<T>(IEnumerable<Expression<Func<T, bool>>> parts)
    {
        var list = parts.ToList();
        if (list.Count == 0) return _ => false;
        var parameter = Expression.Parameter(typeof(T), "j");
        Expression? body = null;
        foreach (var part in list)
        {
            var replaced = new ReplaceParameter(part.Parameters[0], parameter).Visit(part.Body)!;
            body = body is null ? replaced : Expression.OrElse(body, replaced);
        }
        return Expression.Lambda<Func<T, bool>>(body!, parameter);
    }

    /// <summary>A predicate that is true when every part is true.</summary>
    public static Expression<Func<T, bool>> AllOf<T>(params Expression<Func<T, bool>>[] parts)
    {
        var parameter = Expression.Parameter(typeof(T), "j");
        Expression? body = null;
        foreach (var part in parts)
        {
            var replaced = new ReplaceParameter(part.Parameters[0], parameter).Visit(part.Body)!;
            body = body is null ? replaced : Expression.AndAlso(body, replaced);
        }
        return Expression.Lambda<Func<T, bool>>(body ?? Expression.Constant(true), parameter);
    }

    private sealed class ReplaceParameter(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
