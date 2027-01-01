using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.BaseData.Application;

internal static class VenueNatureText
{
    private static readonly (TeachingVenueNature Flag, string Key)[] Values =
    [
        (TeachingVenueNature.GeneralClassroom, "Exports.VenueNature.GeneralClassroom"),
        (TeachingVenueNature.Laboratory, "Exports.VenueNature.Laboratory"),
        (TeachingVenueNature.TrainingRoom, "Exports.VenueNature.TrainingRoom"),
        (TeachingVenueNature.ComputerLab, "Exports.VenueNature.ComputerLab"),
        (TeachingVenueNature.LanguageLab, "Exports.VenueNature.LanguageLab"),
        (TeachingVenueNature.SportsVenue, "Exports.VenueNature.SportsVenue"),
        (TeachingVenueNature.ArtsVenue, "Exports.VenueNature.ArtsVenue")
    ];

    internal static string Format(TeachingVenueNature value) =>
        string.Join(SharedResourceText.Get("Exports.VenueNature.Separator"),
            Values.Where(x => value.HasFlag(x.Flag)).Select(x => SharedResourceText.Get(x.Key)));

    internal static TeachingVenueNature Parse(string text)
    {
        if (text == "机房") return TeachingVenueNature.ComputerLab;
        return Values.FirstOrDefault(x => SharedResourceText.MatchesTranslation(text, x.Key)).Flag;
    }
}
