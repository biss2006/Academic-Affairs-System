using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

public static class ExamApprovalExclusions
{
    public static IQueryable<Guid> TaskIdsForStudent(AppDbContext db, Guid studentId) =>
        db.CourseExemptions.Where(x => x.StudentId == studentId && x.Status == ApprovalStatus.Approved)
            .Select(x => x.TeachingTaskId)
            .Union(db.DeferredExams.Where(x => x.StudentId == studentId && x.Status == ApprovalStatus.Approved)
                .Select(x => x.TeachingTaskId))
            .Union(db.ExamEligibilityDecisions.Where(x => x.StudentId == studentId && x.Cancelled)
                .Select(x => x.TeachingTaskId));

    public static async Task<HashSet<(Guid TeachingTaskId, Guid StudentId)>> LoadAsync(
        AppDbContext db, IEnumerable<Guid> taskIds, CancellationToken token)
    {
        var ids = taskIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        var exemptions = await db.CourseExemptions.AsNoTracking().WhereIn(ids, x => x.TeachingTaskId)
            .Where(x => x.Status == ApprovalStatus.Approved)
            .Select(x => new { x.TeachingTaskId, x.StudentId }).ToListAsync(token);
        var deferred = await db.DeferredExams.AsNoTracking().WhereIn(ids, x => x.TeachingTaskId)
            .Where(x => x.Status == ApprovalStatus.Approved)
            .Select(x => new { x.TeachingTaskId, x.StudentId }).ToListAsync(token);
        var cancelled = await db.ExamEligibilityDecisions.AsNoTracking().WhereIn(ids, x => x.TeachingTaskId)
            .Where(x => x.Cancelled).Select(x => new { x.TeachingTaskId, x.StudentId }).ToListAsync(token);
        return exemptions.Concat(deferred).Concat(cancelled).Select(x => (x.TeachingTaskId, x.StudentId)).ToHashSet();
    }
}
