using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Graduation;

namespace Jiaowu.Api.Tests;

public sealed class DegreeAwardRulesTests
{
    [Theory]
    [InlineData(DegreeThesisRequirement.None, DegreeThesisStatus.Missing, true)]
    [InlineData(DegreeThesisRequirement.PublishedPassed, DegreeThesisStatus.Missing, false)]
    [InlineData(DegreeThesisRequirement.PublishedPassed, DegreeThesisStatus.Unpublished, false)]
    [InlineData(DegreeThesisRequirement.PublishedPassed, DegreeThesisStatus.NotPassed, false)]
    [InlineData(DegreeThesisRequirement.PublishedPassed, DegreeThesisStatus.Passed, true)]
    [InlineData(DegreeThesisRequirement.PublishedPassed, DegreeThesisStatus.Archived, true)]
    [InlineData(DegreeThesisRequirement.ArchivedPassed, DegreeThesisStatus.Passed, false)]
    [InlineData(DegreeThesisRequirement.ArchivedPassed, DegreeThesisStatus.Archived, true)]
    public void Thesis_requirement_is_applied_to_degree_conclusion(DegreeThesisRequirement requirement, DegreeThesisStatus status, bool expected)
    {
        var eligible = DegreeAwardRules.ThesisEligible(requirement, status);
        Assert.Equal(expected ? DegreeAwardConclusion.Granted : DegreeAwardConclusion.NotGranted,
            DegreeAwardRules.Evaluate(true, 3m, 2m, eligible));
    }
    [Fact]
    public void Eligible_student_meeting_gpa_requirement_is_granted()
    {
        var conclusion = DegreeAwardRules.Evaluate(
            true, 3.12m, 2.0m);

        Assert.Equal(DegreeAwardConclusion.Granted, conclusion);
    }

    [Theory]
    [InlineData(false, 3.12, 2.0)]
    [InlineData(true, 1.99, 2.0)]
    public void Missing_prerequisite_prevents_degree_award(
        bool graduationEligible,
        decimal averageGradePoint,
        decimal minimumGradePoint)
    {
        var conclusion = DegreeAwardRules.Evaluate(
            graduationEligible, averageGradePoint, minimumGradePoint);

        Assert.Equal(DegreeAwardConclusion.NotGranted, conclusion);
    }
}
