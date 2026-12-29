using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;

namespace Jiaowu.Api.Modules.Dormitories.Application.Queries;

internal sealed class StudentHygieneQuery(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<DormitoryResult> Mine(CancellationToken ct)
    {
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return new Blocked(SharedResourceText.Get("DormitoryHygiene.StudentProfile.NotLinked"));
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
        if (stays.Count == 0) return new Data(new { Room = room, Scores = Array.Empty<object>() });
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
        return new Data(new { Room = room, Scores = scores });
    }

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
