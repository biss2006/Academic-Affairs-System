using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Attendance.Application;

internal sealed class AttendanceTaskAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal async Task<bool> CanManageTaskAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        if (scope.IsInRole(SystemRoles.SuperAdmin) ||
            scope.IsInRole(SystemRoles.AcademicAdmin))
            return true;

        return await db.TeachingTaskTeachers.AsNoTracking()
            .AnyAsync(
                x => x.TeachingTaskId == teachingTaskId &&
                     x.Teacher!.UserId == scope.UserId,
            cancellationToken);
    }

    internal bool CanManageSheet(AttendanceSheet sheet) =>
        AttendanceSheetAccess.CanManage(currentUserDataScope.Current, sheet.TeachingTask!.Status,
            sheet.TeachingTask.Teachers.Any(x => x.Teacher?.UserId == currentUserDataScope.Current.UserId));

    internal async Task<Guid?> GetCurrentStudentIdAsync(
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        return await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
