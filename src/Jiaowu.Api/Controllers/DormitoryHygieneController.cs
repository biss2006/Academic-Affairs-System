using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dormitory-hygiene")]
public sealed class DormitoryHygieneController(AppDbContext db, ICurrentUserDataScope scope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private static readonly IReadOnlyDictionary<string, string> DormitoryHygieneErrorKeys = new Dictionary<string, string>
    {
        ["批次名称不能为空且不能超过 150 个字符。"] = "DormitoryHygiene.Batch.NameRequired",
        ["检查人员不能超过 100 个字符。"] = "DormitoryHygiene.Batch.InspectorMaxLength",
        ["已发布的检查批次不能删除，可修改批次信息或成绩后重新发布。"] = "DormitoryHygiene.Batch.PublishedCannotDelete",
        ["单次应提交 1 到 2000 条宿舍成绩。"] = "DormitoryHygiene.Scores.CountRange",
        ["Excel 中没有可导入的宿舍成绩。"] = "DormitoryHygiene.Import.NoData",
        ["没有宿舍成绩，不能发布。"] = "DormitoryHygiene.Batch.NoScoresToPublish",
        ["请选择 1 到 500 个检查批次。"] = "DormitoryHygiene.Summary.BatchCountRange",
        ["所选学期不存在。"] = "DormitoryHygiene.Term.NotFound",
        ["只能选择目标学期日期范围内的已发布检查批次。"] = "DormitoryHygiene.Summary.PublishedBatchesInTermOnly",
        ["该学期已有正在排队或计算中的汇总任务，请等待任务完成。"] = "DormitoryHygiene.Summary.AlreadyRunning",
        ["当前账号未关联有效学生档案。"] = "DormitoryHygiene.StudentProfile.NotLinked",
        ["本次提交中宿舍不能重复。"] = "DormitoryHygiene.Scores.DuplicateRoom",
        ["存在不存在的宿舍，请刷新宿舍档案后重试。"] = "DormitoryHygiene.Scores.RoomNotFound",
        ["每个卫生分项必须在 0 到 20 分之间。"] = "DormitoryHygiene.Scores.Range",
        ["问题说明不能超过 1000 个字符，备注不能超过 500 个字符。"] = "DormitoryHygiene.Scores.TextLength",
    };

    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.DormitoryAdmin;
    private const string Viewers = Managers + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;
    private static readonly string[] ImportHeaders =
    [
        "宿舍楼", "房间号", "地面卫生", "床铺整洁", "物品摆放", "设施卫生", "安全规范", "是否违纪", "问题说明", "备注"
    ];

    [HttpGet("rooms")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetRooms(string? keyword = null, int page = 1, int pageSize = 30,
        CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var source = ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.DormitoryBuilding!.Name.Contains(keyword) || x.RoomNumber.Contains(keyword) ||
                x.Beds.Any(b => b.Occupancy != null &&
                    (b.Occupancy.Student!.StudentNumber.Contains(keyword) || b.Occupancy.Student.Name.Contains(keyword))));
        }
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.DormitoryBuilding!.Code).ThenBy(x => x.RoomNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id,
                BuildingName = x.DormitoryBuilding!.Name,
                x.RoomNumber,
                x.Floor,
                Capacity = x.Beds.Count(b => b.IsEnabled),
                OccupantCount = x.Beds.Count(b => b.Occupancy != null),
                x.Notes,
                Occupants = x.Beds.Where(b => b.Occupancy != null).OrderBy(b => b.BedNumber).Select(b => new
                {
                    b.Occupancy!.StudentId,
                    b.Occupancy.Student!.StudentNumber,
                    b.Occupancy.Student.Name,
                    BedNumber = b.BedNumber,
                    CollegeName = b.Occupancy.Student.AdministrativeClass!.Major!.College!.Name,
                    ClassName = b.Occupancy.Student.AdministrativeClass.Name
                }).ToList()
            }).ToListAsync(ct);
        return Ok(new { Items = items, Page = page, PageSize = pageSize, Total = total });
    }

    [HttpGet("batches")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetBatches(string? keyword = null, DormitoryHygieneBatchStatus? status = null,
        int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var rooms = ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var source = db.DormitoryHygieneBatches.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.Name.Contains(keyword) || (x.Inspector != null && x.Inspector.Contains(keyword)));
        }
        if (status.HasValue) source = source.Where(x => x.Status == status.Value);
        var total = await source.CountAsync(ct);
        var items = await source.OrderByDescending(x => x.InspectionDate).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.InspectionDate,
                x.Inspector,
                x.Status,
                x.PublicationCount,
                x.PublishedAt,
                ScoreCount = x.Scores.Count(s => rooms.Any(r => r.Id == s.DormitoryRoomId)),
                ViolationCount = x.Scores.Count(s => s.IsViolation && rooms.Any(r => r.Id == s.DormitoryRoomId)),
                AverageScore = x.Scores.Where(s => rooms.Any(r => r.Id == s.DormitoryRoomId))
                    .Select(s => (decimal?)s.TotalScore).Average()
            }).ToListAsync(ct);
        return Ok(new { Items = items, Page = page, PageSize = pageSize, Total = total });
    }

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBatch(CreateDormitoryHygieneBatchRequest request, CancellationToken ct)
    {
        var name = Normalize(request.Name);
        if (name is null || name.Length > 150) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Batch.NameRequired"));
        if (Normalize(request.Inspector)?.Length > 100) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Batch.InspectorMaxLength"));
        var batch = new DormitoryHygieneBatch { Name = name, InspectionDate = request.InspectionDate, Inspector = Normalize(request.Inspector) };
        db.DormitoryHygieneBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        return Ok(new { batch.Id });
    }

    [HttpPut("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateBatch(Guid id, CreateDormitoryHygieneBatchRequest request,
        CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var name = Normalize(request.Name);
        if (name is null || name.Length > 150) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Batch.NameRequired"));
        if (Normalize(request.Inspector)?.Length > 100) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Batch.InspectorMaxLength"));
        batch.Name = name;
        batch.InspectionDate = request.InspectionDate;
        batch.Inspector = Normalize(request.Inspector);
        await db.SaveChangesAsync(ct);
        return Ok(new { batch.Id, batch.Status });
    }

    [HttpDelete("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeleteBatch(Guid id, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches
            .Include(x => x.Scores)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (batch.Status == DormitoryHygieneBatchStatus.Published)
            return ConflictProblem(SharedResourceText.Get("DormitoryHygiene.Batch.PublishedCannotDelete"));
        var scoreCount = batch.Scores.Count;
        db.DormitoryHygieneBatches.Remove(batch);
        await db.SaveChangesAsync(ct);
        return Ok(new { DeletedScoreCount = scoreCount });
    }

    [HttpGet("batches/{id:guid}/scores")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetScores(Guid id, string? keyword = null, Guid? buildingId = null, int? floor = null,
        DormitoryHygieneGrade? grade = null, bool attentionOnly = false, int page = 1, int pageSize = 30,
        CancellationToken ct = default)
    {
        var batch = await db.DormitoryHygieneBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var rooms = ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var all = from score in db.DormitoryHygieneScores.AsNoTracking()
                  join room in rooms on score.DormitoryRoomId equals room.Id
                  where score.DormitoryHygieneBatchId == id
                  select new { score, room };
        var summary = await all.GroupBy(_ => 1).Select(x => new
        {
            TotalCount = x.Count(),
            AverageScore = Math.Round(x.Average(v => v.score.TotalScore), 1),
            ExcellentCount = x.Count(v => v.score.Grade == DormitoryHygieneGrade.Excellent),
            UnqualifiedCount = x.Count(v => v.score.Grade == DormitoryHygieneGrade.Unqualified),
            ViolationCount = x.Count(v => v.score.IsViolation)
        }).FirstOrDefaultAsync(ct);
        var source = all;
        if (buildingId.HasValue) source = source.Where(x => x.room.DormitoryBuildingId == buildingId.Value);
        if (floor.HasValue) source = source.Where(x => x.room.Floor == floor.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.room.DormitoryBuilding!.Name.Contains(keyword) || x.room.RoomNumber.Contains(keyword));
        }
        if (grade.HasValue) source = source.Where(x => x.score.Grade == grade.Value);
        if (attentionOnly) source = source.Where(x => x.score.Grade == DormitoryHygieneGrade.Unqualified ||
            x.score.IsViolation || x.score.Issues != null);
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.room.DormitoryBuilding!.Code).ThenBy(x => x.room.RoomNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.score.Id,
                x.score.DormitoryRoomId,
                x.room.DormitoryBuildingId,
                BuildingName = x.room.DormitoryBuilding!.Name,
                x.room.RoomNumber,
                x.room.Floor,
                OccupantCount = x.room.Beds.Count(b => b.Occupancy != null),
                x.score.FloorScore,
                x.score.BeddingScore,
                x.score.BelongingsScore,
                x.score.FacilitiesScore,
                x.score.SafetyScore,
                x.score.TotalScore,
                x.score.Grade,
                x.score.IsViolation,
                x.score.Issues,
                x.score.Notes
            }).ToListAsync(ct);
        return Ok(new
        {
            Batch = new { batch.Id, batch.Name, batch.InspectionDate, batch.Inspector, batch.Status, batch.PublicationCount, batch.PublishedAt },
            Summary = summary ?? new { TotalCount = 0, AverageScore = 0m, ExcellentCount = 0, UnqualifiedCount = 0, ViolationCount = 0 },
            Scores = new { Items = items, Page = page, PageSize = pageSize, Total = total }
        });
    }

    [HttpPut("batches/{id:guid}/scores")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpsertScores(Guid id, UpsertDormitoryHygieneScoresRequest request, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (request.Scores.Count == 0 || request.Scores.Count > 2000) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Scores.CountRange"));
        var error = await UpsertScoresAsync(batch, request.Scores, ct);
        return error ?? Ok(new { updated = request.Scores.Count });
    }

    [HttpGet("batches/{id:guid}/template")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadTemplate(Guid id, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var bytes = ExcelWorkbookHelper.Create("宿舍卫生成绩导入", ImportHeaders, [],
            ["每项满分 20 分，总分由系统自动计算。", "宿舍楼与房间号必须和宿舍档案完全一致。", "是否违纪填写“是”或“否”，留空按“否”处理。"], validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Template("宿舍卫生成绩", ".xlsx", batch.Name));
    }

    private static readonly string[] ExportHeaders = ["宿舍楼", "房间号", "楼层", .. ImportHeaders.Skip(2), "总分", "等级"];
    [HttpGet("export-columns")]
    [Authorize(Roles = Viewers)]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Viewers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(Guid id, CancellationToken ct,
        Guid? buildingId = null, int? floor = null, string? columns = null, string? format = null)
    {
        var batch = await db.DormitoryHygieneBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var rooms = ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var query = from score in db.DormitoryHygieneScores.AsNoTracking()
                    join room in rooms on score.DormitoryRoomId equals room.Id
                    where score.DormitoryHygieneBatchId == id
                    select new { score, room };
        if (buildingId.HasValue) query = query.Where(x => x.room.DormitoryBuildingId == buildingId.Value);
        if (floor.HasValue) query = query.Where(x => x.room.Floor == floor.Value);
        var data = await query.OrderBy(x => x.room.DormitoryBuilding!.Code).ThenBy(x => x.room.RoomNumber)
            .Select(x => new
            {
                BuildingName = x.room.DormitoryBuilding!.Name,
                x.room.RoomNumber,
                x.room.Floor,
                x.score.FloorScore,
                x.score.BeddingScore,
                x.score.BelongingsScore,
                x.score.FacilitiesScore,
                x.score.SafetyScore,
                x.score.TotalScore,
                x.score.Grade,
                x.score.IsViolation,
                x.score.Issues,
                x.score.Notes
            }).ToListAsync(ct);
        var headers = ExportHeaders;
        var rows = data.Select(x => (IReadOnlyList<object?>)
            [x.BuildingName, x.RoomNumber, x.Floor, x.FloorScore, x.BeddingScore, x.BelongingsScore,
             x.FacilitiesScore, x.SafetyScore, x.IsViolation ? "是" : "否", x.Issues, x.Notes,
             x.TotalScore, GradeName(x.Grade)]).ToList();
        if (columns is not null || format is not null)
            return TabularExport.Create(this, "宿舍卫生成绩", headers, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create("宿舍卫生成绩", headers, rows);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.DormitoryHygiene"), ".xlsx", batch.Name));
    }

    [HttpPost("batches/{id:guid}/import")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("dormitory-hygiene", "batch", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> Import(Guid id, IFormFile file, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, ImportHeaders, ct); }
        catch (InvalidDataException exception) { return ValidationProblem(exception.Message); }
        if (rows.Count == 0) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Import.NoData"));
        var errors = new List<string>();
        var buildings = rows.Select(x => x["宿舍楼"].Trim()).Distinct().ToList();
        var rooms = await db.DormitoryRooms.Include(x => x.DormitoryBuilding)
            .Where(x => buildings.Contains(x.DormitoryBuilding!.Name)).ToListAsync(ct);
        var roomMap = rooms.ToDictionary(x => $"{x.DormitoryBuilding!.Name}\n{x.RoomNumber}", StringComparer.OrdinalIgnoreCase);
        var inputs = new List<DormitoryHygieneScoreRequest>();
        foreach (var row in rows)
        {
            var key = $"{row["宿舍楼"].Trim()}\n{row["房间号"].Trim()}";
            if (!roomMap.TryGetValue(key, out var room)) { errors.Add(SharedResourceText.Get("DormitoryHygiene.Import.RoomNotFound", row.RowNumber)); continue; }
            inputs.Add(new DormitoryHygieneScoreRequest(room.Id,
                ParseScore(row["地面卫生"], "地面卫生", row.RowNumber, errors),
                ParseScore(row["床铺整洁"], "床铺整洁", row.RowNumber, errors),
                ParseScore(row["物品摆放"], "物品摆放", row.RowNumber, errors),
                ParseScore(row["设施卫生"], "设施卫生", row.RowNumber, errors),
                ParseScore(row["安全规范"], "安全规范", row.RowNumber, errors),
                Normalize(row["问题说明"]), Normalize(row["备注"]),
                ParseViolation(row["是否违纪"], row.RowNumber, errors)));
        }
        if (errors.Count > 0) return ImportValidationProblem(errors);
        var error = await UpsertScoresAsync(batch, inputs, ct);
        return error ?? Ok(new { imported = inputs.Count });
    }

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.Include(x => x.Scores).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (batch.Scores.Count == 0) return ConflictProblem(SharedResourceText.Get("DormitoryHygiene.Batch.NoScoresToPublish"));
        batch.Status = DormitoryHygieneBatchStatus.Published;
        batch.PublicationCount++;
        batch.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(new { batch.PublicationCount, batch.PublishedAt });
    }

    [HttpGet("calculations/options/{academicTermId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetCalculationOptions(Guid academicTermId, CancellationToken ct)
    {
        var term = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.Id == academicTermId)
            .Select(x => new { x.Id, x.Name, x.StartDate, x.EndDate, x.IsCurrent })
            .FirstOrDefaultAsync(ct);
        if (term is null) return NotFound();
        var batches = await db.DormitoryHygieneBatches.AsNoTracking()
            .Where(x => x.Status == DormitoryHygieneBatchStatus.Published &&
                        x.InspectionDate >= term.StartDate && x.InspectionDate <= term.EndDate)
            .OrderBy(x => x.InspectionDate).ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.InspectionDate,
                x.Inspector,
                ScoreCount = x.Scores.Count,
                AverageScore = x.Scores.Select(s => (decimal?)s.TotalScore).Average(),
                ViolationCount = x.Scores.Count(s => s.IsViolation)
            }).ToListAsync(ct);
        return Ok(new { Term = term, Batches = batches });
    }

    [HttpGet("calculations")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetCalculations(Guid? academicTermId = null, int page = 1, int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var source = db.DormitoryHygieneCalculations.AsNoTracking();
        if (academicTermId.HasValue) source = source.Where(x => x.AcademicTermId == academicTermId.Value);
        var total = await source.CountAsync(ct);
        var items = await source.OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.Status,
                x.SelectedBatchCount,
                x.StudentCount,
                x.StudentWithoutScoreCount,
                x.StartedAt,
                x.CompletedAt,
                x.ErrorMessage,
                x.CreatedAt,
                CreatedBy = x.CreatedByUser!.DisplayName,
                BatchNames = x.SelectedBatches.OrderBy(b => b.DormitoryHygieneBatch!.InspectionDate)
                    .Select(b => b.DormitoryHygieneBatch!.Name).ToList()
            }).ToListAsync(ct);
        return Ok(new { Items = items, Page = page, PageSize = pageSize, Total = total });
    }

    [HttpGet("calculations/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetCalculation(Guid id, string? keyword = null, int page = 1, int pageSize = 50,
        CancellationToken ct = default)
    {
        var calculation = await db.DormitoryHygieneCalculations.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.Status,
                x.SelectedBatchCount,
                x.StudentCount,
                x.StudentWithoutScoreCount,
                x.StartedAt,
                x.CompletedAt,
                x.ErrorMessage,
                x.CreatedAt,
                Batches = x.SelectedBatches.OrderBy(b => b.DormitoryHygieneBatch!.InspectionDate).Select(b => new
                {
                    b.DormitoryHygieneBatchId,
                    b.DormitoryHygieneBatch!.Name,
                    b.DormitoryHygieneBatch.InspectionDate
                }).ToList()
            }).FirstOrDefaultAsync(ct);
        if (calculation is null) return NotFound();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 200);
        var source = db.DormitoryHygieneStudentSummaries.AsNoTracking()
            .Where(x => x.DormitoryHygieneCalculationId == id);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.Student!.StudentNumber.Contains(keyword) || x.Student.Name.Contains(keyword));
        }
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.Student!.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                x.AverageScore,
                x.ExpectedBatchCount,
                x.IncludedScoreCount,
                x.MissingScoreCount,
                x.ViolationCount
            }).ToListAsync(ct);
        return Ok(new { Calculation = calculation, Results = new { Items = items, Page = page, PageSize = pageSize, Total = total } });
    }

    [HttpPost("calculations")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateCalculation(CreateDormitoryHygieneCalculationRequest request,
        CancellationToken ct)
    {
        var batchIds = request.BatchIds.Distinct().ToArray();
        if (batchIds.Length == 0 || batchIds.Length > 500)
            return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Summary.BatchCountRange"));
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.AcademicTermId, ct);
        if (term is null) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Term.NotFound"));
        var validBatchCount = await db.DormitoryHygieneBatches.CountAsync(x => batchIds.Contains(x.Id) &&
            x.Status == DormitoryHygieneBatchStatus.Published &&
            x.InspectionDate >= term.StartDate && x.InspectionDate <= term.EndDate, ct);
        if (validBatchCount != batchIds.Length)
            return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Summary.PublishedBatchesInTermOnly"));
        var unfinished = await db.DormitoryHygieneCalculations.AnyAsync(x => x.AcademicTermId == request.AcademicTermId &&
            (x.Status == DormitoryHygieneCalculationStatus.Queued || x.Status == DormitoryHygieneCalculationStatus.Running), ct);
        if (unfinished) return ConflictProblem(SharedResourceText.Get("DormitoryHygiene.Summary.AlreadyRunning"));

        var calculation = new DormitoryHygieneCalculation
        {
            AcademicTermId = request.AcademicTermId,
            CreatedByUserId = scope.Current.UserId,
            SelectedBatchCount = batchIds.Length
        };
        db.DormitoryHygieneCalculations.Add(calculation);
        db.DormitoryHygieneCalculationBatches.AddRange(batchIds.Select(batchId =>
            new DormitoryHygieneCalculationBatch
            {
                DormitoryHygieneCalculationId = calculation.Id,
                DormitoryHygieneBatchId = batchId
            }));
        db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
            BackgroundJobKind.DormitoryHygieneCalculation, calculation.Id));
        await db.SaveChangesAsync(ct);
        return Accepted(new { calculation.Id, calculation.Status, calculation.SelectedBatchCount });
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct)
    {
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return ConflictProblem(SharedResourceText.Get("DormitoryHygiene.StudentProfile.NotLinked"));
        var room = await db.DormitoryOccupancies.AsNoTracking().Where(x => x.StudentId == studentId)
            .Select(x => new
            {
                DormitoryBedId = x.DormitoryBedId,
                DormitoryRoomId = x.DormitoryBed!.DormitoryRoomId,
                BuildingName = x.DormitoryBed.DormitoryRoom!.DormitoryBuilding!.Name,
                x.DormitoryBed.DormitoryRoom.RoomNumber,
                x.DormitoryBed.BedNumber,
                x.CheckInDate,
                Capacity = x.DormitoryBed.DormitoryRoom.Beds.Count(b => b.IsEnabled),
                OccupantCount = x.DormitoryBed.DormitoryRoom.Beds.Count(b => b.Occupancy != null)
            }).FirstOrDefaultAsync(ct);
        var histories = await db.DormitoryStayHistories.AsNoTracking()
            .Include(x => x.ToBed)!.ThenInclude(x => x!.DormitoryRoom)!.ThenInclude(x => x!.DormitoryBuilding)
            .Where(x => x.StudentId == studentId)
            .OrderBy(x => x.EffectiveDate).ThenBy(x => x.OccurredAt).ToListAsync(ct);
        var stays = new List<StudentStayWindow>();
        StudentStayWindow? openStay = null;
        foreach (var history in histories)
        {
            var effectiveDate = history.EffectiveDate ?? DateOnly.FromDateTime(history.OccurredAt);
            if (openStay is not null)
            {
                openStay.EndDate = effectiveDate;
                openStay = null;
            }
            if (history.Action is DormitoryStayAction.CheckIn or DormitoryStayAction.Transfer && history.ToBed?.DormitoryRoom is not null)
            {
                openStay = new StudentStayWindow(history.ToBedId!.Value, history.ToBed.DormitoryRoomId,
                    history.ToBed.DormitoryRoom.DormitoryBuilding!.Name, history.ToBed.DormitoryRoom.RoomNumber,
                    history.ToBed.BedNumber, effectiveDate);
                stays.Add(openStay);
            }
        }
        if (room is not null && (openStay is null || openStay.BedId != room.DormitoryBedId))
            stays.Add(new StudentStayWindow(room.DormitoryBedId, room.DormitoryRoomId, room.BuildingName,
                room.RoomNumber, room.BedNumber, room.CheckInDate));
        if (stays.Count == 0) return Ok(new { Room = room, Scores = Array.Empty<object>() });
        var roomIds = stays.Select(x => x.RoomId).Distinct().ToArray();
        var scoreRows = await db.DormitoryHygieneScores.AsNoTracking()
            .Where(x => roomIds.Contains(x.DormitoryRoomId) && x.DormitoryHygieneBatch!.Status == DormitoryHygieneBatchStatus.Published)
            .Select(x => new
            {
                x.Id,
                x.DormitoryHygieneBatchId,
                BatchName = x.DormitoryHygieneBatch!.Name,
                x.DormitoryHygieneBatch.InspectionDate,
                x.DormitoryHygieneBatch.Inspector,
                x.DormitoryRoomId,
                x.FloorScore,
                x.BeddingScore,
                x.BelongingsScore,
                x.FacilitiesScore,
                x.SafetyScore,
                x.TotalScore,
                x.Grade,
                x.IsViolation,
                x.Issues,
                x.Notes
            }).ToListAsync(ct);
        var scores = scoreRows.Select(score => new
        {
            Score = score,
            Stay = stays.FirstOrDefault(stay => stay.RoomId == score.DormitoryRoomId &&
                score.InspectionDate >= stay.StartDate && (!stay.EndDate.HasValue || score.InspectionDate < stay.EndDate.Value))
        })
            .Where(x => x.Stay is not null).OrderByDescending(x => x.Score.InspectionDate)
            .Select(x => new
            {
                x.Score.Id,
                x.Score.DormitoryHygieneBatchId,
                x.Score.BatchName,
                x.Score.InspectionDate,
                x.Score.Inspector,
                BuildingName = x.Stay!.BuildingName,
                x.Stay.RoomNumber,
                x.Stay.BedNumber,
                x.Score.FloorScore,
                x.Score.BeddingScore,
                x.Score.BelongingsScore,
                x.Score.FacilitiesScore,
                x.Score.SafetyScore,
                x.Score.TotalScore,
                x.Score.Grade,
                x.Score.IsViolation,
                x.Score.Issues,
                x.Score.Notes
            }).ToList();
        return Ok(new { Room = room, Scores = scores });
    }

    private async Task<ActionResult?> UpsertScoresAsync(DormitoryHygieneBatch batch,
        IReadOnlyList<DormitoryHygieneScoreRequest> inputs, CancellationToken ct)
    {
        var roomIds = inputs.Select(x => x.DormitoryRoomId).ToList();
        if (roomIds.Count != roomIds.Distinct().Count()) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Scores.DuplicateRoom"));
        if (await db.DormitoryRooms.CountAsync(x => roomIds.Contains(x.Id), ct) != roomIds.Count)
            return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Scores.RoomNotFound"));
        foreach (var input in inputs)
        {
            if (new[] { input.FloorScore, input.BeddingScore, input.BelongingsScore, input.FacilitiesScore, input.SafetyScore }.Any(x => x is < 0 or > 20))
                return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Scores.Range"));
            if (Normalize(input.Issues)?.Length > 1000 || Normalize(input.Notes)?.Length > 500)
                return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Scores.TextLength"));
        }
        var existing = await db.DormitoryHygieneScores
            .Where(x => x.DormitoryHygieneBatchId == batch.Id && roomIds.Contains(x.DormitoryRoomId))
            .ToDictionaryAsync(x => x.DormitoryRoomId, ct);
        foreach (var input in inputs)
        {
            if (!existing.TryGetValue(input.DormitoryRoomId, out var score))
            {
                score = new DormitoryHygieneScore { DormitoryHygieneBatchId = batch.Id, DormitoryRoomId = input.DormitoryRoomId };
                db.DormitoryHygieneScores.Add(score);
            }
            score.FloorScore = input.FloorScore; score.BeddingScore = input.BeddingScore;
            score.BelongingsScore = input.BelongingsScore; score.FacilitiesScore = input.FacilitiesScore;
            score.SafetyScore = input.SafetyScore;
            score.TotalScore = input.FloorScore + input.BeddingScore + input.BelongingsScore + input.FacilitiesScore + input.SafetyScore;
            score.Grade = GradeFor(score.TotalScore); score.IsViolation = input.IsViolation;
            score.Issues = Normalize(input.Issues); score.Notes = Normalize(input.Notes);
        }
        await db.SaveChangesAsync(ct);
        return null;
    }

    private IQueryable<DormitoryRoom> ApplyRoomScope(IQueryable<DormitoryRoom> source)
    {
        var current = scope.Current;
        if (current.IsInRole(SystemRoles.DormitoryAdmin) || current.Scope == DataScope.All) return source;
        if (current.Scope == DataScope.College)
            return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId));
        if (current.Scope == DataScope.Class)
            return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.AdministrativeClass!.CounselorUserId == current.UserId));
        return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.UserId == current.UserId));
    }

    private static DormitoryHygieneGrade GradeFor(decimal score) => score switch
    { >= 90 => DormitoryHygieneGrade.Excellent, >= 80 => DormitoryHygieneGrade.Good, >= 60 => DormitoryHygieneGrade.Qualified, _ => DormitoryHygieneGrade.Unqualified };
    private static string GradeName(DormitoryHygieneGrade grade) => grade switch
    { DormitoryHygieneGrade.Excellent => "优秀", DormitoryHygieneGrade.Good => "良好", DormitoryHygieneGrade.Qualified => "合格", _ => "不合格" };
    private static decimal ParseScore(string value, string field, int row, List<string> errors)
    {
        if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var score) && score is >= 0 and <= 20) return score;
        errors.Add(SharedResourceText.Get("DormitoryHygiene.Import.ScoreOutOfRange", row, field)); return 0;
    }
    private static bool ParseViolation(string value, int row, List<string> errors)
    {
        var normalized = value.Trim();
        if (normalized is "" or "否" or "0" || normalized.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        if (normalized is "是" or "1" or "违纪" || normalized.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        errors.Add(SharedResourceText.Get("DormitoryHygiene.Import.InvalidViolationFlag", row));
        return false;
    }
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private string LocalizeDormitoryHygieneMessage(string detail) =>
        localizer is not null && DormitoryHygieneErrorKeys.TryGetValue(detail, out var key)
            ? SharedResourceText.Get(localizer, key)
            : detail;

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails { Status = 409, Detail = LocalizeDormitoryHygieneMessage(detail) });
    private ActionResult ValidationProblem(string detail) => BadRequest(new ValidationProblemDetails { Detail = LocalizeDormitoryHygieneMessage(detail) });
    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors) => BadRequest(new ValidationProblemDetails
    { Detail = string.Join("；", errors.Take(20)) + (errors.Count > 20 ? $"；另有 {errors.Count - 20} 项错误" : string.Empty) });

    private sealed class StudentStayWindow(Guid bedId, Guid roomId, string buildingName, string roomNumber,
        string bedNumber, DateOnly startDate)
    {
        public Guid BedId { get; } = bedId;
        public Guid RoomId { get; } = roomId;
        public string BuildingName { get; } = buildingName;
        public string RoomNumber { get; } = roomNumber;
        public string BedNumber { get; } = bedNumber;
        public DateOnly StartDate { get; } = startDate;
        public DateOnly? EndDate { get; set; }
    }
}

public sealed record CreateDormitoryHygieneBatchRequest(string Name, DateOnly InspectionDate, string? Inspector);
public sealed record DormitoryHygieneScoreRequest(Guid DormitoryRoomId, decimal FloorScore, decimal BeddingScore,
    decimal BelongingsScore, decimal FacilitiesScore, decimal SafetyScore, string? Issues, string? Notes,
    bool IsViolation = false);
public sealed record UpsertDormitoryHygieneScoresRequest(IReadOnlyList<DormitoryHygieneScoreRequest> Scores);
public sealed record CreateDormitoryHygieneCalculationRequest(Guid AcademicTermId, IReadOnlyList<Guid> BatchIds);
