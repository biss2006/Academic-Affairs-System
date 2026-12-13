using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.CourseSelection;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application;

internal sealed class EnrollmentPolicy(AppDbContext db)
{
    public async Task<List<ScheduleEntry>> PublishedScheduleEntries(
        Guid academicTermId,
        IReadOnlyCollection<Guid> taskIds,
        CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0) return [];
        return await db.ScheduleEntries.AsNoTracking()
            .Where(x =>
                x.SchedulePlan!.AcademicTermId == academicTermId &&
                x.SchedulePlan.Status == SchedulePlanStatus.Published)
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasSeatAsync(
        CourseSelectionOffering offering, bool isRetake, CancellationToken cancellationToken)
    {
        var taken = await db.CourseEnrollments.CountAsync(x =>
            x.CourseSelectionOfferingId == offering.Id && x.Status == CourseEnrollmentStatus.Enrolled,
            cancellationToken);
        return taken < CourseSelectionRules.EffectiveCapacity(offering.Capacity, isRetake);
    }

    public async Task<bool> IsEligibleForRetakeAsync(
        Guid studentId, Guid courseId, Guid targetAcademicTermId, CancellationToken cancellationToken) =>
        (await RetakeCourseIdsAsync(studentId, targetAcademicTermId, cancellationToken, courseId)).Contains(courseId);

    public async Task<HashSet<Guid>> RetakeCourseIdsAsync(
        Guid studentId, Guid targetAcademicTermId, CancellationToken cancellationToken, Guid? courseId = null) =>
        (await RetakePairsAsync([studentId], targetAcademicTermId, courseId, cancellationToken))
            .Select(pair => pair.CourseId).ToHashSet();

    public async Task<HashSet<Guid>> RetakeStudentIdsAsync(
        IReadOnlyCollection<Guid> studentIds, Guid courseId, Guid termId, CancellationToken cancellationToken) =>
        (await RetakePairsAsync(studentIds, termId, courseId, cancellationToken))
            .Select(pair => pair.StudentId).ToHashSet();

    private async Task<HashSet<(Guid StudentId, Guid CourseId)>> RetakePairsAsync(
        IReadOnlyCollection<Guid> studentIds, Guid targetAcademicTermId, Guid? courseId, CancellationToken cancellationToken)
    {
        var grades = db.GradeRecords.AsNoTracking().WhereIn(studentIds, x => x.StudentId).Where(x =>
            (x.PublishedAt != null || x.GradeSheet!.Status == GradeSheetStatus.Published) &&
            x.GradeSheet!.TeachingTask!.AcademicTermId != targetAcademicTermId);
        var decisions = db.ExamEligibilityDecisions.AsNoTracking().WhereIn(studentIds, x => x.StudentId)
            .Where(x => x.Cancelled && x.TeachingTask!.AcademicTermId != targetAcademicTermId);
        if (courseId.HasValue)
        {
            grades = grades.Where(x => x.GradeSheet!.TeachingTask!.CourseId == courseId);
            decisions = decisions.Where(x => x.TeachingTask!.CourseId == courseId);
        }

        var attempts = await grades.Select(x => new
        {
            x.StudentId, x.GradeSheet!.TeachingTask!.CourseId, x.TotalScore, x.ExamStatus, x.IsPassed
        }).ToListAsync(cancellationToken);
        var cancelled = await decisions.Select(x => new { x.StudentId, x.TeachingTask!.CourseId })
            .Distinct().ToListAsync(cancellationToken);
        var eligible = cancelled.Select(x => (x.StudentId, x.CourseId)).ToHashSet();
        foreach (var group in attempts.GroupBy(x => (x.StudentId, x.CourseId)))
        {
            var evaluation = StudentCourseProgressRules.Evaluate(
                group.Select(x => new StudentCourseAttemptSnapshot(x.TotalScore, x.ExamStatus, x.IsPassed)), false);
            if (evaluation.HasPassedAttempt) eligible.Remove(group.Key);
            else if (evaluation.HasFailedAttempt) eligible.Add(group.Key);
        }
        return eligible;
    }

    public async Task<EnrollmentEligibility> EvaluateWaitlistAsync(
        Student student,
        CourseSelectionOffering offering,
        CancellationToken cancellationToken)
    {
        var round = offering.CourseSelectionRound!;
        var task = offering.TeachingTask!;
        if (student.Status != StudentStatus.Active)
            return new(false, "CourseSelection.Errors.OnlyActiveStudentsCanEnrollOrJoinAWaitlist");
        if (await TeachingTaskRosterQuery.BlockedStudentIdsForTask(db, task.Id)
                .ContainsAsync(student.Id, cancellationToken))
            return new(false, "CourseSelections.Messages.ClassWithdrawnByStatusChange");
        if (task.Status != TeachingTaskStatus.Published)
            return new(false, "CourseSelection.Errors.ThisTeachingClassIsCurrentlyUnavailableForEnrollment");
        if (!CourseSelectionRules.IsGradeEligible(
                round.EligibleGrades.Select(x => x.Grade),
                student.AdministrativeClass!.Grade))
        {
            return new(false, "CourseSelection.Errors.YourYearIsNotEligibleForThisEnrollmentRound");
        }
        if (!offering.IsOpenToAll &&
            !await db.TeachingTaskClasses.AnyAsync(
                x =>
                    x.TeachingTaskId == task.Id &&
                    x.AdministrativeClassId == student.AdministrativeClassId,
                cancellationToken))
            return new(false, "CourseSelection.Errors.YouAreNotEligibleToEnrollInThisClass");

        var isRetake = await IsEligibleForRetakeAsync(
            student.Id,
            task.CourseId,
            round.AcademicTermId,
            cancellationToken);
        if (round.Scope == CourseSelectionScope.RetakeOnly && !isRetake)
            return new(false, "CourseSelection.Errors.OnlyStudentsRetakingAPreviouslyFailedCourseCanEnrollOrJoinAWaitlistInThisRound");
        return await CheckCourseAsync(student, offering, isRetake, waitlist: true, cancellationToken);
    }

    public async Task<EnrollmentEligibility> CheckCourseAsync(
        Student student, CourseSelectionOffering offering, bool isRetake,
        bool waitlist, CancellationToken cancellationToken)
    {
        var round = offering.CourseSelectionRound!;
        var task = offering.TeachingTask!;
        if (!isRetake)
        {
            var duplicateCourse = await db.CourseEnrollments.AnyAsync(
                x =>
                    x.StudentId == student.Id &&
                    x.Status == CourseEnrollmentStatus.Enrolled &&
                    x.CourseSelectionOffering!.TeachingTask!.CourseId == task.CourseId &&
                    x.CourseSelectionOffering.CourseSelectionRound!.AcademicTermId ==
                        round.AcademicTermId,
                cancellationToken);
            if (duplicateCourse)
                return new(false, "CourseSelection.Errors.YouCannotSelectTheSameCourseTwiceInOneTerm");
        }

        var selectedCredits = await db.CourseEnrollments
            .Where(x =>
                x.StudentId == student.Id &&
                x.Status == CourseEnrollmentStatus.Enrolled &&
                x.CourseSelectionOffering!.CourseSelectionRoundId == round.Id)
            .SumAsync(
                x => (decimal?)x.CourseSelectionOffering!.TeachingTask!.Course!.Credits,
                cancellationToken) ?? 0;
        if (selectedCredits + task.Course!.Credits > round.MaxCredits)
        {
            return new(isRetake, waitlist
                ? "CourseSelection.Messages.WaitlistCreditLimit"
                : "CourseSelection.Messages.CreditLimit", selectedCredits + task.Course.Credits, round.MaxCredits);
        }
        var selectedCourseCount = await db.CourseEnrollments.CountAsync(
            x =>
                x.StudentId == student.Id &&
                x.Status == CourseEnrollmentStatus.Enrolled &&
                x.CourseSelectionOffering!.CourseSelectionRoundId == round.Id,
            cancellationToken);
        if (CourseSelectionRules.HasReachedCourseLimit(
                round.MaxCourseCount,
                selectedCourseCount))
        {
            return new(isRetake, "CourseSelection.Messages.CourseLimit", round.MaxCourseCount);
        }

        var candidateEntries = await PublishedScheduleEntries(
            round.AcademicTermId,
            [task.Id],
            cancellationToken);
        if (CourseSelectionRules.RequiresPublishedSchedule(task.SchedulingMode) &&
            candidateEntries.Count == 0)
            return new(isRetake, waitlist
                ? "CourseSelection.Errors.TheClassTimetableIsNotPublishedEnrollmentAndWaitlistingAreUnavailable"
                : "CourseSelection.Errors.TheClassTimetableIsNotPublishedEnrollmentIsUnavailable");

        var selectedTaskIds = await db.CourseEnrollments.AsNoTracking()
            .Where(x =>
                x.StudentId == student.Id &&
                x.Status == CourseEnrollmentStatus.Enrolled &&
                x.CourseSelectionOffering!.CourseSelectionRound!.AcademicTermId ==
                    round.AcademicTermId)
            .Select(x => x.CourseSelectionOffering!.TeachingTaskId)
            .Distinct()
            .ToArrayAsync(cancellationToken);
        var selectedEntries = await PublishedScheduleEntries(
            round.AcademicTermId,
            selectedTaskIds,
            cancellationToken);
        if (CourseSelectionRules.HasScheduleConflict(candidateEntries, selectedEntries))
        {
            if (!isRetake)
                return new(false, "CourseSelection.Errors.ThisClassConflictsWithACourseYouHaveAlreadySelected");
            var overlap = CourseSelectionRules.CalculateScheduleOverlap(
                candidateEntries,
                selectedEntries);
            if (overlap > CourseSelectionRules.MaximumRetakeOverlapPercent)
            {
                return new(true, waitlist
                    ? "CourseSelection.Messages.WaitlistRetakeOverlap"
                    : "CourseSelection.Messages.RetakeOverlap", overlap);
            }
        }

        return new(isRetake, null);
    }
}

internal sealed record EnrollmentEligibility(bool IsRetake, string? ErrorKey, params object?[] ErrorArguments);
