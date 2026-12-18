using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Approvals.Application;

internal sealed class AssessmentReviewAccess(AppDbContext db, CurrentUserScope current)
{
    public CurrentUserScope Current { get; } = current.IsInRole(SystemRoles.StudentAffairsAdmin)
        ? current with { Scope = DataScope.All }
        : current;

    private bool SchoolReviewer => Current.IsInRole(SystemRoles.SuperAdmin) ||
        Current.IsInRole(SystemRoles.AcademicAdmin) || Current.IsInRole(SystemRoles.StudentAffairsAdmin);

    public bool CanReviewFinal => SchoolReviewer ||
        (Current.IsInRole(SystemRoles.CollegeAdmin) && Current.CollegeId.HasValue);

    public IQueryable<ComprehensiveAssessmentDeclaration> PendingDeclarations()
    {
        var counselor = Current.IsInRole(SystemRoles.Counselor);
        var schoolReviewer = SchoolReviewer;
        var collegeReviewer = Current.IsInRole(SystemRoles.CollegeAdmin) && Current.CollegeId.HasValue;
        var userId = Current.UserId;
        var collegeId = Current.CollegeId;
        return db.ComprehensiveAssessmentDeclarations.Where(x =>
            (counselor && x.Status == ComprehensiveAssessmentDeclarationStatus.Submitted &&
             x.Student!.AdministrativeClass!.CounselorUserId == userId) ||
            (x.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved &&
             (schoolReviewer || (collegeReviewer && x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId))));
    }

    public IQueryable<ComprehensiveAssessmentAppeal> ReviewableAppeals()
    {
        var query = db.ComprehensiveAssessmentAppeals.AsQueryable();
        if (!CanReviewFinal) return query.Where(_ => false);
        var collegeId = Current.CollegeId;
        return Current.Scope switch
        {
            DataScope.All => query,
            DataScope.College when collegeId.HasValue =>
                query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId),
            _ => query.Where(_ => false)
        };
    }

    public IQueryable<ComprehensiveAssessmentAppeal> VisibleAppeals()
    {
        var userId = Current.UserId;
        return Current.Scope switch
        {
            DataScope.Self when Current.IsInRole(SystemRoles.Student) =>
                db.ComprehensiveAssessmentAppeals.Where(x => x.Student!.UserId == userId),
            DataScope.Class when Current.IsInRole(SystemRoles.Counselor) =>
                db.ComprehensiveAssessmentAppeals.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == userId),
            _ => ReviewableAppeals()
        };
    }
}
