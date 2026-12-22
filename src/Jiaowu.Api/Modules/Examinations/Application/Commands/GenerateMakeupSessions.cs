using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class GenerateMakeupSessions(AppDbContext db, MakeupExamEligibilityService eligibility)
{
    public async Task ExecuteAsync(Guid id, CancellationToken token)
    {
        await db.MakeupExamAutoJobs.Where(x => x.Id == id && x.Status == MakeupExamAutoJobStatus.Queued)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, MakeupExamAutoJobStatus.Running)
                .SetProperty(x => x.StartedAt, DateTime.UtcNow), token);

        await CommandTransaction.ExecuteAsync(db, async () =>
        {
            var job = await db.MakeupExamAutoJobs.SingleOrDefaultAsync(x =>
                x.Id == id && x.Status == MakeupExamAutoJobStatus.Running, token);
            if (job is null) return false;
            var error = await GenerateAsync(job, token);
            job.Status = error is null ? MakeupExamAutoJobStatus.Succeeded : MakeupExamAutoJobStatus.Failed;
            job.ErrorMessage = error is null ? null : ExamJobText.Store(NotificationText.Resource(error));
            job.CompletedAt = DateTime.UtcNow;
            return true;
        }, changed => changed, null, token);
    }

    private async Task<string?> GenerateAsync(MakeupExamAutoJob job, CancellationToken token)
    {
        if (!await AcademicManagerAccess.IsActiveAsync(db, job.RequestedByUserId, token))
            return "Exams.Job.ManagerRequired";
        var plan = await db.MakeupExamPlans.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == job.MakeupExamPlanId, token);
        if (plan?.Status != MakeupExamPlanStatus.Draft)
            return "MakeupExams.Plan.DraftOnlyForAutomaticGeneration";
        var queries = new ExamJobQueries(db, true);
        if (await queries.FindActiveArrangementJobAsync(plan.Id, token) is not null)
            return "MakeupExams.Plan.ArrangementRunningCannotGenerate";
        if (await queries.FindActivePublishJobAsync(plan.Id, token) is not null)
            return "MakeupExams.Plan.PublishAlreadyRunning";

        var slots = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == plan.AcademicTermId && x.IsEnabled)
            .OrderBy(x => x.PeriodNumber).ToListAsync(token);
        var byNumber = slots.ToDictionary(x => x.PeriodNumber);
        var starts = slots.Where(x => byNumber.TryGetValue(x.PeriodNumber + 1, out var end) &&
            x.StartsAt < end.EndsAt).ToArray();
        if (starts.Length == 0) return "Exams.Job.AutoSlots";

        var tasks = await db.TeachingTasks.AsNoTracking()
            .Where(x => x.AcademicTermId == plan.AcademicTermId && x.Status == TeachingTaskStatus.Published)
            .OrderBy(x => x.TaskNumber).ThenBy(x => x.Id)
            .Select(x => new { x.Id, CourseName = x.Course!.Name }).ToListAsync(token);
        var existing = await db.MakeupExamSessions.AsNoTracking().Where(x => x.MakeupExamPlanId == plan.Id)
            .Select(x => new { x.TeachingTaskId, x.StartsAt, x.EndsAt }).ToListAsync(token);
        var scheduled = existing.Select(x => x.TeachingTaskId).ToHashSet();
        var occupied = existing.ToLookup(x => DateOnly.FromDateTime(x.StartsAt));
        var rooms = await db.Classrooms.AsNoTracking().Where(x => x.IsEnabled)
            .OrderBy(x => x.Capacity).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Name, x.Capacity }).ToListAsync(token);
        var teachers = await db.Teachers.AsNoTracking().Where(x => x.Status == TeacherStatus.Active)
            .OrderBy(x => x.TeacherNumber).ThenBy(x => x.Id).Select(x => x.Id).Take(2).ToListAsync(token);

        job.TotalCourses = tasks.Count;
        job.ProcessedCourses = scheduled.Count(id => tasks.Any(t => t.Id == id));
        job.CreatedSessions = job.EnrolledStudents = 0;
        var messages = new List<string>();
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
        var index = 0;
        var previousEnd = DateTime.MinValue;
        foreach (var batch in tasks.Where(x => !scheduled.Contains(x.Id)).Chunk(100))
        {
            var candidates = await eligibility.LoadAsync(batch.Select(x => x.Id).ToArray(), token);
            foreach (var task in batch)
            {
                token.ThrowIfCancellationRequested();
                job.ProcessedCourses++;
                var students = candidates[task.Id].ToList();
                if (students.Count == 0) continue;

                // Advance past both periods of the preceding session and any manual bookings.
                ScheduleTimeSlot slot;
                DateTime startsAt, endsAt;
                do
                {
                    if (index == starts.Length)
                    {
                        date = date.AddDays(1);
                        index = 0;
                    }
                    while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                        date = date.AddDays(1);
                    slot = starts[index++];
                    startsAt = date.ToDateTime(slot.StartsAt, DateTimeKind.Utc);
                    endsAt = date.ToDateTime(byNumber[slot.PeriodNumber + 1].EndsAt, DateTimeKind.Utc);
                } while (startsAt < previousEnd || occupied[date].Any(x => x.StartsAt < endsAt && startsAt < x.EndsAt));
                previousEnd = endsAt;
                var room = rooms.FirstOrDefault(x => x.Capacity >= students.Count);
                var session = new MakeupExamSession
                {
                    MakeupExamPlanId = plan.Id,
                    TeachingTaskId = task.Id,
                    ClassroomId = room?.Id,
                    ExamDate = date,
                    StartPeriod = slot.PeriodNumber,
                    PeriodCount = 2,
                    StartsAt = startsAt,
                    EndsAt = endsAt,
                    RequiredInvigilatorCount = 2,
                    Enrollments = students.Select(e => new MakeupExamEnrollment
                    {
                        StudentId = e.StudentId,
                        Reason = e.Reason,
                        SourceGradeRecordId = e.SourceGradeRecordId,
                        SourceDeferredExamId = e.SourceDeferredExamId
                    }).ToList()
                };

                foreach (var teacher in teachers)
                    session.Invigilators.Add(new MakeupExamSessionInvigilator { TeacherId = teacher });
                db.MakeupExamSessions.Add(session);
                job.CreatedSessions++;
                job.EnrolledStudents += students.Count;
                if (messages.Count < 20)
                    messages.Add(ExamJobText.Store(NotificationText.Resource("Exams.Job.AutoLine",
                        task.CourseName, date, slot.PeriodNumber,
                        room is null ? NotificationText.Resource("Exams.Job.AutoNoRoom") : (NotificationText)room.Name,
                        students.Count)));
            }
        }
        job.MessagesJson = JsonSerializer.Serialize(messages);
        return null;
    }
}
