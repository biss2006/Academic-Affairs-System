using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application;

internal sealed class CourseApprovalAccess(AppDbContext db, CurrentUserScope current)
{
    private readonly bool super = current.IsInRole(SystemRoles.SuperAdmin);
    private readonly bool academic = current.IsInRole(SystemRoles.AcademicAdmin);
    private readonly bool college = current.IsInRole(SystemRoles.CollegeAdmin);

    public IQueryable<CourseExemption> Exemptions => current.Scope == DataScope.All
        ? db.CourseExemptions.AsNoTracking()
        : db.CourseExemptions.AsNoTracking().Where(x => x.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<DeferredExam> Deferred => current.Scope == DataScope.All
        ? db.DeferredExams.AsNoTracking()
        : db.DeferredExams.AsNoTracking().Where(x => x.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId);

    // Substitutions belong to the student's college, not either course's offering department.
    public IQueryable<CourseSubstitution> Substitutions => current.Scope == DataScope.All
        ? db.CourseSubstitutions.AsNoTracking()
        : db.CourseSubstitutions.AsNoTracking().Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<T> Pending<T>(IQueryable<T> source) where T : class, ICourseApproval =>
        source.Where(x => x.Status == ApprovalStatus.Submitted &&
            (super || ((college || academic) &&
                (x.ReviewerRoleSnapshot == null || x.ReviewerRoleSnapshot == "AnyManager" ||
                 (college && x.ReviewerRoleSnapshot == SystemRoles.CollegeAdmin) ||
                 (academic && x.ReviewerRoleSnapshot == SystemRoles.AcademicAdmin)))));

    public bool CanReview(string? role) => super || role switch
    {
        null or "AnyManager" => college || academic,
        SystemRoles.CollegeAdmin => college,
        SystemRoles.AcademicAdmin => academic,
        _ => false
    };
}
