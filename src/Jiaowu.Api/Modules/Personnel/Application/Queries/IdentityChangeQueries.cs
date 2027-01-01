using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Personnel.Domain;

namespace Jiaowu.Api.Modules.Personnel.Application.Queries;

internal sealed class IdentityChangeQueries(AppDbContext db, ICurrentUserDataScope scope)
{
    internal async Task<PeopleResult> Mine(CancellationToken ct)
    {
        var items = await db.StudentIdentityChanges.AsNoTracking()
            .Where(x => x.Student!.UserId == scope.Current.UserId)
            .OrderByDescending(x => x.CreatedAt).Take(50).ToListAsync(ct);
        return PeopleResult.Found(items.Select(Format));
    }

    internal async Task<PeopleResult> Pending(CancellationToken ct)
    {
        var current = scope.Current;
        var query = db.StudentIdentityChanges.AsNoTracking().Include(x => x.Student)!
            .ThenInclude(x => x!.AdministrativeClass)!.ThenInclude(x => x!.Major)
            .Where(x => x.Status == ApprovalStatus.Submitted);
        if (current.Scope != DataScope.All)
        {
            if (current.Scope != DataScope.College || current.RestrictedCollegeId is null) return PeopleResult.Forbidden();
            query = query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
        }
        var items = await query.OrderBy(x => x.CreatedAt).Take(200).ToListAsync(ct);
        return PeopleResult.Found(items.Select(x => new { x.Id, x.CreatedAt, studentName = x.Student!.Name,
            studentNumber = x.Student.StudentNumber, className = x.Student.AdministrativeClass!.Name,
            changes = IdentityChangeSet.Parse(x.ChangesJson) }));
    }

    private static object Format(StudentIdentityChange item) => new { item.Id, item.CreatedAt, item.Status,
        item.ReviewComment, item.ReviewedAt, changes = IdentityChangeSet.Parse(item.ChangesJson) };
}
