using System.Text.Json;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal sealed class StatisticsReader(AppDbContext db, CurrentUserScope scope, IAppCache cache)
{
    // Resolve access before entering the cache factory, which may run without HttpContext.
    private bool TryResolveCollege(StatisticsQuery query, out Guid? effectiveCollegeId)
    {
        effectiveCollegeId = scope.RestrictedCollegeId ?? query.CollegeId;
        return query.CollegeId is null || query.CollegeId == effectiveCollegeId;
    }

    internal async Task<JsonElement?> SummaryAsync(StatisticsQuery query, CancellationToken cancellationToken)
    {
        if (!TryResolveCollege(query, out var collegeId)) return null;

        return await cache.GetOrCreateAsync(
            query.CacheKey(scope, collegeId),
            async token =>
            {
                var report = await query.LoadAsync(db, collegeId, token);
                return JsonSerializer.SerializeToElement(report.Data, report.Data.GetType());
            },
            AppCacheProfile.Analytics,
            [AppCacheTags.Analytics, AppCacheTags.BaseData, AppCacheTags.Timetables],
            cancellationToken);
    }

    internal async Task<StatisticsReport?> ExportAsync(StatisticsQuery query, CancellationToken cancellationToken)
    {
        if (!TryResolveCollege(query, out var collegeId)) return null;
        return await query.LoadAsync(db, collegeId, cancellationToken);
    }
}
