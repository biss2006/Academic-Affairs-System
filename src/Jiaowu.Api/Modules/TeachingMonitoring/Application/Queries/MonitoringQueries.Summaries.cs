using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.TeachingMonitoring.Contracts;

namespace Jiaowu.Api.Modules.TeachingMonitoring.Application.Queries;

internal sealed partial class MonitoringQueries
{
    private async Task<object> LoadSummaryAsync(
        IQueryable<TeachingTask> tasks,
        CancellationToken cancellationToken)
    {
        var totalTasks = await tasks.CountAsync(cancellationToken);
        var grade = await db.GradeSheets.AsNoTracking()
            .Where(sheet => tasks.Any(task => task.Id == sheet.TeachingTaskId))
            .GroupBy(_ => 1)
            .Select(group => new
            {
                SheetCount = group.Count(),
                DraftCount = group.Count(sheet => sheet.Status == GradeSheetStatus.Draft),
                SubmittedCount = group.Count(sheet => sheet.Status == GradeSheetStatus.Submitted),
                ApprovedCount = group.Count(sheet => sheet.Status == GradeSheetStatus.Approved),
                PublishedCount = group.Count(sheet => sheet.Status == GradeSheetStatus.Published),
                ReturnedCount = group.Count(sheet => sheet.Status == GradeSheetStatus.Returned),
                RecordCount = group.Sum(sheet => sheet.Records.Count),
                CompletedCount = group.Sum(sheet => sheet.Records.Count(record =>
                    record.IsPassed != null ||
                    record.TotalScore != null ||
                    record.ExamStatus != GradeExamStatus.Normal))
            })
            .FirstOrDefaultAsync(cancellationToken);
        var experiment = await db.ExperimentProjects.AsNoTracking()
            .Where(project => tasks.Any(task => task.Id == project.TeachingTaskId))
            .Where(project => project.Status == ExperimentProjectStatus.Published ||
                              project.Status == ExperimentProjectStatus.Closed)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                ProjectCount = group.Count(),
                SheetCount = group.Count(project => project.GradeSheet != null),
                PublishedCount = group.Count(project => project.GradeSheet != null &&
                    project.GradeSheet.Status == ExperimentGradeSheetStatus.Published),
                PendingReviewCount = group.Count(project => project.GradeSheet != null &&
                    (project.GradeSheet.Status == ExperimentGradeSheetStatus.Submitted ||
                     project.GradeSheet.Status == ExperimentGradeSheetStatus.Approved)),
                ReturnedCount = group.Count(project => project.GradeSheet != null &&
                    project.GradeSheet.Status == ExperimentGradeSheetStatus.Returned),
                RecordCount = group.Sum(project => project.GradeSheet == null
                    ? 0
                    : project.GradeSheet.Records.Count),
                CompletedCount = group.Sum(project => project.GradeSheet == null
                    ? 0
                    : project.GradeSheet.Records.Count(record =>
                        record.ParticipationStatus != ExperimentParticipationStatus.Pending &&
                        (record.TotalScore != null ||
                         record.ParticipationStatus != ExperimentParticipationStatus.Completed)))
            })
            .FirstOrDefaultAsync(cancellationToken);

        var gradeSheetCount = grade?.SheetCount ?? 0;
        var experimentProjectCount = experiment?.ProjectCount ?? 0;
        return new
        {
            TotalTaskCount = totalTasks,
            Grade = new
            {
                SheetCount = gradeSheetCount,
                MissingSheetCount = Math.Max(0, totalTasks - gradeSheetCount),
                DraftCount = grade?.DraftCount ?? 0,
                SubmittedCount = grade?.SubmittedCount ?? 0,
                ApprovedCount = grade?.ApprovedCount ?? 0,
                PublishedCount = grade?.PublishedCount ?? 0,
                ReturnedCount = grade?.ReturnedCount ?? 0,
                RecordCount = grade?.RecordCount ?? 0,
                CompletedCount = grade?.CompletedCount ?? 0,
                CompletionRate = Rate(grade?.CompletedCount ?? 0, grade?.RecordCount ?? 0),
                PublicationRate = Rate(grade?.PublishedCount ?? 0, totalTasks)
            },
            Experiment = new
            {
                ProjectCount = experimentProjectCount,
                SheetCount = experiment?.SheetCount ?? 0,
                MissingSheetCount = Math.Max(0, experimentProjectCount - (experiment?.SheetCount ?? 0)),
                PublishedCount = experiment?.PublishedCount ?? 0,
                PendingReviewCount = experiment?.PendingReviewCount ?? 0,
                ReturnedCount = experiment?.ReturnedCount ?? 0,
                RecordCount = experiment?.RecordCount ?? 0,
                CompletedCount = experiment?.CompletedCount ?? 0,
                CompletionRate = Rate(experiment?.CompletedCount ?? 0, experiment?.RecordCount ?? 0),
                PublicationRate = Rate(experiment?.PublishedCount ?? 0, experimentProjectCount)
            }
        };
    }

    internal async Task<object> GetTrends(
        int termCount = 6,
        CancellationToken cancellationToken = default)
    {
        termCount = Math.Clamp(termCount, 1, 12);
        var termIds = await db.AcademicTerms.AsNoTracking()
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.Id)
            .Take(termCount)
            .Select(x => x.Id)
            .ToArrayAsync(cancellationToken);
        var rows = await access.VisibleTasks()
            .Where(x => termIds.Contains(x.AcademicTermId))
            .GroupBy(x => new
            {
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.AcademicTerm.StartDate,
                CollegeId = x.Course!.CollegeId,
                CollegeName = x.Course.College!.Name
            })
            .Select(group => new
            {
                group.Key.AcademicTermId,
                group.Key.TermName,
                group.Key.StartDate,
                group.Key.CollegeId,
                group.Key.CollegeName,
                TotalTaskCount = group.Count(),
                PublishedGradeCount = group.Count(task => db.GradeSheets.Any(sheet =>
                    sheet.TeachingTaskId == task.Id && sheet.Status == GradeSheetStatus.Published)),
                ReturnedGradeCount = group.Count(task => db.GradeSheets.Any(sheet =>
                    sheet.TeachingTaskId == task.Id && sheet.Status == GradeSheetStatus.Returned))
            })
            .OrderBy(x => x.StartDate)
            .ThenBy(x => x.CollegeName)
            .ToListAsync(cancellationToken);
        return rows.Select(x => new
        {
            x.AcademicTermId, x.TermName, x.CollegeId, x.CollegeName,
            x.TotalTaskCount, x.PublishedGradeCount, x.ReturnedGradeCount,
            MissingGradeCount = x.TotalTaskCount - x.PublishedGradeCount,
            PublicationRate = Rate(x.PublishedGradeCount, x.TotalTaskCount)
        });
    }

    private async Task<object> LoadDeadlineSummaryAsync(
        IQueryable<TeachingTask> tasks,
        TeachingMonitoringSettingDto setting,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var courseOverdue = now <= setting.GradeDeadline ? 0 : await tasks.CountAsync(task =>
            !db.GradeSheets.Any(sheet => sheet.TeachingTaskId == task.Id &&
                sheet.Status == GradeSheetStatus.Published), cancellationToken);
        var experimentOverdue = now <= setting.ExperimentGradeDeadline ? 0 : await tasks.CountAsync(task =>
            db.ExperimentProjects.Any(project => project.TeachingTaskId == task.Id &&
                (project.Status == ExperimentProjectStatus.Published || project.Status == ExperimentProjectStatus.Closed) &&
                (project.GradeSheet == null || project.GradeSheet.Status != ExperimentGradeSheetStatus.Published)), cancellationToken);
        return new { CourseOverdueCount = courseOverdue, ExperimentOverdueCount = experimentOverdue,
            setting.GradeDeadline, setting.ExperimentGradeDeadline };
    }

    private static decimal Rate(int numerator, int denominator) =>
        denominator == 0
            ? 0
            : Math.Round(numerator * 100m / denominator, 1, MidpointRounding.AwayFromZero);
}
