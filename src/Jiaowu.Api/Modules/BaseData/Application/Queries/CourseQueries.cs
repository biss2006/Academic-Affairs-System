using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Queries;

internal sealed class CourseQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal async Task<CursorPagedResult<object>> Get(
        CourseCursor? after,
        int pageSize = 20,
        string? keyword = null,
        Guid? collegeId = null,
        Guid? categoryId = null,
        CourseNature? nature = null,
        bool? isEnabled = null,
        CancellationToken cancellationToken = default,
        bool? isArchived = null)
    {
        var scope = currentUserDataScope.Current;
        var canManageAll = scope.IsInRole(SystemRoles.SuperAdmin) ||
                           scope.IsInRole(SystemRoles.AcademicAdmin);
        var canManageCollegeCourses = scope.IsInRole(SystemRoles.CollegeAdmin);
        var managedCollegeId = scope.CollegeId;
        var source = FilteredCourses(keyword, collegeId, categoryId, nature, isEnabled, isArchived);
        var total = await source.CountAsync(cancellationToken);
        if (after is not null)
        {
            source = source.Where(x => x.SortOrder > after.SortOrder ||
                x.SortOrder == after.SortOrder &&
                (x.Code.CompareTo(after.Code) > 0 ||
                 x.Code == after.Code && x.Id.CompareTo(after.Id) > 0));
        }
        var rows = await source
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .ThenBy(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.EnglishName,
                x.CollegeId,
                CollegeName = x.College!.Name,
                x.CourseCategoryId,
                CategoryCode = x.CourseCategory != null ? x.CourseCategory.Code : null,
                CategoryName = x.CourseCategory != null ? x.CourseCategory.Name : null,
                x.Credits,
                x.TotalHours,
                x.LectureHours,
                x.PracticeHours,
                x.Nature,
                x.AssessmentMethod,
                x.GradeEvaluationMethod,
                x.Description,
                PrerequisiteCourseIds = x.Prerequisites
                    .OrderBy(item => item.PrerequisiteCourse!.Code)
                    .Select(item => item.PrerequisiteCourseId),
                Prerequisites = x.Prerequisites
                    .OrderBy(item => item.PrerequisiteCourse!.Code)
                    .Select(item => new
                    {
                        item.PrerequisiteCourseId,
                        item.PrerequisiteCourse!.Code,
                        item.PrerequisiteCourse.Name
                    }),
                x.IsEnabled,
                x.SortOrder,
                x.IsArchived, x.ArchivedAt, x.ArchiveReason, x.CreatedAt,
                CanManage = canManageAll ||
                    canManageCollegeCourses &&
                    x.CollegeId == managedCollegeId &&
                    (x.Nature == CourseNature.MajorRequired ||
                     x.Nature == CourseNature.MajorElective ||
                     x.Nature == CourseNature.Practice)
            })
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return new CursorPagedResult<object>(items.Cast<object>().ToArray(),
            hasMore && last is not null
                ? CursorToken.Encode(new CourseCursor(last.SortOrder, last.Code, last.Id)) : null,
            hasMore, pageSize, total);
    }

    internal sealed record CourseCursor(int SortOrder, string Code, Guid Id);

    internal async Task<object> GetOptions(
        Guid? collegeId = null,
        CourseNature? nature = null,
        string? keyword = null,
        CancellationToken cancellationToken = default)
    {
        var source = FilteredCourses(keyword, collegeId, null, nature, true, false);

        return await source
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
                x.AssessmentMethod,
                x.GradeEvaluationMethod
            })
            .ToListAsync(cancellationToken);
    }

    internal async Task<IReadOnlyList<IReadOnlyList<object?>>> ExportRowsAsync(
        string? keyword, Guid? collegeId, Guid? categoryId, CourseNature? nature,
        bool? isEnabled, bool? isArchived, CancellationToken cancellationToken)
    {
        var source = FilteredCourses(keyword, collegeId, categoryId, nature, isEnabled, isArchived);
        var courses = await source
            .Include(x => x.College)
            .Include(x => x.CourseCategory)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .ToListAsync(cancellationToken);
        return courses
            .Select(x => Row(
                x.Code,
                x.Name,
                x.EnglishName,
                x.College!.Code,
                x.CourseCategory?.Code,
                CourseCatalogText.NatureName(x.Nature),
                x.Credits,
                x.TotalHours,
                x.LectureHours,
                x.PracticeHours,
                AssessmentName(x.AssessmentMethod),
                GradeEvaluationName(x.GradeEvaluationMethod),
                x.Description,
                x.IsEnabled ? SharedResourceText.Get("Exports.Values.Yes") : SharedResourceText.Get("Exports.Values.No"),
                x.SortOrder))
            .ToList();
    }

    private IQueryable<Course> FilteredCourses(
        string? keyword,
        Guid? collegeId,
        Guid? categoryId,
        CourseNature? nature,
        bool? isEnabled, bool? isArchived)
    {
        var source = AcademicDataScopeQueries.ForCourseCatalog(db, currentUserDataScope.Current).AsNoTracking();
        if (isArchived.HasValue) source = source.Where(x => x.IsArchived == isArchived.Value);
        if (collegeId.HasValue)
            source = source.Where(x => x.CollegeId == collegeId.Value);
        if (categoryId.HasValue)
            source = source.Where(x => x.CourseCategoryId == categoryId.Value);
        if (nature.HasValue)
            source = source.Where(x => x.Nature == nature.Value);
        if (isEnabled.HasValue)
            source = source.Where(x => x.IsEnabled == isEnabled.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                x.Code.Contains(keyword) ||
                x.Name.Contains(keyword) ||
                (x.EnglishName != null && x.EnglishName.Contains(keyword)));
        }
        return source;
    }

    private static IReadOnlyList<object?> Row(params object?[] values) => values;

    private static string AssessmentName(AssessmentMethod value) =>
        value == AssessmentMethod.Examination ? SharedResourceText.Get("Exports.Values.Assessment.Examination") : SharedResourceText.Get("Exports.Values.Assessment.Coursework");

    private static string GradeEvaluationName(GradeEvaluationMethod value) => value switch
    {
        GradeEvaluationMethod.PassFail => SharedResourceText.Get("Exports.Values.Grading.PassFail"),
        GradeEvaluationMethod.LetterGrade => SharedResourceText.Get("Exports.Values.Grading.Letter"),
        _ => SharedResourceText.Get("Exports.Values.Grading.Percentage")
    };
}
