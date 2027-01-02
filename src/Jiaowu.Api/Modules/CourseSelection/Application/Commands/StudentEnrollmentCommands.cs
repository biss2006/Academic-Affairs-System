using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.CourseSelection;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Commands;

internal sealed class StudentEnrollmentCommands(
    AppDbContext db, EnrollmentAccess access, EnrollmentPolicy policy, WaitlistService waitlist,
    IStringLocalizer<SharedResource>? localizer)
{
    private Task<CourseSelectionOffering?> LoadOfferingAsync(Guid id, CancellationToken cancellationToken) =>
        db.CourseSelectionOfferings
            .Include(x => x.CourseSelectionRound)
            .ThenInclude(x => x!.EligibleGrades)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Classes)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<EnrollmentResult> Enroll(
        Guid offeringId,
        CancellationToken cancellationToken,
        Guid? replaceEnrollmentId = null)
    {
        return await SelectionTransaction.ExecuteAsync(db,
            async () =>
            {
                var student = await access.CurrentStudentAsync(cancellationToken);
                if (student is null) return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheCurrentAccountIsNotLinkedToAnActiveStudentRecordContactAcademicAdministration"));
                if (student.Status != StudentStatus.Active)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.OnlyActiveStudentsCanEnrollInCourses"));

                var offering = await LoadOfferingAsync(offeringId, cancellationToken);
                if (offering is null) return new EnrollmentResult.Missing();
                var round = offering.CourseSelectionRound!;
                var task = offering.TeachingTask!;
                if (await TeachingTaskRosterQuery.BlockedStudentIdsForTask(db, task.Id)
                        .ContainsAsync(student.Id, cancellationToken))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelections.Messages.ClassWithdrawnByStatusChange"));
                var now = DateTime.UtcNow;
                if (!CourseSelectionRules.IsSelectionOpen(round, now))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheEnrollmentRoundIsNotCurrentlyOpen"));
                if (task.Status != TeachingTaskStatus.Published)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ThisTeachingClassIsCurrentlyUnavailableForEnrollment"));
                if (!CourseSelectionRules.IsGradeEligible(
                        round.EligibleGrades.Select(x => x.Grade),
                        student.AdministrativeClass!.Grade))
                {
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.YourYearIsNotEligibleForThisEnrollmentRound"));
                }
                if (!offering.IsOpenToAll &&
                    !task.Classes.Any(x =>
                        x.AdministrativeClassId == student.AdministrativeClassId))
                    return new EnrollmentResult.Forbidden();

                var isRetake = await policy.IsEligibleForRetakeAsync(
                    student.Id,
                    task.CourseId,
                    round.AcademicTermId,
                    cancellationToken);
                if (round.Scope == CourseSelectionScope.RetakeOnly && !isRetake)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ThisRoundIsLimitedToStudentsRetakingAPreviouslyFailedCourse"));

                var existing = await db.CourseEnrollments.FirstOrDefaultAsync(
                    x =>
                        x.CourseSelectionOfferingId == offering.Id &&
                        x.StudentId == student.Id,
                    cancellationToken);
                if (existing?.Status == CourseEnrollmentStatus.Enrolled)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.YouAreAlreadyEnrolledInThisClass"));

                CourseSelectionOffering? source = null;
                if (replaceEnrollmentId is Guid sourceId)
                {
                    var original = await db.CourseEnrollments.SingleOrDefaultAsync(
                        x => x.Id == sourceId && x.StudentId == student.Id, cancellationToken);
                    if (original is null) return new EnrollmentResult.Missing();
                    source = await LoadOfferingAsync(original.CourseSelectionOfferingId, cancellationToken);
                    if (source is null || source.CourseSelectionRoundId != round.Id ||
                        original.Status != CourseEnrollmentStatus.Enrolled || source.Id == offering.Id)
                        return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.InvalidSwapSource"));
                    if (!CourseSelectionRules.CanWithdraw(round, now))
                        return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ThisRoundNoLongerPermitsWithdrawalsOrWaitlistChanges"));
                    if (await db.CourseEnrollments.AnyAsync(x => x.CourseSelectionOfferingId == offering.Id &&
                            x.Status == CourseEnrollmentStatus.Waitlisted, cancellationToken))
                        return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.SwapQueue"));

                    // Evaluate credits, duplicate courses and schedules against the replacement roster.
                    // SelectionTransaction rolls this write back on every unsuccessful result.
                    original.Status = CourseEnrollmentStatus.Withdrawn;
                    original.WithdrawnAt = now;
                    await db.SaveChangesAsync(cancellationToken);
                }

                if (!await policy.HasSeatAsync(offering, isRetake, cancellationToken))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ThisTeachingClassIsFull"));

                var eligibility = await policy.CheckCourseAsync(student, offering, isRetake,
                    waitlist: false, cancellationToken);
                if (eligibility.ErrorKey is not null)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get(localizer, eligibility.ErrorKey, eligibility.ErrorArguments));

                if (existing is null)
                {
                    existing = new CourseEnrollment
                    {
                        CourseSelectionOfferingId = offering.Id,
                        StudentId = student.Id,
                        EnrollmentType = isRetake ? EnrollmentType.Retake : EnrollmentType.Normal
                    };
                    db.CourseEnrollments.Add(existing);
                }
                else
                {
                    existing.Status = CourseEnrollmentStatus.Enrolled;
                    existing.EnrolledAt = now;
                    existing.WaitlistedAt = null;
                    existing.WaitlistResolvedAt = null;
                    existing.WaitlistResolutionReason = null;
                    existing.WithdrawnAt = null;
                    existing.EnrollmentType = isRetake ? EnrollmentType.Retake : EnrollmentType.Normal;
                }
                await waitlist.ExpireOtherWaitlistsForCourseAsync(
                    [student.Id],
                    task.CourseId,
                    round.AcademicTermId,
                    offering.Id,
                    now,
                    cancellationToken);
                if (source is not null)
                {
                    await db.SaveChangesAsync(cancellationToken);
                    await waitlist.PromoteNextWaitlistedAsync(source, cancellationToken);
                    if (student.UserId is Guid userId)
                        db.Notifications.Add(NotificationText.Create(userId,
                            NotificationText.Resource("Notifications.Templates.CourseSelection.Swapped"),
                            NotificationText.Resource("Notifications.Templates.CourseSelection.SwapDetail",
                                source.TeachingTask!.Course!.Name, source.TeachingTask.TaskNumber,
                                task.Course!.Name, task.TaskNumber),
                            "/course-selections", NotificationCategory.CourseSelection));
                }
                return new EnrollmentResult.Enrolled(existing.Id, isRetake);
            },
            cancellationToken);
    }

    public async Task<EnrollmentResult> JoinWaitlist(
        Guid offeringId,
        CancellationToken cancellationToken)
    {
        return await SelectionTransaction.ExecuteAsync(db,
            async () =>
            {
                var student = await access.CurrentStudentAsync(cancellationToken);
                if (student is null) return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheCurrentAccountIsNotLinkedToAnActiveStudentRecordContactAcademicAdministration"));

                var offering = await LoadOfferingAsync(offeringId, cancellationToken);
                if (offering is null) return new EnrollmentResult.Missing();
                var round = offering.CourseSelectionRound!;
                var now = DateTime.UtcNow;
                if (!CourseSelectionRules.IsSelectionOpen(round, now))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheEnrollmentRoundIsNotCurrentlyOpen"));

                var existing = await db.CourseEnrollments.FirstOrDefaultAsync(
                    x =>
                        x.CourseSelectionOfferingId == offering.Id &&
                        x.StudentId == student.Id,
                    cancellationToken);
                if (existing?.Status == CourseEnrollmentStatus.Enrolled)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.YouAreAlreadyEnrolledInThisClass"));
                if (existing?.Status == CourseEnrollmentStatus.Waitlisted)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.YouAreAlreadyOnThisClassWaitlist"));

                var eligibility = await policy.EvaluateWaitlistAsync(
                    student,
                    offering,
                    cancellationToken);
                if (eligibility.ErrorKey is not null)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get(localizer, eligibility.ErrorKey, eligibility.ErrorArguments));

                var sameCourseWaitlistExists = await db.CourseEnrollments.AnyAsync(
                    x =>
                        x.StudentId == student.Id &&
                        x.Status == CourseEnrollmentStatus.Waitlisted &&
                        x.CourseSelectionOffering!.TeachingTask!.CourseId ==
                            offering.TeachingTask!.CourseId &&
                        x.CourseSelectionOffering.CourseSelectionRound!.AcademicTermId ==
                            round.AcademicTermId,
                    cancellationToken);
                if (sameCourseWaitlistExists)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.YouAreAlreadyWaitlistedForAnotherClassOfThisCourseInThisTerm"));

                if (await policy.HasSeatAsync(offering, eligibility.IsRetake, cancellationToken))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ThisClassStillHasPlacesEnrollDirectly"));

                if (existing is null)
                {
                    existing = new CourseEnrollment
                    {
                        CourseSelectionOfferingId = offering.Id,
                        StudentId = student.Id,
                        Status = CourseEnrollmentStatus.Waitlisted,
                        EnrollmentType = eligibility.IsRetake
                            ? EnrollmentType.Retake
                            : EnrollmentType.Normal,
                        WaitlistedAt = now
                    };
                    db.CourseEnrollments.Add(existing);
                }
                else
                {
                    existing.Status = CourseEnrollmentStatus.Waitlisted;
                    existing.EnrollmentType = eligibility.IsRetake
                        ? EnrollmentType.Retake
                        : EnrollmentType.Normal;
                    existing.WaitlistedAt = now;
                    existing.WaitlistResolvedAt = null;
                    existing.WaitlistResolutionReason = null;
                    existing.WithdrawnAt = null;
                }

                await db.SaveChangesAsync(cancellationToken);
                var positions = await WaitlistOrder.PositionsAsync(db, [offering.Id], student.Id, cancellationToken);
                var position = positions[offering.Id];
                return new EnrollmentResult.Waitlisted(existing.Id, position, eligibility.IsRetake);
            },
            cancellationToken);
    }

    public async Task<EnrollmentResult> Withdraw(Guid id, CancellationToken cancellationToken)
    {
        return await SelectionTransaction.ExecuteAsync(db,
            async () =>
            {
                var student = await access.CurrentStudentAsync(cancellationToken);
                if (student is null) return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheCurrentAccountIsNotLinkedToAnActiveStudentRecordContactAcademicAdministration"));
                var enrollment = await db.CourseEnrollments
                    .Include(x => x.CourseSelectionOffering)
                    .ThenInclude(x => x!.CourseSelectionRound)
                    .ThenInclude(x => x!.EligibleGrades)
                    .Include(x => x.CourseSelectionOffering)
                    .ThenInclude(x => x!.TeachingTask)
                    .ThenInclude(x => x!.Course)
                    .FirstOrDefaultAsync(
                        x => x.Id == id && x.StudentId == student.Id,
                        cancellationToken);
                if (enrollment is null) return new EnrollmentResult.Missing();
                var wasEnrolled = enrollment.Status == CourseEnrollmentStatus.Enrolled;
                var wasWaitlisted =
                    enrollment.Status == CourseEnrollmentStatus.Waitlisted;
                if (!wasEnrolled && !wasWaitlisted)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheCourseHasAlreadyBeenDroppedOrTheWaitlistHasEnded"));
                if (!CourseSelectionRules.CanWithdraw(
                        enrollment.CourseSelectionOffering!.CourseSelectionRound!,
                        DateTime.UtcNow))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ThisRoundNoLongerPermitsWithdrawalsOrWaitlistChanges"));

                enrollment.Status = wasWaitlisted
                    ? CourseEnrollmentStatus.Cancelled
                    : CourseEnrollmentStatus.Withdrawn;
                enrollment.WithdrawnAt = DateTime.UtcNow;
                if (wasEnrolled)
                {
                    // Promotion queries must see the released seat in this transaction.
                    await db.SaveChangesAsync(cancellationToken);
                    await waitlist.PromoteNextWaitlistedAsync(
                        enrollment.CourseSelectionOffering,
                        cancellationToken);
                }
                // Keep the response shape without exposing another student's identity.
                return new EnrollmentResult.Withdrawn(wasWaitlisted, PromotedStudentId: null);
            },
            cancellationToken);
    }
}
