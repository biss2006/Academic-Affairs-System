using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Modules.CourseSelection.Application;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;

namespace Jiaowu.Api.Infrastructure.Academic;

// Shares the review transaction and change tracker with both participating modules.
internal sealed class StatusReviewEffects(AppDbContext db) : IStatusReviewEffects
{
    public string WaitlistCancellationReason => WaitlistReason.StatusChange;

    public void Record(Guid actorId, StudentStatusChange change, bool approved, string? comment, DateTime reviewedAt) =>
        new ApprovalReviewWriter(db, actorId).Record(change, approved, comment, reviewedAt);

    public void RecordReceivingCollege(Guid actorId, StudentStatusChange change, Guid collegeId, bool approved, string? comment) =>
        new ApprovalReviewWriter(db, actorId).RecordReceivingCollege(change, collegeId, approved, comment);

    public async Task PromoteAsync(HashSet<Guid> releasedOfferingIds, CancellationToken token)
    {
        var offerings = await db.CourseSelectionOfferings
            .Include(x => x.CourseSelectionRound).ThenInclude(x => x!.EligibleGrades)
            .Include(x => x.TeachingTask).ThenInclude(x => x!.Course)
            .Where(x => releasedOfferingIds.Contains(x.Id)).ToListAsync(token);
        var selections = new WaitlistService(db, new EnrollmentPolicy(db));
        foreach (var offering in offerings)
            await selections.PromoteNextWaitlistedAsync(offering, token);
    }
}
