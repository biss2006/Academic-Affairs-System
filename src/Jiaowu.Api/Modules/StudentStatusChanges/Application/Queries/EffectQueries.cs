using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using static Jiaowu.Api.Modules.StudentStatusChanges.Application.StatusResult;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application.Queries;

internal sealed class EffectQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly StatusAccess access = new(db, currentUserDataScope);

    public async Task<StatusResult> GetCourseImpact(Guid id, CancellationToken token)
    {
        var change = await access.ScopedChanges().Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (change is null) return new Missing();
        if (change.Type is not (StudentStatusChangeType.Suspension or StudentStatusChangeType.Withdrawal or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer))
            return new Data(new { Items = Array.Empty<CourseImpactItem>() });
        if (change.AffectedTermId is null)
            return new Blocked(SharedResourceText.Get("StudentStatusChanges.Application.TermMissing"));
        var items = await new CourseImpactQuery(db).GetCourseImpactAsync(change, token);
        return new Data(new { Items = items });
    }

    public async Task<StatusResult> GetArchivedGrades(Guid id, CancellationToken token)
    {
        if (!await access.ScopedChanges().AnyAsync(x => x.Id == id, token)) return new Missing();
        var archives = await db.StudentStatusChangeGradeArchives.AsNoTracking()
            .Where(x => x.StudentStatusChangeId == id)
            .OrderBy(x => x.ArchivedAt)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.GradeSheetId,
                x.OriginalGradeRecordId,
                TaskName = db.TeachingTasks.Where(task => task.Id == x.TeachingTaskId).Select(task => task.Name).FirstOrDefault(),
                x.ArchivedByUserId,
                x.ArchivedAt,
                x.SnapshotJson
            })
            .ToListAsync(token);
        return new Data(archives.Select(x => new
        {
            x.Id,
            x.TeachingTaskId,
            x.TaskName,
            x.GradeSheetId,
            x.OriginalGradeRecordId,
            x.ArchivedByUserId,
            x.ArchivedAt,
            Snapshot = JsonSerializer.Deserialize<JsonElement>(x.SnapshotJson)
        }));
    }

    public async Task<StatusResult> GetExperimentEffects(Guid id, CancellationToken token)
    {
        if (!await access.ScopedChanges().AnyAsync(x => x.Id == id, token)) return new Missing();
        return new Data(await db.StudentStatusChangeExperimentEffects.AsNoTracking()
            .Where(x => x.StudentStatusChangeId == id)
            .OrderBy(x => x.CancelledAt)
            .Select(x => new
            {
                x.Id,
                x.ExperimentBookingId,
                x.ExperimentSessionId,
                x.CancelledAt,
                x.CancelledByUserId,
                x.Reason,
                SessionDate = db.ExperimentSessions.Where(session => session.Id == x.ExperimentSessionId)
                    .Select(session => (DateOnly?)session.SessionDate).FirstOrDefault(),
                ProjectName = db.ExperimentSessions.Where(session => session.Id == x.ExperimentSessionId)
                    .Select(session => session.ExperimentProject!.Name).FirstOrDefault(),
                TaskName = db.ExperimentSessions.Where(session => session.Id == x.ExperimentSessionId)
                    .Select(session => session.ExperimentProject!.TeachingTask!.Name).FirstOrDefault()
            })
            .ToListAsync(token));
    }

    public async Task<StatusResult> GetExperimentFollowUp(Guid id, CancellationToken token)
    {
        var change = await access.ScopedChanges().AsNoTracking().Include(x => x.AffectedTerm)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (change is null) return new Missing();
        if (change.State != StudentStatusChangeState.Approved || change.AffectedTerm is null) return new Data(Array.Empty<object>());
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        return new Data(await access.FollowUpBookings(change, today).AsNoTracking().Select(x => new
        {
            BookingId = x.Id,
            x.ExperimentSessionId,
            SessionDate = x.ExperimentSession!.SessionDate,
            x.ExperimentSession.StartPeriod,
            x.ExperimentSession.PeriodCount,
            ProjectName = x.ExperimentProject!.Name,
            TaskName = x.ExperimentProject.TeachingTask!.Name
        }).ToListAsync(token));
    }
}
