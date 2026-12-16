using System.Linq.Expressions;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal sealed class ApprovalQueryScope(AppDbContext db, CurrentUserScope current)
{
    public CurrentUserScope Current => current;
    public CourseApprovalAccess Courses { get; } = new(db, current);

    private IQueryable<T> Filter<T>(Expression<Func<T, bool>> collegeFilter) where T : class
    {
        var source = db.Set<T>().AsNoTracking();
        return current.Scope == DataScope.All ? source : source.Where(collegeFilter);
    }

    public IQueryable<GradeRecord> AssignedGradeRecords =>
        db.GradeRecords.Where(x => x.GradeSheet!.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId));

    public IQueryable<GradeRecord> GradeChangeRecords =>
        current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin)
            ? Filter<GradeRecord>(x => x.GradeSheet!.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId)
            : AssignedGradeRecords;

    public IQueryable<GradeModification> GradeModifications =>
        Filter<GradeModification>(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<GradeModification> PendingGradeModifications
    {
        get
        {
            var final = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin);
            var college = final || current.IsInRole(SystemRoles.CollegeAdmin);
            return GradeModifications.Where(x =>
                (college && x.Status == GradeModificationStatus.TeacherSubmitted) ||
                (final && x.Status == GradeModificationStatus.CollegeApproved));
        }
    }

    public IQueryable<StudentStatusChange> StudentStatusChanges =>
        Filter<StudentStatusChange>(x => x.OriginalClass != null ? x.OriginalClass.Major!.CollegeId == current.RestrictedCollegeId : x.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<CourseAdjustment> CourseAdjustments =>
        Filter<CourseAdjustment>(x => x.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<GradeSheet> GradeSheets =>
        Filter<GradeSheet>(x => x.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<GradeSubmissionBatch> GradeSubmissionBatches =>
        Filter<GradeSubmissionBatch>(x => x.GradeSheet!.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<ExperimentGradeSheet> ExperimentGradeSheets =>
        Filter<ExperimentGradeSheet>(x => x.ExperimentProject!.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<CampusRegistrationApplication> CampusRegistrationApplications =>
        Filter<CampusRegistrationApplication>(x => x.Project!.CollegeId == null || x.Project.CollegeId == current.RestrictedCollegeId);

    public IQueryable<DormitoryApplication> DormitoryApplications =>
        Filter<DormitoryApplication>(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<ComprehensiveAssessmentDeclaration> ComprehensiveAssessmentDeclarations =>
        Filter<ComprehensiveAssessmentDeclaration>(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<ComprehensiveAssessmentAppeal> ComprehensiveAssessmentAppeals =>
        Filter<ComprehensiveAssessmentAppeal>(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);

    public IQueryable<TeachingImprovementPlan> TeachingImprovementPlans =>
        Filter<TeachingImprovementPlan>(x => x.TeachingTask.Course!.CollegeId == current.RestrictedCollegeId);
}
