using System.Globalization;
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
[Route("api/dormitory-hygiene")]
public sealed class DormitoryHygieneController(AppDbContext db, ICurrentUserDataScope scope) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.DormitoryAdmin;
    private const string Viewers = Managers + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;
    private static readonly string[] ImportHeaders =
    [
        "宿舍楼", "房间号", "地面卫生", "床铺整洁", "物品摆放", "设施卫生", "安全规范", "问题说明", "备注"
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
                x.Id, BuildingName = x.DormitoryBuilding!.Name, x.RoomNumber, x.Floor,
                Capacity = x.Beds.Count(b => b.IsEnabled),
                OccupantCount = x.Beds.Count(b => b.Occupancy != null), x.Notes,
                Occupants = x.Beds.Where(b => b.Occupancy != null).OrderBy(b => b.BedNumber).Select(b => new
                {
                    b.Occupancy!.StudentId, b.Occupancy.Student!.StudentNumber, b.Occupancy.Student.Name,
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
                x.Id, x.Name, x.InspectionDate, x.Inspector, x.Status, x.PublicationCount, x.PublishedAt,
                ScoreCount = x.Scores.Count(s => rooms.Any(r => r.Id == s.DormitoryRoomId)),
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
        if (name is null || name.Length > 150) return ValidationProblem("批次名称不能为空且不能超过 150 个字符。");
        if (Normalize(request.Inspector)?.Length > 100) return ValidationProblem("检查人员不能超过 100 个字符。");
        var batch = new DormitoryHygieneBatch { Name = name, InspectionDate = request.InspectionDate, Inspector = Normalize(request.Inspector) };
        db.DormitoryHygieneBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        return Ok(new { batch.Id });
    }

    [HttpGet("batches/{id:guid}/scores")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetScores(Guid id, string? keyword = null, DormitoryHygieneGrade? grade = null,
        bool attentionOnly = false, int page = 1, int pageSize = 30, CancellationToken ct = default)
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
            TotalCount = x.Count(), AverageScore = Math.Round(x.Average(v => v.score.TotalScore), 1),
            ExcellentCount = x.Count(v => v.score.Grade == DormitoryHygieneGrade.Excellent),
            UnqualifiedCount = x.Count(v => v.score.Grade == DormitoryHygieneGrade.Unqualified)
        }).FirstOrDefaultAsync(ct);
        var source = all;
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.room.DormitoryBuilding!.Name.Contains(keyword) || x.room.RoomNumber.Contains(keyword));
        }
        if (grade.HasValue) source = source.Where(x => x.score.Grade == grade.Value);
        if (attentionOnly) source = source.Where(x => x.score.Grade == DormitoryHygieneGrade.Unqualified || x.score.Issues != null);
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.room.DormitoryBuilding!.Code).ThenBy(x => x.room.RoomNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.score.Id, x.score.DormitoryRoomId, BuildingName = x.room.DormitoryBuilding!.Name, x.room.RoomNumber,
                OccupantCount = x.room.Beds.Count(b => b.Occupancy != null),
                x.score.FloorScore, x.score.BeddingScore, x.score.BelongingsScore, x.score.FacilitiesScore,
                x.score.SafetyScore, x.score.TotalScore, x.score.Grade, x.score.Issues, x.score.Notes
            }).ToListAsync(ct);
        return Ok(new
        {
            Batch = new { batch.Id, batch.Name, batch.InspectionDate, batch.Inspector, batch.Status, batch.PublicationCount, batch.PublishedAt },
            Summary = summary ?? new { TotalCount = 0, AverageScore = 0m, ExcellentCount = 0, UnqualifiedCount = 0 },
            Scores = new { Items = items, Page = page, PageSize = pageSize, Total = total }
        });
    }

    [HttpPut("batches/{id:guid}/scores")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpsertScores(Guid id, UpsertDormitoryHygieneScoresRequest request, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (request.Scores.Count == 0 || request.Scores.Count > 2000) return ValidationProblem("单次应提交 1 到 2000 条宿舍成绩。");
        var error = await UpsertScoresAsync(batch, request.Scores, ct);
        return error ?? Ok(new { updated = request.Scores.Count });
    }

    [HttpGet("batches/{id:guid}/template")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> DownloadTemplate(Guid id, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        var bytes = ExcelWorkbookHelper.Create("宿舍卫生成绩导入", ImportHeaders, [],
            ["每项满分 20 分，总分由系统自动计算。", "宿舍楼与房间号必须和宿舍档案完全一致。"]);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Template("宿舍卫生成绩", ".xlsx", batch.Name));
    }

    [HttpPost("batches/{id:guid}/import")]
    [Authorize(Roles = Managers)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> Import(Guid id, IFormFile file, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, ImportHeaders, ct); }
        catch (InvalidDataException exception) { return ValidationProblem(exception.Message); }
        if (rows.Count == 0) return ValidationProblem("Excel 中没有可导入的宿舍成绩。");
        var errors = new List<string>();
        var buildings = rows.Select(x => x["宿舍楼"].Trim()).Distinct().ToList();
        var rooms = await db.DormitoryRooms.Include(x => x.DormitoryBuilding)
            .Where(x => buildings.Contains(x.DormitoryBuilding!.Name)).ToListAsync(ct);
        var roomMap = rooms.ToDictionary(x => $"{x.DormitoryBuilding!.Name}\n{x.RoomNumber}", StringComparer.OrdinalIgnoreCase);
        var inputs = new List<DormitoryHygieneScoreRequest>();
        foreach (var row in rows)
        {
            var key = $"{row["宿舍楼"].Trim()}\n{row["房间号"].Trim()}";
            if (!roomMap.TryGetValue(key, out var room)) { errors.Add($"第 {row.RowNumber} 行：未找到对应宿舍档案。"); continue; }
            inputs.Add(new DormitoryHygieneScoreRequest(room.Id,
                ParseScore(row["地面卫生"], "地面卫生", row.RowNumber, errors),
                ParseScore(row["床铺整洁"], "床铺整洁", row.RowNumber, errors),
                ParseScore(row["物品摆放"], "物品摆放", row.RowNumber, errors),
                ParseScore(row["设施卫生"], "设施卫生", row.RowNumber, errors),
                ParseScore(row["安全规范"], "安全规范", row.RowNumber, errors),
                Normalize(row["问题说明"]), Normalize(row["备注"])));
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
        if (batch.Scores.Count == 0) return ConflictProblem("没有宿舍成绩，不能发布。");
        batch.Status = DormitoryHygieneBatchStatus.Published;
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
        if (studentId is null) return ConflictProblem("当前账号未关联有效学生档案。");
        var room = await db.DormitoryOccupancies.AsNoTracking().Where(x => x.StudentId == studentId)
            .Select(x => new
            {
                DormitoryRoomId = x.DormitoryBed!.DormitoryRoomId,
                BuildingName = x.DormitoryBed.DormitoryRoom!.DormitoryBuilding!.Name,
                x.DormitoryBed.DormitoryRoom.RoomNumber,
                x.DormitoryBed.BedNumber,
                Capacity = x.DormitoryBed.DormitoryRoom.Beds.Count(b => b.IsEnabled),
                OccupantCount = x.DormitoryBed.DormitoryRoom.Beds.Count(b => b.Occupancy != null)
            }).FirstOrDefaultAsync(ct);
        if (room is null) return Ok(new { Room = (object?)null, Scores = Array.Empty<object>() });
        var scores = await db.DormitoryHygieneScores.AsNoTracking()
            .Where(x => x.DormitoryRoomId == room.DormitoryRoomId && x.DormitoryHygieneBatch!.Status == DormitoryHygieneBatchStatus.Published)
            .OrderByDescending(x => x.DormitoryHygieneBatch!.InspectionDate)
            .Select(x => new
            {
                x.Id, x.DormitoryHygieneBatchId, BatchName = x.DormitoryHygieneBatch!.Name,
                x.DormitoryHygieneBatch.InspectionDate, x.DormitoryHygieneBatch.Inspector,
                x.FloorScore, x.BeddingScore, x.BelongingsScore, x.FacilitiesScore,
                x.SafetyScore, x.TotalScore, x.Grade, x.Issues, x.Notes
            }).ToListAsync(ct);
        return Ok(new { Room = room, Scores = scores });
    }

    private async Task<ActionResult?> UpsertScoresAsync(DormitoryHygieneBatch batch,
        IReadOnlyList<DormitoryHygieneScoreRequest> inputs, CancellationToken ct)
    {
        var roomIds = inputs.Select(x => x.DormitoryRoomId).ToList();
        if (roomIds.Count != roomIds.Distinct().Count()) return ValidationProblem("本次提交中宿舍不能重复。");
        if (await db.DormitoryRooms.CountAsync(x => roomIds.Contains(x.Id), ct) != roomIds.Count)
            return ValidationProblem("存在不存在的宿舍，请刷新宿舍档案后重试。");
        foreach (var input in inputs)
        {
            if (new[] { input.FloorScore, input.BeddingScore, input.BelongingsScore, input.FacilitiesScore, input.SafetyScore }.Any(x => x is < 0 or > 20))
                return ValidationProblem("每个卫生分项必须在 0 到 20 分之间。");
            if (Normalize(input.Issues)?.Length > 1000 || Normalize(input.Notes)?.Length > 500)
                return ValidationProblem("问题说明不能超过 1000 个字符，备注不能超过 500 个字符。");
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
            score.Grade = GradeFor(score.TotalScore); score.Issues = Normalize(input.Issues); score.Notes = Normalize(input.Notes);
        }
        await db.SaveChangesAsync(ct);
        return null;
    }

    private IQueryable<DormitoryRoom> ApplyRoomScope(IQueryable<DormitoryRoom> source)
    {
        var current = scope.Current;
        if (current.Scope == DataScope.All) return source;
        if (current.Scope == DataScope.College)
            return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId));
        if (current.Scope == DataScope.Class)
            return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.AdministrativeClass!.CounselorUserId == current.UserId));
        return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.UserId == current.UserId));
    }

    private static DormitoryHygieneGrade GradeFor(decimal score) => score switch
    { >= 90 => DormitoryHygieneGrade.Excellent, >= 80 => DormitoryHygieneGrade.Good, >= 60 => DormitoryHygieneGrade.Qualified, _ => DormitoryHygieneGrade.Unqualified };
    private static decimal ParseScore(string value, string field, int row, List<string> errors)
    {
        if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var score) && score is >= 0 and <= 20) return score;
        errors.Add($"第 {row} 行：{field}必须填写 0 到 20 之间的数字。"); return 0;
    }
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails { Status = 409, Detail = detail });
    private ActionResult ValidationProblem(string detail) => BadRequest(new ValidationProblemDetails { Detail = detail });
    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors) => BadRequest(new ValidationProblemDetails
    { Detail = string.Join("；", errors.Take(20)) + (errors.Count > 20 ? $"；另有 {errors.Count - 20} 项错误" : string.Empty) });
}

public sealed record CreateDormitoryHygieneBatchRequest(string Name, DateOnly InspectionDate, string? Inspector);
public sealed record DormitoryHygieneScoreRequest(Guid DormitoryRoomId, decimal FloorScore, decimal BeddingScore,
    decimal BelongingsScore, decimal FacilitiesScore, decimal SafetyScore, string? Issues, string? Notes);
public sealed record UpsertDormitoryHygieneScoresRequest(IReadOnlyList<DormitoryHygieneScoreRequest> Scores);
