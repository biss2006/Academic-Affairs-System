using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Warnings.Application;

internal sealed class WarningAccess(AppDbContext db, ICurrentUserDataScope scope)
{
    internal Guid UserId => scope.Current.UserId;

    internal IQueryable<WarningRecord> ScopedWarningRecords()
    {
        var query = db.WarningRecords.AsNoTracking().AsQueryable();
        if (scope.Current.Scope == DataScope.College)
            return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == scope.Current.RestrictedCollegeId);
        if (scope.Current.Scope == DataScope.Class)
            return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == scope.Current.UserId);
        return scope.Current.Scope == DataScope.All ? query : query.Where(_ => false);
    }

    internal bool IsRiskManager =>
        scope.Current.IsInRole(SystemRoles.SuperAdmin) || scope.Current.IsInRole(SystemRoles.AcademicAdmin);
    internal bool CanAccessRiskCase(AcademicRiskCase item) =>
        IsRiskManager || item.AssignedCounselorUserId == scope.Current.UserId;

    internal async Task<Guid?> GetStudentIdAsync(CancellationToken ct) => await db.Students.Where(s => s.UserId == scope.Current.UserId).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
}
