using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using static Jiaowu.Api.Modules.Experiments.Domain.ExperimentRules;

namespace Jiaowu.Api.Modules.Experiments.Application.Commands;

internal sealed class BookingCommands(
    AppDbContext db, ExperimentAccess access, IStringLocalizer<SharedResource>? localizer)
{
    public Task<ExperimentResult> CreateProxyBooking(
        Guid id,
        ProxyExperimentBookingRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CreateProxyBookingCore(id, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CreateProxyBookingCore(
        Guid id,
        ProxyExperimentBookingRequest request,
        CancellationToken cancellationToken)
    {
        var session = await access.LoadManagedSessionAsync(id, cancellationToken);
        if (session is null) return ExperimentResult.Missing();
        if (!access.CanManageSession(session)) return ExperimentResult.Forbidden();
        if (!IsTaskOperable(session.ExperimentProject!.TeachingTask!))
            return ExperimentResult.Archived();
        if (session.Status != ExperimentSessionStatus.Scheduled ||
            session.ExperimentProject!.Status != ExperimentProjectStatus.Published ||
            session.ExperimentProject.ArrangementMode != ExperimentArrangementMode.SelfScheduled)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Enrollment.PublishedSelfScheduledOnly"));

        var student = await db.Students.FirstOrDefaultAsync(x =>
            x.Id == request.StudentId && x.Status == StudentStatus.Active,
            cancellationToken);
        if (student is null) return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Student.Unavailable"));
        if (!await TeachingTaskRosterQuery.TaskIdsForStudent(db, student.Id)
                .ContainsAsync(session.ExperimentProject.TeachingTaskId, cancellationToken))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Student.NotOnRoster"));

        var existing = await db.ExperimentBookings.FirstOrDefaultAsync(x =>
            x.ExperimentProjectId == session.ExperimentProjectId && x.StudentId == student.Id,
            cancellationToken);
        if (existing?.Status == ExperimentBookingStatus.Booked)
            return existing.ExperimentSessionId == session.Id
                ? ExperimentResult.Updated()
                : ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Booking.OtherSessionExists"));

        var scheduleProblem = await StudentConflictAsync(student.Id, session, cancellationToken);
        if (scheduleProblem is not null) return ExperimentResult.Conflict(scheduleProblem);
        var reservedCount = await db.ExperimentBookings.CountAsync(x =>
            x.ExperimentSessionId == session.Id && x.Status == ExperimentBookingStatus.Booked,
            cancellationToken);
        if (reservedCount >= session.Capacity)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Session.Full"));

        if (existing is null)
        {
            db.ExperimentBookings.Add(new ExperimentBooking
            {
                ExperimentProjectId = session.ExperimentProjectId,
                ExperimentSessionId = session.Id,
                StudentId = student.Id
            });
        }
        else
        {
            existing.ExperimentSessionId = session.Id;
            existing.Status = ExperimentBookingStatus.Booked;
            existing.BookedAt = DateTime.UtcNow;
            existing.CancelledAt = null;
        }
        session.ReservedCount = reservedCount + 1;
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> CreateProxyBookings(
        Guid id,
        ProxyExperimentBookingBatchRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CreateProxyBookingsCore(id, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CreateProxyBookingsCore(
        Guid id,
        ProxyExperimentBookingBatchRequest request,
        CancellationToken cancellationToken)
    {
        var studentIds = request.StudentIds.Distinct().ToArray();
        if (studentIds.Length == 0)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Student.Required"));
        if (studentIds.Length > 100)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Student.ProxyEnrollmentLimit"));

        var session = await access.LoadManagedSessionAsync(id, cancellationToken);
        if (session is null) return ExperimentResult.Missing();
        if (!access.CanManageSession(session)) return ExperimentResult.Forbidden();
        if (!IsTaskOperable(session.ExperimentProject!.TeachingTask!))
            return ExperimentResult.Archived();
        if (session.Status != ExperimentSessionStatus.Scheduled ||
            session.ExperimentProject!.Status != ExperimentProjectStatus.Published ||
            session.ExperimentProject.ArrangementMode != ExperimentArrangementMode.SelfScheduled)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Enrollment.PublishedSelfScheduledOnly"));

        var students = await db.Students
            .WhereIn(studentIds, x => x.Id)
            .OrderBy(x => x.StudentNumber)
            .ToListAsync(cancellationToken);
        if (students.Count != studentIds.Length)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Student.InvalidRecords"));
        var inactive = students.FirstOrDefault(x => x.Status != StudentStatus.Active);
        if (inactive is not null)
            return ExperimentResult.Conflict(SharedResourceText.Get(localizer, "Experiments.Student.Inactive", inactive.StudentNumber, inactive.Name));

        var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(
            db, [session.ExperimentProject.TeachingTaskId], cancellationToken);
        var eligibleStudentIds = roster.Select(x => x.StudentId).ToHashSet();
        var outOfRoster = students.FirstOrDefault(x => !eligibleStudentIds.Contains(x.Id));
        if (outOfRoster is not null)
            return ExperimentResult.Conflict(SharedResourceText.Get(localizer, "Experiments.Student.OutOfRoster", outOfRoster.StudentNumber, outOfRoster.Name));

        var existingBookings = await db.ExperimentBookings
            .Where(x => x.ExperimentProjectId == session.ExperimentProjectId)
            .WhereIn(studentIds, x => x.StudentId)
            .ToListAsync(cancellationToken);
        var booked = existingBookings.FirstOrDefault(x =>
            x.Status == ExperimentBookingStatus.Booked);
        if (booked is not null)
        {
            var student = students.First(x => x.Id == booked.StudentId);
            return ExperimentResult.Conflict(SharedResourceText.Get(
                localizer,
                booked.ExperimentSessionId == session.Id
                    ? "Experiments.Student.AlreadyBookedThisSession"
                    : "Experiments.Student.AlreadyBookedOtherSession",
                student.StudentNumber,
                student.Name));
        }

        foreach (var student in students)
        {
            var scheduleProblem = await StudentConflictAsync(student.Id, session, cancellationToken);
            if (scheduleProblem is not null)
                return ExperimentResult.Conflict(SharedResourceText.Get(localizer, "Experiments.Student.ScheduleConflict", student.StudentNumber, student.Name, scheduleProblem));
        }

        var reservedCount = await db.ExperimentBookings.CountAsync(x =>
            x.ExperimentSessionId == session.Id && x.Status == ExperimentBookingStatus.Booked,
            cancellationToken);
        if (reservedCount + students.Count > session.Capacity)
            return ExperimentResult.Conflict(SharedResourceText.Get(localizer, "Experiments.Session.RemainingSeats", Math.Max(0, session.Capacity - reservedCount)));

        var bookingsByStudent = existingBookings.ToLookup(x => x.StudentId);
        foreach (var student in students)
        {
            var existing = bookingsByStudent[student.Id].FirstOrDefault();
            if (existing is null)
            {
                db.ExperimentBookings.Add(new ExperimentBooking
                {
                    ExperimentProjectId = session.ExperimentProjectId,
                    ExperimentSessionId = session.Id,
                    StudentId = student.Id
                });
            }
            else
            {
                existing.ExperimentSessionId = session.Id;
                existing.Status = ExperimentBookingStatus.Booked;
                existing.BookedAt = DateTime.UtcNow;
                existing.CancelledAt = null;
            }
        }
        session.ReservedCount = reservedCount + students.Count;
        return ExperimentResult.Found(new { BookedCount = students.Count });
    }

    public Task<ExperimentResult> Book(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => BookCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> BookCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var student = await access.CurrentStudentAsync(cancellationToken);
        if (student is null)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.StudentProfile.NotLinked"));

        var session = await db.ExperimentSessions
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.AcademicTerm)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null ||
            session.Status != ExperimentSessionStatus.Scheduled ||
            session.ExperimentProject!.Status !=
                ExperimentProjectStatus.Published)
            return ExperimentResult.Missing();
        if (!IsTaskOperable(session.ExperimentProject.TeachingTask!))
            return ExperimentResult.Archived();
        if (session.ExperimentProject.ArrangementMode !=
            ExperimentArrangementMode.SelfScheduled)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Enrollment.CentralizedNoBooking"));
        var now = DateTime.UtcNow;
        if (session.ExperimentProject.SelectionStartsAt is null ||
            session.ExperimentProject.SelectionEndsAt is null ||
            now < session.ExperimentProject.SelectionStartsAt ||
            now > session.ExperimentProject.SelectionEndsAt)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Booking.OutsideEnrollmentWindow"));
        if (!await TeachingTaskRosterQuery
                .TaskIdsForStudent(db, student.Id)
                .ContainsAsync(
                    session.ExperimentProject.TeachingTaskId,
                    cancellationToken))
            return ExperimentResult.Forbidden();
        if (session.SessionDate <
            DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Booking.SessionEnded"));

        var existing = await db.ExperimentBookings
            .FirstOrDefaultAsync(x =>
                x.ExperimentProjectId ==
                    session.ExperimentProjectId &&
                x.StudentId == student.Id,
                cancellationToken);
        if (existing?.Status == ExperimentBookingStatus.Booked)
        {
            return existing.ExperimentSessionId == session.Id
                ? ExperimentResult.Updated()
                : ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Booking.ExistingBooking"));
        }

        var scheduleProblem = await StudentConflictAsync(
            student.Id,
            session,
            cancellationToken);
        if (scheduleProblem is not null)
            return ExperimentResult.Conflict(scheduleProblem);

        var reservedCount = await db.ExperimentBookings
            .CountAsync(x =>
                x.ExperimentSessionId == session.Id &&
                x.Status == ExperimentBookingStatus.Booked,
                cancellationToken);
        if (reservedCount >= session.Capacity)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Session.Full"));

        if (existing is null)
        {
            db.ExperimentBookings.Add(new ExperimentBooking
            {
                ExperimentProjectId = session.ExperimentProjectId,
                ExperimentSessionId = session.Id,
                StudentId = student.Id
            });
        }
        else
        {
            existing.ExperimentSessionId = session.Id;
            existing.Status = ExperimentBookingStatus.Booked;
            existing.BookedAt = DateTime.UtcNow;
            existing.CancelledAt = null;
        }
        session.ReservedCount = reservedCount + 1;
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> CancelBooking(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CancelBookingCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CancelBookingCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var student = await access.CurrentStudentAsync(cancellationToken);
        if (student is null)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.StudentProfile.NotLinked"));

        var booking = await db.ExperimentBookings
            .Include(x => x.ExperimentSession)
            .ThenInclude(x => x!.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .FirstOrDefaultAsync(x =>
                x.Id == id &&
                x.StudentId == student.Id,
                cancellationToken);
        if (booking is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(booking.ExperimentSession!.ExperimentProject!.TeachingTask!))
            return ExperimentResult.Archived();
        if (booking.Status == ExperimentBookingStatus.Cancelled)
            return ExperimentResult.Updated();

        booking.Status = ExperimentBookingStatus.Cancelled;
        booking.CancelledAt = DateTime.UtcNow;
        booking.ExperimentSession!.ReservedCount = Math.Max(
            0,
            await db.ExperimentBookings.CountAsync(x =>
                x.ExperimentSessionId ==
                    booking.ExperimentSessionId &&
                x.Status == ExperimentBookingStatus.Booked &&
                x.Id != booking.Id,
                cancellationToken));
        return ExperimentResult.Updated();
    }

    private async Task<string?> StudentConflictAsync(
        Guid studentId,
        ExperimentSession target,
        CancellationToken cancellationToken)
    {
        var project = target.ExperimentProject!;
        var term = project.TeachingTask!.AcademicTerm!;
        var taskIds = await TeachingTaskRosterQuery
            .TaskIdsForStudent(db, studentId)
            .ToListAsync(cancellationToken);
        var (week, dayOfWeek) =
            ClassroomReservationAvailabilityService.ResolveTeachingWeek(
                term,
                target.SessionDate);

        var scheduleEntries = await db.ScheduleEntries.AsNoTracking()
            .Where(x =>
                taskIds.Contains(x.TeachingTaskId) &&
                x.SchedulePlan!.Status == SchedulePlanStatus.Published &&
                x.SchedulePlan.AcademicTermId == term.Id &&
                x.DayOfWeek == dayOfWeek &&
                x.StartWeek <= week &&
                x.EndWeek >= week &&
                x.StartPeriod < target.StartPeriod + target.PeriodCount &&
                target.StartPeriod < x.StartPeriod + x.PeriodCount)
            .Select(x => x.WeekPattern)
            .ToListAsync(cancellationToken);
        if (scheduleEntries.Any(pattern =>
                FreeClassroomRules.MatchesWeek(pattern, week)))
            return SharedResourceText.Get(localizer, "Experiments.Booking.PublishedTimetableConflict");

        var bookingConflict = await db.ExperimentBookings.AsNoTracking()
            .AnyAsync(x =>
                x.StudentId == studentId &&
                x.Status == ExperimentBookingStatus.Booked &&
                x.ExperimentSessionId != target.Id &&
                x.ExperimentSession!.Status ==
                    ExperimentSessionStatus.Scheduled &&
                x.ExperimentSession.SessionDate == target.SessionDate &&
                x.ExperimentSession.StartPeriod <
                    target.StartPeriod + target.PeriodCount &&
                target.StartPeriod <
                    x.ExperimentSession.StartPeriod +
                    x.ExperimentSession.PeriodCount,
                cancellationToken);
        if (bookingConflict) return SharedResourceText.Get(localizer, "Experiments.Booking.OtherLabConflict");

        var centralizedConflict = await db.ExperimentSessions.AsNoTracking()
            .AnyAsync(x =>
                x.Id != target.Id &&
                x.Status == ExperimentSessionStatus.Scheduled &&
                x.SessionDate == target.SessionDate &&
                x.StartPeriod < target.StartPeriod + target.PeriodCount &&
                target.StartPeriod < x.StartPeriod + x.PeriodCount &&
                x.ExperimentProject!.Status ==
                    ExperimentProjectStatus.Published &&
                x.ExperimentProject.ArrangementMode ==
                    ExperimentArrangementMode.Centralized &&
                taskIds.Contains(x.ExperimentProject.TeachingTaskId),
                cancellationToken);
        return centralizedConflict
            ? SharedResourceText.Get("Experiments.Booking.CentralizedConflict")
            : null;
    }
}
