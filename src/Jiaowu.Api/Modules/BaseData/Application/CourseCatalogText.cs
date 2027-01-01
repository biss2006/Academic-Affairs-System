using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.BaseData.Application;

internal static class CourseCatalogText
{
    internal static string NatureName(CourseNature value) => value switch
    {
        CourseNature.GeneralRequired => SharedResourceText.Get("Exports.Values.CourseType.GeneralRequired"),
        CourseNature.MajorRequired => SharedResourceText.Get("Exports.Values.CourseType.MajorRequired"),
        CourseNature.MajorElective => SharedResourceText.Get("Exports.Values.CourseType.MajorElective"),
        CourseNature.GeneralElective => SharedResourceText.Get("Exports.Values.CourseType.GeneralElective"),
        _ => SharedResourceText.Get("Exports.Values.CourseType.Practice")
    };
}
