using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal sealed class ConfigurationQueries(
    AppDbContext db, ICurrentUserDataScope currentUserDataScope, EnrollmentAccess enrollmentAccess)
{
    public async Task<object> GetRounds(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var source = db.CourseSelectionRounds.AsNoTracking().AsQueryable();
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        if (currentUserDataScope.Current.IsInRole(SystemRoles.Student))
        {
            var userId = currentUserDataScope.Current.UserId;
            var studentGrade = await db.Students.AsNoTracking()
                .Where(x => x.UserId == userId)
                .Select(x => (int?)x.AdministrativeClass!.Grade)
                .FirstOrDefaultAsync(cancellationToken);
            source = source.Where(x => x.Status != CourseSelectionRoundStatus.Draft);
            if (studentGrade.HasValue)
            {
                source = source.Where(x =>
                    !x.EligibleGrades.Any() ||
                    x.EligibleGrades.Any(item => item.Grade == studentGrade.Value));
            }
            else
            {
                source = source.Where(_ => false);
            }
        }

        var now = DateTime.UtcNow;
        return await source
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenByDescending(x => x.StartsAt)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                TermIsCurrent = x.AcademicTerm.IsCurrent,
                TermIsArchived = x.AcademicTerm.IsArchived,
                x.StartsAt,
                x.EndsAt,
                x.WithdrawalEndsAt,
                x.MaxCredits,
                x.MaxCourseCount,
                x.Scope,
                EligibleGrades = x.EligibleGrades
                    .OrderBy(item => item.Grade)
                    .Select(item => item.Grade),
                x.Status,
                IsAvailableNow =
                    x.Status == CourseSelectionRoundStatus.Open &&
                    now >= x.StartsAt &&
                    now <= x.EndsAt,
                OfferingCount = x.Offerings.Count,
                x.Notes,
                x.UpdatedAt
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<object> GetConfigurationOptions(
        CancellationToken cancellationToken)
    {
        var grades = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.IsEnabled)
            .Select(x => x.Grade)
            .Distinct()
            .OrderByDescending(x => x)
            .ToListAsync(cancellationToken);
        return new { Grades = grades };
    }

    public async Task<object> GetOfferings(
        Guid roundId,
        CancellationToken cancellationToken)
    {
        var source = enrollmentAccess.ScopedOfferings()
            .AsNoTracking()
            .AsSplitQuery()
            .Where(x => x.CourseSelectionRoundId == roundId);
        return await source
            .OrderBy(x => x.TeachingTask!.Course!.Code)
            .ThenBy(x => x.TeachingTask!.TaskNumber)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.CourseSelectionRoundId,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                CourseNature = x.TeachingTask.Course.Nature,
                CollegeName = x.TeachingTask.Course.College!.Name,
                x.TeachingTask.Course.Credits,
                TeacherNames = x.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                ClassNames = x.TeachingTask.Classes
                    .Select(item => item.AdministrativeClass!.Name),
                x.Capacity,
                EnrolledCount = x.Enrollments.Count(item =>
                    item.Status == CourseEnrollmentStatus.Enrolled),
                WaitlistedCount = x.Enrollments.Count(item =>
                    item.Status == CourseEnrollmentStatus.Waitlisted),
                x.IsOpenToAll,
                x.Notes,
                x.UpdatedAt
            })
            .ToListAsync(cancellationToken);
    }
}
