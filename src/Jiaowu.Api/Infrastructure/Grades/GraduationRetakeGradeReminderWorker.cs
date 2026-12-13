using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Grades.Domain;

namespace Jiaowu.Api.Infrastructure.Grades;

public sealed class GraduationRetakeGradeReminderWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<GraduationRetakeGradeReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), timeProvider);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<GraduationRetakeGradeReminderService>()
                    .SendDueAsync(timeProvider.GetUtcNow().UtcDateTime, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Graduation retake grade reminder scan failed.");
            }
            if (!await timer.WaitForNextTickAsync(stoppingToken)) break;
        }
    }
}

public sealed class GraduationRetakeGradeReminderService(
    AppDbContext db, ILogger<GraduationRetakeGradeReminderService> logger)
{
    public async Task SendDueAsync(DateTime utcNow, CancellationToken token)
    {
        var reminders = await db.GraduationRetakeGradeReminders.AsNoTracking()
            .Where(x => x.ProcessedAt == null && x.SendAt <= utcNow)
            .OrderBy(x => x.SendAt)
            .Select(x => new
            {
                x.GraduationAuditBatchId,
                x.SendAt,
                x.AcademicTermId,
                x.GraduationAuditBatch!.EnrollmentYear,
                x.GraduationAuditBatch.GraduationYear,
                TermName = x.AcademicTerm!.Name
            })
            .ToListAsync(token);

        foreach (var reminder in reminders)
        {
            try
            {
                await db.ExecuteInRetriableTransactionAsync(async transaction =>
                {
                    db.ChangeTracker.Clear();
                    var pending = db.GraduationRetakeGradeReminders.Where(x =>
                        x.GraduationAuditBatchId == reminder.GraduationAuditBatchId &&
                        x.ProcessedAt == null && x.SendAt == reminder.SendAt &&
                        x.AcademicTermId == reminder.AcademicTermId);
                    // Claim and write inbox notifications in the same transaction.
                    if (await pending.ExecuteUpdateAsync(
                            setters => setters.SetProperty(x => x.ProcessedAt, utcNow), token) == 0)
                        return;

                    var count = await AddNotificationsAsync(
                        reminder.AcademicTermId, reminder.TermName, reminder.EnrollmentYear,
                        reminder.GraduationYear, utcNow, token);
                    await db.SaveChangesAsync(token);
                    await db.GraduationRetakeGradeReminders
                        .Where(x => x.GraduationAuditBatchId == reminder.GraduationAuditBatchId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.NotificationCount, count), token);
                    await transaction.CommitAsync(token);
                }, token);
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                logger.LogError(exception, "Processing retake grade reminder for graduation batch {BatchId} failed.",
                    reminder.GraduationAuditBatchId);
            }
        }
    }

    private async Task<int> AddNotificationsAsync(
        Guid termId, string termName, int enrollmentYear, int graduationYear, DateTime utcNow, CancellationToken token)
    {
        var roster = await (
            from enrollment in db.CourseEnrollments.AsNoTracking()
            let task = enrollment.CourseSelectionOffering!.TeachingTask!
            let student = enrollment.Student!
            where enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                enrollment.EnrollmentType == EnrollmentType.Retake &&
                student.EnrollmentYear == enrollmentYear &&
                student.Status == StudentStatus.Active && !student.IsArchived &&
                task.AcademicTermId == termId && !task.AcademicTerm!.IsArchived &&
                (task.Status == TeachingTaskStatus.Published || task.Status == TeachingTaskStatus.Closed)
            join gradeSheet in db.GradeSheets on task.Id equals gradeSheet.TeachingTaskId into sheets
            from sheet in sheets.DefaultIfEmpty()
            where sheet == null || (!sheet.IsArchived &&
                (sheet.Status == GradeSheetStatus.Draft || sheet.Status == GradeSheetStatus.Returned))
            join gradeRecord in db.GradeRecords
                on new { GradeSheetId = (Guid?)sheet.Id, enrollment.StudentId }
                equals new { GradeSheetId = (Guid?)gradeRecord.GradeSheetId, gradeRecord.StudentId } into records
            from record in records.DefaultIfEmpty()
            where record == null || (record.PublishedAt == null && record.ExamStatus == GradeExamStatus.Normal &&
                !record.ScoreSubmissions.Any(submission => submission.GradeSubmissionBatchId != null))
            select new
            {
                TaskId = task.Id,
                task.TaskNumber,
                CourseName = task.Course!.Name,
                SheetId = (Guid?)sheet.Id,
                StudentId = student.Id,
                student.StudentNumber,
                student.Name,
                RecordId = (Guid?)record.Id,
                Method = (GradeEvaluationMethod?)sheet.EvaluationMethod,
                Result = record.Result,
                MissingScore = record != null &&
                    ((sheet.RegularWeight > 0 && record.RegularScore == null) ||
                     (sheet.FinalWeight > 0 && record.FinalScore == null) ||
                     record.ItemScores.Any(score => score.Score == null && score.GradeItem!.Weight > 0))
            }).Distinct().ToListAsync(token);

        var classes = roster
            .Where(x => x.RecordId is null || (x.Method == GradeEvaluationMethod.Percentage
                ? x.MissingScore
                : x.Method.HasValue && !GradeCalculator.IsResultValid(x.Method.Value, x.Result)))
            .GroupBy(x => new { x.TaskId, x.TaskNumber, x.CourseName, x.SheetId })
            .ToList();
        if (classes.Count == 0) return 0;

        var taskIds = classes.Select(group => group.Key.TaskId).ToArray();
        var assignments = await (
            from assignment in db.TeachingTaskTeachers.AsNoTracking()
            join user in db.Users on assignment.Teacher!.UserId equals (Guid?)user.Id
            where taskIds.Contains(assignment.TeachingTaskId) && user.IsEnabled && !assignment.Teacher!.IsArchived
            select new { assignment.TeachingTaskId, UserId = user.Id }).Distinct().ToListAsync(token);
        var recipientsByTask = assignments.ToLookup(x => x.TeachingTaskId, x => x.UserId);
        var notifications = new List<Notification>();
        foreach (var group in classes)
        {
            var students = group.OrderBy(x => x.StudentNumber)
                .Select(x => NotificationText.Resource("Notifications.Templates.GraduationRetake.StudentListItem", x.Name, x.StudentNumber));
            var content = NotificationText.Resource("Notifications.Templates.GraduationRetake.ReminderDetail",
                termName, group.Key.CourseName, group.Key.TaskNumber, graduationYear,
                NotificationText.Rendered(culture => string.Join("\n", students.Select(student => student.Render(culture)))));
            var link = group.Key.SheetId is { } sheetId
                ? $"/grades?sheetId={sheetId}"
                : $"/grades?taskId={group.Key.TaskId}";
            foreach (var userId in recipientsByTask[group.Key.TaskId])
            {
                var notification = NotificationText.Create(userId,
                    NotificationText.Resource("Notifications.Templates.GraduationRetake.ReminderTitle"),
                    content, link, NotificationCategory.Grade);
                // Student names and numbers belong in the authenticated inbox.
                notification.ExternalDeliveryPlannedAt = utcNow;
                notification.CreatedAt = utcNow;
                notifications.Add(notification);
            }
        }
        db.Notifications.AddRange(notifications);
        return notifications.Count;
    }
}
