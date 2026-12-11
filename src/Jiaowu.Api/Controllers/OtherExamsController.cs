using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Jiaowu.Api.Contracts;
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
[Authorize]
[Route("api/other-exams")]
public sealed class OtherExamsController(AppDbContext db, ICurrentUserDataScope scope) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;

    [HttpGet("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetBatches(
        string? keyword = null,
        OtherExamBatchStatus? status = null,
        OtherExamMetricKind? metricKind = null,
        DateOnly? examDateFrom = null,
        DateOnly? examDateTo = null,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<OtherExamBatchCursor>(cursor, out var after)) return BadRequest(SharedResourceText.Get("OtherExams.Messages.InvalidCursor"));
        var source = db.OtherExamBatches.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                (x.ExamCode != null && x.ExamCode.Contains(keyword)) ||
                x.Name.Contains(keyword) ||
                (x.Organizer != null && x.Organizer.Contains(keyword)));
        }
        if (status.HasValue) source = source.Where(x => x.Status == status.Value);
        if (metricKind.HasValue) source = source.Where(x => x.MetricKind == metricKind.Value);
        if (examDateFrom.HasValue) source = source.Where(x => x.ExamDate >= examDateFrom.Value);
        if (examDateTo.HasValue) source = source.Where(x => x.ExamDate <= examDateTo.Value);
        var total = await source.CountAsync(ct);
        if (after is not null)
        {
            source = source.Where(x => x.ExamDate < after.ExamDate ||
                (x.ExamDate == after.ExamDate && (x.CreatedAt < after.CreatedAt ||
                    (x.CreatedAt == after.CreatedAt && x.Id.CompareTo(after.Id) < 0))));
        }
        var rows = await source.OrderByDescending(x => x.ExamDate).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
        .Take(pageSize + 1)
        .Select(x => new { x.Id, x.ExamCode, x.Name, x.Organizer, x.ExamDate, x.CreatedAt, x.MetricKind, x.MaxScore, x.LevelOptions, x.Status, x.PublicationCount, x.PublishedAt, ResultCount = x.Results.Count })
        .ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return Ok(new CursorPagedResult<object>(items, hasMore && last is not null
            ? CursorToken.Encode(new OtherExamBatchCursor(last.ExamDate, last.CreatedAt, last.Id)) : null,
            hasMore, pageSize, total));
    }

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBatch(CreateOtherExamRequest request, CancellationToken ct)
    {
        var code = Normalize(request.ExamCode)?.ToUpperInvariant();
        var name = Normalize(request.Name);
        if (code is null || name is null) return ValidationProblem(SharedResourceText.Get("OtherExams.Messages.ExamCodeAndNameRequired"));
        var error = ValidateDefinition(request.MetricKind, request.MaxScore, request.LevelOptions);
        if (error is not null) return ValidationProblem(error);
        var definitionConflict = await db.OtherExamBatches.AnyAsync(x =>
            x.ExamCode == code && (x.MetricKind != request.MetricKind || x.MaxScore != request.MaxScore || x.LevelOptions != Normalize(request.LevelOptions)), ct);
        if (definitionConflict) return ConflictProblem(SharedResourceText.Get("OtherExams.Messages.EvaluationSettingsConflict"));
        var batch = new OtherExamBatch { ExamCode = code, Name = name, Organizer = Normalize(request.Organizer), ExamDate = request.ExamDate, MetricKind = request.MetricKind, MaxScore = request.MaxScore, LevelOptions = Normalize(request.LevelOptions) };
        db.OtherExamBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        return Ok(new { batch.Id });
    }

    [HttpGet("students/lookup")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> LookupStudent(string studentNumber, CancellationToken ct)
    {
        var number = Normalize(studentNumber);
        if (number is null) return ValidationProblem(SharedResourceText.Get("OtherExams.Messages.StudentNumberRequired"));
        var student = await db.Students.AsNoTracking().Where(x => x.StudentNumber == number)
            .Select(x => new { x.Id, x.StudentNumber, x.Name, CollegeName = x.AdministrativeClass!.Major!.College!.Name, ClassName = x.AdministrativeClass!.Name }).FirstOrDefaultAsync(ct);
        return student is null ? NotFound(new ProblemDetails { Detail = SharedResourceText.Get("OtherExams.Messages.StudentNotFound"), Status = 404 }) : Ok(student);
    }

    [HttpGet("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetBatch(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null,
        string? cursor = null, int pageSize = 30, CancellationToken ct = default)
    {
        var batch = await db.OtherExamBatches.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.ExamCode, x.Name, x.Organizer, x.ExamDate, x.MetricKind, x.MaxScore, x.LevelOptions, x.Status, x.PublicationCount, x.PublishedAt }).FirstOrDefaultAsync(ct);
        if (batch is null) return NotFound();
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<OtherExamResultCursor>(cursor, out var after)) return BadRequest(SharedResourceText.Get("OtherExams.Messages.InvalidCursor"));
        var source = db.OtherExamResults.AsNoTracking().Where(x => x.OtherExamBatchId == id);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            source = source.Where(x => x.Student!.StudentNumber.Contains(term) || x.Student.Name.Contains(term));
        }
        if (grade.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Grade == grade.Value);
        if (collegeId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) source = source.Where(x => x.Student!.AdministrativeClassId == administrativeClassId.Value);
        var total = await source.CountAsync(ct);
        if (after is not null)
        {
            source = source.Where(x => string.Compare(x.Student!.StudentNumber, after.StudentNumber) > 0 ||
                (x.Student!.StudentNumber == after.StudentNumber && x.Id.CompareTo(after.Id) > 0));
        }
        var rows = await source
            .OrderBy(x => x.Student!.StudentNumber)
            .ThenBy(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new { x.Id, x.StudentId, StudentNumber = x.Student!.StudentNumber, StudentName = x.Student.Name, Grade = x.Student.AdministrativeClass!.Grade, CollegeName = x.Student.AdministrativeClass.Major!.College!.Name, MajorName = x.Student.AdministrativeClass.Major.Name, ClassName = x.Student.AdministrativeClass.Name, x.AttemptNumber, x.Score, x.Level, x.IsPassed, x.Notes }).ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).Cast<object>().ToArray();
        var last = rows.Take(pageSize).LastOrDefault();
        return Ok(new
        {
            Batch = batch,
            Results = new CursorPagedResult<object>(items,
                hasMore && last is not null ? CursorToken.Encode(new OtherExamResultCursor(last.StudentNumber, last.Id)) : null,
                hasMore, pageSize, total)
        });
    }

    [HttpGet("batches/{id:guid}/result-filter-options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetResultFilterOptions(Guid id, CancellationToken ct)
    {
        if (!await db.OtherExamBatches.AsNoTracking().AnyAsync(x => x.Id == id, ct)) return NotFound();
        var students = db.Students.AsNoTracking()
            .Where(student => db.OtherExamResults.Any(result => result.OtherExamBatchId == id && result.StudentId == student.Id));
        return Ok(new
        {
            Grades = await students.Select(x => x.AdministrativeClass!.Grade).Distinct().OrderByDescending(x => x).ToListAsync(ct),
            Colleges = await students.Select(x => new { Id = x.AdministrativeClass!.Major!.CollegeId, x.AdministrativeClass.Major.College!.Name }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Majors = await students.Select(x => new { Id = x.AdministrativeClass!.MajorId, x.AdministrativeClass.Major!.Name, x.AdministrativeClass.Major.CollegeId }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Classes = await students.Select(x => new { Id = x.AdministrativeClassId, x.AdministrativeClass!.Name, x.AdministrativeClass.Grade, x.AdministrativeClass.MajorId }).Distinct().OrderByDescending(x => x.Grade).ThenBy(x => x.Name).ToListAsync(ct)
        });
    }

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Cohort", "College", "Major", "AdministrativeClass", "Attempts", "Score", "Level",
        "PassResult", "Notes");

    [HttpGet("export-columns")]
    [Authorize(Roles = Managers)]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportResults(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null,
        CancellationToken ct = default, string? columns = null, string? format = null)
    {
        var batch = await db.OtherExamBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var source = db.OtherExamResults.AsNoTracking().Where(x => x.OtherExamBatchId == id);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            source = source.Where(x => x.Student!.StudentNumber.Contains(term) || x.Student.Name.Contains(term));
        }
        if (grade.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Grade == grade.Value);
        if (collegeId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) source = source.Where(x => x.Student!.AdministrativeClassId == administrativeClassId.Value);
        var data = await source.OrderBy(x => x.Student!.StudentNumber).Select(x => new
        {
            x.Student!.StudentNumber, x.Student.Name, Grade = x.Student.AdministrativeClass!.Grade,
            College = x.Student.AdministrativeClass.Major!.College!.Name,
            Major = x.Student.AdministrativeClass.Major.Name, Class = x.Student.AdministrativeClass.Name,
            x.AttemptNumber, x.Score, x.Level, x.IsPassed, x.Notes
        }).ToListAsync(ct);
        var rows = data.Select(x => (IReadOnlyList<object?>)
            [x.StudentNumber, x.Name, x.Grade, x.College, x.Major, x.Class, x.AttemptNumber,
             x.Score, x.Level, x.IsPassed.HasValue ? x.IsPassed.Value ? SharedResourceText.Get("Exports.Values.Pass") : SharedResourceText.Get("Exports.Values.Fail") : null, x.Notes]).ToList();
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.OtherExamResults"), ExportHeaders, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.OtherExamResults"),
            ExportHeaders,
            rows, [SharedResourceText.Get("Exports.Notes.FilteredAcrossPages")]);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.OtherExamResults"), ".xlsx", batch.ExamCode ?? batch.Name, batch.ExamDate.ToString("yyyyMMdd")));
    }

    [HttpPut("batches/{id:guid}/results")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ReplaceResults(Guid id, ReplaceOtherExamResultsRequest request, CancellationToken ct)
    {
        var batch = await db.OtherExamBatches.Include(x => x.Results).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var result = await MergeResultsAsync(batch, request.Results, ct);
        return result is null ? Ok(new { updated = request.Results.Count }) : result;
    }

    [HttpGet("batches/{id:guid}/template")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadTemplate(Guid id, CancellationToken ct)
    {
        var batch = await db.OtherExamBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var headers = HeadersFor(batch);
        var bytes = ExcelWorkbookHelper.Create("其他考试成绩导入", headers, [], ["第一行为表头，请勿修改；每行填写一名学生。", "学号用于自动匹配姓名、学院和班级，参加次数由系统自动计算。"], validateTemplate: true, maximumScore: batch.MaxScore);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Template("其他考试成绩", ".xlsx", batch.ExamCode ?? batch.Name));
    }

    [HttpPost("batches/{id:guid}/import")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("other-exams", "batch", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> Import(Guid id, IFormFile file, CancellationToken ct)
    {
        var batch = await db.OtherExamBatches.Include(x => x.Results).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, HeadersFor(batch), ct); }
        catch (InvalidDataException ex) { return ValidationProblem(ex.Message); }
        if (rows.Count == 0) return ValidationProblem(SharedResourceText.Get("Grades.Errors.TheExcelFileContainsNoGradesToImport"));
        var inputs = new List<OtherExamResultRequest>();
        var errors = new List<string>();
        foreach (var row in rows)
        {
            var number = row["学号"].Trim();
            if (number.Length == 0) { errors.Add(SharedResourceText.Get("ExcelImport.Row.StudentNumberRequired", row.RowNumber)); continue; }
            var score = batch.MetricKind == OtherExamMetricKind.Score ? ParseScore(row, batch, errors) : null;
            var level = batch.MetricKind == OtherExamMetricKind.Level ? Normalize(row["等级"]) : null;
            var passed = batch.MetricKind == OtherExamMetricKind.PassFail ? ParsePass(row["是否合格"], row.RowNumber, errors) : null;
            inputs.Add(new OtherExamResultRequest(number, score, level, passed, Normalize(row["备注"])));
        }
        if (errors.Count > 0) return ImportValidationProblem(errors);
        var result = await MergeResultsAsync(batch, inputs, ct);
        return result ?? Ok(new { imported = inputs.Count });
    }

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken ct)
    {
        var batch = await db.OtherExamBatches.Include(x => x.Results).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (batch.Results.Count == 0) return ConflictProblem(SharedResourceText.Get("OtherExams.Messages.NoGradesToPublish"));
        batch.Status = OtherExamBatchStatus.Published;
        batch.PublicationCount++;
        batch.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(new { batch.PublicationCount, batch.PublishedAt });
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct)
    {
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"));
        var history = await db.OtherExamResults.AsNoTracking().Where(x => x.StudentId == studentId && x.OtherExamBatch!.Status == OtherExamBatchStatus.Published)
            .OrderByDescending(x => x.OtherExamBatch!.ExamDate).ThenByDescending(x => x.AttemptNumber)
            .Select(x => new { x.Id, ExamCode = x.OtherExamBatch!.ExamCode ?? x.OtherExamBatch.Name, BatchId = x.OtherExamBatchId, ExamName = x.OtherExamBatch.Name, x.OtherExamBatch.ExamDate, x.OtherExamBatch.MetricKind, x.OtherExamBatch.MaxScore, x.OtherExamBatch.LevelOptions, x.AttemptNumber, x.Score, x.Level, x.IsPassed, x.Notes, x.OtherExamBatch.PublishedAt }).ToListAsync(ct);
        var best = history.GroupBy(x => x.ExamCode).Select(g => g.OrderByDescending(x => Rank(x.MetricKind, x.Score, x.Level, x.IsPassed, x.LevelOptions)).ThenByDescending(x => x.ExamDate).First()).ToList();
        return Ok(new { Best = best, History = history });
    }

    private async Task<ActionResult?> ReplaceResultsAsync(OtherExamBatch batch, IReadOnlyList<OtherExamResultRequest> inputs, CancellationToken ct)
    {
        var numbers = inputs.Select(x => x.StudentNumber.Trim()).ToList();
        if (numbers.Count != numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count()) return ValidationProblem(SharedResourceText.Get("OtherExams.Messages.DuplicateStudentInBatch"));
        var studentRows = await db.Students
            .Where(x => numbers.Contains(x.StudentNumber))
            .ToListAsync(ct);
        var students = studentRows.ToDictionary(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase);
        if (students.Count != numbers.Count) return ValidationProblem(SharedResourceText.Get("OtherExams.Messages.UnknownStudentNumbers"));
        foreach (var item in inputs)
        {
            var error = ValidateResult(batch, item.Score, item.Level, item.IsPassed, item.Notes);
            if (error is not null) return ValidationProblem(error);
        }
        var studentIds = students.Values.Select(x => x.Id).ToList();
        var beforeCount = await db.OtherExamResults.AsNoTracking()
            .Where(x => x.OtherExamBatchId != batch.Id && studentIds.Contains(x.StudentId) && (x.OtherExamBatch!.ExamCode == batch.ExamCode || (x.OtherExamBatch.ExamCode == null && batch.ExamCode == null && x.OtherExamBatch.Name == batch.Name)) && (x.OtherExamBatch.ExamDate < batch.ExamDate || (x.OtherExamBatch.ExamDate == batch.ExamDate && x.OtherExamBatch.CreatedAt < batch.CreatedAt)))
            .GroupBy(x => x.StudentId).Select(x => new { StudentId = x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.StudentId, x => x.Count, ct);
        return await db.ExecuteInRetriableTransactionAsync<ActionResult?>(async transaction =>
        {
            db.OtherExamResults.RemoveRange(batch.Results);
            await db.SaveChangesAsync(ct);

            var replacementResults = inputs.Select(x =>
            {
                var student = students[x.StudentNumber.Trim()];
                return new OtherExamResult
                {
                    OtherExamBatchId = batch.Id,
                    StudentId = student.Id,
                    AttemptNumber = beforeCount.GetValueOrDefault(student.Id) + 1,
                    Score = x.Score,
                    Level = Normalize(x.Level),
                    IsPassed = x.IsPassed,
                    Notes = Normalize(x.Notes)
                };
            }).ToList();
            db.OtherExamResults.AddRange(replacementResults);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return null;
        }, ct);
    }

    private async Task<ActionResult?> MergeResultsAsync(OtherExamBatch batch, IReadOnlyList<OtherExamResultRequest> inputs, CancellationToken ct)
    {
        var numbers = inputs.Select(x => x.StudentNumber.Trim()).ToList();
        if (numbers.Count != numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count()) return ValidationProblem(SharedResourceText.Get("OtherExams.Messages.DuplicateStudentInImport"));
        var studentRows = await db.Students.Where(x => numbers.Contains(x.StudentNumber)).ToListAsync(ct);
        var students = studentRows.ToDictionary(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase);
        if (students.Count != numbers.Count) return ValidationProblem(SharedResourceText.Get("OtherExams.Messages.UnknownStudentNumbers"));
        foreach (var item in inputs)
        {
            var error = ValidateResult(batch, item.Score, item.Level, item.IsPassed, item.Notes);
            if (error is not null) return ValidationProblem(error);
        }

        var existing = batch.Results.ToDictionary(x => x.StudentId);
        var newStudentIds = students.Values.Where(x => !existing.ContainsKey(x.Id)).Select(x => x.Id).ToList();
        var beforeCount = await db.OtherExamResults.AsNoTracking()
            .Where(x => x.OtherExamBatchId != batch.Id && newStudentIds.Contains(x.StudentId) &&
                (x.OtherExamBatch!.ExamCode == batch.ExamCode || (x.OtherExamBatch.ExamCode == null && batch.ExamCode == null && x.OtherExamBatch.Name == batch.Name)) &&
                (x.OtherExamBatch.ExamDate < batch.ExamDate || (x.OtherExamBatch.ExamDate == batch.ExamDate && x.OtherExamBatch.CreatedAt < batch.CreatedAt)))
            .GroupBy(x => x.StudentId).Select(x => new { StudentId = x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.StudentId, x => x.Count, ct);

        return await db.ExecuteInRetriableTransactionAsync<ActionResult?>(async transaction =>
        {
            foreach (var item in inputs)
            {
                var student = students[item.StudentNumber.Trim()];
                if (existing.TryGetValue(student.Id, out var result))
                {
                    result.Score = item.Score;
                    result.Level = Normalize(item.Level);
                    result.IsPassed = item.IsPassed;
                    result.Notes = Normalize(item.Notes);
                    continue;
                }
                db.OtherExamResults.Add(new OtherExamResult
                {
                    OtherExamBatchId = batch.Id, StudentId = student.Id,
                    AttemptNumber = beforeCount.GetValueOrDefault(student.Id) + 1,
                    Score = item.Score, Level = Normalize(item.Level), IsPassed = item.IsPassed, Notes = Normalize(item.Notes)
                });
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return null;
        }, ct);
    }

    private static string[] HeadersFor(OtherExamBatch batch) => batch.MetricKind switch
    {
        OtherExamMetricKind.Score => ["学号", "成绩", "备注"],
        OtherExamMetricKind.Level => ["学号", "等级", "备注"],
        _ => ["学号", "是否合格", "备注"]
    };
    private static decimal? ParseScore(ExcelRow row, OtherExamBatch batch, List<string> errors)
    {
        if (decimal.TryParse(row["成绩"], NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value >= 0 && value <= batch.MaxScore) return value;
        errors.Add(SharedResourceText.Get("OtherExams.Import.ScoreOutOfRange", row.RowNumber, batch.MaxScore)); return null;
    }
    private static bool? ParsePass(string value, int row, List<string> errors)
    {
        if (value is "合格" or "是" or "通过" or "true" or "True") return true;
        if (value is "不合格" or "否" or "未通过" or "false" or "False") return false;
        errors.Add(SharedResourceText.Get("OtherExams.Import.InvalidPassFail", row)); return null;
    }
    private static string? ValidateDefinition(OtherExamMetricKind kind, decimal? max, string? levels) => kind switch
    {
        OtherExamMetricKind.Score when !max.HasValue || max <= 0 => "分数制必须填写大于 0 的满分。",
        OtherExamMetricKind.Level when string.IsNullOrWhiteSpace(levels) => "等级制必须填写等级选项。",
        _ => null
    };
    private static string? ValidateResult(OtherExamBatch b, decimal? score, string? level, bool? pass, string? notes)
    {
        if (Normalize(notes)?.Length > 500) return SharedResourceText.Get("OtherExams.Messages.NotesLength");
        return b.MetricKind switch
        {
            OtherExamMetricKind.Score when !score.HasValue || score < 0 || score > b.MaxScore => "分数必须在 0 到满分之间。",
            OtherExamMetricKind.Score when decimal.Round(score.Value, 2) != score.Value => "分数最多保留两位小数。",
            OtherExamMetricKind.Level when string.IsNullOrWhiteSpace(level) => "等级制必须填写等级。",
            OtherExamMetricKind.Level when Normalize(level)!.Length > 50 => "等级不能超过 50 个字符。",
            OtherExamMetricKind.Level when !(b.LevelOptions ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(Normalize(level)!, StringComparer.Ordinal) => "等级必须从该考试场次配置的等级选项中选择。",
            OtherExamMetricKind.PassFail when !pass.HasValue => "合格/不合格考试必须填写结果。",
            _ => null
        };
    }
    private static int Rank(OtherExamMetricKind kind, decimal? score, string? level, bool? pass, string? options)
    {
        if (kind == OtherExamMetricKind.Score) return (int)((score ?? -1) * 1000);
        if (kind == OtherExamMetricKind.PassFail) return pass == true ? 1 : 0;
        var levels = (options ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var index = Array.IndexOf(levels, level ?? "");
        return index >= 0 ? levels.Length - index : -1;
    }
    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50)) ModelState.AddModelError("file", error);
        return ValidationProblem(ModelState);
    }
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ConflictObjectResult ConflictProblem(string message) => new(new ProblemDetails { Status = 409, Detail = message });
}

public sealed record CreateOtherExamRequest([Required] string ExamCode, [Required] string Name, DateOnly ExamDate, OtherExamMetricKind MetricKind, decimal? MaxScore, string? LevelOptions, string? Organizer);
public sealed record ReplaceOtherExamResultsRequest(List<OtherExamResultRequest> Results);
public sealed record OtherExamResultRequest([Required] string StudentNumber, decimal? Score, string? Level, bool? IsPassed, string? Notes);
public sealed record OtherExamBatchCursor(DateOnly ExamDate, DateTime CreatedAt, Guid Id);
public sealed record OtherExamResultCursor(string StudentNumber, Guid Id);
