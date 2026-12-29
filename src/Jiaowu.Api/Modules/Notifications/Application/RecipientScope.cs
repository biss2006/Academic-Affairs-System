using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application;

internal sealed class RecipientScope(AppDbContext db)
{
    internal async Task<Guid?> ResolveSenderCollegeIdAsync(
        CurrentUserScope scope,
        CancellationToken cancellationToken)
    {
        if (scope.CollegeId.HasValue)
            return scope.CollegeId;
        if (!scope.IsInRole(SystemRoles.Counselor))
            return null;

        var collegeIds = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.CounselorUserId == scope.UserId)
            .Select(x => x.Major!.CollegeId)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);
        return collegeIds.Count == 1 ? collegeIds[0] : null;
    }

    internal static bool IsSchoolAdministrator(CurrentUserScope scope) =>
        scope.IsInRole(SystemRoles.SuperAdmin) ||
        scope.IsInRole(SystemRoles.AcademicAdmin);

    internal IQueryable<ApplicationUser> ScopedRecipientQuery(
        CurrentUserScope scope,
        Guid? fixedCollegeId)
    {
        var source = db.Users.AsNoTracking()
            .Where(x => x.IsEnabled && x.Id != scope.UserId);
        if (IsSchoolAdministrator(scope)) return source;
        if (scope.Scope == DataScope.Class && scope.IsInRole(SystemRoles.Counselor))
        {
            return source.Where(user =>
                db.Students.Any(student =>
                    student.UserId == user.Id &&
                    student.AdministrativeClass!.CounselorUserId == scope.UserId &&
                    (!fixedCollegeId.HasValue ||
                     student.AdministrativeClass.Major!.CollegeId == fixedCollegeId.Value)));
        }
        if (!fixedCollegeId.HasValue) return source.Where(_ => false);
        var collegeId = fixedCollegeId.Value;
        return source.Where(user =>
            user.CollegeId == collegeId ||
            db.Students.Any(student =>
                student.UserId == user.Id &&
                student.AdministrativeClass!.Major!.CollegeId == collegeId) ||
            db.Teachers.Any(teacher =>
                teacher.UserId == user.Id &&
                teacher.CollegeId == collegeId));
    }

    internal IQueryable<ApplicationUser> ApplyRecipientFilter(
        IQueryable<ApplicationUser> source,
        MessageRecipientFilter? filter)
    {
        if (filter is null) return source;
        if (filter.CollegeId.HasValue)
        {
            var collegeId = filter.CollegeId.Value;
            source = source.Where(user =>
                user.CollegeId == collegeId ||
                db.Students.Any(student =>
                    student.UserId == user.Id &&
                    student.AdministrativeClass!.Major!.CollegeId == collegeId) ||
                db.Teachers.Any(teacher =>
                    teacher.UserId == user.Id &&
                    teacher.CollegeId == collegeId));
        }
        if (!string.IsNullOrWhiteSpace(filter.Role))
        {
            var role = filter.Role;
            source = source.Where(user =>
                db.UserRoles.Any(userRole =>
                    userRole.UserId == user.Id &&
                    db.Roles.Any(roleEntity =>
                        roleEntity.Id == userRole.RoleId &&
                        roleEntity.Name == role)));
        }
        if (filter.AdministrativeClassId.HasValue)
        {
            var classId = filter.AdministrativeClassId.Value;
            source = source.Where(user =>
                db.Students.Any(student =>
                    student.UserId == user.Id &&
                    student.AdministrativeClassId == classId));
        }
        if (filter.TeachingTaskId.HasValue)
        {
            var taskId = filter.TeachingTaskId.Value;
            source = source.Where(user =>
                db.Students.Any(student =>
                    student.UserId == user.Id &&
                    (db.TeachingTaskClasses.Any(item =>
                         item.TeachingTaskId == taskId &&
                         item.AdministrativeClassId ==
                         student.AdministrativeClassId) ||
                     db.CourseEnrollments.Any(enrollment =>
                         enrollment.StudentId == student.Id &&
                         enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                         enrollment.CourseSelectionOffering!.TeachingTaskId ==
                         taskId))));
        }
        if (!string.IsNullOrWhiteSpace(filter.Keyword))
        {
            var keyword = filter.Keyword;
            source = source.Where(user =>
                user.DisplayName.Contains(keyword) ||
                (user.UserName != null && user.UserName.Contains(keyword)) ||
                (user.StaffNumber != null && user.StaffNumber.Contains(keyword)) ||
                db.Students.Any(student =>
                    student.UserId == user.Id &&
                    (student.Name.Contains(keyword) ||
                     student.StudentNumber.Contains(keyword))) ||
                db.Teachers.Any(teacher =>
                    teacher.UserId == user.Id &&
                    (teacher.Name.Contains(keyword) ||
                     teacher.TeacherNumber.Contains(keyword))));
        }

        return source;
    }

    internal static readonly RoleOption[] RoleOptions =
    [
        new(SystemRoles.Student, "学生"),
        new(SystemRoles.Teacher, "任课教师"),
        new(SystemRoles.Counselor, "辅导员"),
        new(SystemRoles.CollegeAdmin, "学院管理员"),
        new(SystemRoles.AcademicAdmin, "校级教务管理员"),
        new(SystemRoles.Leader, "校领导"),
        new(SystemRoles.SuperAdmin, "超级管理员")
    ];
}
