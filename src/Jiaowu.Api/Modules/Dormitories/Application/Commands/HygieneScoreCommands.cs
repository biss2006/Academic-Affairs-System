using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;
using static Jiaowu.Api.Modules.Dormitories.Domain.DormitoryRules;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryWorkbook;

namespace Jiaowu.Api.Modules.Dormitories.Application.Commands;

internal sealed class HygieneScoreCommands(AppDbContext db)
{
    public async Task<DormitoryResult> UpsertScores(Guid id, UpsertDormitoryHygieneScoresRequest request, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (request.Scores.Count == 0 || request.Scores.Count > 2000) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Scores.CountRange"));
        var error = await UpsertScoresAsync(batch, request.Scores, ct);
        return error ?? new Data(new { updated = request.Scores.Count });
    }

    public async Task<DormitoryResult> Import(Guid id, IFormFile file, CancellationToken ct)
    {
        var batch = await db.DormitoryHygieneBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, TabularExport.DefaultHeaders(ImportHeaderKeys), ct, localizedHeaderKeys: ImportHeaderKeys); }
        catch (InvalidDataException exception) { return new Invalid(exception.Message); }
        if (rows.Count == 0) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Import.NoData"));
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
        if (errors.Count > 0) return ImportErrors(errors);
        var error = await UpsertScoresAsync(batch, inputs, ct);
        return error ?? new Data(new { imported = inputs.Count });
    }

    private async Task<DormitoryResult?> UpsertScoresAsync(DormitoryHygieneBatch batch,
        IReadOnlyList<DormitoryHygieneScoreRequest> inputs, CancellationToken ct)
    {
        var roomIds = inputs.Select(x => x.DormitoryRoomId).ToList();
        if (roomIds.Count != roomIds.Distinct().Count()) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Scores.DuplicateRoom"));
        if (await db.DormitoryRooms.CountAsync(x => roomIds.Contains(x.Id), ct) != roomIds.Count)
            return new Invalid(SharedResourceText.Get("DormitoryHygiene.Scores.RoomNotFound"));
        foreach (var input in inputs)
        {
            if (new[] { input.FloorScore, input.BeddingScore, input.BelongingsScore, input.FacilitiesScore, input.SafetyScore }.Any(x => x is < 0 or > 20))
                return new Invalid(SharedResourceText.Get("DormitoryHygiene.Scores.Range"));
            if (Normalize(input.Issues)?.Length > 1000 || Normalize(input.Notes)?.Length > 500)
                return new Invalid(SharedResourceText.Get("DormitoryHygiene.Scores.TextLength"));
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

    private static decimal ParseScore(string value, string field, int row, List<string> errors)
    {
        if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var score) && score is >= 0 and <= 20) return score;
        errors.Add(SharedResourceText.Get("DormitoryHygiene.Import.ScoreOutOfRange", row, field)); return 0;
    }
    private static bool ParseViolation(string value, int row, List<string> errors)
    {
        var normalized = value.Trim();
        if (normalized is "" or "否" or "0" || (normalized.Equals("false", StringComparison.OrdinalIgnoreCase) || normalized.Equals("no", StringComparison.OrdinalIgnoreCase))) return false;
        if (normalized is "是" or "1" or "违纪" || (normalized.Equals("true", StringComparison.OrdinalIgnoreCase) || normalized.Equals("yes", StringComparison.OrdinalIgnoreCase))) return true;
        errors.Add(SharedResourceText.Get("DormitoryHygiene.Import.InvalidViolationFlag", row));
        return false;
    }

    private static DormitoryResult ImportErrors(IReadOnlyList<string> errors) =>
        new Invalid(string.Join("；", errors.Take(20)) + (errors.Count > 20 ? $"；另有 {errors.Count - 20} 项错误" : string.Empty));
}
