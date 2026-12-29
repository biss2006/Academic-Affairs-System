using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;
using static Jiaowu.Api.Modules.Dormitories.Domain.DormitoryRules;

namespace Jiaowu.Api.Modules.Dormitories.Application.Commands;

internal sealed class OccupancyCommands(AppDbContext db, ICurrentUserDataScope scope)
{
    private readonly DormitoryAccess access = new(db, scope);

    public async Task<DormitoryResult> Transfer(Guid studentId, DormitoryTransferRequest request, CancellationToken ct)
    {
        var occupancy = await db.DormitoryOccupancies.FirstOrDefaultAsync(x => x.StudentId == studentId, ct);
        if (occupancy is null) return new Blocked(SharedResourceText.Get("DormitoryServices.Occupancy.NotHoused"));
        var target = await db.DormitoryBeds.Include(x => x.Occupancy).Include(x => x.DormitoryRoom)!.ThenInclude(x => x!.DormitoryBuilding)
            .FirstOrDefaultAsync(x => x.Id == request.TargetBedId, ct);
        var student = await db.Students.FirstAsync(x => x.Id == studentId, ct);
        if (target is null || !target.IsEnabled || target.Occupancy != null) return new Blocked(SharedResourceText.Get("DormitoryServices.Bed.Unavailable"));
        if (!GenderAllowed(student.Gender, target.DormitoryRoom!) ||
            !GenderCompatible(student.Gender, await access.CurrentRoomGenders(target.DormitoryRoomId, ct, studentId)))
            return new Invalid(SharedResourceText.Get("DormitoryServices.Room.GenderMismatch"));
        var fromBedId = occupancy.DormitoryBedId;
        occupancy.DormitoryBedId = target.Id;
        occupancy.CheckInDate = request.TransferDate;
        db.Add(new DormitoryStayHistory
        {
            StudentId = studentId,
            FromBedId = fromBedId,
            ToBedId = target.Id,
            Action = DormitoryStayAction.Transfer,
            EffectiveDate = request.TransferDate,
            Reason = Normalize(request.Reason),
            OperatedByUserId = scope.Current.UserId
        });
        await db.SaveChangesAsync(ct);
        return new Saved();
    }

    public async Task<DormitoryResult> UpdateCheckInDate(Guid studentId,
        UpdateDormitoryCheckInDateRequest request, CancellationToken ct)
    {
        var occupancy = await db.DormitoryOccupancies
            .FirstOrDefaultAsync(x => x.StudentId == studentId, ct);
        if (occupancy is null) return new Blocked(SharedResourceText.Get("DormitoryServices.Occupancy.NotHoused"));
        var previousDate = occupancy.CheckInDate;
        occupancy.CheckInDate = request.CheckInDate;
        var history = await db.DormitoryStayHistories
            .Where(x => x.StudentId == studentId && x.ToBedId == occupancy.DormitoryBedId &&
                (x.Action == DormitoryStayAction.CheckIn || x.Action == DormitoryStayAction.Transfer))
            .OrderByDescending(x => x.OccurredAt)
            .FirstOrDefaultAsync(ct);
        if (history is not null) history.EffectiveDate = request.CheckInDate;
        await db.SaveChangesAsync(ct);
        return new Data(new
        {
            occupancy.StudentId,
            PreviousCheckInDate = previousDate,
            occupancy.CheckInDate,
            HistoryUpdated = history is not null
        });
    }
}
