using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Grades.Contracts;
using static Jiaowu.Api.Modules.Grades.Application.AnalyticsResult;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed class AnalyticsScheduleQuery(AppDbContext db)
{
    public async Task<AnalyticsResult> GetRefreshSchedule(CancellationToken cancellationToken)
    {
        var setting = await db.CourseGradeStatisticsRefreshSettings.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Key == CourseGradeStatisticsRefreshSetting.DefaultKey,
                cancellationToken);
        var defaults = new CourseGradeStatisticsRefreshSetting();
        var enabled = setting?.IsEnabled ?? defaults.IsEnabled;
        var intervalSeconds = setting?.IntervalSeconds ?? defaults.IntervalSeconds;
        var batchSize = setting?.BatchSize ?? defaults.BatchSize;
        var lastRunAt = setting?.LastRunAt;
        return new Data(new
        {
            IsEnabled = enabled,
            IntervalSeconds = intervalSeconds,
            BatchSize = batchSize,
            LastRunAt = lastRunAt,
            NextRunAt = enabled && lastRunAt.HasValue
                ? lastRunAt.Value.AddSeconds(intervalSeconds)
                : null as DateTime?
        });
    }
}
