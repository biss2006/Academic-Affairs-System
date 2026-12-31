using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

internal sealed class StudentCurriculumScope(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal Task<Student?> FindStudentAsync(CancellationToken cancellationToken) =>
        db.Students.AsNoTracking()
            .Include(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Major)
            .ThenInclude(x => x!.College)
            .FirstOrDefaultAsync(x => x.UserId == currentUserDataScope.Current.UserId, cancellationToken);

    internal IQueryable<CurriculumPlan> PublishedPlans(AdministrativeClass cohort) =>
        db.CurriculumPlans.AsNoTracking()
            .AsSplitQuery()
            .Where(x =>
                x.MajorId == cohort.MajorId &&
                x.EffectiveGrade == cohort.Grade &&
                x.Status == CurriculumPlanStatus.Published)
            .OrderByDescending(x => x.PublishedAt)
            .ThenByDescending(x => x.Id);

    internal IQueryable<GradeRecord> PublishedGrades(Guid studentId) =>
        db.GradeRecords.AsNoTracking()
            .Where(x => x.StudentId == studentId &&
                (x.PublishedAt != null || x.GradeSheet!.Status == GradeSheetStatus.Published));
}
