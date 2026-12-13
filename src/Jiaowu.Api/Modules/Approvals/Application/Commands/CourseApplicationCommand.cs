using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal enum TaskApplicationKind { Exemption, Deferred }

internal abstract record ApplicationResult
{
    public sealed record Created(Guid Id) : ApplicationResult;
    public sealed record StudentMissing : ApplicationResult;
    public sealed record Conflict(string Detail) : ApplicationResult;
    public sealed record InvalidFile(string Detail) : ApplicationResult;
}

internal sealed class CourseApplicationCommand(AppDbContext db, Guid userId)
{
    private readonly CourseApplicationQueries queries = new(db);
    private readonly CourseApprovalRouting routing = new(db);

    public async Task<ApplicationResult> ApplyAsync(TaskApplicationKind kind, Guid taskId, string reason,
        IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken ct)
    {
        await using var prepared = upload;
        var type = kind switch
        {
            TaskApplicationKind.Exemption => CourseApprovalRouting.Exemption,
            TaskApplicationKind.Deferred => CourseApprovalRouting.Deferred,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var id = Guid.NewGuid();
        var attachments = new List<ApprovalAttachment>();
        if (prepared is not null && files is { Count: > 0 })
        {
            // Keep storage I/O outside the transaction. Recheck eligibility after the upload.
            var applicant = await queries.ApplicantAsync(userId, ct);
            if (applicant is null) return new ApplicationResult.StudentMissing();
            var check = await CheckTaskAsync(kind, applicant.Id, taskId, ct);
            if (check.Error is not null) return check.Error;
            var error = await prepared.StageAsync(db, type, id, userId, files, ct, attachments.Add);
            if (error is not null) return new ApplicationResult.InvalidFile(error);
        }

        return await SubmitAsync(type, id, prepared, async applicant =>
        {
            var (task, error) = await CheckTaskAsync(kind, applicant.Id, taskId, ct);
            if (error is not null) return error;
            var role = await routing.SnapshotAsync(type, ct);
            db.ApprovalAttachments.AddRange(attachments);
            if (kind == TaskApplicationKind.Exemption)
            {
                db.CourseExemptions.Add(new CourseExemption
                {
                    Id = id, StudentId = applicant.Id, TeachingTaskId = taskId,
                    Reason = reason.Trim(), ReviewerRoleSnapshot = role
                });
                await routing.QueueAsync(type, id, role, task!.CollegeId,
                    NotificationText.Resource("Notifications.Templates.Approvals.ExemptionPending"),
                    NotificationText.Resource("Notifications.Templates.Approvals.ExemptionPendingDetail", applicant.Name, task.Name), ct);
            }
            else
            {
                db.DeferredExams.Add(new DeferredExam
                {
                    Id = id, StudentId = applicant.Id, TeachingTaskId = taskId,
                    Reason = reason.Trim(), ReviewerRoleSnapshot = role
                });
                await routing.QueueAsync(type, id, role, task!.CollegeId,
                    NotificationText.Resource("Notifications.Templates.Approvals.DeferredPending"),
                    NotificationText.Resource("Notifications.Templates.Approvals.DeferredPendingDetail", applicant.Name, task.Name), ct);
            }
            return new ApplicationResult.Created(id);
        }, ct);
    }

    private sealed record TaskCourse(string Name, Guid CollegeId);

    private async Task<(TaskCourse? Task, ApplicationResult.Conflict? Error)> CheckTaskAsync(
        TaskApplicationKind kind, Guid studentId, Guid taskId, CancellationToken ct)
    {
        var course = await queries.AvailableTasks(studentId).Where(x => x.Id == taskId)
            .Select(x => new TaskCourse(x.Course!.Name, x.Course.CollegeId)).FirstOrDefaultAsync(ct);
        if (course is null)
            return (null, new(SharedResourceText.Get("Approvals.Course.NotInCurrentSchedule")));
        if (kind == TaskApplicationKind.Exemption && await db.CourseExemptions.AnyAsync(x =>
                x.StudentId == studentId && x.TeachingTaskId == taskId && x.Status == ApprovalStatus.Submitted, ct))
            return (null, new(SharedResourceText.Get("Approvals.Exemption.AlreadyPending")));
        if (kind == TaskApplicationKind.Deferred && await db.DeferredExams.AnyAsync(x =>
                x.StudentId == studentId && x.TeachingTaskId == taskId && x.Status == ApprovalStatus.Submitted, ct))
            return (null, new(SharedResourceText.Get("Approvals.DeferredExam.AlreadyPending")));
        return (course, null);
    }

    public Task<ApplicationResult> SubstituteAsync(Guid originalId, Guid substituteId, string reason, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        return SubmitAsync(CourseApprovalRouting.Substitution, id, null, async applicant =>
        {
            if (originalId == substituteId)
                return new ApplicationResult.Conflict(SharedResourceText.Get("Approvals.Substitution.CoursesMustDiffer"));
            var isAssignedCourse = await queries.AvailableTasks(applicant.Id).AnyAsync(x => x.CourseId == originalId, ct);
            var hasFailedOriginal = !isAssignedCourse && await db.GradeRecords.AsNoTracking()
                .AnyAsync(record =>
                    record.StudentId == applicant.Id &&
                    (record.PublishedAt != null ||
                     record.GradeSheet!.Status == GradeSheetStatus.Published) &&
                    record.GradeSheet!.TeachingTask!.CourseId ==
                        originalId &&
                    (record.IsPassed == false || record.IsPassed == null && record.TotalScore < 60),
                    ct);
            var canReplaceOriginal = isAssignedCourse || hasFailedOriginal;
            if (!canReplaceOriginal)
                return new ApplicationResult.Conflict(SharedResourceText.Get("Approvals.Substitution.OriginalCourseRequired"));
            var hasPassedSubstitute = await db.GradeRecords.AsNoTracking()
                .AnyAsync(x =>
                    x.StudentId == applicant.Id &&
                    (x.PublishedAt != null ||
                     x.GradeSheet!.Status == GradeSheetStatus.Published) &&
                    x.GradeSheet!.TeachingTask!.CourseId == substituteId &&
                    (x.IsPassed == true || x.IsPassed == null && x.TotalScore >= 60),
                    ct);
            if (!hasPassedSubstitute)
                return new ApplicationResult.Conflict(SharedResourceText.Get("Approvals.Substitution.PassingPublishedGradeRequired"));
            var rule = await db.CourseEquivalencyRules.AsNoTracking()
                .Where(x => x.IsEnabled && x.OriginalCourseId == originalId &&
                            x.SubstituteCourseId == substituteId)
                .Where(x => !x.MajorId.HasValue || x.MajorId == applicant.MajorId)
                .Where(x => !x.EffectiveGrade.HasValue || x.EffectiveGrade == applicant.Grade)
                .OrderByDescending(x => x.MajorId.HasValue)
                .ThenByDescending(x => x.EffectiveGrade.HasValue)
                .ThenBy(x => x.Id)
                .Select(x => new { x.Id, Original = x.OriginalCourse!.Name, Substitute = x.SubstituteCourse!.Name })
                .FirstOrDefaultAsync(ct);
            if (rule is null)
                return new ApplicationResult.Conflict(SharedResourceText.Get("Approvals.Substitution.EquivalencyRuleMissing"));
            if (await db.CourseSubstitutions.AnyAsync(x => x.StudentId == applicant.Id && x.OriginalCourseId == originalId && x.Status == ApprovalStatus.Submitted, ct))
                return new ApplicationResult.Conflict(SharedResourceText.Get("Approvals.Substitution.AlreadyPending"));
            var role = await routing.SnapshotAsync(CourseApprovalRouting.Substitution, ct);
            db.CourseSubstitutions.Add(new CourseSubstitution
            {
                Id = id, StudentId = applicant.Id, OriginalCourseId = originalId, SubstituteCourseId = substituteId,
                CourseEquivalencyRuleId = rule.Id, Reason = reason.Trim(), ReviewerRoleSnapshot = role
            });
            await routing.QueueAsync(CourseApprovalRouting.Substitution, id, role, applicant.CollegeId,
                NotificationText.Resource("Notifications.Templates.Approvals.SubstitutionPending"),
                NotificationText.Resource("Notifications.Templates.Approvals.SubstitutionPendingDetail",
                    applicant.Name, rule.Substitute, rule.Original), ct);
            return new ApplicationResult.Created(id);
        }, ct);
    }

    private Task<ApplicationResult> SubmitAsync(string type, Guid id, PreparedApprovalAttachments? prepared,
        Func<CourseApplicant, Task<ApplicationResult>> apply, CancellationToken ct)
    {
        var commitStarted = false;
        return db.ExecuteInRetriableTransactionAsync<ApplicationResult>(async transaction =>
        {
            // A transient failure during commit may have left a durable request. Never re-upload or re-notify.
            if (commitStarted)
            {
                if (await ExistsAsync(type, id, ct))
                {
                    prepared?.MarkSaved();
                    return new ApplicationResult.Created(id);
                }
                prepared?.MarkSaveRolledBack();
                commitStarted = false;
            }
            if (!await ApprovalWindowQueries.IsOpenAsync(db, type, DateTime.UtcNow, ct))
                return new ApplicationResult.Conflict(SharedResourceText.Get("ApprovalApplicationWindows.Messages.WindowClosed"));
            var applicant = await queries.ApplicantAsync(userId, ct);
            if (applicant is null) return new ApplicationResult.StudentMissing();
            try
            {
                var result = await apply(applicant);
                if (result is not ApplicationResult.Created) return result;
                await db.SaveChangesAsync(ct);
                commitStarted = true;
                prepared?.MarkSaveStarted();
                await transaction.CommitAsync(ct);
                prepared?.MarkSaved();
                return result;
            }
            catch
            {
                db.ChangeTracker.Clear();
                throw;
            }
        }, ct, IsolationLevel.Serializable);
    }

    private Task<bool> ExistsAsync(string type, Guid id, CancellationToken ct) => type switch
    {
        CourseApprovalRouting.Exemption => db.CourseExemptions.AnyAsync(x => x.Id == id, ct),
        CourseApprovalRouting.Deferred => db.DeferredExams.AnyAsync(x => x.Id == id, ct),
        CourseApprovalRouting.Substitution => db.CourseSubstitutions.AnyAsync(x => x.Id == id, ct),
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };
}
