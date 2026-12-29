using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Dormitories.Application;

internal sealed class DormitoryAccess(AppDbContext db, ICurrentUserDataScope scope)
{
    internal CurrentUserScope DormitoryScope
    {
        get
        {
            var current = scope.Current;
            return current.IsInRole(SystemRoles.DormitoryAdmin) ? current with { Scope = DataScope.All } : current;
        }
    }

    internal IQueryable<DormitoryRoom> ApplyRoomScope(IQueryable<DormitoryRoom> source)
    {
        var current = DormitoryScope;
        if (current.Scope == DataScope.All) return source;
        if (current.Scope == DataScope.College)
            return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId));
        if (current.Scope == DataScope.Class)
            return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.AdministrativeClass!.CounselorUserId == current.UserId));
        return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.UserId == current.UserId));
    }

    internal IQueryable<DormitoryApplication> ApplyApplicationScope(IQueryable<DormitoryApplication> source)
    {
        var current = DormitoryScope;
        if (current.Scope == DataScope.All) return source;
        if (current.Scope == DataScope.College) return source.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
        if (current.Scope == DataScope.Class) return source.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return source.Where(x => x.Student!.UserId == current.UserId);
    }

    internal async Task<Guid?> CurrentStudentId(CancellationToken ct) => await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);

    internal async Task<List<Gender>> CurrentRoomGenders(Guid roomId, CancellationToken ct, Guid? excludingStudentId = null) =>
        await db.DormitoryOccupancies.AsNoTracking()
            .Where(x => x.DormitoryBed!.DormitoryRoomId == roomId &&
                (!excludingStudentId.HasValue || x.StudentId != excludingStudentId.Value))
            .Select(x => x.Student!.Gender).Where(x => x != Gender.Unknown).Distinct().ToListAsync(ct);
}
