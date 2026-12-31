using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application;

internal sealed class CurriculumPlanAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal IQueryable<CurriculumPlan> ScopedPlans()
    {
        var source = db.CurriculumPlans.AsQueryable();
        var collegeId = ScopedCollegeId();
        return collegeId.HasValue
            ? source.Where(x => x.Major!.CollegeId == collegeId.Value)
            : source;
    }

    internal async Task<Major?> FindAccessibleMajorAsync(Guid majorId, CancellationToken cancellationToken)
    {
        var source = db.Majors.AsQueryable();
        var collegeId = ScopedCollegeId();
        if (collegeId.HasValue) source = source.Where(x => x.CollegeId == collegeId.Value);
        return await source.FirstOrDefaultAsync(x => x.Id == majorId, cancellationToken);
    }

    internal async Task<CurriculumPlan?> EditablePlanAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        await ScopedPlans().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    internal async Task<CurriculumPlan?> ModifiablePlanAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        await ScopedPlans()
            .Include(x => x.Major)
            .FirstOrDefaultAsync(
                x => x.Id == id &&
                     (x.Status == CurriculumPlanStatus.Draft ||
                      x.Status == CurriculumPlanStatus.Published),
                cancellationToken);

    internal Guid? ScopedCollegeId()
        => currentUserDataScope.Current.RestrictedCollegeId;
}
