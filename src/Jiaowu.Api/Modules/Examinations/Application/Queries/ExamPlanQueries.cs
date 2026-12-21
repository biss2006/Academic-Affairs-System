using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal sealed class ExamPlanQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<ExamResult> ListAsync(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var source = db.ExamPlans.AsNoTracking().AsQueryable();
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        if (!IsManager())
            source = source.Where(x => x.Status == ExamPlanStatus.Published);
        return ExamResult.Found(await source.OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                TermIsCurrent = x.AcademicTerm.IsCurrent,
                TermIsArchived = x.AcademicTerm.IsArchived,
                x.Status,
                SessionCount = x.Sessions.Count,
                x.Notes,
                x.PublishedAt
            }).ToListAsync(cancellationToken));
    }

    public async Task<ExamResult> DetailAsync(
        Guid id,
        int page = 1,
        int pageSize = 20,
        string? keyword = null,
        string? allocation = null,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 100);
        keyword = Normalize(keyword);
        allocation = Normalize(allocation)?.ToLowerInvariant();
        if (allocation is not null and not ("room" or "invigilator" or "complete"))
            return ExamResult.Invalid(SharedResourceText.Get("Exams.Assignments.InvalidStatusFilter"));

        var manager = IsManager();
        var plan = await db.ExamPlans.AsNoTracking()
            .Where(x => x.Id == id && (manager || x.Status == ExamPlanStatus.Published))
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.Status,
                x.Notes,
                x.PublishedAt,
                TotalSessionCount = x.Sessions.Count
            }).FirstOrDefaultAsync(cancellationToken);
        if (plan is null) return ExamResult.Missing();

        var sessionQuery = db.ExamSessions.AsNoTracking()
            .Where(x => x.ExamPlanId == id);
        if (keyword is not null)
        {
            sessionQuery = sessionQuery.Where(x =>
                x.TeachingTask!.TaskNumber.Contains(keyword) ||
                x.TeachingTask.Name.Contains(keyword) ||
                x.TeachingTask.Course!.Code.Contains(keyword) ||
                x.TeachingTask.Course.Name.Contains(keyword));
        }

        sessionQuery = allocation switch
        {
            "room" => sessionQuery.Where(x =>
                !x.RoomLinks.Any() && !x.ClassroomId.HasValue),
            "invigilator" => sessionQuery.Where(x =>
                (x.RoomLinks.Any() && x.RoomLinks.Any(link =>
                    link.ExamRoom!.Invigilators.Count <
                    x.RequiredInvigilatorCount)) ||
                (!x.RoomLinks.Any() &&
                 x.Invigilators.Count < x.RequiredInvigilatorCount)),
            "complete" => sessionQuery.Where(x =>
                (x.RoomLinks.Any() || x.ClassroomId.HasValue) &&
                ((x.RoomLinks.Any() && x.RoomLinks.All(link =>
                      link.ExamRoom!.Invigilators.Count >=
                      x.RequiredInvigilatorCount)) ||
                 (!x.RoomLinks.Any() &&
                  x.Invigilators.Count >= x.RequiredInvigilatorCount))),
            _ => sessionQuery
        };

        var filteredSessionCount = await sessionQuery.CountAsync(cancellationToken);
        var lastPage = Math.Max(1,
            (int)Math.Ceiling(filteredSessionCount / (double)pageSize));
        page = Math.Min(page, lastPage);
        var sessions = await sessionQuery
            .OrderBy(item => item.ExamDate)
            .ThenBy(item => item.StartPeriod)
            .ThenBy(item => item.TeachingTask!.TaskNumber)
            .ThenBy(item => item.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new
            {
                item.Id,
                item.TeachingTaskId,
                item.TeachingTask!.TaskNumber,
                TaskName = item.TeachingTask.Name,
                CourseCode = item.TeachingTask.Course!.Code,
                CourseName = item.TeachingTask.Course.Name,
                item.ClassroomId,
                ClassroomName = item.Classroom != null ? item.Classroom.Name : null,
                BuildingName = item.Classroom != null
                    ? item.Classroom.Building!.Name
                    : null,
                ClassroomCapacity = item.Classroom != null
                    ? (int?)item.Classroom.Capacity
                    : null,
                item.ExamDate,
                item.StartPeriod,
                item.PeriodCount,
                item.StartsAt,
                item.EndsAt,
                item.RequiredBuildingId,
                item.RequiredBuildingIds,
                RequiredBuildingName = item.RequiredBuilding != null
                    ? item.RequiredBuilding.Name
                    : null,
                item.RequiredInvigilatorCount,
                item.Notes,
                InvigilatorIds = item.Invigilators.Select(i => i.TeacherId),
                InvigilatorNames = item.Invigilators.Select(i => i.Teacher!.Name)
            })
            .ToListAsync(cancellationToken);
        var pageSessionIds = sessions.Select(x => x.Id).ToArray();
        var scheduledTeachingTaskIds = await db.ExamSessions.AsNoTracking()
            .Where(x => x.ExamPlanId == id)
            .OrderBy(x => x.TeachingTaskId)
            .Select(x => x.TeachingTaskId)
            .ToListAsync(cancellationToken);

        var roomSessionLinks = await db.ExamRoomSessions.AsNoTracking()
            .WhereIn(pageSessionIds, x => x.ExamSessionId)
            .Select(x => new
            {
                x.ExamRoomId,
                x.ExamSessionId,
                SeatCount = x.ExamRoom!.Seats.Count(seat =>
                    seat.ExamSessionId == x.ExamSessionId)
            })
            .ToListAsync(cancellationToken);
        var pageRoomIds = roomSessionLinks.Select(x => x.ExamRoomId).Distinct().ToArray();
        var roomSummaries = await db.ExamRooms.AsNoTracking()
            .WhereIn(pageRoomIds, x => x.Id)
            .OrderBy(x => x.Classroom!.Building!.Name)
            .ThenBy(x => x.Classroom!.Name)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                ExamRoomId = x.Id,
                x.ClassroomId,
                ClassroomName = x.Classroom!.Name,
                BuildingName = x.Classroom.Building!.Name,
                ClassroomCapacity = x.Classroom.Capacity,
                TotalSeatCount = x.Seats.Count,
                SessionCount = x.SessionLinks.Count
            })
            .ToListAsync(cancellationToken);
        var roomInvigilators = await db.ExamRoomInvigilators.AsNoTracking()
            .WhereIn(pageRoomIds, x => x.ExamRoomId)
            .OrderBy(x => x.Teacher!.TeacherNumber)
            .ThenBy(x => x.Teacher!.Name)
            .Select(x => new
            {
                x.ExamRoomId,
                x.TeacherId,
                TeacherName = x.Teacher!.Name
            })
            .ToListAsync(cancellationToken);

        var linksByRoom = roomSessionLinks.ToLookup(x => x.ExamRoomId);
        var invigilatorsByRoom = roomInvigilators.ToLookup(x => x.ExamRoomId);
        var roomsBySession = roomSummaries
            .SelectMany(room => linksByRoom[room.ExamRoomId].Select(link => new
            {
                link.ExamSessionId,
                Room = new
                {
                    room.ExamRoomId,
                    room.ClassroomId,
                    room.ClassroomName,
                    room.BuildingName,
                    room.ClassroomCapacity,
                    link.SeatCount,
                    room.TotalSeatCount,
                    IsMixed = room.SessionCount > 1,
                    InvigilatorIds = invigilatorsByRoom[room.ExamRoomId]
                        .Select(invigilator => invigilator.TeacherId)
                        .ToList(),
                    InvigilatorNames = invigilatorsByRoom[room.ExamRoomId]
                        .Select(invigilator => invigilator.TeacherName)
                        .ToList()
                }
            }))
            .ToLookup(x => x.ExamSessionId, x => x.Room);
        var rosterCounts = (await TeachingTaskRosterQuery.LoadForTasksAsync(
                db,
                sessions.Select(x => x.TeachingTaskId),
                cancellationToken))
            .GroupBy(x => x.TeachingTaskId)
            .ToDictionary(x => x.Key, x => x.Count());
        return ExamResult.Found(new
        {
            plan.Id,
            plan.Name,
            plan.AcademicTermId,
            plan.TermName,
            plan.Status,
            plan.Notes,
            plan.PublishedAt,
            plan.TotalSessionCount,
            FilteredSessionCount = filteredSessionCount,
            SessionPage = page,
            SessionPageSize = pageSize,
            ScheduledTeachingTaskIds = scheduledTeachingTaskIds,
            Sessions = sessions.Select(item => new
            {
                item.Id,
                item.TeachingTaskId,
                item.TaskNumber,
                item.TaskName,
                item.CourseCode,
                item.CourseName,
                item.ClassroomId,
                item.ClassroomName,
                item.BuildingName,
                item.ClassroomCapacity,
                item.ExamDate,
                item.StartPeriod,
                item.PeriodCount,
                item.StartsAt,
                item.EndsAt,
                item.RequiredBuildingId,
                item.RequiredBuildingIds,
                item.RequiredBuildingName,
                item.RequiredInvigilatorCount,
                item.Notes,
                item.InvigilatorIds,
                item.InvigilatorNames,
                ExamRooms = roomsBySession[item.Id],
                StudentCount = rosterCounts.GetValueOrDefault(item.TeachingTaskId)
            })
        });
    }

    private bool IsManager() =>
        currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin);

    public Task<ExamArrangementJob?> FindActiveArrangementJobAsync(
        Guid planId,
        CancellationToken cancellationToken) =>
        db.ExamArrangementJobs.AsNoTracking()
            .Where(x =>
                x.Kind == ExamArrangementKind.FormalExam &&
                x.ActivePlanId == planId &&
                (x.Status == ExamArrangementJobStatus.Queued ||
                 x.Status == ExamArrangementJobStatus.Running))
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
