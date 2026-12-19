using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Experiments;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using static Jiaowu.Api.Modules.Experiments.Domain.ExperimentRules;

namespace Jiaowu.Api.Modules.Experiments.Application.Commands;

internal sealed class SessionCommands(
    AppDbContext db, ExperimentAccess access,
    ClassroomReservationAvailabilityService classroomAvailability, IStringLocalizer<SharedResource>? localizer)
{
    public Task<ExperimentResult> CreateSession(
        Guid projectId,
        ExperimentSessionRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CreateSessionCore(projectId, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CreateSessionCore(
        Guid projectId,
        ExperimentSessionRequest request,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.AcademicTerm)
            .FirstOrDefaultAsync(x => x.Id == projectId, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status == ExperimentProjectStatus.Closed)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.ClosedCannotAddSessions"));
        if (project.ArrangementMode == ExperimentArrangementMode.Centralized)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.CentralizedUsesTimetable"));

        var problem = await ValidateSessionAsync(
            project,
            request,
            cancellationToken);
        if (problem is not null) return ExperimentResult.Conflict(problem);

        var session = new ExperimentSession
        {
            ExperimentProjectId = project.Id,
            ClassroomId = request.ClassroomId,
            SessionDate = request.SessionDate,
            StartPeriod = request.StartPeriod,
            PeriodCount = request.PeriodCount,
            Capacity = await ResolveSessionCapacityAsync(
                project,
                request.Capacity,
                cancellationToken),
            Notes = Normalize(request.Notes)
        };
        session.Instructors = request.InstructorTeacherIds!
            .Distinct()
            .Select(teacherId => new ExperimentSessionInstructor { TeacherId = teacherId })
            .ToList();
        db.ExperimentSessions.Add(session);

        if (project.Status == ExperimentProjectStatus.Published)
            StageSessionNotice(project, session, await access.RosterUserIdsAsync(project.TeachingTaskId, cancellationToken));
        return ExperimentResult.Created(new { session.Id });
    }

    public Task<ExperimentResult> CreateSessions(
        ExperimentSessionBatchRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CreateSessionsCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CreateSessionsCore(
        ExperimentSessionBatchRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Items.Count == 0)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Session.AtLeastOneRequired"));
        if (request.Items.Count > 100)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Session.BatchLimit"));
        if (request.Items.Any(x => x.ProjectId == Guid.Empty))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Session.ProjectRequired"));

        var projectIds = request.Items.Select(x => x.ProjectId).Distinct().ToList();
        var projects = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.AcademicTerm)
            .WhereIn(projectIds, x => x.Id)
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        if (projects.Count != projectIds.Count)
            return ExperimentResult.Invalid(
                SharedResourceText.Get("Experiments.Messages.ProjectsOutsideScope"));
        if (projects.Values.Any(x => !IsTaskOperable(x.TeachingTask!)))
            return ExperimentResult.Archived();

        var createdSessions = new List<(ExperimentProject Project, ExperimentSession Session)>(
            request.Items.Count);
        foreach (var item in request.Items)
        {
            var project = projects[item.ProjectId];
            if (project.Status == ExperimentProjectStatus.Closed)
                return ExperimentResult.Conflict(
                    SharedResourceText.Get("Experiments.Sessions.ProjectClosed", project.Name));
            if (project.ArrangementMode == ExperimentArrangementMode.Centralized)
                return ExperimentResult.Conflict(
                    SharedResourceText.Get("Experiments.Sessions.ProjectCentralized", project.Name));

            var sessionRequest = item.ToSessionRequest();
            var problem = await ValidateSessionAsync(
                project,
                sessionRequest,
                cancellationToken);
            if (problem is not null)
                return ExperimentResult.Conflict(
                    SharedResourceText.Get("Experiments.Sessions.ProjectValidation", project.Name, problem));

            var session = new ExperimentSession
            {
                ExperimentProjectId = project.Id,
                ClassroomId = item.ClassroomId,
                SessionDate = item.SessionDate,
                StartPeriod = item.StartPeriod,
                PeriodCount = item.PeriodCount,
                Capacity = await ResolveSessionCapacityAsync(
                    project,
                    item.Capacity,
                    cancellationToken),
                Notes = Normalize(item.Notes)
            };
            session.Instructors = item.InstructorTeacherIds!
                .Distinct()
                .Select(teacherId => new ExperimentSessionInstructor { TeacherId = teacherId })
                .ToList();
            db.ExperimentSessions.Add(session);
            // Subsequent room and instructor conflict queries must see earlier sessions in this batch.
            await db.SaveChangesAsync(cancellationToken);
            createdSessions.Add((project, session));
        }

        foreach (var group in createdSessions
                     .Where(x => x.Project.Status == ExperimentProjectStatus.Published)
                     .GroupBy(x => x.Project.TeachingTaskId))
        {
            var userIds = await access.RosterUserIdsAsync(group.Key, cancellationToken);
            foreach (var (project, session) in group)
                StageSessionNotice(project, session, userIds);
        }

        return ExperimentResult.Created(new
        {
            Count = createdSessions.Count,
            SessionIds = createdSessions.Select(x => x.Session.Id)
        });
    }

    private void StageSessionNotice(ExperimentProject project, ExperimentSession session, IReadOnlyList<Guid> userIds)
    {
        if (userIds.Count == 0) return;
        NotificationService.StageToUserIds(db, userIds,
            NotificationText.Resource("Notifications.Templates.Experiments.NewSession"),
            NotificationText.Resource("Notifications.Templates.Experiments.NewSessionDetail",
                project.Name, session.SessionDate, session.StartPeriod, session.StartPeriod + session.PeriodCount - 1),
            "/experiments", NotificationCategory.Schedule);
    }

    public Task<ExperimentResult> CancelSession(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CancelSessionCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CancelSessionCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var session = await db.ExperimentSessions
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .Include(x => x.Instructors)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return ExperimentResult.Missing();
        if (!access.CanManageSession(session)) return ExperimentResult.Forbidden();
        if (!IsTaskOperable(session.ExperimentProject!.TeachingTask!))
            return ExperimentResult.Archived();
        if (session.Status == ExperimentSessionStatus.Cancelled)
            return ExperimentResult.Updated();

        if (session.ExperimentProject!.Status == ExperimentProjectStatus.Draft)
        {
            db.ExperimentSessions.Remove(session);
            return ExperimentResult.Updated();
        }

        var affectedUserIds =
            session.ExperimentProject.ArrangementMode ==
                ExperimentArrangementMode.Centralized
                ? await access.RosterUserIdsAsync(
                    session.ExperimentProject.TeachingTaskId,
                    cancellationToken)
                : await db.ExperimentBookings
                    .Where(x =>
                        x.ExperimentSessionId == id &&
                        x.Status == ExperimentBookingStatus.Booked &&
                        x.Student!.UserId.HasValue)
                    .Select(x => x.Student!.UserId!.Value)
                    .Distinct()
                    .ToListAsync(cancellationToken);
        var bookings = await db.ExperimentBookings
            .Where(x =>
                x.ExperimentSessionId == id &&
                x.Status == ExperimentBookingStatus.Booked)
            .ToListAsync(cancellationToken);
        foreach (var booking in bookings)
        {
            booking.Status = ExperimentBookingStatus.Cancelled;
            booking.CancelledAt = DateTime.UtcNow;
        }
        session.Status = ExperimentSessionStatus.Cancelled;
        session.CancelledAt = DateTime.UtcNow;
        session.ReservedCount = 0;

        if (affectedUserIds.Count > 0)
        {
            NotificationService.StageToUserIds(
                db,
                affectedUserIds,
                NotificationText.Resource("Notifications.Templates.Experiments.SessionCancelled"),
                NotificationText.Resource("Notifications.Templates.Experiments.SessionCancelledDetail", session.ExperimentProject.Name, session.SessionDate),
                "/experiments",
                NotificationCategory.Schedule);
        }
        return ExperimentResult.Updated();
    }

    private async Task<string?> ValidateInstructorTeacherIdsAsync(
        ExperimentProject project,
        IReadOnlyList<Guid>? instructorTeacherIds,
        CancellationToken cancellationToken)
    {
        var ids = instructorTeacherIds?.Where(x => x != Guid.Empty).Distinct().ToList() ?? [];
        if (ids.Count == 0) return SharedResourceText.Get(localizer, "Experiments.Session.SelectInstructor");
        if (ids.Count > 20) return SharedResourceText.Get(localizer, "Experiments.Session.InstructorLimit");
        var validCount = await db.TeachingTaskTeachers.AsNoTracking()
            .Where(x => x.TeachingTaskId == project.TeachingTaskId &&
                        ids.Contains(x.TeacherId) &&
                        x.Teacher!.Status == TeacherStatus.Active)
            .Select(x => x.TeacherId)
            .Distinct()
            .CountAsync(cancellationToken);
        return validCount == ids.Count
            ? null
            : SharedResourceText.Get("Experiments.Session.ActiveInstructor");
    }

    private async Task<string?> ValidateSessionAsync(
        ExperimentProject project,
        ExperimentSessionRequest request,
        CancellationToken cancellationToken)
    {
        var instructorProblem = await ValidateInstructorTeacherIdsAsync(
            project, request.InstructorTeacherIds, cancellationToken);
        if (instructorProblem is not null) return instructorProblem;
        if (request.SessionDate < project.StartDate ||
            request.SessionDate > project.EndDate)
            return SharedResourceText.Get(localizer, "Experiments.Session.OutsideProjectDates");

        var configuredPeriodCount = await db.ScheduleTimeSlots.AsNoTracking()
            .CountAsync(x =>
                x.AcademicTermId ==
                    project.TeachingTask!.AcademicTermId &&
                x.IsEnabled,
                cancellationToken);
        var validPeriodCount = await db.ScheduleTimeSlots.AsNoTracking()
            .CountAsync(x =>
                x.AcademicTermId ==
                    project.TeachingTask!.AcademicTermId &&
                x.IsEnabled &&
                x.PeriodNumber >= request.StartPeriod &&
                x.PeriodNumber <
                    request.StartPeriod + request.PeriodCount,
                cancellationToken);
        var usesValidDefaultPeriods =
            configuredPeriodCount == 0 &&
            request.StartPeriod + request.PeriodCount - 1 <= 12;
        if (!usesValidDefaultPeriods &&
            validPeriodCount != request.PeriodCount)
            return SharedResourceText.Get(localizer, "Experiments.Session.PeriodsUnavailable");

        var classroom = await db.Classrooms.AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Id == request.ClassroomId && x.IsEnabled &&
                x.AvailabilityStatus == ClassroomAvailabilityStatus.Normal,
                cancellationToken);
        if (classroom is null) return SharedResourceText.Get(localizer, "Experiments.Session.RoomUnavailable");
        if (request.Capacity > classroom.Capacity)
            return SharedResourceText.Get("Experiments.Sessions.RoomCapacity", classroom.Capacity);
        if (project.ArrangementMode ==
            ExperimentArrangementMode.Centralized)
        {
            var rosterCount = await TeachingTaskRosterQuery
                .ForTask(db, project.TeachingTaskId)
                .CountAsync(cancellationToken);
            if (rosterCount > classroom.Capacity)
                return SharedResourceText.Get("Experiments.Sessions.CentralizedRoomCapacity", rosterCount, classroom.Capacity);
        }

        var occupiedRooms =
            await classroomAvailability.GetOccupiedClassroomIdsAsync(
                project.TeachingTask!.AcademicTerm!,
                request.SessionDate,
                request.StartPeriod,
                request.PeriodCount,
                null,
                cancellationToken);
        if (occupiedRooms.Contains(request.ClassroomId))
            return SharedResourceText.Get(localizer, "Experiments.Session.RoomTimetableConflict");

        var experimentRoomConflict = await db.ExperimentSessions.AsNoTracking()
            .AnyAsync(x =>
                x.ClassroomId == request.ClassroomId &&
                x.SessionDate == request.SessionDate &&
                x.Status == ExperimentSessionStatus.Scheduled &&
                x.StartPeriod <
                    request.StartPeriod + request.PeriodCount &&
                request.StartPeriod < x.StartPeriod + x.PeriodCount,
                cancellationToken);
        if (experimentRoomConflict)
            return SharedResourceText.Get(localizer, "Experiments.Session.RoomLabConflict");

        if (project.ArrangementMode ==
            ExperimentArrangementMode.Centralized)
        {
            return await CentralizedTaskConflictAsync(
                project.TeachingTaskId,
                project.TeachingTask.AcademicTerm!,
                request.SessionDate,
                request.StartPeriod,
                request.PeriodCount,
                cancellationToken);
        }
        return null;
    }

    private async Task<string?> CentralizedTaskConflictAsync(
        Guid teachingTaskId,
        AcademicTerm term,
        DateOnly date,
        int startPeriod,
        int periodCount,
        CancellationToken cancellationToken)
    {
        var teacherIds = await db.TeachingTaskTeachers.AsNoTracking()
            .Where(x => x.TeachingTaskId == teachingTaskId)
            .Select(x => x.TeacherId)
            .ToListAsync(cancellationToken);
        var classIds = await db.TeachingTaskClasses.AsNoTracking()
            .Where(x => x.TeachingTaskId == teachingTaskId)
            .Select(x => x.AdministrativeClassId)
            .ToListAsync(cancellationToken);
        var (week, dayOfWeek) =
            ClassroomReservationAvailabilityService.ResolveTeachingWeek(
                term,
                date);

        var relatedTaskIds = (await CentralizedExperimentConflictQuery
                .TaskIdsForTeachers(db, teacherIds)
                .ToListAsync(cancellationToken))
            .Concat(await CentralizedExperimentConflictQuery
                .TaskIdsForClasses(db, classIds)
                .ToListAsync(cancellationToken))
            .Distinct()
            .ToArray();

        var scheduleConflicts = await CentralizedExperimentConflictQuery
            .ScheduleEntries(
                db,
                relatedTaskIds,
                term.Id,
                dayOfWeek,
                week,
                startPeriod,
                periodCount)
            .Select(x => new { x.TeachingTaskId, x.WeekPattern })
            .ToListAsync(cancellationToken);
        if (scheduleConflicts.Any(x =>
                FreeClassroomRules.MatchesWeek(x.WeekPattern, week)))
            return SharedResourceText.Get(localizer, "Experiments.Session.CentralizedTimetableConflict");

        var experimentConflict = await CentralizedExperimentConflictQuery
            .ExperimentSessions(
                db,
                relatedTaskIds,
                date,
                startPeriod,
                periodCount)
            .AnyAsync(cancellationToken);
        return experimentConflict
            ? SharedResourceText.Get("Experiments.Session.CentralizedLabConflict")
            : null;
    }

    private async Task<int> ResolveSessionCapacityAsync(
        ExperimentProject project,
        int requestedCapacity,
        CancellationToken cancellationToken)
    {
        if (project.ArrangementMode !=
            ExperimentArrangementMode.Centralized)
            return requestedCapacity;

        var rosterCount = await TeachingTaskRosterQuery
            .ForTask(db, project.TeachingTaskId)
            .CountAsync(cancellationToken);
        return rosterCount > 0 ? rosterCount : requestedCapacity;
    }
}
