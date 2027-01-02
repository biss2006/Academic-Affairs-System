using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.CourseSelection;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CourseSelection.Contracts;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal enum OptionsStatus { Available, ProfileMissing, RoundMissing, Forbidden }

internal sealed class StudentSelectionQueries(AppDbContext db, EnrollmentAccess enrollmentAccess, EnrollmentPolicy enrollmentPolicy)
{
    public async Task<(OptionsStatus Status, StudentSelectionOptions? Options)> GetOptionsAsync(
        Guid roundId, CancellationToken cancellationToken)
    {
        var student = await enrollmentAccess.CurrentStudentAsync(cancellationToken);
        if (student is null) return (OptionsStatus.ProfileMissing, null);
        var round = await db.CourseSelectionRounds.AsNoTracking()
            .Include(x => x.EligibleGrades)
            .FirstOrDefaultAsync(x => x.Id == roundId, cancellationToken);
        if (round is null || round.Status == CourseSelectionRoundStatus.Draft)
            return (OptionsStatus.RoundMissing, null);
        var eligibleGrades = round.EligibleGrades
            .Select(x => x.Grade)
            .ToArray();
        if (!CourseSelectionRules.IsGradeEligible(
                eligibleGrades,
                student.AdministrativeClass!.Grade))
        {
            return (OptionsStatus.Forbidden, null);
        }
        var retakeCourseIds = await enrollmentPolicy.RetakeCourseIdsAsync(
            student.Id,
            round.AcademicTermId,
            cancellationToken);

        var noClassroom = SharedResourceText.Get("CourseSelection.Messages.NoClassroom");
        var offerings = await db.CourseSelectionOfferings.AsNoTracking()
            .Where(x =>
                x.CourseSelectionRoundId == roundId &&
                x.TeachingTask!.Status == TeachingTaskStatus.Published &&
                (x.IsOpenToAll ||
                 x.TeachingTask.Classes.Any(item =>
                     item.AdministrativeClassId == student.AdministrativeClassId) ||
                 x.Enrollments.Any(item =>
                     item.StudentId == student.Id &&
                     (item.Status == CourseEnrollmentStatus.Enrolled ||
                      item.Status == CourseEnrollmentStatus.Waitlisted))))
            .OrderBy(x => x.TeachingTask!.Course!.Code).ThenBy(x => x.Id)
            .Select(x => new StudentOfferingDto(
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.CourseId,
                x.TeachingTask.TaskNumber,
                x.TeachingTask.Course!.Code,
                x.TeachingTask.Course.Name,
                x.TeachingTask.Course.Credits,
                x.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                x.Capacity,
                x.Enrollments.Count(item =>
                    item.Status == CourseEnrollmentStatus.Enrolled),
                x.Enrollments.Count(item =>
                    item.Status == CourseEnrollmentStatus.Waitlisted),
                x.IsOpenToAll,
                 x.Enrollments
                     .Where(item => item.StudentId == student.Id)
                     .Select(item => (CourseEnrollmentStatus?)item.Status)
                     .FirstOrDefault(),
                 x.TeachingTask.SchedulingMode == TeachingTaskSchedulingMode.Flexible,
                 retakeCourseIds.Contains(x.TeachingTask.CourseId),
                 db.ScheduleEntries
                    .Where(entry =>
                        entry.TeachingTaskId == x.TeachingTaskId &&
                        entry.SchedulePlan!.AcademicTermId == round.AcademicTermId &&
                        entry.SchedulePlan.Status == SchedulePlanStatus.Published)
                    .OrderBy(entry => entry.DayOfWeek)
                    .ThenBy(entry => entry.StartPeriod)
                    .Select(entry => new StudentScheduleDto(
                        entry.DayOfWeek,
                        entry.StartPeriod,
                        entry.PeriodCount,
                        entry.StartWeek,
                        entry.EndWeek,
                        entry.WeekPattern,
                        entry.Classroom == null ? noClassroom : entry.Classroom.Name))
                    .ToList(),
                null))
            .ToListAsync(cancellationToken);

        if (round.Scope == CourseSelectionScope.RetakeOnly)
        {
            offerings = offerings.Where(x =>
                x.IsRetake ||
                x.EnrollmentStatus == CourseEnrollmentStatus.Enrolled ||
                x.EnrollmentStatus == CourseEnrollmentStatus.Waitlisted)
                .ToList();
        }

        var waitlistedOfferingIds = offerings
            .Where(x => x.EnrollmentStatus == CourseEnrollmentStatus.Waitlisted)
            .Select(x => x.Id)
            .ToArray();
        if (waitlistedOfferingIds.Length > 0)
        {
            var positions = await WaitlistOrder.PositionsAsync(db, waitlistedOfferingIds, student.Id, cancellationToken);
            offerings = offerings.Select(x => positions.TryGetValue(x.Id, out var position)
                ? x with { WaitlistPosition = position } : x).ToList();
        }

        // Enrollment limits are per round, while time conflicts span the entire term.
        var otherClasses = await db.CourseEnrollments.AsNoTracking()
            .Where(x => x.StudentId == student.Id && x.Status == CourseEnrollmentStatus.Enrolled &&
                x.CourseSelectionOffering!.CourseSelectionRoundId != round.Id &&
                x.CourseSelectionOffering.CourseSelectionRound!.AcademicTermId == round.AcademicTermId)
            .OrderBy(x => x.Id)
            .Select(x => new OtherRoundClass(x.CourseSelectionOffering!.TeachingTask!.CourseId,
                x.CourseSelectionOffering.TeachingTask.Course!.Name, x.CourseSelectionOffering.TeachingTask.TaskNumber,
                db.ScheduleEntries.Where(e => e.TeachingTaskId == x.CourseSelectionOffering.TeachingTaskId &&
                    e.SchedulePlan!.AcademicTermId == round.AcademicTermId && e.SchedulePlan.Status == SchedulePlanStatus.Published)
                    .OrderBy(e => e.DayOfWeek).ThenBy(e => e.StartPeriod).ThenBy(e => e.Id)
                    .Select(e => new StudentScheduleDto(e.DayOfWeek, e.StartPeriod, e.PeriodCount, e.StartWeek,
                        e.EndWeek, e.WeekPattern, e.Classroom == null ? noClassroom : e.Classroom.Name))
                    .ToList())).ToListAsync(cancellationToken);

        return (OptionsStatus.Available, new StudentSelectionOptions(
            new SelectionRoundInfo(round.Id, round.Name, round.StartsAt, round.EndsAt, round.WithdrawalEndsAt,
                round.MaxCredits, round.MaxCourseCount, round.Scope, eligibleGrades, round.Status,
                CourseSelectionRules.IsSelectionOpen(round, DateTime.UtcNow)),
            new SelectionStudentInfo(student.Id, student.StudentNumber, student.Name,
                student.AdministrativeClass!.Name, student.AdministrativeClass.Grade),
            offerings, otherClasses));
    }

    public async Task<IReadOnlyList<StudentEnrollmentInfo>?> GetEnrollmentsAsync(
        Guid? academicTermId, CancellationToken cancellationToken)
    {
        var student = await enrollmentAccess.CurrentStudentAsync(cancellationToken);
        if (student is null) return null;
        var source = db.CourseEnrollments.AsNoTracking()
            .Where(x => x.StudentId == student.Id);
        if (academicTermId.HasValue)
        {
            source = source.Where(x =>
                x.CourseSelectionOffering!.CourseSelectionRound!.AcademicTermId ==
                academicTermId);
        }
        var now = DateTime.UtcNow;
        return await source.OrderByDescending(x => x.EnrolledAt).ThenBy(x => x.Id)
            .Select(x => new StudentEnrollmentInfo(
                x.Id, x.CourseSelectionOfferingId, x.CourseSelectionOffering!.CourseSelectionRoundId,
                x.CourseSelectionOffering.CourseSelectionRound!.Name,
                x.CourseSelectionOffering.CourseSelectionRound.AcademicTerm!.Name,
                x.CourseSelectionOffering.TeachingTaskId, x.CourseSelectionOffering.TeachingTask!.TaskNumber,
                x.CourseSelectionOffering.TeachingTask.Course!.Code, x.CourseSelectionOffering.TeachingTask.Course.Name,
                x.CourseSelectionOffering.TeachingTask.Course.Credits,
                x.CourseSelectionOffering.TeachingTask.Teachers.OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                x.Status, x.EnrollmentType, x.EnrolledAt, x.WaitlistedAt, x.WaitlistResolvedAt,
                WaitlistReason.Display(x.WaitlistResolutionReason), x.WithdrawnAt,
                (x.Status == CourseEnrollmentStatus.Enrolled || x.Status == CourseEnrollmentStatus.Waitlisted) &&
                x.CourseSelectionOffering.CourseSelectionRound.Status == CourseSelectionRoundStatus.Open &&
                now <= x.CourseSelectionOffering.CourseSelectionRound.WithdrawalEndsAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StudentMoodleCourse>?> GetMoodleCoursesAsync(
        Guid academicTermId, CancellationToken cancellationToken)
    {
        var student = await enrollmentAccess.CurrentStudentAsync(cancellationToken);
        if (student is null) return null;
        var taskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, student.Id);
        return await db.TeachingTasks.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId && x.Status == TeachingTaskStatus.Published &&
                x.MoodleCourseUrl != null && taskIds.Contains(x.Id))
            .OrderBy(x => x.Course!.Code).ThenBy(x => x.TaskNumber).ThenBy(x => x.Id)
            .Select(x => new StudentMoodleCourse(x.Id, x.TaskNumber, x.Name, x.Course!.Name, x.MoodleCourseUrl!))
            .ToListAsync(cancellationToken);
    }
}
