using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

internal sealed class CurriculumPlanQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly CurriculumPlanAccess access = new(db, currentUserDataScope);

    internal async Task<CursorPagedResult<object>> GetPlans(
        PlanCursor? after,
        int pageSize,
        string? keyword,
        Guid? collegeId,
        Guid? majorId,
        int? effectiveGrade,
        CurriculumPlanStatus? status,
        CancellationToken cancellationToken)
    {
        var source = access.ScopedPlans().AsNoTracking();
        if (collegeId.HasValue)
            source = source.Where(x => x.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.MajorId == majorId);
        if (effectiveGrade.HasValue)
            source = source.Where(x => x.EffectiveGrade == effectiveGrade);
        if (status.HasValue) source = source.Where(x => x.Status == status);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                x.Name.Contains(keyword) ||
                x.Version.Contains(keyword) ||
                x.Major!.Name.Contains(keyword));
        }

        var total = await source.CountAsync(cancellationToken);
        if (after is not null)
        {
            source = source.Where(x => x.EffectiveGrade < after.EffectiveGrade ||
                x.EffectiveGrade == after.EffectiveGrade &&
                (x.CreatedAt < after.CreatedAt ||
                 x.CreatedAt == after.CreatedAt && x.Id.CompareTo(after.Id) < 0));
        }
        var keys = await source
            .OrderByDescending(x => x.EffectiveGrade)
            .ThenByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new { x.Id, x.EffectiveGrade, x.CreatedAt })
            .ToListAsync(cancellationToken);
        var hasMore = keys.Count > pageSize;
        var ids = keys.Take(pageSize).Select(x => x.Id).ToArray();
        var items = await source.WhereIn(ids, x => x.Id)
            .OrderByDescending(x => x.EffectiveGrade).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Version,
                x.MajorId,
                MajorName = x.Major!.Name,
                CollegeId = x.Major.CollegeId,
                CollegeName = x.Major.College!.Name,
                x.EffectiveGrade,
                x.TotalCredits,
                x.Status,
                x.PublishedAt,
                ModuleCount = x.Modules.Count,
                CourseCount = x.Modules.SelectMany(module => module.Courses).Count(),
                x.UpdatedAt
            })
            .ToListAsync(cancellationToken);
        var last = keys.Take(pageSize).LastOrDefault();
        return new CursorPagedResult<object>(items.Cast<object>().ToArray(),
            hasMore && last is not null ? CursorToken.Encode(new PlanCursor(last.EffectiveGrade, last.CreatedAt, last.Id)) : null,
            hasMore, pageSize, total);
    }

    internal sealed record PlanCursor(int EffectiveGrade, DateTime CreatedAt, Guid Id);

    internal async Task<object> GetFilterOptions(CancellationToken cancellationToken)
    {
        var collegeId = access.ScopedCollegeId();
        var majors = db.Majors.AsNoTracking().Where(x => x.IsEnabled);
        if (collegeId.HasValue)
            majors = majors.Where(x => x.CollegeId == collegeId.Value);

        var majorOptions = await majors
            .OrderBy(x => x.College!.SortOrder)
            .ThenBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.CollegeId,
                CollegeName = x.College!.Name,
                x.SchoolingYears
            })
            .ToListAsync(cancellationToken);

        var accessibleMajors = db.Majors.AsNoTracking().Where(x => x.IsEnabled);
        if (collegeId.HasValue)
            accessibleMajors = accessibleMajors.Where(
                x => x.CollegeId == collegeId.Value);
        var colleges = await db.Colleges.AsNoTracking()
            .Where(x =>
                x.IsEnabled &&
                accessibleMajors.Any(major => major.CollegeId == x.Id))
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .Select(x => new { x.Id, x.Code, x.Name })
            .ToListAsync(cancellationToken);
        var grades = await access.ScopedPlans()
            .AsNoTracking()
            .Select(x => x.EffectiveGrade)
            .Distinct()
            .OrderByDescending(x => x)
            .ToListAsync(cancellationToken);

        return new { Colleges = colleges, Majors = majorOptions, Grades = grades };
    }

    internal async Task<object> GetCourseOptions(CancellationToken cancellationToken)
    {
        // A plan may deliberately reference enabled courses offered by another college.
        // This endpoint is limited to curriculum-plan managers; it must not share the
        // course-catalogue list scope used for ordinary catalogue browsing.
        var courses = await db.Courses.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.CollegeId,
                CollegeName = x.College!.Name,
                x.CourseCategoryId,
                CategoryName = x.CourseCategory != null ? x.CourseCategory.Name : null,
                x.Credits,
                x.TotalHours,
                x.LectureHours,
                x.PracticeHours,
                x.Nature,
                x.AssessmentMethod
            })
            .ToListAsync(cancellationToken);
        return courses;
    }

    internal async Task<object?> GetPlan(Guid id, CancellationToken cancellationToken)
    {
        var plan = await access.ScopedPlans()
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Version,
                x.MajorId,
                MajorName = x.Major!.Name,
                SchoolingYears = x.Major.SchoolingYears,
                CollegeId = x.Major.CollegeId,
                CollegeName = x.Major.College!.Name,
                x.EffectiveGrade,
                x.TotalCredits,
                x.Status,
                x.Description,
                x.PublishedAt,
                x.CreatedAt,
                x.UpdatedAt,
                Modules = x.Modules
                    .OrderBy(module => module.SortOrder)
                    .ThenBy(module => module.Code)
                    .Select(module => new
                    {
                        module.Id,
                        module.Code,
                        module.Name,
                        module.RequiredCredits,
                        module.SortOrder,
                        AssignedCredits = module.Courses.Sum(course => course.Course!.Credits),
                        Courses = module.Courses
                            .OrderBy(course => course.RecommendedSemester)
                            .ThenBy(course => course.Course!.Code)
                            .Select(course => new
                            {
                                course.Id,
                                course.CourseId,
                                CourseCode = course.Course!.Code,
                                CourseName = course.Course.Name,
                                course.Course.Credits,
                                course.Course.TotalHours,
                                course.Course.Nature,
                                CategoryName = course.Course.CourseCategory != null
                                    ? course.Course.CourseCategory.Name
                                    : null,
                                course.RecommendedSemester,
                                course.Type,
                                course.Notes
                            })
                    })
            })
            .FirstOrDefaultAsync(cancellationToken);

        return plan;
    }
}
