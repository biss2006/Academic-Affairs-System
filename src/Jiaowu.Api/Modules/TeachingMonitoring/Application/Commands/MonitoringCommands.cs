using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.TeachingMonitoring.Contracts;

namespace Jiaowu.Api.Modules.TeachingMonitoring.Application.Commands;

internal abstract record MonitoringResult
{
    internal sealed record Saved(TeachingMonitoringSettingDto? Setting = null) : MonitoringResult;
    internal sealed record Missing : MonitoringResult;
    internal sealed record Invalid(string Detail) : MonitoringResult;
    internal sealed record Conflict(string Detail) : MonitoringResult;
}

internal sealed class MonitoringCommands(AppDbContext db, MonitoringAccess access)
{
    internal Task<MonitoringResult> RecordIssue(Guid taskId, IssueNoteRequest request, bool exams, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            if (!access.CanManage || request.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(request.Content) ||
                request.Content.Length > 500 || string.IsNullOrWhiteSpace(request.Kind) || request.Kind.Length > 32)
                return new MonitoringResult.Invalid(SharedResourceText.Get("TeachingMonitoring.Issues.Invalid"));
            var signals = new Queries.MonitoringQueries(db, access).Signals(null, null, null, exams, taskId);
            var kinds = await signals.Select(x => x.Kind).ToListAsync(ct);
            if (!kinds.Contains(request.Kind, StringComparer.Ordinal)) return new MonitoringResult.Missing();
            var previous = await db.TeachingIssueNotes.SingleOrDefaultAsync(x => x.Id == request.RequestId, ct);
            if (previous is not null)
                return previous.OperatorId == access.UserId && previous.TeachingTaskId == taskId &&
                    previous.Kind == request.Kind && previous.Content == request.Content.Trim()
                    ? new MonitoringResult.Saved()
                    : new MonitoringResult.Conflict(SharedResourceText.Get("TeachingMonitoring.Issues.Duplicate"));
            db.TeachingIssueNotes.Add(new TeachingIssueNote
            {
                Id = request.RequestId, TeachingTaskId = taskId, Kind = request.Kind,
                Content = request.Content.Trim(), OperatorId = access.UserId
            });
            return new MonitoringResult.Saved();
        }, ct);

    internal Task<MonitoringResult> SaveSetting(
        Guid academicTermId,
        TeachingMonitoringSettingRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            var term = await db.AcademicTerms.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == academicTermId, cancellationToken);
            if (term is null) return new MonitoringResult.Missing();
            var earliest = term.StartDate.ToDateTime(TimeOnly.MinValue);
            if (request.GradeDeadline < earliest || request.ExperimentGradeDeadline < earliest)
                return new MonitoringResult.Invalid(SharedResourceText.Get("TeachingMonitoring.Messages.DeadlineBeforeTerm"));
            if (request.ReminderCooldownHours is < 1 or > 168)
                return new MonitoringResult.Invalid(SharedResourceText.Get("TeachingMonitoring.Messages.InvalidReminderCooldown"));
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
            return new MonitoringResult.Saved(new TeachingMonitoringSettingDto(academicTermId,
                setting.GradeDeadline, setting.ExperimentGradeDeadline, setting.ReminderCooldownHours, true));
        }, cancellationToken);

    internal Task<MonitoringResult> Remind(
        Guid teachingTaskId,
        TeachingMonitoringReminderRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(async () =>
        {
            if (!Enum.IsDefined(request.Kind))
                return new MonitoringResult.Invalid(SharedResourceText.Get("TeachingMonitoring.Messages.InvalidReminderKind"));
            var task = await access.ScopedTasks()
                .Include(x => x.Course)
                .Include(x => x.Teachers).ThenInclude(x => x.Teacher)
                .FirstOrDefaultAsync(x => x.Id == teachingTaskId, cancellationToken);
            if (task is null) return new MonitoringResult.Missing();
            var setting = await access.GetEffectiveSettingAsync(task.AcademicTermId, cancellationToken);
            if (setting is null) return new MonitoringResult.Missing();
            var cooldownSince = DateTime.UtcNow.AddHours(-setting.ReminderCooldownHours);
            if (await db.TeachingMonitoringReminders.AnyAsync(x =>
                x.TeachingTaskId == task.Id && x.Kind == request.Kind && x.SentAt >= cooldownSince,
                cancellationToken))
                return new MonitoringResult.Conflict(SharedResourceText.Get("TeachingMonitoring.Messages.ReminderCooldown", setting.ReminderCooldownHours));
            var teacherUserIds = task.Teachers.Where(x => x.Teacher?.UserId != null)
                .Select(x => x.Teacher!.UserId!.Value).Distinct().ToArray();
            if (teacherUserIds.Length == 0)
                return new MonitoringResult.Conflict(SharedResourceText.Get("TeachingMonitoring.Messages.TeacherAccountUnavailable"));
            var message = string.IsNullOrWhiteSpace(request.Message)
                ? NotificationText.Resource("Notifications.Templates.TeachingMonitoring.ReminderDetail", task.Course!.Name)
                : request.Message.Trim();
            db.TeachingMonitoringReminders.Add(new TeachingMonitoringReminder
            {
                TeachingTaskId = task.Id,
                Kind = request.Kind,
                SentByUserId = access.UserId,
                Message = message.Render(System.Globalization.CultureInfo.InvariantCulture)
            });
            NotificationService.StageToUserIds(db, teacherUserIds,
                NotificationText.Resource("Notifications.Templates.TeachingMonitoring.Reminder"),
                message, "/grades", NotificationCategory.Grade);
            return new MonitoringResult.Saved();
        }, cancellationToken);

    private Task<MonitoringResult> ExecuteAsync(Func<Task<MonitoringResult>> change, CancellationToken token) =>
        CommandTransaction.ExecuteAsync(db, change, result => result is MonitoringResult.Saved, null, token);
}
