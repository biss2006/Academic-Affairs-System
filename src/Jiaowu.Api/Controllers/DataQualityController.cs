using Jiaowu.Api.Infrastructure.Localization;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = Administrators)]
[Route("api/data-quality")]
public sealed class DataQualityController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string Administrators =
        $"{SystemRoles.SuperAdmin},{SystemRoles.AcademicAdmin},{SystemRoles.CollegeAdmin}";

    [HttpGet("batches")]
    public async Task<ActionResult> GetBatches(
        int page = 1,
        int pageSize = 20,
        string? module = null,
        DataImportBatchStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("DataQuality.Messages.InvalidPagination"));
        var source = ScopedBatches().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(module))
            source = source.Where(x => x.Module == module.Trim());
        if (status.HasValue) source = source.Where(x => x.Status == status.Value);
        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .GroupJoin(db.Users.AsNoTracking(), batch => batch.CreatedByUserId,
                user => user.Id, (batch, users) => new { batch, users })
            .SelectMany(x => x.users.DefaultIfEmpty(), (x, user) => new
            {
                x.batch.Id,
                x.batch.Module,
                x.batch.Target,
                x.batch.FileName,
                x.batch.FileSize,
                x.batch.FileSha256,
                x.batch.Status,
                x.batch.TotalRows,
                x.batch.CreatedCount,
                x.batch.UpdatedCount,
                x.batch.ErrorCount,
                x.batch.CreatedByUserId,
                OperatorName = user == null ? null : user.DisplayName,
                x.batch.CollegeId,
                x.batch.CompletedAt,
                x.batch.CreatedAt,
                CanRollback = false
            })
            .ToListAsync(cancellationToken);
        return Ok(new
        {
            Items = items,
            Total = total,
            Page = page,
            PageSize = pageSize,
            RollbackPolicy = "导入可能更新既有正式数据或账号凭据；未保存逐字段快照的批次不提供通用回滚。"
        });
    }

    [HttpGet("batches/{id:guid}/errors.xlsx")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadErrors(
        Guid id,
        CancellationToken cancellationToken)
    {
        var batch = await ScopedBatches().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (batch is null) return NotFound();
        var errors = string.IsNullOrWhiteSpace(batch.ErrorJson)
            ? []
            : JsonSerializer.Deserialize<string[]>(batch.ErrorJson) ?? [];
        var rows = errors.Select((error, index) =>
            (IReadOnlyList<object?>)[index + 1, error]);
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("Exports.ImportErrors.Title"), [SharedResourceText.Get("Exports.Columns.RowNumber"), SharedResourceText.Get("Exports.ImportErrors.Details")], rows,
            [SharedResourceText.Get("Exports.ImportErrors.Note")]);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(batch.Module + "-" + batch.Target + "-" + SharedResourceText.Get("Exports.ImportErrors.Title"), ".xlsx"));
    }

    [HttpGet("scan")]
    public async Task<ActionResult> Scan(CancellationToken cancellationToken)
    {
        var collegeId = currentUserDataScope.Current.RestrictedCollegeId;
        var students = db.Students.AsNoTracking()
            .Where(x => collegeId == null ||
                        x.AdministrativeClass!.Major!.CollegeId == collegeId);
        var teachers = db.Teachers.AsNoTracking()
            .Where(x => collegeId == null || x.CollegeId == collegeId);
        var courses = db.Courses.AsNoTracking()
            .Where(x => collegeId == null || x.CollegeId == collegeId);

        var duplicateStudents = await students.GroupBy(x => x.StudentNumber)
            .Where(x => x.Count() > 1).CountAsync(cancellationToken);
        var duplicateTeachers = await teachers.GroupBy(x => x.TeacherNumber)
            .Where(x => x.Count() > 1).CountAsync(cancellationToken);
        var duplicateCourses = await courses.GroupBy(x => x.Code)
            .Where(x => x.Count() > 1).CountAsync(cancellationToken);
        var unlinkedStudents = await students.CountAsync(x => x.UserId == null, cancellationToken);
        var unlinkedTeachers = await teachers.CountAsync(x => x.UserId == null, cancellationToken);
        var mismatchedStudents = await students.CountAsync(x => x.UserId != null &&
            db.Users.Any(user => user.Id == x.UserId &&
                user.StaffNumber != null && user.StaffNumber != x.StudentNumber),
            cancellationToken);
        var mismatchedTeachers = await teachers.CountAsync(x => x.UserId != null &&
            db.Users.Any(user => user.Id == x.UserId &&
                user.StaffNumber != null && user.StaffNumber != x.TeacherNumber),
            cancellationToken);
        var disabledIdentityLinks = await students.CountAsync(x =>
                x.UserId != null && db.Users.Any(user =>
                    user.Id == x.UserId && !user.IsEnabled), cancellationToken) +
            await teachers.CountAsync(x =>
                x.UserId != null && db.Users.Any(user =>
                    user.Id == x.UserId && !user.IsEnabled), cancellationToken);
        var currentTerms = await db.AcademicTerms.AsNoTracking()
            .CountAsync(x => x.IsCurrent, cancellationToken);

        var checks = new[]
        {
            Check("student-number-duplicates", "重复学号", "error", duplicateStudents,
                "学生学号应全局唯一。"),
            Check("teacher-number-duplicates", "重复工号", "error", duplicateTeachers,
                "教师工号应全局唯一。"),
            Check("course-code-duplicates", "重复课程编码", "error", duplicateCourses,
                "课程编码应在可见数据范围内唯一。"),
            Check("identity-number-mismatch", "账号身份号不一致", "error",
                mismatchedStudents + mismatchedTeachers,
                "关联账号的工号/学号与教师或学生档案不一致。"),
            Check("disabled-identity-links", "档案关联停用账号", "warning",
                disabledIdentityLinks,
                "仍在档案中关联但已停用的账号可能无法完成自助业务。"),
            Check("student-account-links", "学生未关联账号", "info", unlinkedStudents,
                "未关联账号的学生不能使用学生自助服务。"),
            Check("teacher-account-links", "教师未关联账号", "info", unlinkedTeachers,
                "未关联账号的教师不能使用教师工作台。"),
            Check("current-academic-term", "当前学期数量异常", "error",
                currentTerms == 1 ? 0 : Math.Abs(currentTerms - 1),
                $"系统应且仅应有一个当前学期，当前为 {currentTerms} 个。")
        };

        return Ok(new
        {
            ScannedAt = DateTime.UtcNow,
            Scope = collegeId == null ? "All" : "College",
            CollegeId = collegeId,
            Checks = checks,
            ErrorCount = checks.Where(x => x.Severity == "error").Sum(x => x.Count),
            WarningCount = checks.Where(x => x.Severity == "warning").Sum(x => x.Count),
            InfoCount = checks.Where(x => x.Severity == "info").Sum(x => x.Count)
        });
    }

    private IQueryable<DataImportBatch> ScopedBatches()
    {
        var current = currentUserDataScope.Current;
        if (current.Scope == DataScope.All) return db.DataImportBatches;
        if (current.CollegeId.HasValue)
            return db.DataImportBatches.Where(x => x.CollegeId == current.CollegeId);
        return db.DataImportBatches.Where(x => x.CreatedByUserId == current.UserId);
    }

    private static DataQualityCheck Check(
        string code,
        string name,
        string severity,
        int count,
        string description) => new(code, name, severity, count, description);
}

public sealed record DataQualityCheck(
    string Code,
    string Name,
    string Severity,
    int Count,
    string Description);
