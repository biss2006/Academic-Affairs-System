using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.CourseSelection;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application;

// The caller owns the serializable transaction, including the released seat and notifications.
internal sealed class WaitlistService(AppDbContext db, EnrollmentPolicy policy)
{
    internal async Task<CourseEnrollment?> PromoteNextWaitlistedAsync(
        CourseSelectionOffering offering,
        CancellationToken cancellationToken)
    {
        var round = offering.CourseSelectionRound!;
        if (!CourseSelectionRules.CanPromoteWaitlist(round, DateTime.UtcNow))
            return null;

        var enrolledCount = await db.CourseEnrollments.CountAsync(
            x =>
                x.CourseSelectionOfferingId == offering.Id &&
                x.Status == CourseEnrollmentStatus.Enrolled,
            cancellationToken);
        var now = DateTime.UtcNow;
        await foreach (var candidate in CandidatesAsync(offering.Id, cancellationToken))
        {
            var eligibility = await policy.EvaluateWaitlistAsync(
                candidate.Student!,
                offering,
                cancellationToken);
            if (eligibility.ErrorKey is not null)
            {
                candidate.Status = CourseEnrollmentStatus.Expired;
                candidate.WithdrawnAt = now;
                candidate.WaitlistResolvedAt = now;
                candidate.WaitlistResolutionReason = WaitlistReason.Encode(eligibility.ErrorKey, eligibility.ErrorArguments);
                if (candidate.Student!.UserId is Guid invalidUserId)
                {
                    db.Notifications.Add(NotificationText.Create(invalidUserId,
                        NotificationText.Resource("CourseSelections.Messages.WaitlistExpired"),
                        NotificationText.Resource("Notifications.Templates.CourseSelection.WaitlistExpiredDetail", offering.TeachingTask!.Course!.Name,
                                NotificationText.Resource(eligibility.ErrorKey, eligibility.ErrorArguments)),
                        "/course-selections", NotificationCategory.CourseSelection));
                }
                continue;
            }

            var effectiveCapacity = CourseSelectionRules.EffectiveCapacity(
                offering.Capacity,
                eligibility.IsRetake);
            if (enrolledCount >= effectiveCapacity)
                continue;

            candidate.Status = CourseEnrollmentStatus.Enrolled;
            candidate.EnrollmentType = eligibility.IsRetake
                ? EnrollmentType.Retake
                : EnrollmentType.Normal;
            candidate.EnrolledAt = now;
            candidate.WaitlistResolvedAt = now;
            candidate.WaitlistResolutionReason = WaitlistReason.Promoted;
            candidate.WithdrawnAt = null;
            await ExpireOtherWaitlistsForCourseAsync(
                [candidate.StudentId],
                offering.TeachingTask!.CourseId,
                round.AcademicTermId,
                offering.Id,
                now,
                cancellationToken);
            if (candidate.Student!.UserId is Guid userId)
            {
                db.Notifications.Add(NotificationText.Create(userId,
                    NotificationText.Resource("CourseSelections.Messages.WaitlistPromoted"),
                    NotificationText.Resource("Notifications.Templates.CourseSelection.WaitlistPromotedDetail", offering.TeachingTask.Course!.Name),
                    "/course-selections", NotificationCategory.CourseSelection));
            }
            return candidate;
        }

        return null;
    }

    private async IAsyncEnumerable<CourseEnrollment> CandidatesAsync(
        Guid offeringId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The caller saves queue changes after promotion. Pages therefore see a stable roster.
        const int pageSize = 32;
        for (var offset = 0; ; offset += pageSize)
        {
            var page = await WaitlistOrder.Ordered(db.CourseEnrollments
                .Include(x => x.Student)
                .ThenInclude(x => x!.AdministrativeClass)
                .Where(x => x.CourseSelectionOfferingId == offeringId && x.Status == CourseEnrollmentStatus.Waitlisted))
                .Skip(offset).Take(pageSize)
                .ToListAsync(cancellationToken);
            foreach (var candidate in page) yield return candidate;
            if (page.Count < pageSize) yield break;
        }
    }

    public async Task ExpireOtherWaitlistsForCourseAsync(
        IReadOnlyCollection<Guid> studentIds,
        Guid courseId,
        Guid academicTermId,
        Guid retainedOfferingId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var otherWaitlists = await db.CourseEnrollments
            .WhereIn(studentIds, x => x.StudentId)
            .Where(x =>
                x.CourseSelectionOfferingId != retainedOfferingId &&
                x.Status == CourseEnrollmentStatus.Waitlisted &&
                x.CourseSelectionOffering!.TeachingTask!.CourseId == courseId &&
                x.CourseSelectionOffering.CourseSelectionRound!.AcademicTermId ==
                    academicTermId)
            .ToListAsync(cancellationToken);
        foreach (var waitlist in otherWaitlists)
        {
            waitlist.Status = CourseEnrollmentStatus.Expired;
            waitlist.WithdrawnAt = now;
            waitlist.WaitlistResolvedAt = now;
            waitlist.WaitlistResolutionReason = WaitlistReason.OtherClass;
        }
    }
}
