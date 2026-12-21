using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal sealed class MakeupStudentQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<ExamResult> GetRosterAsync(Guid id, CancellationToken cancellationToken)
    {
        var unassigned = SharedResourceText.Get("Exports.ExamSignIn.Unassigned");
        var session = await db.MakeupExamSessions.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                CourseName = x.TeachingTask.Course!.Name,
                ClassroomName = x.Classroom != null ? x.Classroom.Name : unassigned,
                x.StartsAt
            }).FirstOrDefaultAsync(cancellationToken);
        if (session is null) return ExamResult.Missing();

        var students = await db.MakeupExamEnrollments.AsNoTracking()
            .Where(e => e.MakeupExamSessionId == id)
            .OrderBy(e => e.Student!.StudentNumber)
            .Select(e => new
            {
                e.StudentId,
                e.Student!.StudentNumber,
                e.Student.Name,
                ClassName = e.Student.AdministrativeClass!.Name,
                e.Reason,
                e.MakeupScore
            })
            .ToListAsync(cancellationToken);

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
                student.Reason,
                student.MakeupScore,
                SeatNumber = (index + 1).ToString("D3")
            })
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
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.StudentProfile.NotLinked"));
            var schedule = await db.MakeupExamEnrollments.AsNoTracking()
                .Where(x => x.StudentId == studentId &&
                    x.MakeupExamSession!.MakeupExamPlan!.Status == MakeupExamPlanStatus.Published)
                .OrderBy(x => x.MakeupExamSession!.ExamDate)
                .ThenBy(x => x.MakeupExamSession!.StartPeriod).ThenBy(x => x.MakeupExamSessionId)
                .Select(x => new
                {
                    x.MakeupExamSession!.Id,
                    PlanName = x.MakeupExamSession.MakeupExamPlan!.Name,
                    x.MakeupExamSession.ExamDate,
                    x.MakeupExamSession.StartPeriod,
                    x.MakeupExamSession.PeriodCount,
                    x.MakeupExamSession.StartsAt,
                    x.MakeupExamSession.EndsAt,
                    x.MakeupExamSession.TeachingTask!.TaskNumber,
                    CourseCode = x.MakeupExamSession.TeachingTask.Course!.Code,
                    CourseName = x.MakeupExamSession.TeachingTask.Course.Name,
                    ClassroomName = x.MakeupExamSession.Classroom != null
                        ? x.MakeupExamSession.Classroom.Name : null,
                    BuildingName = x.MakeupExamSession.Classroom != null
                        ? x.MakeupExamSession.Classroom.Building!.Name : null,
                    x.Reason,
                    x.MakeupScore,
                    IsMakeup = true
                })
                .ToListAsync(cancellationToken);
            if (schedule.Count == 0) return ExamResult.Found(schedule);

            var sessionIds = schedule.Select(x => x.Id).Distinct().ToArray();
            var seatRows = await db.MakeupExamEnrollments.AsNoTracking()
                .WhereIn(sessionIds, x => x.MakeupExamSessionId)
                .OrderBy(x => x.Student!.StudentNumber)
                .Select(x => new
                {
                    x.MakeupExamSessionId,
                    x.StudentId,
                    x.Student!.StudentNumber
                })
                .ToListAsync(cancellationToken);
            var seatNumbers = seatRows
                .GroupBy(x => x.MakeupExamSessionId)
                .SelectMany(group => group.Select((row, index) => new
                {
                    row.MakeupExamSessionId,
                    row.StudentId,
                    SeatNumber = (index + 1).ToString("D3")
                }))
                .ToDictionary(x => (x.MakeupExamSessionId, x.StudentId), x => x.SeatNumber);

            return ExamResult.Found(schedule.Select(x => new
            {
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
                x.Reason,
                x.MakeupScore,
                SeatNumber = seatNumbers.GetValueOrDefault((x.Id, studentId.Value)),
                x.IsMakeup
            }));
        }
        if (scope.IsInRole(SystemRoles.Teacher))
        {
            return ExamResult.Found(await db.MakeupExamSessions.AsNoTracking()
                .Where(x => x.MakeupExamPlan!.Status == MakeupExamPlanStatus.Published &&
                    x.Invigilators.Any(i => i.Teacher!.UserId == scope.UserId))
                .OrderBy(x => x.ExamDate).ThenBy(x => x.StartPeriod).ThenBy(x => x.Id)
                .Select(x => new
                {
                    x.Id,
                    PlanName = x.MakeupExamPlan!.Name,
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
                    EnrolledCount = x.Enrollments.Count,
                    IsMakeup = true
                })
                .ToListAsync(cancellationToken));
        }
        return ExamResult.Found(Array.Empty<object>());
    }

    public async Task<ExamResult> GetMyTeachingSessionsAsync(CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        return ExamResult.Found(await db.MakeupExamSessions.AsNoTracking()
            .Where(x => x.MakeupExamPlan!.Status == MakeupExamPlanStatus.Published &&
                x.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == userId))
            .OrderBy(x => x.ExamDate).ThenBy(x => x.StartPeriod).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                PlanName = x.MakeupExamPlan!.Name,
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
                EnrolledCount = x.Enrollments.Count,
                GradedCount = x.Enrollments.Count(e => e.MakeupScore != null),
                Enrollments = x.Enrollments.OrderBy(e => e.Student!.StudentNumber)
                    .Select(e => new
                    {
                        e.StudentId,
                        e.Student!.StudentNumber,
                        e.Student.Name,
                        ClassName = e.Student.AdministrativeClass!.Name,
                        e.Reason,
                        e.MakeupScore
                    }).ToList(),
                IsMakeup = true
            })
            .ToListAsync(cancellationToken));
    }
}
