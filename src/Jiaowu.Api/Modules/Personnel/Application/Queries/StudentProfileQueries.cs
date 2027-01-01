using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Personnel.Application.Queries;

internal sealed class StudentProfileQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal async Task<PeopleResult> Get(
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var profile = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new StudentProfileDto(
                x.StudentNumber,
                x.Name,
                x.AdministrativeClass!.Name,
                x.AdministrativeClass.Major!.Name,
                x.AdministrativeClass.Major.College!.Name,
                x.EnrollmentYear,
                x.EnrollmentDate,
                x.Status,
                x.Gender,
                x.DateOfBirth,
                x.EnglishName,
                x.IdCardNumber,
                x.Nationality,
                x.Ethnicity,
                x.PoliticalStatus,
                x.NativePlace,
                x.HouseholdAddress,
                x.CurrentAddress,
                x.PostalCode,
                x.Phone,
                x.Email,
                x.Qq,
                x.WeChat,
                x.EmergencyContactName,
                x.EmergencyContactRelationship,
                x.EmergencyContactPhone,
                x.SpecialTags,
                x.SpecialNeeds,
                x.Biography,
                null))
            .SingleOrDefaultAsync(cancellationToken);

        if (profile is null) return PeopleResult.Missing();
        var dormitory = await db.DormitoryOccupancies.AsNoTracking()
            .Where(occupancy => occupancy.Student!.UserId == userId)
            .Select(occupancy => new StudentDormitoryInfoDto(
                occupancy.DormitoryBed!.DormitoryRoomId,
                occupancy.DormitoryBed.DormitoryRoom!.DormitoryBuilding!.Name,
                occupancy.DormitoryBed.DormitoryRoom.RoomNumber,
                occupancy.DormitoryBed.DormitoryRoom.Beds.Count(bed => bed.IsEnabled),
                occupancy.DormitoryBed.DormitoryRoom.Beds.Count(bed => bed.Occupancy != null),
                occupancy.DormitoryBed.BedNumber))
            .SingleOrDefaultAsync(cancellationToken);

        return PeopleResult.Found(profile with { Dormitory = dormitory });
    }
}
