using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Approvals.Contracts;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class StudentLeaveCommands(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<ApprovalCommandResult> CreateAsync(CreateStudentLeaveRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Type) || request.StartAt == default || request.EndAt == default || request.EndAt <= request.StartAt || string.IsNullOrWhiteSpace(request.Reason))
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("StudentLeaves.Messages.InvalidLeaveRequest"));
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return new ApprovalCommandResult(ApprovalCommandStatus.Forbidden);
        var leave = new StudentLeave { StudentId = studentId.Value, Type = request.Type, StartAt = request.StartAt.UtcDateTime,
            EndAt = request.EndAt.UtcDateTime, Reason = request.Reason.Trim() };
        db.StudentLeaves.Add(leave);
        await db.SaveChangesAsync(ct);
        return new ApprovalCommandResult(ApprovalCommandStatus.Assigned, Id: leave.Id);
    }

    public async Task<ApprovalCommandResult> ReviewAsync(Guid id, ReviewStudentLeaveRequest request, CancellationToken ct)
    {
        if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment))
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("StudentLeaves.Messages.RejectionCommentRequired"));
        return await db.ExecuteInRetriableTransactionAsync<ApprovalCommandResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var writer = new ApprovalReviewWriter(db, scope.Current.UserId);
            if (!await writer.ReviewLeaveAsync(Scoped(), id, request.Approved, request.Comment, ct))
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("StudentLeaves.Messages.RequestUnavailableForReview"));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);
    }

    public async Task<ApprovalCommandResult> WithdrawAsync(Guid id, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var updated = await db.StudentLeaves.Where(x => x.Id == id && x.Student!.UserId == scope.Current.UserId && x.Status == StudentLeaveStatus.Submitted)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, StudentLeaveStatus.Withdrawn).SetProperty(x => x.UpdatedAt, now), ct);
        return updated == 1 ? new ApprovalCommandResult(ApprovalCommandStatus.Updated) : ApprovalCommandResult.Conflict(SharedResourceText.Get("StudentLeaves.Messages.RequestUnavailable"));
    }

    public IQueryable<StudentLeave> Scoped()
    {
        var query = db.StudentLeaves.AsNoTracking();
        if (scope.Current.Scope == DataScope.All) return query;
        var collegeId = scope.Current.RestrictedCollegeId;
        return collegeId.HasValue ? query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) : query.Where(x => false);
    }
}
