using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;

namespace Jiaowu.Api.Modules.Dormitories.Application.Queries;

internal sealed class HousingExport(AppDbContext db)
{
    internal async Task<List<object?[]>> Rows(CancellationToken ct)
    {
        return await db.DormitoryBeds.AsNoTracking().OrderBy(x => x.DormitoryRoom!.DormitoryBuilding!.Code)
            .ThenBy(x => x.DormitoryRoom!.RoomNumber).ThenBy(x => x.BedNumber)
            .Select(x => new object?[]
            {
                x.DormitoryRoom!.DormitoryBuilding!.Code, x.DormitoryRoom.DormitoryBuilding.Name,
                x.DormitoryRoom.DormitoryBuilding.Campus != null ? x.DormitoryRoom.DormitoryBuilding.Campus.Code : null,
                x.DormitoryRoom.DormitoryBuilding.FloorCount, GenderPolicyName(x.DormitoryRoom.DormitoryBuilding.GenderPolicy),
                x.DormitoryRoom.DormitoryBuilding.IsEnabled ? "启用" : "停用", x.DormitoryRoom.RoomNumber,
                x.DormitoryRoom.Floor, GenderPolicyName(x.DormitoryRoom.GenderPolicy), x.DormitoryRoom.IsEnabled ? "启用" : "停用",
                x.BedNumber, x.IsEnabled ? "启用" : "停用", x.Occupancy != null ? x.Occupancy.Student!.StudentNumber : null,
                x.Occupancy != null ? x.Occupancy.CheckInDate : null, x.DormitoryRoom.Notes
            }).ToListAsync(ct);
    }

    private static string GenderPolicyName(DormitoryGenderPolicy value) => value switch
    {
        DormitoryGenderPolicy.Male => "男生",
        DormitoryGenderPolicy.Female => "女生",
        _ => "不限"
    };
}
