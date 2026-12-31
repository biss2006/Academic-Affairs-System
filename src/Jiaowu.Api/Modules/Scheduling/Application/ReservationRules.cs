using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Scheduling.Application;

internal sealed class ReservationRules(AppDbContext db, ICurrentUserDataScope scope)
{
    internal ScheduleResult? ReviewCollegeError()
    {
        if (!scope.Current.IsInRole(SystemRoles.CollegeAdmin))
            return new ScheduleResult(ScheduleStatus.Denied);
        return scope.Current.CollegeId.HasValue
            ? null
            : ScheduleResult.Conflict(SharedResourceText.Get("ClassroomReservations.Review.CollegeNotConfigured"));
    }

    internal async Task<(
        AcademicTerm? Term,
        ScheduleResult? Error)> ValidateSlotAsync(
        Guid academicTermId,
        DateOnly reservationDate,
        int startPeriod,
        int periodCount,
        CancellationToken cancellationToken)
    {
        var term = await db.AcademicTerms.AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.Id == academicTermId &&
                item.IsEnabled &&
                !item.IsArchived,
                cancellationToken);
        if (term is null) return (null, ScheduleResult.Missing());
        if (reservationDate < TodayInChina())
            return (null, ScheduleResult.Invalid(SharedResourceText.Get("ClassroomReservations.Date.CannotBeInPast")));
        if (reservationDate < term.StartDate || reservationDate > term.EndDate)
            return (null, ScheduleResult.Invalid(SharedResourceText.Get("ClassroomReservations.Date.OutsideTerm")));
        var hasPublishedTimetable = await db.SchedulePlans.AsNoTracking()
            .AnyAsync(plan =>
                plan.AcademicTermId == term.Id &&
                plan.Status == SchedulePlanStatus.Published,
                cancellationToken);
        if (!hasPublishedTimetable)
            return (null, ScheduleResult.Conflict(
                SharedResourceText.Get("ClassroomReservations.Messages.TimetableNotPublished")));

        var requestedPeriods = Enumerable.Range(startPeriod, periodCount).ToArray();
        var configuredPeriodCount = await db.ScheduleTimeSlots.AsNoTracking()
            .CountAsync(slot =>
                slot.AcademicTermId == academicTermId,
                cancellationToken);
        if (configuredPeriodCount == 0)
        {
            if (requestedPeriods.Any(period => period > 12))
                return (null, ScheduleResult.Invalid(SharedResourceText.Get("ClassroomReservations.Periods.NotFound")));
        }
        else
        {
            var enabledPeriods = await db.ScheduleTimeSlots.AsNoTracking()
                .Where(slot =>
                    slot.AcademicTermId == academicTermId &&
                    slot.IsEnabled)
                .WhereIn(requestedPeriods, slot => slot.PeriodNumber)
                .CountAsync(cancellationToken);
            if (enabledPeriods != requestedPeriods.Length)
                return (null, ScheduleResult.Invalid(SharedResourceText.Get("ClassroomReservations.Periods.Unavailable")));
        }
        return (term, null);
    }

    internal async Task<ApplicantResolution> ResolveApplicantAsync(
        CancellationToken cancellationToken)
    {
        if (scope.Current.UserId == Guid.Empty)
            return new(null, SharedResourceText.Get("ClassroomReservations.Applicant.Unidentified"));
        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.Id == scope.Current.UserId &&
                item.IsEnabled,
                cancellationToken);
        if (user is null) return new(null, SharedResourceText.Get("ClassroomReservations.Applicant.Unavailable"));

        var linkedCollegeIds = new List<Guid>();
        if (user.CollegeId.HasValue) linkedCollegeIds.Add(user.CollegeId.Value);
        var teacherCollegeId = await db.Teachers.AsNoTracking()
            .Where(teacher => teacher.UserId == user.Id)
            .Select(teacher => (Guid?)teacher.CollegeId)
            .FirstOrDefaultAsync(cancellationToken);
        if (teacherCollegeId.HasValue)
            linkedCollegeIds.Add(teacherCollegeId.Value);
        var studentCollegeId = await db.Students.AsNoTracking()
            .Where(student => student.UserId == user.Id)
            .Select(student =>
                (Guid?)student.AdministrativeClass!.Major!.CollegeId)
            .FirstOrDefaultAsync(cancellationToken);
        if (studentCollegeId.HasValue)
            linkedCollegeIds.Add(studentCollegeId.Value);

        var distinctIds = linkedCollegeIds.Distinct().ToArray();
        if (distinctIds.Length == 0)
            return new(null, SharedResourceText.Get("ClassroomReservations.Applicant.CollegeRequired"));
        if (distinctIds.Length > 1)
            return new(null, SharedResourceText.Get("ClassroomReservations.Applicant.CollegeMismatch"));
        var college = await db.Colleges.AsNoTracking()
            .Where(item => item.Id == distinctIds[0] && item.IsEnabled)
            .Select(item => new { item.Id, item.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return college is null
            ? new(null, SharedResourceText.Get("ClassroomReservations.Applicant.CollegeUnavailable"))
            : new(
                new ApplicantContext(user, college.Id, college.Name),
                null);
    }

    internal static DateOnly TodayInChina()
    {
        var now = DateTimeOffset.UtcNow;
        if (TimeZoneInfo.TryFindSystemTimeZoneById("Asia/Shanghai", out var zone) ||
            TimeZoneInfo.TryFindSystemTimeZoneById("China Standard Time", out zone))
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);

        return DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(8)).DateTime);
    }

    internal sealed record ApplicantContext(
        ApplicationUser User,
        Guid CollegeId,
        string CollegeName);

    internal sealed record ApplicantResolution(
        ApplicantContext? Context,
        string? Error);
}
