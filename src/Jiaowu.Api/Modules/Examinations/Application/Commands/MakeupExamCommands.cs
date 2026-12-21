using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class MakeupExamCommands(
    AppDbContext db, ExamSessionQueries timeSlots, IStringLocalizer<SharedResource>? localizer)
{
    private ExamJobQueries JobQueries => new(db, true);

    public Task<ExamResult> CreatePlanAsync(
        MakeupExamPlanRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            if (!await db.AcademicTerms.AnyAsync(
                    x => x.Id == request.AcademicTermId && x.IsEnabled,
                    cancellationToken))
                return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.TermUnavailable"));
            var plan = new MakeupExamPlan
            {
                AcademicTermId = request.AcademicTermId,
                Name = request.Name.Trim(),
                Notes = Normalize(request.Notes)
            };
            db.MakeupExamPlans.Add(plan);
            return ExamResult.Created(plan.Id);
        }, cancellationToken);

    public Task<ExamResult> ArchiveAsync(Guid id, CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            if (await JobQueries.FindActiveArrangementJobAsync(id, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.ArrangementRunningCannotArchive"));
            var plan = await db.MakeupExamPlans.FindAsync([id], cancellationToken);
            if (plan is null) return ExamResult.Missing();
            if (plan.Status != MakeupExamPlanStatus.Published)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.PublishedOnlyForArchive"));
            plan.Status = MakeupExamPlanStatus.Archived;
            return ExamResult.Updated();
        }, cancellationToken);

    public Task<ExamResult> CreateSessionAsync(
        Guid planId,
        CreateMakeupExamSessionRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            if (await JobQueries.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.ArrangementRunningCannotEditSessions"));
            var plan = await db.MakeupExamPlans.FindAsync([planId], cancellationToken);
            if (plan is null) return ExamResult.Missing();
            if (plan.Status != MakeupExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.PublishedCannotEditSessions"));

            var timeResult = await timeSlots.ResolveExamTimeAsync(plan.AcademicTermId,
                request.ExamDate, request.StartPeriod, request.PeriodCount, cancellationToken);
            if (timeResult.Error is not null) return timeResult.Error;
            var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

            var validation = await ValidateSessionAsync(plan, null,
                request.TeachingTaskId, request.ClassroomId, request.InvigilatorIds,
                startsAt, endsAt, cancellationToken);
            if (validation is not null) return validation;

            var session = new MakeupExamSession
            {
                MakeupExamPlanId = planId,
                TeachingTaskId = request.TeachingTaskId,
                ClassroomId = request.ClassroomId,
                ExamDate = request.ExamDate,
                StartPeriod = request.StartPeriod,
                PeriodCount = request.PeriodCount,
                StartsAt = startsAt,
                EndsAt = endsAt,
                RequiredBuildingId = request.RequiredBuildingId,
                RequiredBuildingIds = SerializeBuildingIds(request.RequiredBuildingIds),
                RequiredInvigilatorCount = request.RequiredInvigilatorCount,
                Notes = Normalize(request.Notes),
                Invigilators = (request.InvigilatorIds ?? []).Distinct().Select(id =>
                    new MakeupExamSessionInvigilator { TeacherId = id }).ToList()
            };
            db.MakeupExamSessions.Add(session);
            return ExamResult.Created(session.Id);
        }, cancellationToken);

    public Task<ExamResult> CreateSessionsBatchAsync(
        Guid planId,
        CreateMakeupExamSessionsBatchRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            if (await JobQueries.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.ArrangementRunningCannotEditSessions"));
            var plan = await db.MakeupExamPlans.FindAsync([planId], cancellationToken);
            if (plan is null) return ExamResult.Missing();
            if (plan.Status != MakeupExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.PublishedCannotEditSessions"));

            var taskIds = request.TeachingTaskIds.Distinct().ToArray();
            if (taskIds.Length == 0)
                return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.Sessions.TeachingClassRequired"));
            if (taskIds.Length > 100)
                return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.Sessions.TeachingClassLimit"));

            var timeResult = await timeSlots.ResolveExamTimeAsync(plan.AcademicTermId,
                request.ExamDate, request.StartPeriod, request.PeriodCount, cancellationToken);
            if (timeResult.Error is not null) return timeResult.Error;
            var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

            var validTaskIds = await db.TeachingTasks.AsNoTracking()
                .Where(x => x.AcademicTermId == plan.AcademicTermId &&
                            x.Status == TeachingTaskStatus.Published)
                .WhereIn(taskIds, x => x.Id)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            if (validTaskIds.Count != taskIds.Length)
                return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.Sessions.InvalidTeachingClasses"));

            var duplicateTaskIds = await db.MakeupExamSessions.AsNoTracking()
                .Where(x => x.MakeupExamPlanId == planId)
                .WhereIn(taskIds, x => x.TeachingTaskId)
                .Select(x => x.TeachingTaskId)
                .ToListAsync(cancellationToken);
            if (duplicateTaskIds.Count > 0)
                return ExamResult.Conflict(SharedResourceText.Get(localizer, "MakeupExams.Sessions.DuplicateCount", duplicateTaskIds.Count));

            // Batch sessions have no room or invigilators. The task set was validated above.
            if (startsAt >= endsAt)
                return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.Session.InvalidTimeRange"));

            db.MakeupExamSessions.AddRange(taskIds.Select(taskId => new MakeupExamSession
            {
                MakeupExamPlanId = planId,
                TeachingTaskId = taskId,
                ExamDate = request.ExamDate,
                StartPeriod = request.StartPeriod,
                PeriodCount = request.PeriodCount,
                StartsAt = startsAt,
                EndsAt = endsAt,
                RequiredBuildingId = request.RequiredBuildingId,
                RequiredBuildingIds = SerializeBuildingIds(request.RequiredBuildingIds),
                RequiredInvigilatorCount = request.RequiredInvigilatorCount,
                Notes = Normalize(request.Notes)
            }));

            return ExamResult.Updated(new { createdCount = taskIds.Length });
        }, cancellationToken, "MakeupExams.Sessions.BatchCreateFailed");

    public Task<ExamResult> UpdateSessionAsync(
        Guid planId,
        Guid id,
        CreateMakeupExamSessionRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            if (await JobQueries.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.ArrangementRunningCannotEditSessions"));
            var session = await db.MakeupExamSessions
                .Include(x => x.MakeupExamPlan)
                .Include(x => x.Invigilators)
                .FirstOrDefaultAsync(x => x.Id == id && x.MakeupExamPlanId == planId, cancellationToken);
            if (session is null) return ExamResult.Missing();
            if (session.MakeupExamPlan!.Status != MakeupExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.PublishedCannotEditSessions"));

            var timeResult = await timeSlots.ResolveExamTimeAsync(session.MakeupExamPlan.AcademicTermId,
                request.ExamDate, request.StartPeriod, request.PeriodCount, cancellationToken);
            if (timeResult.Error is not null) return timeResult.Error;
            var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

            var validation = await ValidateSessionAsync(session.MakeupExamPlan, id,
                request.TeachingTaskId, request.ClassroomId, request.InvigilatorIds,
                startsAt, endsAt, cancellationToken);
            if (validation is not null) return validation;

            if (session.TeachingTaskId != request.TeachingTaskId &&
                await db.MakeupExamEnrollments.AnyAsync(x => x.MakeupExamSessionId == id, cancellationToken))
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Session.EnrolledTaskLocked"));

            session.TeachingTaskId = request.TeachingTaskId;
            session.ClassroomId = request.ClassroomId;
            session.ExamDate = request.ExamDate;
            session.StartPeriod = request.StartPeriod;
            session.PeriodCount = request.PeriodCount;
            session.StartsAt = startsAt;
            session.EndsAt = endsAt;
            session.RequiredBuildingId = request.RequiredBuildingId;
            session.RequiredBuildingIds = SerializeBuildingIds(request.RequiredBuildingIds);
            session.RequiredInvigilatorCount = request.RequiredInvigilatorCount;
            session.Notes = Normalize(request.Notes);

            db.MakeupExamSessionInvigilators.RemoveRange(session.Invigilators);
            session.Invigilators = (request.InvigilatorIds ?? []).Distinct().Select(tid =>
                new MakeupExamSessionInvigilator { TeacherId = tid }).ToList();

            return ExamResult.Updated();
        }, cancellationToken);

    public Task<ExamResult> DeleteSessionAsync(
        Guid planId,
        Guid id,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            if (await JobQueries.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.ArrangementRunningCannotEditSessions"));
            var session = await db.MakeupExamSessions.Include(x => x.MakeupExamPlan)
                .FirstOrDefaultAsync(x => x.Id == id && x.MakeupExamPlanId == planId, cancellationToken);
            if (session is null) return ExamResult.Missing();
            if (session.MakeupExamPlan!.Status != MakeupExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.PublishedCannotEditSessions"));
            db.MakeupExamSessions.Remove(session);
            return ExamResult.Updated();
        }, cancellationToken);

    private async Task<ExamResult?> ValidateSessionAsync(
        MakeupExamPlan plan,
        Guid? currentId,
        Guid teachingTaskId,
        Guid? classroomId,
        IReadOnlyCollection<Guid>? invigilatorIds,
        DateTime startsAt,
        DateTime endsAt,
        CancellationToken cancellationToken)
    {
        if (startsAt >= endsAt) return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.Session.InvalidTimeRange"));
        var task = await db.TeachingTasks.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == teachingTaskId, cancellationToken);
        if (task is null || task.AcademicTermId != plan.AcademicTermId)
            return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.Session.TermMismatch"));

        if (classroomId.HasValue)
        {
            var room = await db.Classrooms.AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == classroomId.Value && x.IsEnabled, cancellationToken);
            if (room is null) return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.Room.Unavailable"));
        }

        var teacherIds = (invigilatorIds ?? []).Distinct().ToArray();
        if (teacherIds.Length > 0)
        {
            if (await db.Teachers
                    .Where(x => x.Status == TeacherStatus.Active)
                    .WhereIn(teacherIds, x => x.Id)
                    .CountAsync(cancellationToken) != teacherIds.Length)
                return ExamResult.Invalid(SharedResourceText.Get("MakeupExams.Invigilator.Invalid"));
        }

        var overlaps = db.MakeupExamSessions.Where(x => x.MakeupExamPlanId == plan.Id &&
            x.Id != currentId && x.StartsAt < endsAt && startsAt < x.EndsAt);

        if (classroomId.HasValue)
        {
            if (await overlaps.AnyAsync(
                    x => x.ClassroomId == classroomId.Value, cancellationToken))
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Room.TimeSlotOccupied"));
        }

        if (teacherIds.Length > 0)
        {
            if (await db.MakeupExamSessionInvigilators
                    .Where(i => overlaps.Any(x => x.Id == i.MakeupExamSessionId))
                    .WhereIn(teacherIds, i => i.TeacherId)
                    .AnyAsync(cancellationToken))
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Invigilator.TimeSlotOccupied"));
        }

        return null;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string? SerializeBuildingIds(IReadOnlyCollection<Guid>? ids) =>
        ids is { Count: > 0 }
            ? System.Text.Json.JsonSerializer.Serialize(ids)
            : null;
}
