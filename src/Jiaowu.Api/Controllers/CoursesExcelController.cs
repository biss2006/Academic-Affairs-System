using Jiaowu.Api.Infrastructure.Localization;
using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/courses")]
public sealed class CoursesExcelController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache cache) : ControllerBase
{
    private const string WriteRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private static readonly string[] HeaderKeys =
    [
        "CatalogCourseCode", "CourseName", "EnglishTitle", "OfferingCollegeCode", "CourseCategoryCode", "CourseNature",
        "Credits", "TotalHours", "LectureHours", "PracticeHours", "AssessmentMethod", "GradeEvaluationMethod",
        "CourseDescription", "Enabled", "SortOrder"
    ];

    [HttpGet("template")]
    [Authorize(Roles = WriteRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult DownloadTemplate()
    {
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.GetDefault("ExcelImport.Templates.CoursesSheet"),
            TabularExport.DefaultHeaders(HeaderKeys),
            [],
            [
                "请勿修改第一行列名；每行填写一门课程，课程编码是全校唯一标识。",
                "开课学院编码、课程分类编码必须已在系统中存在；课程分类还必须处于启用状态。",
                "课程性质请填写：通识必修、专业必修、专业选修、通识选修或实践课程。",
                "考核方式请填写考试或考查；成绩评价方式请填写百分制、合格/不合格或ABCDE等级制；启用状态请填写是或否。",
                "课程编码已存在时更新课程，不存在时新增课程。",
                "学院管理员只能维护本学院的专业必修、专业选修和实践课程。",
                "讲授学时与实践学时之和不能超过总学时；整批任一行有误时均不会写入。"
            ], validateTemplate: true);
        return File(
            bytes,
            ExcelWorkbookHelper.ContentType,
            DownloadFileName.Template(SharedResourceText.Get("Exports.Sheets.CourseCatalog"), ".xlsx"));
    }

    [HttpGet("export-columns")]
    public IActionResult ExportColumns() => Ok(TabularExport.LocalizeHeaders(HeaderKeys));

    [HttpGet("export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(
        string? keyword = null,
        Guid? collegeId = null,
        Guid? categoryId = null,
        CourseNature? nature = null,
        bool? isEnabled = null,
        CancellationToken cancellationToken = default,
        bool? isArchived = null,
        string? columns = null,
        string? format = null)
    {
        var source = ApplyFilters(
            ScopedCourses().AsNoTracking(),
            keyword,
            collegeId,
            categoryId,
            nature,
            isEnabled);
        if (isArchived.HasValue) source = source.Where(x => x.IsArchived == isArchived.Value);
        var courses = await source
            .Include(x => x.College)
            .Include(x => x.CourseCategory)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .ToListAsync(cancellationToken);
        var rows = courses
            .Select(x => Row(
                x.Code,
                x.Name,
                x.EnglishName,
                x.College!.Code,
                x.CourseCategory?.Code,
                NatureName(x.Nature),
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

        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.CourseCatalog"), TabularExport.LocalizeHeaders(HeaderKeys), rows, columns, format);
    }

    [HttpPost("import")]
    [Authorize(Roles = WriteRoles)]
    [TrackExcelImport("courses", "course-catalog")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ExcelImportResult>> Import(
        IFormFile file,
        CancellationToken cancellationToken,
        bool validateOnly = false)
    {
        IReadOnlyList<ExcelRow> rows;
        try
        {
            rows = await ExcelWorkbookHelper.ReadAsync(
                file,
                TabularExport.DefaultHeaders(HeaderKeys.Where(key => key != "GradeEvaluationMethod").ToArray()),
                cancellationToken, localizedHeaderKeys: HeaderKeys);
        }
        catch (InvalidDataException exception)
        {
            return ValidationProblem(exception.Message);
        }

        if (rows.Count == 0)
            return ValidationProblem(SharedResourceText.Get("CoursesExcel.Messages.NoCourseData"));

        return await db.ExecuteInRetriableTransactionAsync<
            ActionResult<ExcelImportResult>>(
            async transaction =>
            {
                var errors = new List<string>();
                try
                {
                    var result = await ImportRowsAsync(
                        rows,
                        errors,
                        cancellationToken);
                    if (errors.Count > 0)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return ImportValidationProblem(errors);
                    }

                    await db.SaveChangesAsync(cancellationToken);
                    if (validateOnly)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        db.ChangeTracker.Clear();
                        return Ok(result with { Preview = true });
                    }
                    await transaction.CommitAsync(cancellationToken);
                    await cache.RemoveByTagAsync(
                        AppCacheTags.Timetables,
                        cancellationToken);
                    return Ok(result);
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Conflict(new ProblemDetails
                    {
                        Title = SharedResourceText.Get("CoursesExcel.Messages.ImportFailed"),
                        Detail = SharedResourceText.Get("CoursesExcel.Messages.InvalidCourseImport"),
                        Status = StatusCodes.Status409Conflict
                    });
                }
            },
            cancellationToken);
    }

    private async Task<ExcelImportResult> ImportRowsAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.Courses.ToDictionaryAsync(
            x => x.Code,
            StringComparer.OrdinalIgnoreCase,
            cancellationToken);
        var colleges = await db.Colleges.AsNoTracking().ToDictionaryAsync(
            x => x.Code,
            StringComparer.OrdinalIgnoreCase,
            cancellationToken);
        var categories = await db.CourseCategories.AsNoTracking().ToDictionaryAsync(
            x => x.Code,
            StringComparer.OrdinalIgnoreCase,
            cancellationToken);
        var importedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var created = 0;
        var updated = 0;

        foreach (var row in rows)
        {
            var code = Required(row, "课程编码", 40, errors);
            var name = Required(row, "课程名称", 100, errors);
            var englishName = Optional(row, "英文名称", 150, errors);
            var collegeCode = Required(row, "开课学院编码", 40, errors);
            var categoryCode = Required(row, "课程分类编码", 40, errors);
            var nature = ParseNature(row, errors);
            var credits = ParseDecimal(row, "学分", 0.1m, 99m, errors);
            var totalHours = ParseInt(row, "总学时", 1, 1000, errors);
            var lectureHours = ParseInt(row, "讲授学时", 0, 1000, errors);
            var practiceHours = ParseInt(row, "实践学时", 0, 1000, errors);
            var assessment = ParseAssessment(row, errors);
            var gradeEvaluation = ParseGradeEvaluation(row, errors);
            var description = Optional(row, "课程简介", 1000, errors);
            var enabled = ParseEnabled(row, errors);
            var sortOrder = ParseInt(row, "排序", 0, int.MaxValue, errors);

            if (code is null || name is null || collegeCode is null ||
                categoryCode is null || nature is null || credits is null ||
                totalHours is null || lectureHours is null ||
                practiceHours is null || assessment is null ||
                enabled is null || sortOrder is null)
                continue;

            if (!importedCodes.Add(code))
            {
                errors.Add(SharedResourceText.Get("Courses.Import.DuplicateCode", row.RowNumber, code));
                continue;
            }
            if (!colleges.TryGetValue(collegeCode, out var college))
            {
                errors.Add(SharedResourceText.Get("Courses.Import.CollegeCodeNotFound", row.RowNumber, collegeCode));
                continue;
            }
            if (!categories.TryGetValue(categoryCode, out var category))
            {
                errors.Add(SharedResourceText.Get("Courses.Import.CategoryCodeNotFound", row.RowNumber, categoryCode));
                continue;
            }
            if (!category.IsEnabled)
            {
                errors.Add(SharedResourceText.Get("Courses.Import.CategoryDisabled", row.RowNumber, category.Name));
                continue;
            }
            if (lectureHours.Value + practiceHours.Value > totalHours.Value)
            {
                errors.Add(
                    SharedResourceText.Get("Courses.Import.HoursExceedTotal", row.RowNumber));
                continue;
            }
            if (!CanManage(college.Id, nature.Value))
            {
                errors.Add(
                    SharedResourceText.Get("Courses.Import.CollegeCourseTypeOutsideScope", row.RowNumber, college.Name, NatureName(nature.Value)));
                continue;
            }

            var entity = existing.GetValueOrDefault(code);
            if (entity is not null && !CanManage(entity.CollegeId, entity.Nature))
            {
                errors.Add(
                    SharedResourceText.Get("Courses.Import.CodeOutsideScope", row.RowNumber, code));
                continue;
            }

            if (entity is null)
            {
                entity = new Course
                {
                    Code = code,
                    Name = name,
                    CollegeId = college.Id
                };
                db.Courses.Add(entity);
                existing[code] = entity;
                created++;
            }
            else
            {
                updated++;
            }

            if (entity.IsArchived)
            {
                errors.Add(SharedResourceText.Get("ExcelImport.Row.RestoreArchivedBeforeUpdate", row.RowNumber));
                continue;
            }
            entity.Name = name;
            entity.EnglishName = englishName;
            entity.CollegeId = college.Id;
            entity.CourseCategoryId = category.Id;
            entity.Credits = credits.Value;
            entity.TotalHours = totalHours.Value;
            entity.LectureHours = lectureHours.Value;
            entity.PracticeHours = practiceHours.Value;
            entity.Nature = nature.Value;
            entity.AssessmentMethod = assessment.Value;
            if (gradeEvaluation.HasValue)
                entity.GradeEvaluationMethod = gradeEvaluation.Value;
            entity.Description = description;
            entity.IsEnabled = enabled.Value;
            entity.SortOrder = sortOrder.Value;
        }

        return new(created, updated, rows.Count);
    }

    private IQueryable<Course> ScopedCourses()
    {
        var scope = currentUserDataScope.Current;
        var source = db.Courses.AsQueryable();
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
        {
            return source.Where(x => x.CollegeId == scope.RestrictedCollegeId);
        }
        if (scope.Scope == DataScope.Class)
        {
            return source.Where(course => db.TeachingTasks.Any(task =>
                task.CourseId == course.Id &&
                task.Classes.Any(item =>
                    item.AdministrativeClass!.CounselorUserId == scope.UserId)));
        }

        var userId = scope.UserId;
        var isTeacher = scope.IsInRole(SystemRoles.Teacher);
        var isStudent = scope.IsInRole(SystemRoles.Student);
        return source.Where(course =>
            isTeacher && db.TeachingTasks.Any(task =>
                task.CourseId == course.Id &&
                task.Teachers.Any(item => item.Teacher!.UserId == userId)) ||
            isStudent && db.TeachingTasks.Any(task =>
                task.CourseId == course.Id &&
                task.Classes.Any(item =>
                    item.AdministrativeClass!.Students.Any(student =>
                        student.UserId == userId))));
    }

    private static IQueryable<Course> ApplyFilters(
        IQueryable<Course> source,
        string? keyword,
        Guid? collegeId,
        Guid? categoryId,
        CourseNature? nature,
        bool? isEnabled)
    {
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

    private bool CanManage(Guid collegeId, CourseNature nature) =>
        CourseMaintenancePolicy.CanManage(
            currentUserDataScope.Current,
            collegeId,
            nature);

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50))
            ModelState.AddModelError("file", error);
        if (errors.Count > 50)
            ModelState.AddModelError("file", SharedResourceText.Get("ExcelImport.MoreErrors", errors.Count - 50));
        return ValidationProblem(ModelState);
    }

    private static string? Required(
        ExcelRow row,
        string header,
        int maximumLength,
        List<string> errors)
    {
        var value = Optional(row, header, maximumLength, errors);
        if (value is not null) return value;
        if (string.IsNullOrWhiteSpace(row[header]))
            errors.Add(SharedResourceText.Get("ExcelImport.Row.Required", row.RowNumber, header));
        return null;
    }

    private static string? Optional(
        ExcelRow row,
        string header,
        int maximumLength,
        List<string> errors)
    {
        var value = string.IsNullOrWhiteSpace(row[header])
            ? null
            : row[header].Trim();
        if (value is null || value.Length <= maximumLength) return value;
        errors.Add(
            SharedResourceText.Get("ExcelImport.Row.MaximumLength", row.RowNumber, header, maximumLength));
        return null;
    }

    private static int? ParseInt(
        ExcelRow row,
        string header,
        int minimum,
        int maximum,
        List<string> errors)
    {
        if (int.TryParse(
                row[header],
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var value) &&
            value >= minimum &&
            value <= maximum)
            return value;
        errors.Add(
            SharedResourceText.Get("ExcelImport.Row.IntegerRange", row.RowNumber, header, minimum, maximum));
        return null;
    }

    private static decimal? ParseDecimal(
        ExcelRow row,
        string header,
        decimal minimum,
        decimal maximum,
        List<string> errors)
    {
        if (decimal.TryParse(
                row[header],
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var value) &&
            value >= minimum &&
            value <= maximum)
            return value;
        errors.Add(
            SharedResourceText.Get("ExcelImport.Row.NumberRange", row.RowNumber, header, minimum, maximum));
        return null;
    }

    private static CourseNature? ParseNature(ExcelRow row, List<string> errors)
    {
        var value = row["课程性质"];
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.CourseType.GeneralRequired") ||
            value.Equals(nameof(CourseNature.GeneralRequired), StringComparison.OrdinalIgnoreCase))
            return CourseNature.GeneralRequired;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.CourseType.MajorRequired") ||
            value.Equals(nameof(CourseNature.MajorRequired), StringComparison.OrdinalIgnoreCase))
            return CourseNature.MajorRequired;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.CourseType.MajorElective") ||
            value.Equals(nameof(CourseNature.MajorElective), StringComparison.OrdinalIgnoreCase))
            return CourseNature.MajorElective;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.CourseType.GeneralElective") ||
            value.Equals(nameof(CourseNature.GeneralElective), StringComparison.OrdinalIgnoreCase))
            return CourseNature.GeneralElective;
        if (value is "实践" or "实践课程" || SharedResourceText.MatchesTranslation(value, "Exports.Values.CourseType.Practice") ||
            value.Equals(nameof(CourseNature.Practice), StringComparison.OrdinalIgnoreCase))
            return CourseNature.Practice;
        errors.Add(
            SharedResourceText.Get("Courses.Import.InvalidCourseType", row.RowNumber));
        return null;
    }

    private static AssessmentMethod? ParseAssessment(
        ExcelRow row,
        List<string> errors)
    {
        var value = row["考核方式"];
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Assessment.Examination") ||
            value.Equals(nameof(AssessmentMethod.Examination), StringComparison.OrdinalIgnoreCase))
            return AssessmentMethod.Examination;
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Assessment.Coursework") ||
            value.Equals(nameof(AssessmentMethod.Assessment), StringComparison.OrdinalIgnoreCase))
            return AssessmentMethod.Assessment;
        errors.Add(SharedResourceText.Get("Courses.Import.InvalidExamMethod", row.RowNumber));
        return null;
    }

    private static bool? ParseEnabled(ExcelRow row, List<string> errors)
    {
        var value = row["启用状态"];
        if (value is "是" or "启用" or "1" ||
            (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("yes", StringComparison.OrdinalIgnoreCase)))
            return true;
        if (value is "否" or "停用" or "0" ||
            (value.Equals("false", StringComparison.OrdinalIgnoreCase) || value.Equals("no", StringComparison.OrdinalIgnoreCase)))
            return false;
        errors.Add(SharedResourceText.Get("Courses.Import.InvalidEnabledValue", row.RowNumber));
        return null;
    }

    private static GradeEvaluationMethod? ParseGradeEvaluation(
        ExcelRow row,
        List<string> errors)
    {
        if (!row.Values.ContainsKey("成绩评价方式")) return null;
        var value = row["成绩评价方式"];
        if (SharedResourceText.MatchesTranslation(value, "Exports.Values.Grading.Percentage") ||
            value.Equals(nameof(GradeEvaluationMethod.Percentage), StringComparison.OrdinalIgnoreCase))
            return GradeEvaluationMethod.Percentage;
        if (value is "合格/不合格" or "合格制" || SharedResourceText.MatchesTranslation(value, "Exports.Values.Grading.PassFail") ||
            value.Equals(nameof(GradeEvaluationMethod.PassFail), StringComparison.OrdinalIgnoreCase))
            return GradeEvaluationMethod.PassFail;
        if (value is "ABCDE等级制" or "ABCDE 等级制" or "等级制" || SharedResourceText.MatchesTranslation(value, "Exports.Values.Grading.Letter") ||
            value.Equals(nameof(GradeEvaluationMethod.LetterGrade), StringComparison.OrdinalIgnoreCase))
            return GradeEvaluationMethod.LetterGrade;
        errors.Add(SharedResourceText.Get("Courses.Import.InvalidGradeMethod", row.RowNumber));
        return null;
    }

    private static IReadOnlyList<object?> Row(params object?[] values) => values;

    private static string NatureName(CourseNature value) => value switch
    {
        CourseNature.GeneralRequired => SharedResourceText.Get("Exports.Values.CourseType.GeneralRequired"),
        CourseNature.MajorRequired => SharedResourceText.Get("Exports.Values.CourseType.MajorRequired"),
        CourseNature.MajorElective => SharedResourceText.Get("Exports.Values.CourseType.MajorElective"),
        CourseNature.GeneralElective => SharedResourceText.Get("Exports.Values.CourseType.GeneralElective"),
        _ => SharedResourceText.Get("Exports.Values.CourseType.Practice")
    };

    private static string AssessmentName(AssessmentMethod value) =>
        value == AssessmentMethod.Examination ? SharedResourceText.Get("Exports.Values.Assessment.Examination") : SharedResourceText.Get("Exports.Values.Assessment.Coursework");

    private static string GradeEvaluationName(GradeEvaluationMethod value) => value switch
    {
        GradeEvaluationMethod.PassFail => SharedResourceText.Get("Exports.Values.Grading.PassFail"),
        GradeEvaluationMethod.LetterGrade => SharedResourceText.Get("Exports.Values.Grading.Letter"),
        _ => SharedResourceText.Get("Exports.Values.Grading.Percentage")
    };
}
