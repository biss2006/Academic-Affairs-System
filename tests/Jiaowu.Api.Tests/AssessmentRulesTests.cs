using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Domain;
using Stage = Jiaowu.Api.Domain.Academic.ComprehensiveAssessmentBatchStatus;

namespace Jiaowu.Api.Tests;

public sealed class AssessmentRulesTests
{
    [Fact]
    public void ManualTransitionsCannotBypassReviewOrPublication()
    {
        foreach (var from in Enum.GetValues<Stage>())
        foreach (var to in Enum.GetValues<Stage>())
        {
            var allowed = (from, to) is (Stage.Draft, Stage.Collecting) or (Stage.Collecting, Stage.Reviewing);
            Assert.Equal(allowed, AssessmentRules.CanTransition(from, to));
        }
    }

    [Theory]
    [InlineData(Stage.Draft, false)]
    [InlineData(Stage.Collecting, false)]
    [InlineData(Stage.Reviewing, true)]
    [InlineData(Stage.Publicizing, true)]
    [InlineData(Stage.Published, true)]
    public void PublicityAllowsRevisionsOnlyAfterReview(Stage stage, bool allowed) =>
        Assert.Equal(allowed, AssessmentRules.CanPublicize(stage));

    [Fact]
    public void DeclarationWindowUsesInclusiveScheduledBoundsAndFallsBackToCollecting()
    {
        var start = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddDays(1);
        var batch = new ComprehensiveAssessmentBatch { Name = "Test", AcademicYear = "2026" };
        Assert.False(AssessmentRules.IsDeclarationWindowOpen(batch, start));
        batch.Status = Stage.Collecting;
        Assert.True(AssessmentRules.IsDeclarationWindowOpen(batch, start));
        batch.ScheduleNodes.Add(new() { NodeType = ComprehensiveAssessmentScheduleNodeType.DeclarationOpen, ScheduledAt = start });
        Assert.False(AssessmentRules.IsDeclarationWindowOpen(batch, start.AddTicks(-1)));
        Assert.True(AssessmentRules.IsDeclarationWindowOpen(batch, end.AddTicks(1)));
        batch.ScheduleNodes.Add(new() { NodeType = ComprehensiveAssessmentScheduleNodeType.DeclarationClose, ScheduledAt = end });
        Assert.True(AssessmentRules.IsDeclarationWindowOpen(batch, start));
        Assert.True(AssessmentRules.IsDeclarationWindowOpen(batch, end));
        Assert.False(AssessmentRules.IsDeclarationWindowOpen(batch, end.AddTicks(1)));
    }
}
