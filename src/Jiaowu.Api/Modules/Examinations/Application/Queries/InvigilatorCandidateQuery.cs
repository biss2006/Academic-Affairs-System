using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal static class InvigilatorCandidateQuery
{
    public static IQueryable<Teacher> Create(
        AppDbContext db,
        IEnumerable<Guid> excludedTeacherIds) =>
        db.Teachers.AsNoTracking()
            .Where(x => x.Status == TeacherStatus.Active)
            .WhereNotIn(excludedTeacherIds, x => x.Id);
}
