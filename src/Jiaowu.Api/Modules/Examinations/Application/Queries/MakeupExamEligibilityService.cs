using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

public sealed class MakeupExamEligibilityService(AppDbContext db)
{
    public async Task<List<EligibleStudent>> GetEligibleStudentsAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var candidates = await LoadAsync([teachingTaskId], cancellationToken);
        return [.. candidates[teachingTaskId].OrderBy(x => x.StudentNumber).ThenBy(x => x.StudentId)];
    }

    internal async Task<ILookup<Guid, EligibleStudent>> LoadAsync(
        IReadOnlyCollection<Guid> tasks, CancellationToken token)
    {
        var sheets = db.GradeSheets.AsNoTracking().WhereIn(tasks, x => x.TeachingTaskId);
        var records = db.GradeRecords.AsNoTracking().WhereIn(tasks, x => x.GradeSheet!.TeachingTaskId);
        var cancelled = db.ExamEligibilityDecisions.Where(x => x.Cancelled);
        var enrolled = db.MakeupExamEnrollments.Where(x =>
            x.MakeupExamSession!.MakeupExamPlan!.Status != MakeupExamPlanStatus.Archived);

        // An approved deferred sitting takes precedence even if its grade row is absent.
        var deferred = await db.DeferredExams.AsNoTracking()
            .WhereIn(tasks, x => x.TeachingTaskId)
            .Where(x => x.Status == ApprovalStatus.Approved &&
                sheets.Any(s => s.TeachingTaskId == x.TeachingTaskId) &&
                !cancelled.Any(c => c.TeachingTaskId == x.TeachingTaskId && c.StudentId == x.StudentId) &&
                !enrolled.Any(e => e.MakeupExamSession!.TeachingTaskId == x.TeachingTaskId && e.StudentId == x.StudentId))
            .OrderByDescending(x => x.ReviewedAt).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.TeachingTaskId, x.StudentId, x.Student!.StudentNumber, x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name, x.Id,
                GradeId = records.Where(r => r.GradeSheet!.TeachingTaskId == x.TeachingTaskId && r.StudentId == x.StudentId)
                    .Select(r => (Guid?)r.Id).FirstOrDefault()
            }).ToListAsync(token);

        var grades = await records
            .Where(x => (x.ExamStatus == GradeExamStatus.Absent ||
                x.ExamStatus == GradeExamStatus.Normal && (x.IsPassed == false || x.IsPassed == null && x.TotalScore < 60)) &&
                !cancelled.Any(c => c.TeachingTaskId == x.GradeSheet!.TeachingTaskId && c.StudentId == x.StudentId) &&
                !enrolled.Any(e => e.MakeupExamSession!.TeachingTaskId == x.GradeSheet!.TeachingTaskId && e.StudentId == x.StudentId))
            .Select(x => new
            {
                x.GradeSheet!.TeachingTaskId, x.StudentId, x.Student!.StudentNumber, x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name, x.Id, x.TotalScore, x.ExamStatus
            }).ToListAsync(token);

        var result = new Dictionary<(Guid Task, Guid Student), EligibleStudent>();
        foreach (var row in deferred)
            result.TryAdd((row.TeachingTaskId, row.StudentId), new EligibleStudent(
                row.StudentId, row.StudentNumber, row.Name, row.ClassName, MakeupReason.DeferredApproved,
                SourceGradeRecordId: row.GradeId, SourceDeferredExamId: row.Id));
        foreach (var row in grades)
        {
            var absent = row.ExamStatus == GradeExamStatus.Absent;
            result.TryAdd((row.TeachingTaskId, row.StudentId), new EligibleStudent(
                row.StudentId, row.StudentNumber, row.Name, row.ClassName,
                absent ? MakeupReason.Absent : MakeupReason.Failed, absent ? null : row.TotalScore, row.Id));
        }
        return result.ToLookup(x => x.Key.Task, x => x.Value);
    }
}

public sealed record EligibleStudent(
    Guid StudentId,
    string StudentNumber,
    string Name,
    string ClassName,
    MakeupReason Reason,
    decimal? TotalScore = null,
    Guid? SourceGradeRecordId = null,
    Guid? SourceDeferredExamId = null,
    string? Detail = null);
