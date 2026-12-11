using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Academic;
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
[Route("api/physical-fitness")]
public sealed class PhysicalFitnessController(AppDbContext db, ICurrentUserDataScope scope) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.PhysicalEducationAdmin;
    private const string Viewers = Managers + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;
    private static readonly string[] ImportHeaders =
    [
        "学号", "状态", "年级", "身高(cm)", "体重(kg)", "肺活量(ml)", "50米跑(秒)",
        "坐位体前屈(cm)", "立定跳远(cm)", "引体向上/仰卧起坐(次)", "1000米/800米跑(秒)", "特殊情况原因", "备注"
    ];

    [HttpGet("batches")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetBatches(
        string? keyword = null,
        PhysicalTestBatchStatus? status = null,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<PhysicalTestBatchCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get("PhysicalFitness.Messages.InvalidCursor"));
        var source = db.PhysicalTestBatches.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.Name.Contains(keyword) || x.AcademicYear.Contains(keyword));
        }
        if (status.HasValue) source = source.Where(x => x.Status == status.Value);
        var total = await source.CountAsync(ct);
        if (after is not null)
        {
            source = source.Where(x => x.TestDate < after.TestDate ||
                x.TestDate == after.TestDate && x.Id.CompareTo(after.Id) < 0);
        }
        var accessibleStudents = ApplyStudentScope(db.Students.AsNoTracking());
        var rows = await source.OrderByDescending(x => x.TestDate).ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Id, x.Name, x.AcademicYear, x.TestDate, x.StandardVersion, x.Status,
                x.PublicationCount, x.PublishedAt,
                RecordCount = x.Records.Count(r => accessibleStudents.Any(s => s.Id == r.StudentId)),
                NormalCount = x.Records.Count(r => r.Status == PhysicalTestRecordStatus.Normal && accessibleStudents.Any(s => s.Id == r.StudentId)),
                ExemptCount = x.Records.Count(r => r.Status == PhysicalTestRecordStatus.Exempt && accessibleStudents.Any(s => s.Id == r.StudentId))
            }).ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).Cast<object>().ToList();
        var last = rows.Take(pageSize).LastOrDefault();
        return Ok(new CursorPagedResult<object>(items,
            hasMore && last is not null ? CursorToken.Encode(new PhysicalTestBatchCursor(last.TestDate, last.Id)) : null,
            hasMore, pageSize, total));
    }

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBatch(CreatePhysicalTestBatchRequest request, CancellationToken ct)
    {
        var name = Normalize(request.Name);
        var academicYear = Normalize(request.AcademicYear);
        if (name is null || name.Length > 150) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Batch.NameRequired"));
        if (!TryParseAcademicYear(academicYear, out _)) return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.InvalidAcademicYear"));
        if (await db.PhysicalTestBatches.AnyAsync(x => x.AcademicYear == academicYear && x.Name == name, ct))
            return ConflictProblem(SharedResourceText.Get("PhysicalFitness.Messages.BatchNameExists"));
        var batch = new PhysicalTestBatch
        {
            Name = name,
            AcademicYear = academicYear!,
            TestDate = request.TestDate,
            StandardVersion = PhysicalFitnessScoringService.StandardVersion
        };
        db.PhysicalTestBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetRecords), new { id = batch.Id }, new { batch.Id });
    }

    [HttpGet("batches/{id:guid}/records")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetRecords(
        Guid id,
        string? keyword = null,
        PhysicalTestRecordStatus? status = null,
        PhysicalTestGrade? grade = null,
        int? studentGrade = null,
        Guid? collegeId = null,
        Guid? majorId = null,
        Guid? administrativeClassId = null,
        bool attentionOnly = false,
        string? cursor = null,
        int pageSize = 30,
        CancellationToken ct = default)
    {
        var batch = await db.PhysicalTestBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<PhysicalTestRecordCursor>(cursor, out var after)) return BadRequest(SharedResourceText.Get("PhysicalFitness.Messages.InvalidCursor"));
        var students = ApplyStudentScope(db.Students.AsNoTracking());
        var batchRecords = from record in db.PhysicalTestRecords.AsNoTracking()
                           join student in students on record.StudentId equals student.Id
                           where record.PhysicalTestBatchId == id
                           select new { record, student };
        var statusDistribution = await batchRecords
            .GroupBy(x => x.record.Status)
            .Select(x => new { Status = x.Key, Count = x.Count() })
            .ToListAsync(ct);
        var gradeDistribution = await batchRecords
            .Where(x => x.record.Status == PhysicalTestRecordStatus.Normal && x.record.Grade.HasValue)
            .GroupBy(x => x.record.Grade!.Value)
            .Select(x => new { Grade = x.Key, Count = x.Count() })
            .ToListAsync(ct);
        var scoreSummary = await batchRecords
            .Where(x => x.record.Status == PhysicalTestRecordStatus.Normal && x.record.TotalScore.HasValue)
            .GroupBy(_ => 1)
            .Select(x => new
            {
                Count = x.Count(),
                AverageScore = x.Average(item => (double)item.record.TotalScore!.Value),
                HighestScore = x.Max(item => item.record.TotalScore!.Value),
                PassCount = x.Count(item => item.record.Grade != PhysicalTestGrade.Fail)
            })
            .FirstOrDefaultAsync(ct);

        var source = batchRecords;
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.student.StudentNumber.Contains(keyword) || x.student.Name.Contains(keyword));
        }
        if (status.HasValue) source = source.Where(x => x.record.Status == status.Value);
        if (grade.HasValue)
            source = source.Where(x => x.record.Status == PhysicalTestRecordStatus.Normal && x.record.Grade == grade.Value);
        if (studentGrade.HasValue) source = source.Where(x => x.student.AdministrativeClass!.Grade == studentGrade.Value);
        if (collegeId.HasValue) source = source.Where(x => x.student.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.student.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) source = source.Where(x => x.student.AdministrativeClassId == administrativeClassId.Value);
        if (attentionOnly)
            source = source.Where(x => x.record.Status != PhysicalTestRecordStatus.Normal || x.record.Grade == PhysicalTestGrade.Fail);
        var total = await source.CountAsync(ct);
        if (after is not null)
            source = source.Where(x => string.Compare(x.student.StudentNumber, after.StudentNumber) > 0 ||
                x.student.StudentNumber == after.StudentNumber && x.record.Id.CompareTo(after.Id) > 0);
        var rows = await source.OrderBy(x => x.student.StudentNumber).ThenBy(x => x.record.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.record.Id, x.record.StudentId, x.student.StudentNumber, x.student.Name,
                Gender = x.student.Gender,
                CollegeName = x.student.AdministrativeClass!.Major!.College!.Name,
                ClassName = x.student.AdministrativeClass.Name,
                x.record.GradeLevel, x.record.Status, x.record.SpecialReason,
                x.record.StandardScore, x.record.BonusScore, x.record.TotalScore,
                x.record.Grade, x.record.CalculatedAt, x.record.Notes,
                Items = x.record.Items.OrderBy(item => item.ItemCode).Select(item => new
                {
                    item.ItemCode, item.Value, item.Unit, item.Score,
                    item.BonusScore, item.Weight, item.WeightedScore
                }).ToList()
            }).ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).Cast<object>().ToList();
        var last = rows.Take(pageSize).LastOrDefault();
        return Ok(new
        {
            Batch = new { batch.Id, batch.Name, batch.AcademicYear, batch.TestDate, batch.StandardVersion, batch.Status, batch.PublicationCount, batch.PublishedAt },
            Summary = new
            {
                TotalCount = statusDistribution.Sum(x => x.Count),
                ScoredCount = scoreSummary?.Count ?? 0,
                AverageScore = scoreSummary is null ? (decimal?)null : Math.Round((decimal)scoreSummary.AverageScore, 1),
                HighestScore = scoreSummary?.HighestScore,
                PassCount = scoreSummary?.PassCount ?? 0,
                PassRate = scoreSummary is null || scoreSummary.Count == 0
                    ? (decimal?)null
                    : Math.Round(scoreSummary.PassCount * 100m / scoreSummary.Count, 1),
                StatusDistribution = statusDistribution.OrderBy(x => x.Status),
                GradeDistribution = gradeDistribution.OrderBy(x => x.Grade)
            },
            Page = new CursorPagedResult<object>(items,
                hasMore && last is not null ? CursorToken.Encode(new PhysicalTestRecordCursor(last.StudentNumber, last.Id)) : null,
                hasMore, pageSize, total)
        });
    }

    [HttpGet("batches/{id:guid}/record-filter-options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetRecordFilterOptions(Guid id, CancellationToken ct)
    {
        if (!await db.PhysicalTestBatches.AsNoTracking().AnyAsync(x => x.Id == id, ct)) return NotFound();
        var students = ApplyStudentScope(db.Students.AsNoTracking())
            .Where(student => db.PhysicalTestRecords.Any(record => record.PhysicalTestBatchId == id && record.StudentId == student.Id));
        return Ok(new
        {
            Grades = await students.Select(x => x.AdministrativeClass!.Grade).Distinct().OrderByDescending(x => x).ToListAsync(ct),
            Colleges = await students.Select(x => new { Id = x.AdministrativeClass!.Major!.CollegeId, x.AdministrativeClass.Major.College!.Name }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Majors = await students.Select(x => new { Id = x.AdministrativeClass!.MajorId, x.AdministrativeClass.Major!.Name, x.AdministrativeClass.Major.CollegeId }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Classes = await students.Select(x => new { Id = x.AdministrativeClassId, x.AdministrativeClass!.Name, x.AdministrativeClass.Grade, x.AdministrativeClass.MajorId }).Distinct().OrderByDescending(x => x.Grade).ThenBy(x => x.Name).ToListAsync(ct)
        });
    }

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Cohort", "College", "Major", "AdministrativeClass", "UniversityYear", "FitnessStatus",
        "StandardScore", "BonusScore", "CompositeScore", "ResultGrade", "SpecialReason", "Notes");

    [HttpGet("export-columns")]
    [Authorize(Roles = Managers)]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportRecords(
        Guid id, string? keyword = null, PhysicalTestRecordStatus? status = null,
        PhysicalTestGrade? grade = null, int? studentGrade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null, bool attentionOnly = false,
        CancellationToken ct = default, string? columns = null, string? format = null)
    {
        var batch = await db.PhysicalTestBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var students = ApplyStudentScope(db.Students.AsNoTracking());
        var source = from record in db.PhysicalTestRecords.AsNoTracking()
                     join student in students on record.StudentId equals student.Id
                     where record.PhysicalTestBatchId == id
                     select new { record, student };
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            source = source.Where(x => x.student.StudentNumber.Contains(term) || x.student.Name.Contains(term));
        }
        if (status.HasValue) source = source.Where(x => x.record.Status == status.Value);
        if (grade.HasValue) source = source.Where(x => x.record.Status == PhysicalTestRecordStatus.Normal && x.record.Grade == grade.Value);
        if (studentGrade.HasValue) source = source.Where(x => x.student.AdministrativeClass!.Grade == studentGrade.Value);
        if (collegeId.HasValue) source = source.Where(x => x.student.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.student.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) source = source.Where(x => x.student.AdministrativeClassId == administrativeClassId.Value);
        if (attentionOnly) source = source.Where(x => x.record.Status != PhysicalTestRecordStatus.Normal || x.record.Grade == PhysicalTestGrade.Fail);
        var data = await source.OrderBy(x => x.student.StudentNumber).Select(x => new
        {
            x.student.StudentNumber, x.student.Name,
            College = x.student.AdministrativeClass!.Major!.College!.Name,
            Major = x.student.AdministrativeClass.Major.Name,
            Class = x.student.AdministrativeClass.Name,
            StudentGrade = x.student.AdministrativeClass.Grade,
            x.record.GradeLevel, x.record.Status, x.record.StandardScore, x.record.BonusScore,
            x.record.TotalScore, x.record.Grade, x.record.SpecialReason, x.record.Notes
        }).ToListAsync(ct);
        var rows = data.Select(x => (IReadOnlyList<object?>)
            [x.StudentNumber, x.Name, x.StudentGrade, x.College, x.Major, x.Class, x.GradeLevel,
             x.Status.ToString(), x.StandardScore, x.BonusScore, x.TotalScore, x.Grade?.ToString(),
             x.SpecialReason, x.Notes]).ToList();
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.FitnessResults"), ExportHeaders, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.FitnessResults"),
            ExportHeaders,
            rows, [SharedResourceText.Get("Exports.Notes.PermittedAcrossPages")]);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.FitnessResults"), ".xlsx", batch.AcademicYear, batch.Name));
    }

    [HttpGet("students/lookup")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> LookupStudent([Required] string studentNumber, CancellationToken ct)
    {
        studentNumber = studentNumber.Trim();
        var student = await ApplyStudentScope(db.Students.AsNoTracking())
            .Where(x => x.StudentNumber == studentNumber)
            .Select(x => new
            {
                x.Id, x.StudentNumber, x.Name, x.Gender, x.EnrollmentYear,
                CollegeName = x.AdministrativeClass!.Major!.College!.Name,
                ClassName = x.AdministrativeClass.Name
            }).FirstOrDefaultAsync(ct);
        return student is null ? NotFound() : Ok(student);
    }

    [HttpPut("batches/{id:guid}/records")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpsertRecords(Guid id, UpsertPhysicalTestRecordsRequest request, CancellationToken ct)
    {
        var batch = await db.PhysicalTestBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (request.Records.Count == 0) return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.RecordRequired"));
        if (request.Records.Count > 2000) return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.RecordBatchTooLarge"));
        var error = await UpsertRecordsAsync(batch, request.Records, ct);
        return error ?? Ok(new { updated = request.Records.Count });
    }

    [HttpDelete("records/{recordId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeleteRecord(Guid recordId, CancellationToken ct)
    {
        var record = await db.PhysicalTestRecords.FirstOrDefaultAsync(x => x.Id == recordId, ct);
        if (record is null) return NotFound();
        var batch = await db.PhysicalTestBatches.FindAsync([record.PhysicalTestBatchId], ct);
        if (batch is null) return NotFound();
        db.PhysicalTestRecords.Remove(record);
        batch.Status = PhysicalTestBatchStatus.Draft;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("batches/{id:guid}/template")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> Template(Guid id, CancellationToken ct)
    {
        var batch = await db.PhysicalTestBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var bytes = ExcelWorkbookHelper.Create("体测数据", ImportHeaders, [],
        [
            "状态可填：正常、缺测、缓测、免测；留空按正常处理。",
            "正常记录必须填写全部测试数值；男生力量项目为引体向上、耐力项目为 1000 米，女生分别为 1 分钟仰卧起坐和 800 米。",
            "耐力跑统一填写总秒数，例如 3 分 42 秒填写 222。年级留空时按学年与入学年份自动计算。",
            $"本批次按照《{batch.StandardVersion}》自动计分。"
        ], validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Template("体测数据", ".xlsx", batch.AcademicYear));
    }

    [HttpPost("batches/{id:guid}/import")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("physical-fitness", "batch", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> Import(Guid id, IFormFile file, CancellationToken ct)
    {
        var batch = await db.PhysicalTestBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, ImportHeaders, ct); }
        catch (InvalidDataException exception) { return ValidationProblem(exception.Message); }
        if (rows.Count == 0) return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.NoImportData"));
        var errors = new List<string>();
        var records = new List<PhysicalTestRecordRequest>();
        foreach (var row in rows)
        {
            var status = ParseStatus(row["状态"], row.RowNumber, errors);
            var gradeLevel = ParseOptionalInt(row["年级"], "年级", row.RowNumber, errors);
            records.Add(new PhysicalTestRecordRequest(
                row["学号"], status, gradeLevel,
                ParseOptionalDecimal(row["身高(cm)"], "身高", row.RowNumber, errors),
                ParseOptionalDecimal(row["体重(kg)"], "体重", row.RowNumber, errors),
                ParseOptionalDecimal(row["肺活量(ml)"], "肺活量", row.RowNumber, errors),
                ParseOptionalDecimal(row["50米跑(秒)"], "50 米跑", row.RowNumber, errors),
                ParseOptionalDecimal(row["坐位体前屈(cm)"], "坐位体前屈", row.RowNumber, errors),
                ParseOptionalDecimal(row["立定跳远(cm)"], "立定跳远", row.RowNumber, errors),
                ParseOptionalDecimal(row["引体向上/仰卧起坐(次)"], "力量项目", row.RowNumber, errors),
                ParseOptionalDecimal(row["1000米/800米跑(秒)"], "耐力跑", row.RowNumber, errors),
                Normalize(row["特殊情况原因"]), Normalize(row["备注"])));
        }
        if (errors.Count > 0) return ImportValidationProblem(errors);
        var error = await UpsertRecordsAsync(batch, records, ct);
        return error ?? Ok(new { updated = records.Count });
    }

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken ct)
    {
        var batch = await db.PhysicalTestBatches.Include(x => x.Records).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (batch.Records.Count == 0) return ConflictProblem(SharedResourceText.Get("PhysicalFitness.Messages.NoRecordsToPublish"));
        if (batch.Records.Any(x => x.Status == PhysicalTestRecordStatus.Normal && !x.TotalScore.HasValue))
            return ConflictProblem(SharedResourceText.Get("PhysicalFitness.Messages.UnscoredRecords"));
        batch.Status = PhysicalTestBatchStatus.Published;
        batch.PublicationCount++;
        batch.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(new { batch.PublicationCount, batch.PublishedAt });
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct)
    {
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"));
        var records = await db.PhysicalTestRecords.AsNoTracking()
            .Where(x => x.StudentId == studentId && x.PhysicalTestBatch!.Status == PhysicalTestBatchStatus.Published)
            .OrderByDescending(x => x.PhysicalTestBatch!.TestDate)
            .Select(x => new
            {
                x.Id, x.PhysicalTestBatchId, BatchName = x.PhysicalTestBatch!.Name,
                x.PhysicalTestBatch.AcademicYear, x.PhysicalTestBatch.TestDate,
                x.PhysicalTestBatch.StandardVersion, x.Status, x.GradeLevel,
                x.SpecialReason, x.StandardScore, x.BonusScore, x.TotalScore, x.Grade, x.Notes,
                Items = x.Items.OrderBy(item => item.ItemCode).Select(item => new
                {
                    item.ItemCode, item.Value, item.Unit, item.Score,
                    item.BonusScore, item.Weight, item.WeightedScore
                }).ToList()
            }).ToListAsync(ct);
        return Ok(new { Records = records });
    }

    private async Task<ActionResult?> UpsertRecordsAsync(
        PhysicalTestBatch batch,
        IReadOnlyList<PhysicalTestRecordRequest> inputs,
        CancellationToken ct)
    {
        var numbers = inputs.Select(x => x.StudentNumber.Trim()).ToList();
        if (numbers.Any(string.IsNullOrWhiteSpace)) return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.StudentNumberRequired"));
        if (numbers.Count != numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.DuplicateStudentNumber"));
        var students = await ApplyStudentScope(db.Students)
            .Where(x => numbers.Contains(x.StudentNumber))
            .ToDictionaryAsync(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase, ct);
        if (students.Count != numbers.Count) return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.StudentNumberUnavailable"));
        if (!TryParseAcademicYear(batch.AcademicYear, out var academicYearStart))
            return ConflictProblem(SharedResourceText.Get("PhysicalFitness.Messages.GradeYearUnavailable"));

        var existing = await db.PhysicalTestRecords
            .Where(x => x.PhysicalTestBatchId == batch.Id && students.Values.Select(s => s.Id).Contains(x.StudentId))
            .ToDictionaryAsync(x => x.StudentId, ct);
        var prepared = new List<(PhysicalTestRecordRequest Input, Student Student, int GradeLevel, PhysicalFitnessScoreResult? Score)>();
        foreach (var input in inputs)
        {
            var student = students[input.StudentNumber.Trim()];
            var gradeLevel = input.GradeLevel ?? academicYearStart - student.EnrollmentYear + 1;
            if (gradeLevel is < 1 or > 4) return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.GradeOutOfRange", student.StudentNumber));
            if (!Enum.IsDefined(input.Status)) return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.InvalidStudentStatus", student.StudentNumber));
            if (Normalize(input.Notes)?.Length > 500 || Normalize(input.SpecialReason)?.Length > 500)
                return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.ReasonOrNotesTooLong", student.StudentNumber));
            PhysicalFitnessScoreResult? score = null;
            if (input.Status == PhysicalTestRecordStatus.Normal)
            {
                if (input.HeightCm is null || input.WeightKg is null || input.VitalCapacityMl is null ||
                    input.Sprint50MSeconds is null || input.SitAndReachCm is null || input.StandingLongJumpCm is null ||
                    input.StrengthCount is null || input.EnduranceRunSeconds is null)
                    return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.AllFitnessResultsRequired", student.StudentNumber));
                try
                {
                    score = PhysicalFitnessScoringService.Calculate(student.Gender, gradeLevel,
                        new PhysicalFitnessMeasurements(input.HeightCm.Value, input.WeightKg.Value,
                            input.VitalCapacityMl.Value, input.Sprint50MSeconds.Value,
                            input.SitAndReachCm.Value, input.StandingLongJumpCm.Value,
                            input.StrengthCount.Value, input.EnduranceRunSeconds.Value));
                }
                catch (ArgumentException exception)
                {
                    return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.StudentValidationDetail", student.StudentNumber, exception.Message));
                }
            }
            else if (input.Status is PhysicalTestRecordStatus.Deferred or PhysicalTestRecordStatus.Exempt &&
                     string.IsNullOrWhiteSpace(input.SpecialReason))
            {
                return ValidationProblem(SharedResourceText.Get("PhysicalFitness.Messages.DeferredOrExemptReasonRequired", student.StudentNumber));
            }
            prepared.Add((input, student, gradeLevel, score));
        }

        return await db.ExecuteInRetriableTransactionAsync<ActionResult?>(async transaction =>
        {
            var existingRecordIds = existing.Values.Select(x => x.Id).ToList();
            if (existingRecordIds.Count > 0)
            {
                await db.PhysicalTestItemResults
                    .Where(x => existingRecordIds.Contains(x.PhysicalTestRecordId))
                    .ExecuteDeleteAsync(ct);
                var trackedOldItems = db.ChangeTracker.Entries<PhysicalTestItemResult>()
                    .Where(x => existingRecordIds.Contains(x.Entity.PhysicalTestRecordId))
                    .ToList();
                foreach (var record in existing.Values) record.Items.Clear();
                foreach (var entry in trackedOldItems) entry.State = EntityState.Detached;
            }
            foreach (var item in prepared)
            {
                if (!existing.TryGetValue(item.Student.Id, out var record))
                {
                    record = new PhysicalTestRecord { PhysicalTestBatchId = batch.Id, StudentId = item.Student.Id };
                    db.PhysicalTestRecords.Add(record);
                }
                record.GradeLevel = item.GradeLevel;
                record.Status = item.Input.Status;
                record.SpecialReason = Normalize(item.Input.SpecialReason);
                record.Notes = Normalize(item.Input.Notes);
                record.StandardScore = item.Score?.StandardScore;
                record.BonusScore = item.Score?.BonusScore;
                record.TotalScore = item.Score?.TotalScore;
                record.Grade = item.Score?.Grade;
                record.CalculatedAt = item.Score is null ? null : DateTime.UtcNow;
                if (item.Score is not null)
                {
                    foreach (var scoreItem in item.Score.Items)
                    {
                        db.PhysicalTestItemResults.Add(new PhysicalTestItemResult
                        {
                            PhysicalTestRecordId = record.Id,
                            ItemCode = scoreItem.ItemCode,
                            Value = scoreItem.Value,
                            Unit = scoreItem.Unit,
                            Score = scoreItem.Score,
                            BonusScore = scoreItem.BonusScore,
                            Weight = scoreItem.Weight,
                            WeightedScore = scoreItem.WeightedScore
                        });
                    }
                }
            }
            batch.Status = PhysicalTestBatchStatus.Draft;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return null;
        }, ct);
    }

    private IQueryable<Student> ApplyStudentScope(IQueryable<Student> source)
    {
        var current = scope.Current;
        if (current.IsInRole(SystemRoles.PhysicalEducationAdmin) || current.Scope == DataScope.All) return source;
        if (current.Scope == DataScope.College)
            return source.Where(x => x.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
        if (current.Scope == DataScope.Class)
            return source.Where(x => x.AdministrativeClass!.CounselorUserId == current.UserId);
        return source.Where(x => x.UserId == current.UserId);
    }

    private static bool TryParseAcademicYear(string? value, out int start)
    {
        start = 0;
        var match = Regex.Match(value ?? "", @"^(\d{4})-(\d{4})$");
        return match.Success && int.TryParse(match.Groups[1].Value, out start) &&
            int.TryParse(match.Groups[2].Value, out var end) && end == start + 1;
    }

    private static PhysicalTestRecordStatus ParseStatus(string value, int row, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim() == "正常") return PhysicalTestRecordStatus.Normal;
        if (value.Trim() == "缺测") return PhysicalTestRecordStatus.Missing;
        if (value.Trim() == "缓测") return PhysicalTestRecordStatus.Deferred;
        if (value.Trim() == "免测") return PhysicalTestRecordStatus.Exempt;
        errors.Add(SharedResourceText.Get("PhysicalFitness.Import.InvalidStatus", row));
        return PhysicalTestRecordStatus.Normal;
    }

    private static decimal? ParseOptionalDecimal(string value, string field, int row, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result)) return result;
        errors.Add(SharedResourceText.Get("PhysicalFitness.Import.NumberRequired", row, field));
        return null;
    }

    private static int? ParseOptionalInt(string value, string field, int row, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)) return result;
        errors.Add(SharedResourceText.Get("PhysicalFitness.Import.IntegerRequired", row, field));
        return null;
    }

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50)) ModelState.AddModelError("file", error);
        return ValidationProblem(ModelState);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ConflictObjectResult ConflictProblem(string message) => new(new ProblemDetails { Status = 409, Detail = message });
}

public sealed record CreatePhysicalTestBatchRequest([Required] string Name, [Required] string AcademicYear, DateOnly TestDate);
public sealed record UpsertPhysicalTestRecordsRequest(List<PhysicalTestRecordRequest> Records);
public sealed record PhysicalTestRecordRequest(
    [Required] string StudentNumber,
    PhysicalTestRecordStatus Status,
    int? GradeLevel,
    decimal? HeightCm,
    decimal? WeightKg,
    decimal? VitalCapacityMl,
    decimal? Sprint50MSeconds,
    decimal? SitAndReachCm,
    decimal? StandingLongJumpCm,
    decimal? StrengthCount,
    decimal? EnduranceRunSeconds,
    string? SpecialReason,
    string? Notes);
public sealed record PhysicalTestBatchCursor(DateOnly TestDate, Guid Id);
public sealed record PhysicalTestRecordCursor(string StudentNumber, Guid Id);
