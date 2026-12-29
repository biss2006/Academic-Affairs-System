using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application;

internal abstract class AssessmentAccess(AppDbContext context, AssessmentReviewAccess review)
{
    protected AppDbContext db { get; } = context;
    protected AssessmentReviewAccess ReviewAccess { get; } = review;
    protected CurrentUserScope AssessmentScope => ReviewAccess.Current;

    protected IQueryable<ComprehensiveAssessmentScheme> ScopedSchemes()
    {
        var query = db.ComprehensiveAssessmentSchemes.AsQueryable();
        var collegeId = RestrictedCollegeId();
        return collegeId.HasValue ? query.Where(x => x.CollegeId == null || x.CollegeId == collegeId) : query;
    }

    protected IQueryable<ComprehensiveAssessmentBatch> ScopedBatches() => ApplyBatchScope(db.ComprehensiveAssessmentBatches);
    protected IQueryable<ComprehensiveAssessmentScheme> EditableSchemes()
    {
        var current = AssessmentScope;
        return current.Scope == DataScope.College
            ? db.ComprehensiveAssessmentSchemes.Where(x => x.CollegeId == current.CollegeId)
            : db.ComprehensiveAssessmentSchemes;
    }

    protected IQueryable<ComprehensiveAssessmentBatch> EditableBatches()
    {
        var current = AssessmentScope;
        return current.Scope == DataScope.College
            ? db.ComprehensiveAssessmentBatches.Where(x => x.CollegeId == current.CollegeId)
            : db.ComprehensiveAssessmentBatches;
    }

    protected IQueryable<ComprehensiveAssessmentBatch> ApplyBatchScope(IQueryable<ComprehensiveAssessmentBatch> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College) return query.Where(x => x.CollegeId == null || x.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class)
            return query.Where(x => x.CollegeId == null || db.AdministrativeClasses.Any(@class =>
                @class.CounselorUserId == current.UserId &&
                @class.Major!.CollegeId == x.CollegeId));
        return query;
    }

    protected IQueryable<ComprehensiveAssessmentResult> ApplyResultScope(IQueryable<ComprehensiveAssessmentResult> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College) return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class) return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    protected IQueryable<ComprehensiveAssessmentLiveResult> ApplyLiveResultScope(
        IQueryable<ComprehensiveAssessmentLiveResult> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College)
            return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class)
            return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    protected IQueryable<Student> ApplyStudentScope(IQueryable<Student> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College)
            return query.Where(x => x.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class)
            return query.Where(x => x.AdministrativeClass!.CounselorUserId == current.UserId);
        if (current.Scope == DataScope.Self)
            return query.Where(x => x.UserId == current.UserId);
        return query;
    }

    protected Guid? RestrictedCollegeId() => AssessmentScope.Scope == DataScope.College
        ? AssessmentScope.CollegeId ?? Guid.Empty : null;

    protected async Task<Guid?> CurrentStudentIdAsync(CancellationToken token)
    {
        if (!AssessmentScope.IsInRole(SystemRoles.Student)) return null;
        return await db.Students.AsNoTracking().Where(x => x.UserId == AssessmentScope.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(token);
    }

    protected async Task<bool> StudentBelongsToBatch(Guid studentId, ComprehensiveAssessmentBatch batch, CancellationToken token) =>
        await db.Students.AsNoTracking().AnyAsync(x => x.Id == studentId &&
            (!batch.CollegeId.HasValue || x.AdministrativeClass!.Major!.CollegeId == batch.CollegeId), token);
}
