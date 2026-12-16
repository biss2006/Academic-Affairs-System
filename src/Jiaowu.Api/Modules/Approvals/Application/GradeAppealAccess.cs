using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application;

internal sealed class GradeAppealAccess(AppDbContext db, CurrentUserScope current)
{
    public IQueryable<GradeAppeal> ScopedReviewQuery()
    {
        var query = db.GradeAppeals.AsQueryable();
        if (current.Roles.Contains(SystemRoles.Teacher) &&
            !current.Roles.Any(x => x is SystemRoles.SuperAdmin or SystemRoles.AcademicAdmin or SystemRoles.CollegeAdmin))
            return query.Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Teachers
                .Any(t => t.Teacher!.UserId == current.UserId));
        if (current.Scope == DataScope.College && current.RestrictedCollegeId.HasValue)
            return query.Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId ==
                current.RestrictedCollegeId.Value);
        return current.Scope == DataScope.All ? query : query.Where(_ => false);
    }

    public async Task<Guid?> CurrentStudentIdAsync(CancellationToken cancellationToken) =>
        await db.Students.AsNoTracking()
            .Where(x => x.UserId == current.UserId)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
