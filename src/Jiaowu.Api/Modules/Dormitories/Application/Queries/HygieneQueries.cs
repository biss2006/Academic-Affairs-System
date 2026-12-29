using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;

namespace Jiaowu.Api.Modules.Dormitories.Application.Queries;

internal sealed class HygieneQueries(AppDbContext db, ICurrentUserDataScope scope)
{
    private readonly DormitoryAccess access = new(db, scope);

    public async Task<DormitoryResult> GetRooms(string? keyword = null, int page = 1, int pageSize = 30,
        CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var source = access.ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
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
        return new Data(new { Items = items, Page = page, PageSize = pageSize, Total = total });
    }

    public async Task<DormitoryResult> GetBatches(string? keyword = null, DormitoryHygieneBatchStatus? status = null,
        int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var rooms = access.ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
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
        return new Data(new { Items = items, Page = page, PageSize = pageSize, Total = total });
    }

    public async Task<DormitoryResult> GetScores(Guid id, string? keyword = null, Guid? buildingId = null, int? floor = null,
        DormitoryHygieneGrade? grade = null, bool attentionOnly = false, int page = 1, int pageSize = 30,
        CancellationToken ct = default)
    {
        var batch = await db.DormitoryHygieneBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var rooms = access.ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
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
        return new Data(new
        {
            Batch = new { batch.Id, batch.Name, batch.InspectionDate, batch.Inspector, batch.Status, batch.PublicationCount, batch.PublishedAt },
            Summary = summary ?? new { TotalCount = 0, AverageScore = 0m, ExcellentCount = 0, UnqualifiedCount = 0, ViolationCount = 0 },
            Scores = new { Items = items, Page = page, PageSize = pageSize, Total = total }
        });
    }

    internal Task<DormitoryHygieneBatch?> FindBatch(Guid id, CancellationToken ct) =>
        db.DormitoryHygieneBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);

    internal async Task<List<IReadOnlyList<object?>>> ExportRows(Guid id, CancellationToken ct, Guid? buildingId, int? floor)
    {
        var rooms = access.ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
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
        return data.Select(x => (IReadOnlyList<object?>)
            [x.BuildingName, x.RoomNumber, x.Floor, x.FloorScore, x.BeddingScore, x.BelongingsScore,
             x.FacilitiesScore, x.SafetyScore, x.IsViolation ? SharedResourceText.Get("Exports.Values.Yes") : SharedResourceText.Get("Exports.Values.No"), x.Issues, x.Notes,
             x.TotalScore, GradeName(x.Grade)]).ToList();
    }

    private static string GradeName(DormitoryHygieneGrade grade) => grade switch
    { DormitoryHygieneGrade.Excellent => SharedResourceText.Get("Exports.Values.Excellent"), DormitoryHygieneGrade.Good => SharedResourceText.Get("Exports.Values.Good"), DormitoryHygieneGrade.Qualified => SharedResourceText.Get("Exports.Values.Pass"), _ => SharedResourceText.Get("Exports.Values.Fail") };
}
