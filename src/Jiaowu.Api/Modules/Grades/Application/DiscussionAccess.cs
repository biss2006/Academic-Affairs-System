using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application;

internal sealed class DiscussionAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public bool CanModerate() => currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin);

    public async Task<Guid?> GetAccessibleCourseIdAsync(Guid sheetId, CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var sheet = await db.GradeSheets.AsNoTracking().Where(x => x.Id == sheetId)
            .Select(x => new { x.Status, x.TeachingTask!.CourseId, CourseCollegeId = x.TeachingTask.Course!.CollegeId })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheet is null) return null;
        if (scope.IsInRole(SystemRoles.Student))
        {
            if (sheet.Status != GradeSheetStatus.Published) return null;
            return await db.GradeRecords.AsNoTracking().AnyAsync(x => x.GradeSheetId == sheetId && x.Student!.UserId == scope.UserId, cancellationToken)
                ? sheet.CourseId : null;
        }
        if (scope.Scope == DataScope.All) return sheet.CourseId;
        if (scope.Scope == DataScope.College && scope.CanAccessCollege(sheet.CourseCollegeId)) return sheet.CourseId;
        if (scope.IsInRole(SystemRoles.Teacher))
            return await db.TeachingTasks.AsNoTracking().AnyAsync(x =>
                x.CourseId == sheet.CourseId && x.Teachers.Any(t => t.Teacher!.UserId == scope.UserId),
                cancellationToken) ? sheet.CourseId : null;
        if (scope.IsInRole(SystemRoles.Counselor))
            return await db.GradeRecords.AsNoTracking().AnyAsync(x => x.GradeSheetId == sheetId && x.Student!.AdministrativeClass!.CounselorUserId == scope.UserId, cancellationToken) ? sheet.CourseId : null;
        return null;
    }
}
