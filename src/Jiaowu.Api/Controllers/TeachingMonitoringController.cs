using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = Managers)]
[Route("api/teaching-monitoring")]
public sealed class TeachingMonitoringController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string Managers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Leader;

    [HttpGet]
    public async Task<ActionResult> GetOverview(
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
        keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();

        var source = ScopedTasks().AsNoTracking()
            .Where(task => task.Status == TeachingTaskStatus.Published ||
                           task.Status == TeachingTaskStatus.Closed);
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
            source = source.Where(task =>
                db.GradeSheets.Any(sheet =>
                    sheet.TeachingTaskId == task.Id &&
                    sheet.Status == GradeSheetStatus.Returned) ||
                task.Status == TeachingTaskStatus.Closed &&
                !db.GradeSheets.Any(sheet =>
                    sheet.TeachingTaskId == task.Id &&
                    sheet.Status == GradeSheetStatus.Published) ||
                db.ExperimentProjects.Any(project =>
                    project.TeachingTaskId == task.Id &&
                    (project.Status == ExperimentProjectStatus.Published ||
                     project.Status == ExperimentProjectStatus.Closed) &&
                    (project.GradeSheet != null &&
                         project.GradeSheet.Status == ExperimentGradeSheetStatus.Returned ||
                     task.Status == TeachingTaskStatus.Closed &&
                         (project.GradeSheet == null ||
                          project.GradeSheet.Status != ExperimentGradeSheetStatus.Published))));
        }

        var total = await source.CountAsync(cancellationToken);
        var pageTasks = await source
            .OrderByDescending(task => task.AcademicTerm!.StartDate)
            .ThenBy(task => task.Course!.Code)
            .ThenBy(task => task.TaskNumber)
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
        var items = pageTasks.Select(task =>
        {
            gradeSheets.TryGetValue(task.Id, out var grade);
            experimentProgress.TryGetValue(task.Id, out var experiment);
            var expectedStudents = rosterCounts.GetValueOrDefault(task.Id);
            var needsAttention = grade?.Status == GradeSheetStatus.Returned ||
                task.Status == TeachingTaskStatus.Closed &&
                    grade?.Status != GradeSheetStatus.Published ||
                experiment?.ReturnedSheetCount > 0 ||
                task.Status == TeachingTaskStatus.Closed &&
                    experiment is { ProjectCount: > 0 } &&
                    experiment.PublishedSheetCount < experiment.ProjectCount;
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

        return Ok(new { Summary = summary, Items = items, Total = total, Page = page, PageSize = pageSize });
    }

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

    private IQueryable<TeachingTask> ScopedTasks()
    {
        var source = db.TeachingTasks.AsQueryable();
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College && scope.CollegeId.HasValue)
            return source.Where(task => task.Course!.CollegeId == scope.CollegeId.Value);
        return source.Where(_ => false);
    }

    private static decimal Rate(int numerator, int denominator) =>
        denominator == 0
            ? 0
            : Math.Round(numerator * 100m / denominator, 1, MidpointRounding.AwayFromZero);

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
