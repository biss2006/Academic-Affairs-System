using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Infrastructure.Notifications.NotificationText;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class PublishExamJob(AppDbContext db)
{
    public async Task<ExamPlanPublished?> ExecuteAsync(Guid id, CancellationToken token)
    {
        await db.ExamPublishJobs.Where(x => x.Id == id && x.Status == ExamPublishJobStatus.Queued &&
                x.Kind != ExamPublishJobKind.ExperimentProjects)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, ExamPublishJobStatus.Running)
                .SetProperty(x => x.StartedAt, DateTime.UtcNow)
                .SetProperty(x => x.CurrentStep, "Exams.Job.PublishRunning"), token);
        var result = await CommandTransaction.ExecuteAsync<ExamPublishJob?>(db, async () =>
        {
            var job = await db.ExamPublishJobs.SingleOrDefaultAsync(x => x.Id == id &&
                x.Status == ExamPublishJobStatus.Running && x.Kind != ExamPublishJobKind.ExperimentProjects, token);
            if (job is null) return null;
            try
            {
                if (!await AcademicManagerAccess.IsActiveAsync(db, job.RequestedByUserId, token))
                    throw new ExamJobException(Resource("Exams.Job.ManagerRequired"));
                var makeup = job.Kind == ExamPublishJobKind.MakeupExam;
                var queries = new ExamJobQueries(db, makeup);
                if (await queries.FindActiveArrangementJobAsync(job.PlanId, token) is not null)
                    throw new ExamJobException(Resource(makeup
                        ? "MakeupExams.Plan.WaitForArrangementBeforePublish" : "Exams.Plan.WaitForArrangementBeforePublish"));
                if (job.Kind == ExamPublishJobKind.FormalExam)
                    await PublishFormalExamAsync(job, token);
                else if (job.Kind == ExamPublishJobKind.MakeupExam)
                    await PublishMakeupExamAsync(job, token);
                else
                    throw new ExamJobException(Resource("Exams.Job.Invalid"));
                job.Status = ExamPublishJobStatus.Succeeded;
                job.CurrentStep = "Exams.Job.PublishDone";
                job.ErrorMessage = null;
            }
            catch (ExamJobException ex)
            {
                job.Status = ExamPublishJobStatus.Failed;
                job.CurrentStep = "Exams.Job.PublishFailed";
                job.ErrorMessage = ExamJobText.Store(ex.Detail);
            }
            job.ActivePlanId = null;
            job.CompletedAt = DateTime.UtcNow;
            return job;
        }, value => value is not null, null, token);
        return result is { Status: ExamPublishJobStatus.Succeeded }
            ? new ExamPlanPublished(result.Id, result.PlanId, result.Kind)
            : null;
    }

    private async Task PublishFormalExamAsync(
        ExamPublishJob job,
        CancellationToken ct)
    {
        var plan = await db.ExamPlans
            .FirstOrDefaultAsync(x => x.Id == job.PlanId, ct);
        if (plan is null)
            throw new ExamJobException(Resource("Exams.Job.Missing"));
        if (plan.Status != ExamPlanStatus.Draft)
            throw new ExamJobException(Resource("Exams.Plan.DraftOnlyForPublish"));

        // Step 1: check sessions exist — simple count, no JOIN
        var sessionCount = await db.ExamSessions
            .CountAsync(x => x.ExamPlanId == job.PlanId, ct);
        if (sessionCount == 0)
            throw new ExamJobException(
                Resource("Exams.Plan.SessionRequiredForPublish"));

        // Step 2: load session summaries — only necessary columns, no Include chains
        var sessions = await db.ExamSessions
            .AsNoTracking()
            .Where(x => x.ExamPlanId == job.PlanId)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.ClassroomId,
                InvigilatorCount = x.Invigilators.Count,
                RoomLinkCount = x.RoomLinks.Count
            })
            .ToListAsync(ct);

        // Step 3: load roster counts — independent query
        var taskIds = sessions.Select(x => x.TeachingTaskId).ToArray();
        var rosterCounts = (await TeachingTaskRosterQuery
                .LoadForTasksAsync(db, taskIds, ct))
            .GroupBy(x => x.TeachingTaskId)
            .ToDictionary(x => x.Key, x => x.Count());
        var seatCounts = await db.ExamSeats.AsNoTracking()
            .Where(seat => seat.ExamSession!.ExamPlanId == job.PlanId)
            .GroupBy(seat => seat.ExamSessionId)
            .Select(group => new { SessionId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.SessionId, item => item.Count, ct);

        // Step 4: validate each session's assignment completeness
        var unassignedSessionIds = new List<Guid>();
        foreach (var session in sessions)
        {
            var rosterCount = rosterCounts.GetValueOrDefault(session.TeachingTaskId);
            if (session.RoomLinkCount > 0)
            {
                var assignedSeatCount = seatCounts.GetValueOrDefault(session.Id);
                if (assignedSeatCount != rosterCount)
                    unassignedSessionIds.Add(session.Id);
            }
            else if (!session.ClassroomId.HasValue ||
                     session.InvigilatorCount == 0)
            {
                unassignedSessionIds.Add(session.Id);
            }
        }

        if (unassignedSessionIds.Count > 0)
            throw new ExamJobException(
                Resource("Exams.Job.Incomplete", unassignedSessionIds.Count));

        // Step 5: check room invigilator sufficiency — separate query
        var insufficientInvigilatorCount = await db.ExamRoomSessions
            .Where(link =>
                link.ExamRoom!.ExamPlanId == job.PlanId &&
                link.ExamRoom.Invigilators.Count <
                link.ExamRoom.RequiredInvigilatorCount)
            .Select(link => link.ExamSessionId)
            .Distinct()
            .CountAsync(ct);
        if (insufficientInvigilatorCount > 0)
            throw new ExamJobException(
                Resource("Exams.Job.MixedShortage", insufficientInvigilatorCount));

        // Step 6: validate mixed rooms — split into two independent queries
        //   to avoid Seats × SessionLinks Cartesian product

        // 6a: capacity overflow
        var overCapacityCount = await db.ExamRooms
            .Where(r => r.ExamPlanId == job.PlanId)
            .Select(r => new
            {
                r.Id,
                SeatCount = r.Seats.Count,
                Capacity = r.Classroom!.Capacity
            })
            .CountAsync(x => x.SeatCount > x.Capacity, ct);
        if (overCapacityCount > 0)
            throw new ExamJobException(
                Resource("Exams.Job.Overflow", overCapacityCount));

        // 6b: course mismatch
        var courseMismatchCount = await db.ExamRoomSessions
            .Where(link =>
                link.ExamRoom!.ExamPlanId == job.PlanId &&
                link.ExamSession!.TeachingTask!.CourseId !=
                link.ExamRoom.CourseId)
            .Select(link => link.ExamRoomId)
            .Distinct()
            .CountAsync(ct);
        if (courseMismatchCount > 0)
            throw new ExamJobException(
                Resource("Exams.Job.Mismatch", courseMismatchCount));

        // Step 7: publish
        plan.Status = ExamPlanStatus.Published;
        plan.PublishedAt = DateTime.UtcNow;
    }

    private async Task PublishMakeupExamAsync(
        ExamPublishJob job,
        CancellationToken ct)
    {
        var plan = await db.MakeupExamPlans
            .FirstOrDefaultAsync(x => x.Id == job.PlanId, ct);
        if (plan is null)
            throw new ExamJobException(Resource("Exams.Job.MakeupMissing"));
        if (plan.Status != MakeupExamPlanStatus.Draft)
            throw new ExamJobException(Resource("MakeupExams.Plan.DraftOnlyForPublish"));

        // Step 1: check sessions exist — simple count
        var sessionCount = await db.MakeupExamSessions
            .CountAsync(x => x.MakeupExamPlanId == job.PlanId, ct);
        if (sessionCount == 0)
            throw new ExamJobException(
                Resource("Exams.Plan.SessionRequiredForPublish"));

        // Step 2: load session summaries — only necessary columns
        var sessions = await db.MakeupExamSessions
            .AsNoTracking()
            .Where(x => x.MakeupExamPlanId == job.PlanId)
            .Select(x => new
            {
                x.Id,
                x.ClassroomId,
                InvigilatorCount = x.Invigilators.Count,
                EnrollmentCount = x.Enrollments.Count
            })
            .ToListAsync(ct);

        // Step 3: validate completeness — no Include chain needed
        var unassigned = sessions.Count(x =>
            !x.ClassroomId.HasValue || x.InvigilatorCount == 0);
        if (unassigned > 0)
            throw new ExamJobException(
                Resource("Exams.Job.MakeupIncomplete", unassigned));

        // Step 4: validate enrollments
        var empty = sessions.Count(x => x.EnrollmentCount == 0);
        if (empty > 0)
            throw new ExamJobException(
                Resource("Exams.Job.Empty", empty));

        // Step 5: publish
        plan.Status = MakeupExamPlanStatus.Published;
        plan.PublishedAt = DateTime.UtcNow;
    }
}

internal sealed class ExamJobException(NotificationText detail) : InvalidOperationException
{
    public NotificationText Detail { get; } = detail;
}
