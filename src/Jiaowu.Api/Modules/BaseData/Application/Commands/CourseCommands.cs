using Jiaowu.Api.Modules.BaseData.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed class CourseCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope, IAppCache cache)
{
    internal async Task<CatalogResult> Create(
        CourseRequest request,
        CancellationToken cancellationToken)
    {
        var entity = new Course
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            EnglishName = Normalize(request.EnglishName),
            CollegeId = request.CollegeId,
            CourseCategoryId = request.CourseCategoryId,
            Credits = request.Credits,
            TotalHours = request.TotalHours,
            LectureHours = request.LectureHours,
            PracticeHours = request.PracticeHours,
            Nature = request.Nature,
            AssessmentMethod = request.AssessmentMethod,
            GradeEvaluationMethod = request.GradeEvaluationMethod,
            Description = Normalize(request.Description),
            IsEnabled = request.IsEnabled,
            SortOrder = request.SortOrder
        };
        var validation = await ValidateAsync(entity.Id, request, cancellationToken);
        if (validation is not null) return validation;

        entity.Prerequisites = NormalizePrerequisiteIds(request)
            .Select(prerequisiteId => new CoursePrerequisite
            {
                CourseId = entity.Id,
                PrerequisiteCourseId = prerequisiteId
            })
            .ToList();
        db.Courses.Add(entity);
        return await SaveAsync(entity.Id, true, cancellationToken);
    }

    internal async Task<CatalogResult> Update(
        Guid id,
        CourseRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.Courses
            .Include(x => x.Prerequisites)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        if (!CanManage(entity.CollegeId, entity.Nature)) return new CatalogResult(CatalogStatus.Forbidden);
        var validation = await ValidateAsync(id, request, cancellationToken);
        if (validation is not null) return validation;

        if (entity.IsArchived) return CatalogResult.Conflict(SharedResourceText.Get("Courses.Messages.RestoreBeforeEditing"));
        entity.Code = request.Code.Trim();
        entity.Name = request.Name.Trim();
        entity.EnglishName = Normalize(request.EnglishName);
        entity.CollegeId = request.CollegeId;
        entity.CourseCategoryId = request.CourseCategoryId;
        entity.Credits = request.Credits;
        entity.TotalHours = request.TotalHours;
        entity.LectureHours = request.LectureHours;
        entity.PracticeHours = request.PracticeHours;
        entity.Nature = request.Nature;
        entity.AssessmentMethod = request.AssessmentMethod;
        entity.GradeEvaluationMethod = request.GradeEvaluationMethod;
        entity.Description = Normalize(request.Description);
        entity.IsEnabled = request.IsEnabled;
        entity.SortOrder = request.SortOrder;
        var prerequisiteIds = NormalizePrerequisiteIds(request).ToHashSet();
        db.CoursePrerequisites.RemoveRange(
            entity.Prerequisites.Where(x =>
                !prerequisiteIds.Contains(x.PrerequisiteCourseId)));
        foreach (var prerequisiteId in prerequisiteIds.Except(
                     entity.Prerequisites.Select(x => x.PrerequisiteCourseId)))
        {
            entity.Prerequisites.Add(new CoursePrerequisite
            {
                CourseId = entity.Id,
                PrerequisiteCourseId = prerequisiteId
            });
        }
        return await SaveAsync(entity.Id, false, cancellationToken);
    }

    internal async Task<CatalogResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var entity = await db.Courses.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        if (!CanManage(entity.CollegeId, entity.Nature)) return new CatalogResult(CatalogStatus.Forbidden);
        if (entity.IsArchived) return CatalogResult.Conflict(SharedResourceText.Get("Courses.Messages.ArchivedCannotDelete"));
        db.Courses.Remove(entity);
        return await SaveAsync(id, false, cancellationToken);
    }

    private async Task<CatalogResult?> ValidateAsync(
        Guid courseId,
        CourseRequest request,
        CancellationToken cancellationToken)
    {
        if (!CanManage(request.CollegeId, request.Nature)) return new CatalogResult(CatalogStatus.Forbidden);
        if (!await db.Colleges.AnyAsync(x => x.Id == request.CollegeId, cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.College.NotFound"));
        if (!await db.CourseCategories.AnyAsync(
                x => x.Id == request.CourseCategoryId && x.IsEnabled,
                cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("Courses.Messages.CategoryUnavailable"));
        if (request.LectureHours + request.PracticeHours > request.TotalHours)
            return CatalogResult.Invalid(SharedResourceText.Get("Courses.Messages.HoursExceedTotal"));

        var prerequisiteIds = NormalizePrerequisiteIds(request).ToArray();
        if (prerequisiteIds.Contains(courseId))
            return CatalogResult.Invalid(SharedResourceText.Get("Courses.Messages.SelfPrerequisite"));
        var accessiblePrerequisiteCount = await ScopedCourses()
            .CountAsync(x =>
                prerequisiteIds.Contains(x.Id) &&
                x.IsEnabled,
                cancellationToken);
        if (accessiblePrerequisiteCount != prerequisiteIds.Length)
            return CatalogResult.Invalid(SharedResourceText.Get("Courses.Messages.PrerequisiteUnavailable"));
        if (await CreatesPrerequisiteCycleAsync(
                courseId,
                prerequisiteIds,
                cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("Courses.Messages.PrerequisiteCycle"));
        return null;
    }

    private async Task<bool> CreatesPrerequisiteCycleAsync(
        Guid courseId,
        IReadOnlyCollection<Guid> prerequisiteIds,
        CancellationToken cancellationToken)
    {
        if (prerequisiteIds.Count == 0) return false;

        var edges = await db.CoursePrerequisites.AsNoTracking()
            .Where(x => x.CourseId != courseId)
            .Select(x => new { x.CourseId, x.PrerequisiteCourseId })
            .ToListAsync(cancellationToken);
        var prerequisitesByCourse = edges
            .GroupBy(x => x.CourseId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(x => x.PrerequisiteCourseId).ToArray());

        foreach (var prerequisiteId in prerequisiteIds)
        {
            var pending = new Stack<Guid>();
            var visited = new HashSet<Guid>();
            pending.Push(prerequisiteId);
            while (pending.TryPop(out var candidate))
            {
                if (candidate == courseId) return true;
                if (!visited.Add(candidate) ||
                    !prerequisitesByCourse.TryGetValue(candidate, out var next))
                    continue;
                foreach (var item in next) pending.Push(item);
            }
        }
        return false;
    }

    private static IEnumerable<Guid> NormalizePrerequisiteIds(CourseRequest request) =>
        (request.PrerequisiteCourseIds ?? []).Distinct();

    private IQueryable<Course> ScopedCourses() =>
        AcademicDataScopeQueries.ForCourseCatalog(db, currentUserDataScope.Current);

    private bool CanManage(Guid collegeId, CourseNature nature)
        => CourseMaintenancePolicy.CanManage(
            currentUserDataScope.Current,
            collegeId,
            nature);

    private async Task<CatalogResult> SaveAsync(
        Guid id,
        bool created,
        CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await cache.RemoveByTagAsync(AppCacheTags.Timetables, cancellationToken);
            return created ? new CatalogResult(CatalogStatus.Created, new { id }) : new CatalogResult(CatalogStatus.Saved);
        }
        catch (DbUpdateException)
        {
            return new CatalogResult(CatalogStatus.Referenced);
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
