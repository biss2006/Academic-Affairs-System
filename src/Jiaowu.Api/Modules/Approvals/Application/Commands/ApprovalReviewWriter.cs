using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

// The caller owns authorization and the transaction. Stage the decision and notices without saving early.
internal sealed partial class ApprovalReviewWriter(AppDbContext db, Guid reviewer) : IDormitoryReviewWriter, ISchedulingReviewWriter
{
    public void Record(ICourseApproval request, bool approved, string? comment)
    {
        var type = request switch
        {
            CourseExemption => "CourseExemption",
            DeferredExam => "DeferredExam",
            CourseSubstitution => "CourseSubstitution",
            _ => throw new InvalidOperationException()
        };
        var decision = AddEvent(type, request.Id, approved, comment);
        request.Status = approved ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        request.ReviewComment = decision.Comment;
        request.ReviewedAt = decision.ReviewedAt;
        request.ReviewedByUserId = decision.ReviewerUserId;
    }

    public void Record(GradeModification change, bool approved, string? comment = null)
    {
        var college = change.Status switch
        {
            GradeModificationStatus.TeacherSubmitted => true,
            GradeModificationStatus.CollegeApproved => false,
            _ => throw new InvalidOperationException("A completed grade change cannot be reviewed.")
        };
        var decision = AddEvent("GradeModification", change.Id, approved, comment, college ? "college" : "final");
        if (college)
        {
            change.CollegeReviewedAt = decision.ReviewedAt;
            change.CollegeReviewedByUserId = decision.ReviewerUserId;
        }
        else
        {
            change.FinalReviewedAt = decision.ReviewedAt;
            change.FinalReviewedByUserId = decision.ReviewerUserId;
        }
        if (!approved) change.ReviewComment = decision.Comment;
        change.Status = !approved ? GradeModificationStatus.Rejected
            : college ? GradeModificationStatus.CollegeApproved : GradeModificationStatus.Approved;
    }

    public async Task<bool> ReviewLeaveAsync(IQueryable<StudentLeave> scoped, Guid id,
        bool approved, string? comment, CancellationToken ct)
    {
        var decision = CreateEvent("StudentLeave", id, approved, comment);
        var status = approved ? StudentLeaveStatus.Approved : StudentLeaveStatus.Rejected;
        var updated = await scoped.Where(x => x.Id == id && x.Status == StudentLeaveStatus.Submitted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, status)
                .SetProperty(x => x.ReviewComment, decision.Comment)
                .SetProperty(x => x.ReviewedAt, decision.ReviewedAt)
                .SetProperty(x => x.ReviewedByUserId, decision.ReviewerUserId)
                .SetProperty(x => x.UpdatedAt, decision.ReviewedAt), ct);
        if (updated != 1) return false;
        db.ApprovalReviewEvents.Add(decision);
        return true;
    }

    public void Record(DormitoryApplication application, bool approved, string? comment)
    {
        var counselor = application.Status switch
        {
            DormitoryApplicationStatus.Submitted => true,
            DormitoryApplicationStatus.CounselorApproved => false,
            _ => throw new InvalidOperationException("A completed housing application cannot be reviewed.")
        };
        var decision = AddEvent("DormitoryApplication", application.Id, approved,
            string.IsNullOrWhiteSpace(comment) ? null : comment, counselor ? "counselor" : "final");
        if (counselor)
        {
            application.CounselorReviewedByUserId = decision.ReviewerUserId;
            application.CounselorReviewedAt = decision.ReviewedAt;
            application.CounselorComment = decision.Comment;
        }
        else
        {
            application.FinalReviewedByUserId = decision.ReviewerUserId;
            application.FinalReviewedAt = decision.ReviewedAt;
            application.FinalComment = decision.Comment;
        }
        application.Status = !approved ? DormitoryApplicationStatus.Rejected
            : counselor ? DormitoryApplicationStatus.CounselorApproved : DormitoryApplicationStatus.Approved;
    }

    // Status changes have their own transition history. A second generic event would duplicate audit rows.
    public void Record(StudentStatusChange change, bool approved, string? comment, DateTime reviewedAt)
    {
        var previous = change.State;
        var next = previous switch
        {
            StudentStatusChangeState.Submitted => StudentStatusChangeState.CounselorApproved,
            StudentStatusChangeState.CounselorApproved => StudentStatusChangeState.CollegeApproved,
            StudentStatusChangeState.CollegeApproved => StudentStatusChangeState.Approved,
            _ => throw new InvalidOperationException("The student status change is not awaiting review.")
        };
        change.State = approved ? next : StudentStatusChangeState.Rejected;
        if (change.State == StudentStatusChangeState.Approved) change.ApprovedAt = reviewedAt;
        change.ReviewComment = comment?.Trim();
        change.ReviewedAt = reviewedAt;
        db.StudentStatusChangeEvents.Add(new StudentStatusChangeEvent
        {
            StudentStatusChangeId = change.Id, FromState = previous, ToState = change.State,
            ActorUserId = reviewer, OccurredAt = reviewedAt, Comment = change.ReviewComment
        });
    }

    public void RecordReceivingCollege(StudentStatusChange change, Guid collegeId, bool approved, string? comment)
    {
        var now = DateTime.UtcNow;
        change.ReceivingCollegeId = collegeId;
        change.ReceivingCollegeReviewerId = reviewer;
        change.ReceivingCollegeReviewedAt = now;
        change.ReceivingCollegeReviewComment = comment?.Trim();
        // Acceptance leaves the application at CollegeApproved until university review.
        if (!approved) Record(change, false, comment, now);
    }

    private ApprovalReviewEvent AddEvent(string type, Guid id, bool approved, string? comment, string? stage = null)
    {
        var decision = CreateEvent(type, id, approved, comment, stage);
        db.ApprovalReviewEvents.Add(decision);
        return decision;
    }

    private ApprovalReviewEvent CreateEvent(string type, Guid id, bool approved, string? comment, string? stage = null) =>
        new()
        {
            Type = type, ApprovalId = id, ReviewerUserId = reviewer, ReviewedAt = DateTime.UtcNow,
            Stage = stage, Approved = approved, Comment = comment?.Trim()
        };

    public void Notify(Guid userId, NotificationText title, NotificationText content, string? link, NotificationCategory category) =>
        db.Notifications.Add(NotificationText.Create(userId, title, content, link, category));

    public static NotificationText RejectionDetail(string? comment,
        string fallback = "Notifications.Templates.Approvals.GradeChangeRejectedDetail") =>
        string.IsNullOrWhiteSpace(comment) ? NotificationText.Resource(fallback) : comment;
}
