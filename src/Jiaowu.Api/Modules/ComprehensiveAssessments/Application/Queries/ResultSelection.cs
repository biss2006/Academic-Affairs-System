using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Queries;

internal abstract class ResultSelection(AppDbContext context, AssessmentReviewAccess review)
    : AssessmentAccess(context, review)
{
    protected IQueryable<ComprehensiveAssessmentResult> FinalResults(
        Guid id, string? keyword, int? grade, Guid? collegeId, Guid? majorId, Guid? classId)
    {
        var query = ApplyResultScope(db.ComprehensiveAssessmentResults.AsNoTracking()).Where(x => x.ComprehensiveAssessmentBatchId == id);
        if (grade.HasValue) query = query.Where(x => x.Student!.EnrollmentYear == grade);
        if (collegeId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (classId.HasValue) query = query.Where(x => x.Student!.AdministrativeClassId == classId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) || x.Student.Name.Contains(value) || x.Student.AdministrativeClass!.Name.Contains(value));
        }
        return query;
    }

    protected IQueryable<ComprehensiveAssessmentLiveResult> LiveResults(
        Guid id, string? keyword, int? grade, Guid? collegeId, Guid? majorId, Guid? classId)
    {
        var query = ApplyLiveResultScope(db.ComprehensiveAssessmentLiveResults.AsNoTracking())
            .Where(x => x.ComprehensiveAssessmentBatchId == id);
        if (grade.HasValue) query = query.Where(x => x.Student!.EnrollmentYear == grade);
        if (collegeId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (classId.HasValue) query = query.Where(x => x.Student!.AdministrativeClassId == classId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) ||
                                     x.Student.Name.Contains(value) ||
                                     x.Student.AdministrativeClass!.Name.Contains(value));
        }
        return query;
    }
}
