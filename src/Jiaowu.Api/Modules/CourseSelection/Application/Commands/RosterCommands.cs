using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.CourseSelection;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Commands;

internal sealed class RosterCommands(
    AppDbContext db, ICurrentUserDataScope currentUserDataScope, EnrollmentAccess access,
    EnrollmentPolicy policy, WaitlistService waitlist)
{
    public async Task<EnrollmentResult> AdminEnroll(
        Guid id,
        IReadOnlyCollection<Guid> requestedIds,
        CancellationToken cancellationToken)
    {
        var studentIds = requestedIds.Distinct().ToArray();
        if (studentIds.Length == 0)
            return new EnrollmentResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.SelectAtLeastOneStudent"));
        if (studentIds.Length > 100)
            return new EnrollmentResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.AtMost100StudentsCanBeEnrolledAtOnce"));

        return await db.ExecuteInRetriableTransactionAsync<EnrollmentResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var offering = await db.CourseSelectionOfferings
                    .Include(x => x.CourseSelectionRound)
                    .ThenInclude(x => x!.EligibleGrades)
                    .Include(x => x.TeachingTask)
                    .ThenInclude(x => x!.Course)
                    .Include(x => x.TeachingTask)
                    .ThenInclude(x => x!.Classes)
                    .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
                if (offering is null) return new EnrollmentResult.Missing();
                var round = offering.CourseSelectionRound!;
                var task = offering.TeachingTask!;
                if (!CourseSelectionRules.SupportsProxyEnrollment(task.Course!.Nature))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.AdministrativeEnrollmentIsOnlyAvailableForRequiredGeneralCourses"));
                if (round.Status == CourseSelectionRoundStatus.Draft)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.AdministrativeEnrollmentIsOnlyAvailableAfterTheRoundOpens"));
                if (task.Status != TeachingTaskStatus.Published)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.AdministrativeEnrollmentIsUnavailableForThisClass"));

                var students = await db.Students
                    .Include(x => x.AdministrativeClass)
                    .WhereIn(studentIds, x => x.Id)
                    .OrderBy(x => x.StudentNumber)
                    .ToListAsync(cancellationToken);
                if (students.Count != studentIds.Length)
                    return new EnrollmentResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheSelectionContainsInvalidStudentRecords"));
                if (await TeachingTaskRosterQuery.BlockedStudentIdsForTask(db, task.Id)
                        .AnyAsync(studentId => studentIds.Contains(studentId), cancellationToken))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelections.Messages.StatusChangedStudentsCannotReenroll"));
                var inactive = students.FirstOrDefault(x => x.Status != StudentStatus.Active);
                if (inactive is not null)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Messages.InactiveStudent", inactive.StudentNumber, inactive.Name));
                var eligibleGrades = round.EligibleGrades
                    .Select(x => x.Grade)
                    .ToArray();
                var wrongGrade = students.FirstOrDefault(student =>
                    !CourseSelectionRules.IsGradeEligible(
                        eligibleGrades,
                        student.AdministrativeClass!.Grade));
                if (wrongGrade is not null)
                {
                    return new EnrollmentResult.Conflict(
                        SharedResourceText.Get("CourseSelection.Messages.IneligibleStudentYear", wrongGrade.StudentNumber, wrongGrade.Name));
                }
                var outOfScope = students.FirstOrDefault(student =>
                    !offering.IsOpenToAll &&
                    !task.Classes.Any(item =>
                        item.AdministrativeClassId == student.AdministrativeClassId));
                if (outOfScope is not null)
                {
                    return new EnrollmentResult.Conflict(
                        SharedResourceText.Get("CourseSelection.Messages.IneligibleStudentScope", outOfScope.StudentNumber, outOfScope.Name));
                }

                var existingEnrollments = await db.CourseEnrollments
                    .Where(x => x.CourseSelectionOfferingId == id)
                    .WhereIn(studentIds, x => x.StudentId)
                    .ToListAsync(cancellationToken);
                var alreadyEnrolled = existingEnrollments.FirstOrDefault(x =>
                    x.Status == CourseEnrollmentStatus.Enrolled);
                if (alreadyEnrolled is not null)
                {
                    var student = students.First(x => x.Id == alreadyEnrolled.StudentId);
                    return new EnrollmentResult.Conflict(
                        SharedResourceText.Get("CourseSelection.Messages.StudentAlreadyOnRoster", student.StudentNumber, student.Name));
                }

                var enrolledCount = await db.CourseEnrollments.CountAsync(
                    x =>
                        x.CourseSelectionOfferingId == id &&
                        x.Status == CourseEnrollmentStatus.Enrolled,
                    cancellationToken);
                if (enrolledCount + students.Count > offering.Capacity)
                {
                    return new EnrollmentResult.Conflict(
                        SharedResourceText.Get("CourseSelection.Messages.InsufficientPlaces", Math.Max(0, offering.Capacity - enrolledCount)));
                }

                var enrolledInTerm = db.CourseEnrollments.AsNoTracking()
                    .WhereIn(studentIds, x => x.StudentId)
                    .Where(x => x.Status == CourseEnrollmentStatus.Enrolled &&
                        x.CourseSelectionOffering!.CourseSelectionRound!.AcademicTermId == round.AcademicTermId);
                var selected = await enrolledInTerm.Select(x => new
                {
                    x.StudentId,
                    x.CourseSelectionOffering!.CourseSelectionRoundId,
                    x.CourseSelectionOffering.TeachingTaskId,
                    x.CourseSelectionOffering.TeachingTask!.CourseId,
                    x.CourseSelectionOffering.TeachingTask.Course!.Credits
                }).ToListAsync(cancellationToken);
                var duplicateStudentIds = selected.Where(x => x.CourseId == task.CourseId)
                    .Select(x => x.StudentId).ToHashSet();
                if (duplicateStudentIds.Count > 0)
                {
                    var student = students.First(x => duplicateStudentIds.Contains(x.Id));
                    return new EnrollmentResult.Conflict(
                        SharedResourceText.Get("CourseSelection.Messages.StudentAlreadySelectedCourse", student.StudentNumber, student.Name));
                }

                var candidateEntries = await policy.PublishedScheduleEntries(
                    round.AcademicTermId,
                    [task.Id],
                    cancellationToken);
                if (CourseSelectionRules.RequiresPublishedSchedule(task.SchedulingMode) &&
                    candidateEntries.Count == 0)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheClassTimetableIsNotPublishedAdministrativeEnrollmentIsUnavailable"));

                var selectedByStudent = selected.ToLookup(x => x.StudentId);
                var selectedTasks = enrolledInTerm.Select(x => x.CourseSelectionOffering!.TeachingTaskId);
                var schedules = await db.ScheduleEntries.AsNoTracking()
                    .Where(x => x.SchedulePlan!.AcademicTermId == round.AcademicTermId &&
                        x.SchedulePlan.Status == SchedulePlanStatus.Published && selectedTasks.Contains(x.TeachingTaskId))
                    .ToListAsync(cancellationToken);
                var schedulesByTask = schedules.ToLookup(x => x.TeachingTaskId);
                foreach (var student in students)
                {
                    var courses = selectedByStudent[student.Id];
                    var inRound = courses.Where(x => x.CourseSelectionRoundId == round.Id).ToList();
                    if (inRound.Sum(x => x.Credits) + task.Course.Credits > round.MaxCredits)
                        return new EnrollmentResult.Conflict(
                            SharedResourceText.Get("CourseSelection.Messages.StudentCreditLimit", student.StudentNumber, student.Name, round.MaxCredits));
                    if (CourseSelectionRules.HasReachedCourseLimit(round.MaxCourseCount, inRound.Count))
                        return new EnrollmentResult.Conflict(
                            SharedResourceText.Get("CourseSelection.Messages.StudentCourseLimit", student.StudentNumber, student.Name, round.MaxCourseCount));

                    var selectedEntries = courses.Select(x => x.TeachingTaskId).Distinct()
                        .SelectMany(taskId => schedulesByTask[taskId]);
                    if (CourseSelectionRules.HasScheduleConflict(candidateEntries, selectedEntries))
                    {
                        return new EnrollmentResult.Conflict(
                            SharedResourceText.Get("CourseSelection.Messages.StudentScheduleConflict", student.StudentNumber, student.Name));
                    }
                }

                await EnrollStudentsAsync(offering, studentIds, existingEnrollments, null, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new EnrollmentResult.RosterUpdated(students.Count);
            },
            cancellationToken,
            IsolationLevel.Serializable);
    }

    public async Task<EnrollmentResult> ForceEnroll(
        Guid offeringId,
        IReadOnlyCollection<Guid> requestedIds,
        CancellationToken cancellationToken)
    {
        var studentIds = requestedIds.Distinct().ToArray();
        if (studentIds.Length == 0)
            return new EnrollmentResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.SelectAtLeastOneStudent"));
        if (studentIds.Length > 100)
            return new EnrollmentResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.AtMost100StudentsCanBeForceEnrolledAtOnce"));

        return await db.ExecuteInRetriableTransactionAsync<EnrollmentResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var offering = await db.CourseSelectionOfferings
                    .Include(x => x.CourseSelectionRound)
                    .Include(x => x.TeachingTask)
                    .ThenInclude(x => x!.Course)
                    .FirstOrDefaultAsync(x => x.Id == offeringId, cancellationToken);
                if (offering is null) return new EnrollmentResult.Missing();
                var round = offering.CourseSelectionRound!;
                var task = offering.TeachingTask!;
                if (!currentUserDataScope.Current.CanAccessCollege(task.Course!.CollegeId))
                    return new EnrollmentResult.Forbidden();

                if (round.Status == CourseSelectionRoundStatus.Draft)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ForceEnrollmentIsOnlyAvailableAfterTheRoundOpens"));
                if (task.Status != TeachingTaskStatus.Published)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ThisTeachingClassIsCurrentlyUnavailableForEnrollment"));

                var students = await db.Students
                    .Include(x => x.AdministrativeClass)
                    .WhereIn(studentIds, x => x.Id)
                    .OrderBy(x => x.StudentNumber)
                    .ToListAsync(cancellationToken);
                if (students.Count != studentIds.Length)
                    return new EnrollmentResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheSelectionContainsInvalidStudentRecords"));
                if (students.Any(x => x.Status != StudentStatus.Active))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelections.Messages.OnlyActiveStudentsCanBeEnrolled"));
                if (await TeachingTaskRosterQuery.BlockedStudentIdsForTask(db, task.Id)
                        .AnyAsync(studentId => studentIds.Contains(studentId), cancellationToken))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelections.Messages.StatusChangedStudentsCannotReenroll"));

                var existingEnrollments = await db.CourseEnrollments
                    .Where(x => x.CourseSelectionOfferingId == offeringId)
                    .WhereIn(studentIds, x => x.StudentId)
                    .ToListAsync(cancellationToken);
                var alreadyEnrolled = existingEnrollments
                    .FirstOrDefault(x => x.Status == CourseEnrollmentStatus.Enrolled);
                if (alreadyEnrolled is not null)
                {
                    var dup = students.First(x => x.Id == alreadyEnrolled.StudentId);
                    return new EnrollmentResult.Conflict(
                        SharedResourceText.Get("CourseSelection.Messages.StudentAlreadyOnRoster", dup.StudentNumber, dup.Name));
                }

                var retakes = await policy.RetakeStudentIdsAsync(
                    studentIds, task.CourseId, round.AcademicTermId, cancellationToken);
                await EnrollStudentsAsync(offering, studentIds, existingEnrollments, retakes, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new EnrollmentResult.RosterUpdated(students.Count);
            },
            cancellationToken,
            IsolationLevel.Serializable);
    }

    private async Task EnrollStudentsAsync(
        CourseSelectionOffering offering, IReadOnlyCollection<Guid> studentIds,
        IReadOnlyCollection<CourseEnrollment> existing, IReadOnlySet<Guid>? retakes,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var byStudent = existing.ToDictionary(x => x.StudentId);
        foreach (var studentId in studentIds)
        {
            if (!byStudent.TryGetValue(studentId, out var enrollment))
            {
                enrollment = new CourseEnrollment { CourseSelectionOfferingId = offering.Id, StudentId = studentId };
                db.CourseEnrollments.Add(enrollment);
            }
            // Proxy enrollment preserves an existing classification. Forced enrollment rechecks history.
            if (retakes is not null)
                enrollment.EnrollmentType = retakes.Contains(studentId) ? EnrollmentType.Retake : EnrollmentType.Normal;
            enrollment.Status = CourseEnrollmentStatus.Enrolled;
            enrollment.EnrolledAt = now;
            enrollment.WaitlistedAt = null;
            enrollment.WaitlistResolvedAt = null;
            enrollment.WaitlistResolutionReason = null;
            enrollment.WithdrawnAt = null;
        }

        await waitlist.ExpireOtherWaitlistsForCourseAsync(studentIds, offering.TeachingTask!.CourseId,
            offering.CourseSelectionRound!.AcademicTermId, offering.Id, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<EnrollmentResult> AdminWithdraw(
        Guid offeringId,
        Guid enrollmentId,
        CancellationToken cancellationToken)
    {
        return await db.ExecuteInRetriableTransactionAsync<EnrollmentResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var enrollment = await db.CourseEnrollments
                    .Include(x => x.CourseSelectionOffering)
                    .ThenInclude(x => x!.CourseSelectionRound)
                    .ThenInclude(x => x!.EligibleGrades)
                    .Include(x => x.CourseSelectionOffering)
                    .ThenInclude(x => x!.TeachingTask)
                    .ThenInclude(x => x!.Course)
                    .FirstOrDefaultAsync(
                        x =>
                            x.Id == enrollmentId &&
                            x.CourseSelectionOfferingId == offeringId,
                        cancellationToken);
                if (enrollment is null) return new EnrollmentResult.Missing();
                var offering = enrollment.CourseSelectionOffering!;
                if (!CourseSelectionRules.SupportsProxyEnrollment(
                        offering.TeachingTask!.Course!.Nature))
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.AdministrativeRosterChangesAreOnlyAvailableForRequiredGeneralCourses"));
                if (offering.TeachingTask.Status != TeachingTaskStatus.Published)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheRosterForThisClassCannotCurrentlyBeChanged"));
                if (enrollment.Status != CourseEnrollmentStatus.Enrolled)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.TheStudentIsNoLongerOnThisClassRoster"));

                enrollment.Status = CourseEnrollmentStatus.Withdrawn;
                enrollment.WithdrawnAt = DateTime.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                var promoted = await waitlist.PromoteNextWaitlistedAsync(
                    offering,
                    cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new EnrollmentResult.Removed(promoted?.StudentId);
            },
            cancellationToken,
            IsolationLevel.Serializable);
    }

    public async Task<EnrollmentResult> AdminCancelWaitlist(
        Guid offeringId,
        Guid enrollmentId,
        CancellationToken cancellationToken)
    {
        return await db.ExecuteInRetriableTransactionAsync<EnrollmentResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                if (!await access.ScopedOfferings().AnyAsync(
                        x => x.Id == offeringId,
                        cancellationToken))
                    return new EnrollmentResult.Missing();
                var enrollment = await db.CourseEnrollments
                    .Include(x => x.Student)
                    .Include(x => x.CourseSelectionOffering)
                    .ThenInclude(x => x!.TeachingTask)
                    .ThenInclude(x => x!.Course)
                    .FirstOrDefaultAsync(
                        x =>
                            x.Id == enrollmentId &&
                            x.CourseSelectionOfferingId == offeringId &&
                            x.Status == CourseEnrollmentStatus.Waitlisted,
                        cancellationToken);
                if (enrollment is null) return new EnrollmentResult.Missing();

                enrollment.Status = CourseEnrollmentStatus.Cancelled;
                enrollment.WithdrawnAt = DateTime.UtcNow;
                if (enrollment.Student!.UserId is Guid userId)
                {
                    db.Notifications.Add(NotificationText.Create(userId,
                        NotificationText.Resource("CourseSelections.Messages.WaitlistCancelled"),
                        NotificationText.Resource("Notifications.Templates.CourseSelection.WaitlistCancelledDetail", enrollment.CourseSelectionOffering!.TeachingTask!.Course!.Name),
                        "/course-selections", NotificationCategory.CourseSelection));
                }
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new EnrollmentResult.Cancelled();
            },
            cancellationToken,
            IsolationLevel.Serializable);
    }
}
