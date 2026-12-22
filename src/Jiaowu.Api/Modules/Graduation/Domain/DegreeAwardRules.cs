using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Graduation.Domain;

public static class DegreeAwardRules
{
    public static DegreeAwardConclusion Evaluate(
        bool graduationEligible,
        decimal averageGradePoint,
        decimal minimumGradePoint,
        bool thesisEligible = true) =>
        graduationEligible &&
        thesisEligible &&
        averageGradePoint >= minimumGradePoint
            ? DegreeAwardConclusion.Granted
            : DegreeAwardConclusion.NotGranted;

    public static bool ThesisEligible(DegreeThesisRequirement requirement, DegreeThesisStatus status) => requirement switch
    {
        DegreeThesisRequirement.None => true,
        DegreeThesisRequirement.PublishedPassed => status is DegreeThesisStatus.Passed or DegreeThesisStatus.Archived,
        DegreeThesisRequirement.ArchivedPassed => status == DegreeThesisStatus.Archived,
        _ => false
    };
}
