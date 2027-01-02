using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.TeachingMonitoring.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.TeachingMonitoring.Application.Queries;

internal sealed partial class MonitoringQueries
{
    internal sealed class Signal
    {
        public Guid TaskId { get; init; }
        public required string Kind { get; init; }
        public int Priority { get; init; }
    }

    internal IQueryable<Signal> Signals(Guid? term, Guid? college, string? keyword, bool exams, Guid? taskId = null)
    {
        var tasks = FilterTasks(term, college, keyword, false);
        if (taskId.HasValue) tasks = tasks.Where(x => x.Id == taskId);
        var active = tasks.Where(x => x.Status == TeachingTaskStatus.Published);
        var schedule = db.ScheduleEntries.Where(e => e.SchedulePlan!.Status == SchedulePlanStatus.Published);
        var grades = FilterTasks(term, college, keyword, true);
        if (taskId.HasValue) grades = grades.Where(x => x.Id == taskId);
        var signals = active.Where(x => !x.Teachers.Any())
            .Select(x => new Signal { TaskId = x.Id, Kind = "Teacher", Priority = 1 })
            .Concat(active.Where(x => x.SchedulingMode == TeachingTaskSchedulingMode.Standard &&
                    !schedule.Any(e => e.TeachingTaskId == x.Id && e.SchedulePlan!.AcademicTermId == x.AcademicTermId))
                .Select(x => new Signal { TaskId = x.Id, Kind = "Schedule", Priority = 1 }))
            .Concat(active.Where(x => schedule.Any(e => e.TeachingTaskId == x.Id &&
                    e.SchedulePlan!.AcademicTermId == x.AcademicTermId && e.Classroom!.Capacity < x.Capacity))
                .Select(x => new Signal { TaskId = x.Id, Kind = "Room", Priority = 2 }))
            .Concat(grades
                .Select(x => new Signal { TaskId = x.Id, Kind = "Grade", Priority = 2 }));
        if (access.CanManage)
        {
            var open = db.CourseSelectionOfferings.Where(o => o.CourseSelectionRound!.Status == CourseSelectionRoundStatus.Open);
            signals = signals.Concat(active.Where(x => x.AcademicTerm!.IsCurrent &&
                    db.CourseEnrollments.Any(e => e.CourseSelectionOffering!.TeachingTaskId == x.Id &&
                        e.Status == CourseEnrollmentStatus.Enrolled && e.Student!.Status != StudentStatus.Active))
                .Select(x => new Signal { TaskId = x.Id, Kind = "StudentStatus", Priority = 2 }));
            signals = signals.Concat(active.Where(x => open.Any(o => o.TeachingTaskId == x.Id &&
                    o.Enrollments.Any(e => e.Status == CourseEnrollmentStatus.Waitlisted)))
                .Select(x => new Signal { TaskId = x.Id, Kind = "Queue", Priority = 2 }))
                .Concat(active.Where(x => open.Any(o => o.TeachingTaskId == x.Id &&
                    o.Enrollments.Count(e => e.Status == CourseEnrollmentStatus.Enrolled &&
                        e.EnrollmentType == EnrollmentType.Normal) > o.Capacity))
                    .Select(x => new Signal { TaskId = x.Id, Kind = "Capacity", Priority = 1 }));
        }
        if (exams && access.SchoolManager)
        {
            var sessions = db.ExamSessions.Where(s => s.ExamPlan!.Status == ExamPlanStatus.Published);
            signals = signals.Concat(tasks.Where(x => sessions.Any(s => s.TeachingTaskId == x.Id &&
                    (s.RoomLinks.Any(link => link.ExamRoom!.Invigilators.Count < link.ExamRoom.RequiredInvigilatorCount)
                     || !s.RoomLinks.Any() && s.Invigilators.Count < s.RequiredInvigilatorCount)))
                .Select(x => new Signal { TaskId = x.Id, Kind = "Invigilator", Priority = 1 }))
                .Concat(tasks.Where(x => sessions.Any(s => s.TeachingTaskId == x.Id &&
                    (s.RoomLinks.Any(link => link.ExamRoom!.Seats.Count > link.ExamRoom.Classroom!.Capacity)
                     || !s.RoomLinks.Any() && s.ClassroomId == null)))
                    .Select(x => new Signal { TaskId = x.Id, Kind = "ExamRoom", Priority = 1 }));
        }
        return signals;
    }

    internal async Task<object> History(Guid term, Guid? college, string? keyword, string? kind,
        int page, bool exams, CancellationToken ct)
    {
        var tasks = FilterTasks(term, college, keyword, false);
        var notes = from note in db.TeachingIssueNotes.AsNoTracking()
                    join task in tasks on note.TeachingTaskId equals task.Id
                    join actor in db.Users on note.OperatorId equals actor.Id into authors
                    from author in authors.DefaultIfEmpty()
                    select new
                    {
                        note.Id, note.Kind, note.CreatedAt, note.Content, Operator = author.DisplayName,
                        task.TaskNumber, CourseName = task.Course!.Name, CollegeName = task.Course.College!.Name
                    };
        if (!exams || !access.SchoolManager) notes = notes.Where(x => x.Kind != "ExamRoom" && x.Kind != "Invigilator");
        if (!access.CanManage) notes = notes.Where(x => x.Kind != "Queue" && x.Kind != "Capacity" && x.Kind != "StudentStatus");
        if (kind is not null) notes = notes.Where(x => x.Kind == kind);
        return new
        {
            Total = await notes.CountAsync(ct),
            Items = await notes.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
                .Skip((page - 1) * 20).Take(20).ToListAsync(ct)
        };
    }

    internal async Task<TeachingIssuePage> Issues(Guid term, Guid? college, string? keyword, string? kind,
        int page, bool exams, CancellationToken ct)
    {
        var signals = Signals(term, college, keyword, exams);
        var counts = await signals.GroupBy(x => x.Kind).Select(g => new { Kind = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Kind, x => x.Count, ct);
        var total = kind is null ? counts.Values.Sum() : counts.GetValueOrDefault(kind);
        if (total == 0) return new(total, counts, []);
        if (kind is not null) signals = signals.Where(x => x.Kind == kind);
        const int pageSize = 20;
        var ranked = signals.OrderBy(x => x.Priority).ThenBy(x => x.Kind).ThenBy(x => x.TaskId)
            .Skip((page - 1) * pageSize).Take(pageSize);
        var manage = access.CanManage;
        var rows = await (from issue in ranked
            join task in access.VisibleTasks() on issue.TaskId equals task.Id
            orderby issue.Priority, issue.Kind, issue.TaskId
            select new
            {
                issue.TaskId, issue.Kind, issue.Priority, task.TaskNumber, task.Capacity,
                Course = task.Course!.Name, College = task.Course.College!.Name,
                Room = db.ScheduleEntries.Where(e => e.TeachingTaskId == task.Id &&
                    e.SchedulePlan!.Status == SchedulePlanStatus.Published && e.SchedulePlan.AcademicTermId == term)
                    .Min(e => (int?)e.Classroom!.Capacity),
                Waiting = manage ? db.CourseEnrollments.Count(e => e.CourseSelectionOffering!.TeachingTaskId == task.Id &&
                    e.CourseSelectionOffering.CourseSelectionRound!.Status == CourseSelectionRoundStatus.Open &&
                    e.Status == CourseEnrollmentStatus.Waitlisted) : 0,
                Last = db.TeachingIssueNotes.Where(n => n.TeachingTaskId == task.Id && n.Kind == issue.Kind)
                    .Max(n => (DateTime?)n.CreatedAt)
            }).ToListAsync(ct);
        var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(db, rows.Select(x => x.TaskId), ct);
        var sizes = roster.CountBy(x => x.TeachingTaskId).ToDictionary();
        return new(total, counts, rows.Select(x => new TeachingIssueRow(x.TaskId, x.TaskNumber, x.Course,
            x.College, x.Kind, x.Priority == 1, sizes.GetValueOrDefault(x.TaskId), x.Room, x.Capacity,
            x.Waiting, x.Last)).ToArray());
    }
}
