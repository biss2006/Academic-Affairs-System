using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Infrastructure.Excel;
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
                task.TermEndDate.ToDateTime(TimeOnly.MaxValue).AddDays(7);
            var experimentDeadline = setting?.ExperimentGradeDeadline ??
                task.TermEndDate.ToDateTime(TimeOnly.MaxValue).AddDays(7);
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
            var needsAttention = grade?.Status == GradeSheetStatus.Returned ||
                task.Status == TeachingTaskStatus.Closed &&
                    grade?.Status != GradeSheetStatus.Published ||
                experiment?.ReturnedSheetCount > 0 ||
                task.Status == TeachingTaskStatus.Closed &&
                    experiment is { ProjectCount: > 0 } &&
                    experiment.PublishedSheetCount < experiment.ProjectCount ||
                gradeOverdue || experimentOverdue;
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
            ? await GetEffectiveSettingAsync(academicTermId.Value, cancellationToken)
            : null;
        var deadlineSummary = academicTermId.HasValue && selectedSetting is not null
            ? await LoadDeadlineSummaryAsync(source, selectedSetting, now, cancellationToken)
            : null;
        return Ok(new { Summary = summary, DeadlineSummary = deadlineSummary, Setting = selectedSetting,
            Items = items, Total = total, Page = page, PageSize = pageSize });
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

    [HttpGet("trends")]
    public async Task<ActionResult> GetTrends(
        int termCount = 6,
        CancellationToken cancellationToken = default)
    {
        termCount = Math.Clamp(termCount, 1, 12);
        var termIds = await db.AcademicTerms.AsNoTracking()
            .OrderByDescending(x => x.StartDate)
            .Take(termCount)
            .Select(x => x.Id)
            .ToArrayAsync(cancellationToken);
        var rows = await ScopedTasks().AsNoTracking()
            .Where(x => termIds.Contains(x.AcademicTermId) &&
                (x.Status == TeachingTaskStatus.Published || x.Status == TeachingTaskStatus.Closed))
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
        return Ok(rows.Select(x => new
        {
            x.AcademicTermId, x.TermName, x.CollegeId, x.CollegeName,
            x.TotalTaskCount, x.PublishedGradeCount, x.ReturnedGradeCount,
            MissingGradeCount = x.TotalTaskCount - x.PublishedGradeCount,
            PublicationRate = Rate(x.PublishedGradeCount, x.TotalTaskCount)
        }));
    }

    [HttpPut("settings/{academicTermId:guid}")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> SaveSetting(
        Guid academicTermId,
        TeachingMonitoringSettingRequest request,
        CancellationToken cancellationToken)
    {
        var term = await db.AcademicTerms.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == academicTermId, cancellationToken);
        if (term is null) return NotFound();
        var earliest = term.StartDate.ToDateTime(TimeOnly.MinValue);
        if (request.GradeDeadline < earliest || request.ExperimentGradeDeadline < earliest)
            return ValidationProblem(SharedResourceText.Get("TeachingMonitoring.Messages.DeadlineBeforeTerm"));
        if (request.ReminderCooldownHours is < 1 or > 168)
            return ValidationProblem(SharedResourceText.Get("TeachingMonitoring.Messages.InvalidReminderCooldown"));
        var setting = await db.TeachingMonitoringSettings
            .FirstOrDefaultAsync(x => x.AcademicTermId == academicTermId, cancellationToken);
        if (setting is null)
        {
            setting = new TeachingMonitoringSetting { AcademicTermId = academicTermId };
            db.TeachingMonitoringSettings.Add(setting);
        }
        setting.GradeDeadline = request.GradeDeadline.ToUniversalTime();
        setting.ExperimentGradeDeadline = request.ExperimentGradeDeadline.ToUniversalTime();
        setting.ReminderCooldownHours = request.ReminderCooldownHours;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(await GetEffectiveSettingAsync(academicTermId, cancellationToken));
    }

    [HttpPost("{teachingTaskId:guid}/remind")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Remind(
        Guid teachingTaskId,
        TeachingMonitoringReminderRequest request,
        CancellationToken cancellationToken)
    {
        var task = await ScopedTasks()
            .Include(x => x.Course)
            .Include(x => x.Teachers).ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == teachingTaskId, cancellationToken);
        if (task is null) return NotFound();
        var setting = await GetEffectiveSettingAsync(task.AcademicTermId, cancellationToken);
        var cooldownSince = DateTime.UtcNow.AddHours(-setting.ReminderCooldownHours);
        if (await db.TeachingMonitoringReminders.AnyAsync(x =>
            x.TeachingTaskId == task.Id && x.Kind == request.Kind && x.SentAt >= cooldownSince,
            cancellationToken))
            return ConflictProblem(SharedResourceText.Get("TeachingMonitoring.Messages.ReminderCooldown", setting.ReminderCooldownHours));
        var teacherUserIds = task.Teachers.Where(x => x.Teacher?.UserId != null)
            .Select(x => x.Teacher!.UserId!.Value).Distinct().ToArray();
        if (teacherUserIds.Length == 0)
            return ConflictProblem(SharedResourceText.Get("TeachingMonitoring.Messages.TeacherAccountUnavailable"));
        var message = string.IsNullOrWhiteSpace(request.Message)
            ? NotificationText.Resource("Notifications.Templates.TeachingMonitoring.ReminderDetail", task.Course!.Name)
            : request.Message.Trim();
        db.TeachingMonitoringReminders.Add(new TeachingMonitoringReminder
        {
            TeachingTaskId = task.Id,
            Kind = request.Kind,
            SentByUserId = currentUserDataScope.Current.UserId,
            Message = message.Render(System.Globalization.CultureInfo.InvariantCulture)
        });
        await db.SaveChangesAsync(cancellationToken);
        await NotificationService.SendToUserIdsAsync(db, teacherUserIds,
            NotificationText.Resource("Notifications.Templates.TeachingMonitoring.Reminder"), message, "/grades", cancellationToken, NotificationCategory.Grade);
        return NoContent();
    }

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "Term", "College", "CourseCode", "CourseName", "TeachingClassNumber", "Teachers", "CourseGradeStatus",
        "LabProjectCount", "PublishedLabGradeCount");
    [HttpGet("export-columns")]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(
        Guid? academicTermId = null,
        Guid? collegeId = null,
        string? keyword = null,
        CancellationToken cancellationToken = default, string? columns = null, string? format = null)
    {
        keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
        var source = ScopedTasks().AsNoTracking().Where(task =>
            task.Status == TeachingTaskStatus.Published || task.Status == TeachingTaskStatus.Closed);
        if (academicTermId.HasValue) source = source.Where(x => x.AcademicTermId == academicTermId);
        if (collegeId.HasValue) source = source.Where(x => x.Course!.CollegeId == collegeId);
        if (keyword is not null) source = source.Where(x => x.TaskNumber.Contains(keyword) ||
            x.Name.Contains(keyword) || x.Course!.Code.Contains(keyword) || x.Course.Name.Contains(keyword));
        var rows = await source.OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code).ThenBy(x => x.TaskNumber)
            .Select(x => new
            {
                TermName = x.AcademicTerm!.Name, CollegeName = x.Course!.College!.Name,
                x.Course.Code, CourseName = x.Course.Name, x.TaskNumber,
                TeacherNames = x.Teachers.OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name).ToArray(),
                GradeStatus = db.GradeSheets.Where(s => s.TeachingTaskId == x.Id).Select(s => (GradeSheetStatus?)s.Status).FirstOrDefault(),
                ExperimentCount = db.ExperimentProjects.Count(p => p.TeachingTaskId == x.Id &&
                    (p.Status == ExperimentProjectStatus.Published || p.Status == ExperimentProjectStatus.Closed)),
                PublishedExperimentCount = db.ExperimentProjects.Count(p => p.TeachingTaskId == x.Id &&
                    p.GradeSheet != null && p.GradeSheet.Status == ExperimentGradeSheetStatus.Published)
            }).Take(5000).ToListAsync(cancellationToken);
        var data = rows.Select(x => (IReadOnlyList<object?>)
            [x.TermName, x.CollegeName, x.Code, x.CourseName, x.TaskNumber, string.Join("、", x.TeacherNames),
             x.GradeStatus?.ToString() ?? SharedResourceText.Get("Exports.Notes.NoGradeSheet"), x.ExperimentCount, x.PublishedExperimentCount]).ToList();
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.TeachingMonitoring"), ExportHeaders, data, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.Sheets.TeachingMonitoring"),
            ExportHeaders,
            data,
            [SharedResourceText.Get("Exports.Notes.FilteredByAccess"), SharedResourceText.Get("Exports.Notes.TeachingClassLimit")]);
        return File(bytes, ExcelWorkbookHelper.ContentType, $"{SharedResourceText.Get("Exports.Sheets.TeachingMonitoring")}-{DateTime.Now:yyyyMMddHHmmss}.xlsx");
    }

    private async Task<TeachingMonitoringSettingDto> GetEffectiveSettingAsync(
        Guid academicTermId,
        CancellationToken cancellationToken)
    {
        var value = await db.TeachingMonitoringSettings.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId)
            .Select(x => new TeachingMonitoringSettingDto(x.AcademicTermId, x.GradeDeadline,
                x.ExperimentGradeDeadline, x.ReminderCooldownHours, true))
            .FirstOrDefaultAsync(cancellationToken);
        if (value is not null) return value;
        var term = await db.AcademicTerms.AsNoTracking().Where(x => x.Id == academicTermId)
            .Select(x => new { x.Id, x.EndDate }).FirstAsync(cancellationToken);
        var deadline = term.EndDate.ToDateTime(TimeOnly.MaxValue).AddDays(7);
        return new TeachingMonitoringSettingDto(term.Id, deadline, deadline, 24, false);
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

    private IQueryable<TeachingTask> ScopedTasks()
    {
        var source = db.TeachingTasks.AsQueryable();
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College && scope.CollegeId.HasValue)
            return source.Where(task => task.Course!.CollegeId == scope.CollegeId.Value);
        return source.Where(_ => false);
    }

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get("TeachingMonitoring.Messages.OperationFailed"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });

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

public sealed record TeachingMonitoringSettingRequest(
    DateTime GradeDeadline,
    DateTime ExperimentGradeDeadline,
    int ReminderCooldownHours);

public sealed record TeachingMonitoringSettingDto(
    Guid AcademicTermId,
    DateTime GradeDeadline,
    DateTime ExperimentGradeDeadline,
    int ReminderCooldownHours,
    bool IsCustomized);

public sealed record TeachingMonitoringReminderRequest(
    TeachingMonitoringReminderKind Kind,
    [System.ComponentModel.DataAnnotations.MaxLength(500)] string? Message);
