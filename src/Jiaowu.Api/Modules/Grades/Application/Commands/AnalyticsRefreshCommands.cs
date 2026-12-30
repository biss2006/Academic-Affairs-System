using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using static Jiaowu.Api.Modules.Grades.Application.AnalyticsResult;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed class AnalyticsRefreshCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly AnalyticsAccess access = new(db, currentUserDataScope);

    public async Task<AnalyticsResult> SaveRefreshSchedule(
        SaveGradeStatisticsRefreshScheduleRequest request,
        CancellationToken cancellationToken)
    {
        if (request.IntervalSeconds is < 10 or > 86400)
            return new InvalidSchedule(SharedResourceText.Get("GradeAnalytics.Messages.RefreshIntervalOutOfRange"));
        if (request.BatchSize is < 1 or > 5000)
            return new InvalidSchedule(SharedResourceText.Get("GradeAnalytics.Messages.BatchSizeOutOfRange"));

        var setting = await db.CourseGradeStatisticsRefreshSettings
            .SingleOrDefaultAsync(
                x => x.Key == CourseGradeStatisticsRefreshSetting.DefaultKey,
                cancellationToken);
        if (setting is null)
        {
            setting = new CourseGradeStatisticsRefreshSetting();
            db.CourseGradeStatisticsRefreshSettings.Add(setting);
        }

        setting.IsEnabled = request.IsEnabled;
        setting.IntervalSeconds = request.IntervalSeconds;
        setting.BatchSize = request.BatchSize;
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    public async Task<AnalyticsResult> RefreshTeachingClassAnalysis(
        Guid gradeSheetId,
        CancellationToken cancellationToken)
    {
        var exists = await db.GradeSheets.AsNoTracking()
            .AnyAsync(x => x.Id == gradeSheetId &&
                access.VisibleTeachingTasks().Any(task => task.Id == x.TeachingTaskId),
                cancellationToken);
        if (!exists) return new Missing();

        var job = new CourseGradeStatisticsRefreshJob { GradeSheetId = gradeSheetId };
        db.CourseGradeStatisticsRefreshJobs.Add(job);
        db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
            BackgroundJobKind.CourseGradeStatisticsRefresh,
            job.Id));
        await db.SaveChangesAsync(cancellationToken);
        return new Queued(job.Id);
    }
}
