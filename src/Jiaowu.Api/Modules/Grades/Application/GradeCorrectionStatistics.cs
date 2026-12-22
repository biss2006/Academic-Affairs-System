using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Grades.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application;

internal sealed class GradeCorrectionStatistics(AppDbContext db, StudentAcademicStatisticsService? statistics)
    : IGradeCorrectedHandler
{
    public async Task HandleAsync(GradeCorrected change, CancellationToken cancellationToken)
    {
        if (statistics is not null)
            await statistics.RebuildAsync([change.StudentId], cancellationToken);

        var existingRefresh = await db.CourseGradeStatisticsRefreshJobs
            .AnyAsync(x => x.GradeSheetId == change.GradeSheetId &&
                x.Status != CourseGradeStatisticsRefreshJobStatus.Succeeded &&
                x.Status != CourseGradeStatisticsRefreshJobStatus.Failed, cancellationToken);
        if (!existingRefresh)
        {
            var job = new CourseGradeStatisticsRefreshJob
            {
                GradeSheetId = change.GradeSheetId,
                Status = CourseGradeStatisticsRefreshJobStatus.Queued
            };
            db.CourseGradeStatisticsRefreshJobs.Add(job);
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.CourseGradeStatisticsRefresh, job.Id));
        }
    }

    public ValueTask AfterCommitAsync(CancellationToken cancellationToken) =>
        statistics?.InvalidateCacheAsync(cancellationToken) ?? ValueTask.CompletedTask;
}
