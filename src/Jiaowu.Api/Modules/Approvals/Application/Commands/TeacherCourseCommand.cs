using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class TeacherCourseCommand(AppDbContext db, CurrentUserScope current)
{
    private readonly TeacherCourseAccess access = new(db, current);

    public Task<ApprovalCommandResult> SubmitAsync(Guid termId, Guid courseId, string? statement, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var teacherId = await access.CurrentTeacherIdAsync(ct);
            if (!teacherId.HasValue) return TeacherNotLinked();
            var error = await ValidateCourseAsync(termId, courseId, ct);
            if (error is not null) return error;

            var item = await FindAsync(termId, teacherId.Value, courseId, ct);
            if (item?.Status is TeacherCourseApplicationStatus.Pending or TeacherCourseApplicationStatus.Approved)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("TeacherCourseApplications.Messages.ApplicationAlreadySubmittedOrApproved"));
            item ??= Create(termId, teacherId.Value, courseId);
            item.Status = TeacherCourseApplicationStatus.Pending;
            item.Statement = Normalize(statement);
            item.ReviewComment = null;
            item.SubmittedAt = DateTime.UtcNow;
            item.ReviewedAt = null;
            item.ReviewedByUserId = null;
            return new ApprovalCommandResult(ApprovalCommandStatus.Created, Id: item.Id);
        }, ct);

    public Task<ApprovalCommandResult> WithdrawAsync(Guid id, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var teacherId = await access.CurrentTeacherIdAsync(ct);
            if (!teacherId.HasValue) return TeacherNotLinked();
            var item = await db.TeacherCourseApplications.FirstOrDefaultAsync(
                x => x.Id == id && x.TeacherId == teacherId.Value, ct);
            if (item is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            if (item.Status != TeacherCourseApplicationStatus.Pending)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("TeacherCourseApplications.Messages.OnlyPendingCanWithdraw"));
            item.Status = TeacherCourseApplicationStatus.Withdrawn;
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);

    public Task<ApprovalCommandResult> AssignAsync(Guid termId, Guid teacherId, Guid courseId, string? comment, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var error = await ValidateCourseAsync(termId, courseId, ct);
            if (error is not null) return error;
            if (!await access.CanAssignAsync(teacherId, ct))
                return ApprovalCommandResult.Invalid(SharedResourceText.Get("TeacherCourseApplications.Messages.TeacherUnavailable"));

            var item = await FindAsync(termId, teacherId, courseId, ct);
            if (item?.Status == TeacherCourseApplicationStatus.Approved)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("TeacherCourseApplications.Messages.TeacherAlreadyQualified"));
            item ??= Create(termId, teacherId, courseId);
            new ApprovalReviewWriter(db, current.UserId).Record(item, true,
                Normalize(comment) ?? SharedResourceText.Get("TeacherCourseApplications.Messages.DirectAssignment"));
            return new ApprovalCommandResult(ApprovalCommandStatus.Assigned, Id: item.Id);
        }, ct);

    public Task<ApprovalCommandResult> ReviewAsync(Guid id, TeacherCourseApplicationStatus status, string? comment, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            if (status is not (TeacherCourseApplicationStatus.Approved or TeacherCourseApplicationStatus.Rejected))
                return ApprovalCommandResult.Invalid(SharedResourceText.Get("TeacherCourseApplications.Messages.InvalidReviewDecision"));
            var item = await access.Applications.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (item is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            if (item.Status != TeacherCourseApplicationStatus.Pending)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("TeacherCourseApplications.Messages.OnlyPendingCanReview"));
            new ApprovalReviewWriter(db, current.UserId).Record(item, status == TeacherCourseApplicationStatus.Approved, Normalize(comment));
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);

    private async Task<ApprovalCommandResult?> ValidateCourseAsync(Guid termId, Guid courseId, CancellationToken ct)
    {
        if (!await db.AcademicTerms.AnyAsync(x => x.Id == termId && x.IsEnabled && !x.IsArchived, ct))
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTermDoesNotExistOrIsDisabled"));
        if (!await db.Courses.AnyAsync(x => x.Id == courseId && x.IsEnabled && !x.IsArchived, ct))
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("TeacherCourseApplications.Messages.CourseUnavailable"));
        return null;
    }

    private Task<TeacherCourseApplication?> FindAsync(Guid termId, Guid teacherId, Guid courseId, CancellationToken ct) =>
        db.TeacherCourseApplications.FirstOrDefaultAsync(x =>
            x.AcademicTermId == termId && x.TeacherId == teacherId && x.CourseId == courseId, ct);

    private TeacherCourseApplication Create(Guid termId, Guid teacherId, Guid courseId)
    {
        var item = new TeacherCourseApplication
        {
            AcademicTermId = termId, TeacherId = teacherId, CourseId = courseId, SubmittedAt = DateTime.UtcNow
        };
        db.TeacherCourseApplications.Add(item);
        return item;
    }

    private static ApprovalCommandResult TeacherNotLinked() =>
        ApprovalCommandResult.Conflict(SharedResourceText.Get("TeacherCourseApplications.Messages.ActiveTeacherNotLinked"));

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
