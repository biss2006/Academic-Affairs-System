using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.TeachingMonitoring.Contracts;
using Jiaowu.Api.Infrastructure.Teaching;

namespace Jiaowu.Api.Modules.TeachingMonitoring.Application.Queries;

internal sealed partial class MonitoringQueries(AppDbContext db, MonitoringAccess access)
{
    private IQueryable<TeachingTask> FilterTasks(
        Guid? academicTermId, Guid? collegeId, string? keyword, bool attentionOnly)
    {
        keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();

        var source = access.VisibleTasks();
        if (academicTermId.HasValue)
            source = source.Where(task => task.AcademicTermId == academicTermId.Value);
        if (collegeId.HasValue)
            source = source.Where(task => task.Course!.CollegeId == collegeId.Value);
        if (keyword is not null)
            source = source.Where(task =>
                task.TaskNumber.Contains(keyword) ||
                task.Name.Contains(keyword) ||
                task.Course!.Code.Contains(keyword) ||
                task.Course.Name.Contains(keyword) ||
                task.Teachers.Any(item =>
                    item.Teacher!.TeacherNumber.Contains(keyword) ||
                    item.Teacher.Name.Contains(keyword)) ||
                task.Classes.Any(item =>
                    item.AdministrativeClass!.Code.Contains(keyword) ||
                    item.AdministrativeClass.Name.Contains(keyword)));
        if (attentionOnly)
        {
            var now = DateTime.UtcNow;
            var cutoff = DateOnly.FromDateTime(now).AddDays(-MonitoringAccess.DefaultGraceDays);
            var settings = db.TeachingMonitoringSettings.AsNoTracking();
            source = source.Where(task =>
                db.GradeSheets.Any(sheet =>
                    sheet.TeachingTaskId == task.Id &&
                    sheet.Status == GradeSheetStatus.Returned) ||
                (task.Status == TeachingTaskStatus.Closed ||
                 settings.Any(s => s.AcademicTermId == task.AcademicTermId && s.GradeDeadline < now) ||
                 task.AcademicTerm!.EndDate < cutoff && !settings.Any(s => s.AcademicTermId == task.AcademicTermId)) &&
                !db.GradeSheets.Any(sheet =>
                    sheet.TeachingTaskId == task.Id &&
                    sheet.Status == GradeSheetStatus.Published) ||
                db.ExperimentProjects.Any(project =>
                    project.TeachingTaskId == task.Id &&
                    (project.Status == ExperimentProjectStatus.Published ||
                     project.Status == ExperimentProjectStatus.Closed) &&
                    (project.GradeSheet != null &&
                         project.GradeSheet.Status == ExperimentGradeSheetStatus.Returned ||
                     (task.Status == TeachingTaskStatus.Closed ||
                      settings.Any(s => s.AcademicTermId == task.AcademicTermId && s.ExperimentGradeDeadline < now) ||
                      task.AcademicTerm!.EndDate < cutoff && !settings.Any(s => s.AcademicTermId == task.AcademicTermId)) &&
                         (project.GradeSheet == null ||
                          project.GradeSheet.Status != ExperimentGradeSheetStatus.Published))));
        }
        return source;
    }

    private static IOrderedQueryable<TeachingTask> Ordered(IQueryable<TeachingTask> source) =>
        source.OrderByDescending(task => task.AcademicTerm!.StartDate)
            .ThenBy(task => task.Course!.Code)
            .ThenBy(task => task.TaskNumber)
            .ThenBy(task => task.Id);

    internal async Task<object> GetOverview(
        Guid? academicTermId = null,
        Guid? collegeId = null,
        string? keyword = null,
        bool attentionOnly = false,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 50);
        var source = FilterTasks(academicTermId, collegeId, keyword, attentionOnly);
        var total = await source.CountAsync(cancellationToken);
        var pageTasks = await Ordered(source)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(task => new
            {
                task.Id,
                task.TaskNumber,
                TaskName = task.Name,
                task.Status,
                task.AcademicTermId,
                TermName = task.AcademicTerm!.Name,
                TermEndDate = task.AcademicTerm.EndDate,
                CollegeId = task.Course!.CollegeId,
                CollegeName = task.Course.College!.Name,
                CourseCode = task.Course.Code,
                CourseName = task.Course.Name,
                TeacherNames = task.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name)
                    .ToArray(),
                ClassNames = task.Classes
                    .OrderBy(item => item.AdministrativeClass!.Code)
                    .Select(item => item.AdministrativeClass!.Name)
                    .ToArray()
            })
            .ToListAsync(cancellationToken);

        var taskIds = pageTasks.Select(task => task.Id).ToArray();
        var termIds = pageTasks.Select(task => task.AcademicTermId).Distinct().ToArray();
        var settings = await db.TeachingMonitoringSettings.AsNoTracking()
            .WhereIn(termIds, x => x.AcademicTermId)
            .ToDictionaryAsync(x => x.AcademicTermId, cancellationToken);
        var lastReminders = await db.TeachingMonitoringReminders.AsNoTracking()
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .GroupBy(x => x.TeachingTaskId)
            .Select(group => new { TeachingTaskId = group.Key, SentAt = group.Max(x => x.SentAt) })
            .ToDictionaryAsync(x => x.TeachingTaskId, x => x.SentAt, cancellationToken);
        var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(
            db, taskIds, cancellationToken);
        var rosterCounts = roster.GroupBy(item => item.TeachingTaskId)
            .ToDictionary(group => group.Key, group => group.Count());

        var gradeSheets = await db.GradeSheets.AsNoTracking()
            .WhereIn(taskIds, sheet => sheet.TeachingTaskId)
            .Select(sheet => new GradeProgress(
                sheet.TeachingTaskId,
                sheet.Id,
                sheet.Status,
                sheet.Records.Count,
                sheet.Records.Count(record =>
                    record.IsPassed != null ||
                    record.TotalScore != null ||
                    record.ExamStatus != GradeExamStatus.Normal),
                sheet.SubmittedAt,
                sheet.ReviewedAt,
                sheet.PublishedAt,
                sheet.UpdatedAt))
            .ToDictionaryAsync(item => item.TeachingTaskId, cancellationToken);

        var experimentProgress = await db.ExperimentProjects.AsNoTracking()
            .WhereIn(taskIds, project => project.TeachingTaskId)
            .Where(project => project.Status == ExperimentProjectStatus.Published ||
                              project.Status == ExperimentProjectStatus.Closed)
            .GroupBy(project => project.TeachingTaskId)
            .Select(group => new ExperimentProgress(
                group.Key,
                group.Count(),
                group.Count(project => project.GradeSheet != null),
                group.Count(project => project.GradeSheet != null &&
                    project.GradeSheet.Status == ExperimentGradeSheetStatus.Submitted),
                group.Count(project => project.GradeSheet != null &&
                    project.GradeSheet.Status == ExperimentGradeSheetStatus.Approved),
                group.Count(project => project.GradeSheet != null &&
                    project.GradeSheet.Status == ExperimentGradeSheetStatus.Published),
                group.Count(project => project.GradeSheet != null &&
                    project.GradeSheet.Status == ExperimentGradeSheetStatus.Returned),
                group.Sum(project => project.GradeSheet == null
                    ? 0
                    : project.GradeSheet.Records.Count),
                group.Sum(project => project.GradeSheet == null
                    ? 0
                    : project.GradeSheet.Records.Count(record =>
                        record.ParticipationStatus != ExperimentParticipationStatus.Pending &&
                        (record.TotalScore != null ||
                         record.ParticipationStatus != ExperimentParticipationStatus.Completed))),
                group.Max(project => project.GradeSheet == null
                    ? (DateTime?)null
                    : project.GradeSheet.UpdatedAt)))
            .ToDictionaryAsync(item => item.TeachingTaskId, cancellationToken);

        var summary = await LoadSummaryAsync(source, cancellationToken);
        var now = DateTime.UtcNow;
        var items = pageTasks.Select(task =>
        {
            gradeSheets.TryGetValue(task.Id, out var grade);
            experimentProgress.TryGetValue(task.Id, out var experiment);
            var expectedStudents = rosterCounts.GetValueOrDefault(task.Id);
            settings.TryGetValue(task.AcademicTermId, out var setting);
            var gradeDeadline = setting?.GradeDeadline ??
                MonitoringAccess.DefaultDeadline(task.TermEndDate);
            var experimentDeadline = setting?.ExperimentGradeDeadline ??
                MonitoringAccess.DefaultDeadline(task.TermEndDate);
            var gradeIncomplete = grade?.Status != GradeSheetStatus.Published;
            var experimentIncomplete = experiment is { ProjectCount: > 0 } &&
                experiment.PublishedSheetCount < experiment.ProjectCount;
            var gradeOverdue = now > gradeDeadline && gradeIncomplete;
            var experimentOverdue = now > experimentDeadline && experimentIncomplete;
            var reasons = new List<string>();
            if (grade?.Status == GradeSheetStatus.Returned) reasons.Add(SharedResourceText.Get("TeachingMonitoring.Attention.GradeReturned"));
            if (task.Status == TeachingTaskStatus.Closed && gradeIncomplete) reasons.Add(SharedResourceText.Get("TeachingMonitoring.Attention.GradeClosed"));
            if (experiment?.ReturnedSheetCount > 0) reasons.Add(SharedResourceText.Get("TeachingMonitoring.Attention.LabReturned"));
            if (task.Status == TeachingTaskStatus.Closed && experimentIncomplete) reasons.Add(SharedResourceText.Get("TeachingMonitoring.Attention.LabClosed"));
            if (gradeOverdue) reasons.Add(SharedResourceText.Get("TeachingMonitoring.Attention.GradeOverdue", Math.Max(1, (now - gradeDeadline).Days)));
            if (experimentOverdue) reasons.Add(SharedResourceText.Get("TeachingMonitoring.Attention.LabOverdue", Math.Max(1, (now - experimentDeadline).Days)));
            var needsAttention = reasons.Count > 0;
            return new
            {
                task.Id,
                task.TaskNumber,
                task.TaskName,
                task.Status,
                task.AcademicTermId,
                task.TermName,
                task.CollegeId,
                task.CollegeName,
                task.CourseCode,
                task.CourseName,
                task.TeacherNames,
                task.ClassNames,
                GradeDeadline = gradeDeadline,
                ExperimentGradeDeadline = experimentDeadline,
                GradeOverdue = gradeOverdue,
                ExperimentOverdue = experimentOverdue,
                AttentionReasons = reasons,
                LastReminderAt = lastReminders.GetValueOrDefault(task.Id),
                ExpectedStudentCount = expectedStudents,
                NeedsAttention = needsAttention,
                Grade = grade is null ? null : new
                {
                    SheetId = grade.SheetId,
                    grade.Status,
                    StudentCount = grade.RecordCount,
                    grade.CompletedCount,
                    CompletionRate = Rate(grade.CompletedCount, grade.RecordCount),
                    grade.SubmittedAt,
                    grade.ReviewedAt,
                    grade.PublishedAt,
                    grade.UpdatedAt
                },
                Experiment = experiment is null ? new
                {
                    ProjectCount = 0,
                    SheetCount = 0,
                    SubmittedSheetCount = 0,
                    ApprovedSheetCount = 0,
                    PublishedSheetCount = 0,
                    ReturnedSheetCount = 0,
                    RecordCount = 0,
                    CompletedCount = 0,
                    CompletionRate = 0m,
                    UpdatedAt = (DateTime?)null
                } : new
                {
                    experiment.ProjectCount,
                    experiment.SheetCount,
                    experiment.SubmittedSheetCount,
                    experiment.ApprovedSheetCount,
                    experiment.PublishedSheetCount,
                    experiment.ReturnedSheetCount,
                    experiment.RecordCount,
                    experiment.CompletedCount,
                    CompletionRate = Rate(experiment.CompletedCount, experiment.RecordCount),
                    experiment.UpdatedAt
                }
            };
        }).ToList();

        var selectedSetting = academicTermId.HasValue
            ? await access.GetEffectiveSettingAsync(academicTermId.Value, cancellationToken)
            : null;
        var deadlineSummary = academicTermId.HasValue && selectedSetting is not null
            ? await LoadDeadlineSummaryAsync(source, selectedSetting, now, cancellationToken)
            : null;
        return new { Summary = summary, DeadlineSummary = deadlineSummary, Setting = selectedSetting,
            Items = items, Total = total, Page = page, PageSize = pageSize };
    }

    private sealed record GradeProgress(
        Guid TeachingTaskId,
        Guid SheetId,
        GradeSheetStatus Status,
        int RecordCount,
        int CompletedCount,
        DateTime? SubmittedAt,
        DateTime? ReviewedAt,
        DateTime? PublishedAt,
        DateTime UpdatedAt);

    private sealed record ExperimentProgress(
        Guid TeachingTaskId,
        int ProjectCount,
        int SheetCount,
        int SubmittedSheetCount,
        int ApprovedSheetCount,
        int PublishedSheetCount,
        int ReturnedSheetCount,
        int RecordCount,
        int CompletedCount,
        DateTime? UpdatedAt);
}
