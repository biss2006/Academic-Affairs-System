using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal abstract class StatisticsQuery(string area, Guid? collegeId, string titleKey)
{
    internal Guid? CollegeId => collegeId;
    internal string TitleKey => titleKey;
    protected abstract string[] Filters { get; }

    internal string CacheKey(CurrentUserScope scope, Guid? effectiveCollegeId) =>
        AppCacheKeys.Statistics(area, scope.Scope.ToString(), effectiveCollegeId,
            [System.Globalization.CultureInfo.CurrentUICulture.Name, .. Filters]);

    internal abstract Task<StatisticsReport> LoadAsync(
        AppDbContext db, Guid? effectiveCollegeId, CancellationToken cancellationToken);

    protected static string KeyPart(Guid? value) =>
        value?.ToString("N") ?? "-";

    protected static string KeyPart(int? value) =>
        value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-";

    protected static string KeyPart<TEnum>(TEnum? value)
        where TEnum : struct, Enum =>
        value?.ToString() ?? "-";
}
