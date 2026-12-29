using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Modules.Dormitories.Domain;

internal static class DormitoryRules
{
    internal static bool GenderAllowed(Gender gender, DormitoryRoom room) =>
        GenderAllowed(gender, room.GenderPolicy, room.GenderPolicy == DormitoryGenderPolicy.Any ? room.DormitoryBuilding!.GenderPolicy : room.GenderPolicy);

    internal static bool GenderAllowed(Gender gender, DormitoryGenderPolicy roomPolicy, DormitoryGenderPolicy buildingPolicy)
    {
        var policy = roomPolicy != DormitoryGenderPolicy.Any ? roomPolicy : buildingPolicy;
        return policy == DormitoryGenderPolicy.Any ||
            policy == DormitoryGenderPolicy.Male && gender == Gender.Male ||
            policy == DormitoryGenderPolicy.Female && gender == Gender.Female;
    }

    internal static bool GenderCompatible(Gender gender, IEnumerable<Gender> roomGenders)
    {
        var genders = roomGenders.Where(x => x != Gender.Unknown).Distinct().ToList();
        return gender == Gender.Unknown ? genders.Count == 0 : genders.Count == 0 || genders.All(x => x == gender);
    }

    internal static bool GenderCompatible(Gender gender, Gender? lockedGender) =>
        lockedGender is null || gender != Gender.Unknown && lockedGender == gender;

    internal static Gender? FirstKnownGender(IEnumerable<Gender> genders)
    {
        foreach (var gender in genders)
            if (gender != Gender.Unknown)
                return gender;
        return null;
    }

    internal static DormitoryHygieneGrade GradeFor(decimal score) => score switch
    { >= 90 => DormitoryHygieneGrade.Excellent, >= 80 => DormitoryHygieneGrade.Good, >= 60 => DormitoryHygieneGrade.Qualified, _ => DormitoryHygieneGrade.Unqualified };

    internal static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
