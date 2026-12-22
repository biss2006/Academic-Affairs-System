using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal sealed class ExamStudentQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<ExamResult> GetRosterAsync(Guid id, CancellationToken cancellationToken)
    {
        var session = await db.ExamSessions.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                CourseName = x.TeachingTask.Course!.Name,
                ClassroomName = x.Classroom != null ? x.Classroom.Name : SharedResourceText.Get("Exports.ExamSignIn.Unassigned"),
                x.StartsAt
            }).FirstOrDefaultAsync(cancellationToken);
        if (session is null) return ExamResult.Missing();

        var hasAssignedSeats = await db.ExamSeats.AnyAsync(x => x.ExamSessionId == id, cancellationToken);
        var blockedStudents = TeachingTaskRosterQuery.BlockedStudentIdsForTask(db, session.TeachingTaskId);
        var excludedStudents = db.CourseExemptions.Where(x => x.TeachingTaskId == session.TeachingTaskId && x.Status == ApprovalStatus.Approved).Select(x => x.StudentId)
            .Union(db.DeferredExams.Where(x => x.TeachingTaskId == session.TeachingTaskId && x.Status == ApprovalStatus.Approved).Select(x => x.StudentId))
            .Union(db.ExamEligibilityDecisions.Where(x => x.TeachingTaskId == session.TeachingTaskId && x.Cancelled).Select(x => x.StudentId));
        var assignedStudents = await db.ExamSeats.AsNoTracking()
            .Where(x => x.ExamSessionId == id)
            .Where(x => !blockedStudents.Contains(x.StudentId) && !excludedStudents.Contains(x.StudentId))
            .OrderBy(x => x.ExamRoom!.Classroom!.Building!.Name)
            .ThenBy(x => x.ExamRoom!.Classroom!.Name)
            .ThenBy(x => x.SeatNumber)
            .Select(x => new
            {
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                x.ExamRoomId,
                ClassroomName = x.ExamRoom!.Classroom!.Name,
                BuildingName = x.ExamRoom.Classroom.Building!.Name,
                x.SeatNumber
            })
            .ToListAsync(cancellationToken);
        if (hasAssignedSeats)
        {
            return ExamResult.Found(new
            {
                session.Id,
                session.TeachingTaskId,
                session.TaskNumber,
                session.CourseName,
                ClassroomName = string.Join(
                    SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"),
                    assignedStudents
                        .Select(x => $"{x.BuildingName} · {x.ClassroomName}")
                        .Distinct()),
                session.StartsAt,
                Students = assignedStudents.Select(student => new
                {
                    student.StudentId,
                    student.StudentNumber,
                    student.Name,
                    student.ClassName,
                    student.ExamRoomId,
                    student.ClassroomName,
                    student.BuildingName,
                    SeatNumber = student.SeatNumber.ToString("D3")
                })
            });
        }

        var students = await TeachingTaskRosterQuery.LoadForTasksAsync(
            db,
            [session.TeachingTaskId],
            cancellationToken);
        var excludedIds = (await excludedStudents.ToListAsync(cancellationToken)).ToHashSet();

        return ExamResult.Found(new
        {
            session.Id,
            session.TeachingTaskId,
            session.TaskNumber,
            session.CourseName,
            session.ClassroomName,
            session.StartsAt,
            Students = students.Select((student, index) => new
            {
                student.StudentId,
                student.StudentNumber,
                student.Name,
                student.ClassName,
                SeatNumber = (index + 1).ToString("D3")
            }).Where(student => !excludedIds.Contains(student.StudentId))
        });
    }

    public async Task<ExamResult> GetMyScheduleAsync(CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        if (scope.IsInRole(SystemRoles.Student))
        {
            var studentId = await db.Students.Where(x => x.UserId == scope.UserId)
                .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(cancellationToken);
            if (!studentId.HasValue)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));

            var blockedTaskIds = TeachingTaskRosterQuery.BlockedTaskIdsForStudent(db, studentId.Value);
            var excludedTaskIds = ExamApprovalExclusions.TaskIdsForStudent(db, studentId.Value);
            var assignedSchedule = await db.ExamSeats.AsNoTracking()
                .Where(x =>
                    x.StudentId == studentId.Value &&
                    x.ExamRoom!.ExamPlan!.Status == ExamPlanStatus.Published &&
                    !blockedTaskIds.Contains(x.ExamSession!.TeachingTaskId) &&
                    !excludedTaskIds.Contains(x.ExamSession.TeachingTaskId))
                .Select(x => new
                {
                    x.ExamSessionId,
                    PlanName = x.ExamRoom!.ExamPlan!.Name,
                    x.ExamRoom.ExamDate,
                    x.ExamRoom.StartPeriod,
                    x.ExamRoom.PeriodCount,
                    x.ExamRoom.StartsAt,
                    x.ExamRoom.EndsAt,
                    x.ExamSession!.TeachingTask!.TaskNumber,
                    CourseCode = x.ExamRoom.Course!.Code,
                    CourseName = x.ExamRoom.Course.Name,
                    ClassroomName = x.ExamRoom.Classroom!.Name,
                    BuildingName = x.ExamRoom.Classroom.Building!.Name,
                    InvigilatorNames = x.ExamRoom.Invigilators
                        .Select(i => i.Teacher!.Name),
                    x.SeatNumber
                })
                .ToListAsync(cancellationToken);

            var rosterTaskIds = TeachingTaskRosterQuery.TaskIdsForStudent(
                db,
                studentId.Value);
            var legacySchedule = await db.ExamSessions.AsNoTracking()
                .Where(x => x.ExamPlan!.Status == ExamPlanStatus.Published &&
                    !x.RoomLinks.Any() &&
                    rosterTaskIds.Contains(x.TeachingTaskId) && !excludedTaskIds.Contains(x.TeachingTaskId))
                .OrderBy(x => x.ExamDate).ThenBy(x => x.StartPeriod)
                .Select(x => new
                {
                    x.Id,
                    PlanName = x.ExamPlan!.Name,
                    x.ExamDate,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartsAt,
                    x.EndsAt,
                    x.TeachingTask!.TaskNumber,
                    CourseCode = x.TeachingTask.Course!.Code,
                    CourseName = x.TeachingTask.Course.Name,
                    ClassroomName = x.Classroom != null ? x.Classroom.Name : null,
                    BuildingName = x.Classroom != null ? x.Classroom.Building!.Name : null,
                    InvigilatorNames = x.Invigilators.Select(i => i.Teacher!.Name),
                    x.TeachingTaskId,
                    IsExam = true
                })
                .ToListAsync(cancellationToken);
            var taskIds = legacySchedule
                .Select(x => x.TeachingTaskId)
                .Distinct()
                .ToArray();
            var seatRows = await TeachingTaskRosterQuery.LoadForTasksAsync(
                db,
                taskIds,
                cancellationToken);
            var seatNumbers = seatRows
                .GroupBy(x => x.TeachingTaskId)
                .SelectMany(group => group.Select((row, index) => new
                {
                    row.TeachingTaskId,
                    row.StudentId,
                    SeatNumber = (index + 1).ToString("D3")
                }))
                .ToDictionary(x => (x.TeachingTaskId, x.StudentId), x => x.SeatNumber);

            return ExamResult.Found(assignedSchedule.Select(x => new ExamScheduleResponse(
                    x.ExamSessionId,
                    x.PlanName,
                    x.ExamDate,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartsAt,
                    x.EndsAt,
                    x.TaskNumber,
                    x.CourseCode,
                    x.CourseName,
                    x.ClassroomName,
                    x.BuildingName,
                    x.InvigilatorNames.ToList(),
                    x.SeatNumber.ToString("D3"),
                    null,
                    true))
                .Concat(legacySchedule.Select(x => new ExamScheduleResponse(
                    x.Id,
                    x.PlanName,
                    x.ExamDate,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartsAt,
                    x.EndsAt,
                    x.TaskNumber,
                    x.CourseCode,
                    x.CourseName,
                    x.ClassroomName,
                    x.BuildingName,
                    x.InvigilatorNames.ToList(),
                    seatNumbers.GetValueOrDefault(
                        (x.TeachingTaskId, studentId.Value)),
                    null,
                    x.IsExam)))
                .OrderBy(x => x.ExamDate)
                .ThenBy(x => x.StartPeriod).ThenBy(x => x.Id));
        }
        if (scope.IsInRole(SystemRoles.Teacher))
        {
            var roomSchedule = await db.ExamRooms.AsNoTracking()
                .Where(x =>
                    x.ExamPlan!.Status == ExamPlanStatus.Published &&
                    x.Invigilators.Any(i => i.Teacher!.UserId == scope.UserId))
                .OrderBy(x => x.ExamDate)
                .ThenBy(x => x.StartPeriod)
                .Select(x => new
                {
                    x.Id,
                    PlanName = x.ExamPlan!.Name,
                    x.ExamDate,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartsAt,
                    x.EndsAt,
                    TaskNumbers = x.SessionLinks
                        .Select(link =>
                            link.ExamSession!.TeachingTask!.TaskNumber),
                    CourseCode = x.Course!.Code,
                    CourseName = x.Course.Name,
                    ClassroomName = x.Classroom!.Name,
                    BuildingName = x.Classroom.Building!.Name,
                    InvigilatorNames = x.Invigilators
                        .Select(i => i.Teacher!.Name),
                    StudentCount = x.Seats.Count
                })
                .ToListAsync(cancellationToken);

            var legacySchedule = await db.ExamSessions.AsNoTracking()
                .Where(x => x.ExamPlan!.Status == ExamPlanStatus.Published &&
                    !x.RoomLinks.Any() &&
                    x.Invigilators.Any(i => i.Teacher!.UserId == scope.UserId))
                .OrderBy(x => x.ExamDate).ThenBy(x => x.StartPeriod)
                .Select(x => new
                {
                    x.Id,
                    PlanName = x.ExamPlan!.Name,
                    x.ExamDate,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartsAt,
                    x.EndsAt,
                    x.TeachingTask!.TaskNumber,
                    CourseCode = x.TeachingTask.Course!.Code,
                    CourseName = x.TeachingTask.Course.Name,
                    ClassroomName = x.Classroom != null ? x.Classroom.Name : null,
                    BuildingName = x.Classroom != null ? x.Classroom.Building!.Name : null,
                    InvigilatorNames = x.Invigilators.Select(i => i.Teacher!.Name),
                    x.TeachingTaskId,
                    IsExam = true
                })
                .ToListAsync(cancellationToken);
            var rosterCounts = (await TeachingTaskRosterQuery.LoadForTasksAsync(
                    db,
                    legacySchedule.Select(x => x.TeachingTaskId),
                    cancellationToken))
                .GroupBy(x => x.TeachingTaskId)
                .ToDictionary(x => x.Key, x => x.Count());
            return ExamResult.Found(roomSchedule.Select(x => new ExamScheduleResponse(
                    x.Id,
                    x.PlanName,
                    x.ExamDate,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartsAt,
                    x.EndsAt,
                    string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), x.TaskNumbers.OrderBy(value => value)),
                    x.CourseCode,
                    x.CourseName,
                    x.ClassroomName,
                    x.BuildingName,
                    x.InvigilatorNames.ToList(),
                    null,
                    x.StudentCount,
                    true))
                .Concat(legacySchedule.Select(x => new ExamScheduleResponse(
                    x.Id,
                    x.PlanName,
                    x.ExamDate,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartsAt,
                    x.EndsAt,
                    x.TaskNumber,
                    x.CourseCode,
                    x.CourseName,
                    x.ClassroomName,
                    x.BuildingName,
                    x.InvigilatorNames.ToList(),
                    null,
                    rosterCounts.GetValueOrDefault(x.TeachingTaskId),
                    x.IsExam)))
                .OrderBy(x => x.ExamDate)
                .ThenBy(x => x.StartPeriod).ThenBy(x => x.Id));
        }
        return ExamResult.Found(Array.Empty<object>());
    }
}
