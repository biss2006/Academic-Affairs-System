using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal enum CourseReviewResult { Saved, Missing, Forbidden, Processed, PublishedGrade }

internal sealed class CourseReviewCommand(AppDbContext db, CurrentUserScope current)
{
    private readonly CourseApprovalAccess access = new(db, current);

    public Task<CourseReviewResult> Exemption(Guid id, bool approve, string? comment, CancellationToken ct) =>
        ReviewAsync(access.Exemptions.Include(x => x.TeachingTask).ThenInclude(x => x!.Course),
            id, approve, comment, ct);

    public Task<CourseReviewResult> Deferred(Guid id, bool approve, string? comment, CancellationToken ct) =>
        ReviewAsync(access.Deferred.Include(x => x.TeachingTask).ThenInclude(x => x!.Course),
            id, approve, comment, ct);

    public Task<CourseReviewResult> Substitution(Guid id, bool approve, string? comment, CancellationToken ct) =>
        ReviewAsync(access.Substitutions.Include(x => x.OriginalCourse).Include(x => x.SubstituteCourse),
            id, approve, comment, ct);

    private Task<CourseReviewResult> ReviewAsync<T>(
        IQueryable<T> source, Guid id, bool approve, string? comment, CancellationToken ct)
        where T : class, ICourseApproval =>
        db.ExecuteInRetriableTransactionAsync(async transaction =>
        {
            var request = await source.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (request is null) return CourseReviewResult.Missing;
            if (!access.CanReview(request.ReviewerRoleSnapshot)) return CourseReviewResult.Forbidden;
            if (request.Status != ApprovalStatus.Submitted) return CourseReviewResult.Processed;

            // Only start tracking a fresh write set after the scoped read has authorized this attempt.
            db.ChangeTracker.Clear();
            db.Entry(request).State = EntityState.Unchanged;
            if (approve && !await ApplyGradeEffectAsync(request, ct))
                return CourseReviewResult.PublishedGrade;

            var now = DateTime.UtcNow;
            request.Status = approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
            request.ReviewComment = comment?.Trim();
            request.ReviewedAt = now;
            request.ReviewedByUserId = current.UserId;
            db.ApprovalReviewEvents.Add(new ApprovalReviewEvent
            {
                Type = request switch
                {
                    CourseExemption => "CourseExemption",
                    DeferredExam => "DeferredExam",
                    CourseSubstitution => "CourseSubstitution",
                    _ => throw new InvalidOperationException()
                },
                ApprovalId = id,
                ReviewerUserId = current.UserId,
                ReviewedAt = now,
                Approved = approve,
                Comment = request.ReviewComment
            });
            var userId = await db.Students.Where(x => x.Id == request.StudentId)
                .Select(x => x.UserId).FirstOrDefaultAsync(ct);
            if (userId.HasValue)
            {
                var (title, content) = Message(request, approve);
                db.Notifications.Add(NotificationText.Create(userId.Value, title, content,
                    "/approvals", NotificationCategory.Approval));
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return CourseReviewResult.Saved;
        }, ct, IsolationLevel.Serializable);

    private async Task<bool> ApplyGradeEffectAsync(ICourseApproval request, CancellationToken ct)
    {
        // An approved substitution is resolved by the curriculum and graduation queries.
        if (request is CourseSubstitution) return true;
        var (taskId, status) = request switch
        {
            CourseExemption ex => (ex.TeachingTaskId, GradeExamStatus.Exempt),
            DeferredExam exam => (exam.TeachingTaskId, GradeExamStatus.Deferred),
            _ => throw new InvalidOperationException()
        };
        var record = await db.GradeRecords.Include(x => x.GradeSheet)
            .FirstOrDefaultAsync(x => x.GradeSheet!.TeachingTaskId == taskId && x.StudentId == request.StudentId, ct);
        if (record is not null && (record.PublishedAt.HasValue || record.GradeSheet!.Status == GradeSheetStatus.Published))
            return false;

        var eligibility = await db.ExamEligibilityDecisions.FirstOrDefaultAsync(x =>
            x.TeachingTaskId == taskId && x.StudentId == request.StudentId && x.Cancelled, ct);
        if (eligibility is not null)
        {
            eligibility.PreviousExamStatus = status;
            if (status == GradeExamStatus.Exempt) eligibility.PreviousGradeResult = null;
        }
        if (record is null || record.ExamStatus == GradeExamStatus.Disqualified) return true;
        record.ExamStatus = status;
        if (status == GradeExamStatus.Exempt)
        {
            record.RegularScore = null;
            record.FinalScore = null;
            record.TotalScore = null;
            record.GradePoint = null;
        }
        return true;
    }

    private static (NotificationText Title, NotificationText Content) Message(ICourseApproval request, bool approve)
    {
        if (!approve)
        {
            var title = request switch
            {
                CourseExemption => NotificationText.Resource("Notifications.Templates.Approvals.CourseExemptionRejected"),
                DeferredExam => NotificationText.Resource("Notifications.Templates.Approvals.DeferredExamRejected"),
                CourseSubstitution => NotificationText.Resource("Notifications.Templates.Approvals.CourseSubstitutionRejected"),
                _ => throw new InvalidOperationException()
            };
            return (title, string.IsNullOrWhiteSpace(request.ReviewComment)
                ? NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeRejectedDetail")
                : request.ReviewComment);
        }
        return request switch
        {
            CourseExemption ex => (NotificationText.Resource("Notifications.Templates.Approvals.CourseExemptionApproved"),
                NotificationText.Resource("Notifications.Templates.Approvals.CourseExemptionApprovedDetail", ex.TeachingTask!.Course!.Name)),
            DeferredExam exam => (NotificationText.Resource("Notifications.Templates.Approvals.DeferredExamApproved"),
                NotificationText.Resource("Notifications.Templates.Approvals.DeferredExamApprovedDetail", exam.TeachingTask!.Course!.Name)),
            CourseSubstitution sub => (NotificationText.Resource("Notifications.Templates.Approvals.CourseSubstitutionApproved"),
                NotificationText.Resource("Notifications.Templates.Approvals.CourseSubstitutionApprovedDetail",
                    sub.SubstituteCourse!.Name, sub.OriginalCourse!.Name)),
            _ => throw new InvalidOperationException()
        };
    }
}
