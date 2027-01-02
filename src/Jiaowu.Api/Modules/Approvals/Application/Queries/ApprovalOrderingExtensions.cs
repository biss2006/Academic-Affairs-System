using System.Linq.Expressions;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal static class ApprovalOrderingExtensions
{
    public static IQueryable<T> WhereApprovalId<T>(this IQueryable<T> source,
        Expression<Func<T, Guid>> selector, Guid id)
    {
        Expression<Func<Guid>> value = () => id;
        var body = Expression.Equal(selector.Body, value.Body);
        return source.Where(Expression.Lambda<Func<T, bool>>(body, selector.Parameters));
    }

    public static IQueryable<T> WhereApprovalBefore<T>(this IQueryable<T> source,
        Expression<Func<T, DateTime>> selector, DateTime? cutoff, bool exclusive = false)
    {
        if (!cutoff.HasValue) return source;
        var effectiveCutoff = cutoff.Value;
        Expression<Func<DateTime>> boundary = () => effectiveCutoff;
        var body = exclusive ? Expression.LessThan(selector.Body, boundary.Body)
            : Expression.LessThanOrEqual(selector.Body, boundary.Body);
        return source.Where(Expression.Lambda<Func<T, bool>>(body, selector.Parameters));
    }

    public static IOrderedQueryable<T> OrderByApprovalTime<T>(this IQueryable<T> source,
        Expression<Func<T, DateTime>> selector, bool oldestFirst) =>
        oldestFirst ? source.OrderBy(selector) : source.OrderByDescending(selector);
}
