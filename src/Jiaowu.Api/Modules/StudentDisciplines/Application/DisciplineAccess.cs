using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.StudentDisciplines.Application;

internal sealed class DisciplineAccess(AppDbContext db, CurrentUserScope scope)
{
    public IQueryable<Student> Students()
    {
        if (scope.IsInRole(SystemRoles.StudentAffairsAdmin)) return db.Students;
        if (scope.IsInRole(SystemRoles.SuperAdmin) || scope.IsInRole(SystemRoles.AcademicAdmin))
            return scope.Scope == DataScope.All ? db.Students : db.Students.Where(_ => false);
        return scope.Scope switch
        {
            DataScope.College when scope.IsInRole(SystemRoles.CollegeAdmin) => db.Students.Where(x => x.AdministrativeClass!.Major!.CollegeId == scope.RestrictedCollegeId),
            DataScope.Class when scope.IsInRole(SystemRoles.Counselor) => db.Students.Where(x => x.AdministrativeClass!.CounselorUserId == scope.UserId),
            _ => db.Students.Where(_ => false)
        };
    }

    public IQueryable<StudentDiscipline> Records()
    {
        var students = Students();
        return db.StudentDisciplines.Where(x => students.Any(s => s.Id == x.StudentId));
    }

    public bool CanEdit(StudentDiscipline item) =>
        item.CreatedByUserId == scope.UserId &&
        item.State is StudentDisciplineState.Draft or StudentDisciplineState.Rejected or StudentDisciplineState.Withdrawn;
}
