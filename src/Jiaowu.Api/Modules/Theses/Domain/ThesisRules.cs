using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Theses.Domain;

internal static class ThesisRules
{
    public static bool ValidWeights(int advisor, int reviewer, int defense) =>
        advisor is >= 0 and <= 100 && reviewer is >= 0 and <= 100 && defense is >= 0 and <= 100 && advisor + reviewer + defense == 100;

    public static bool ValidThesisScore(decimal? score) => score is >= 0 and <= 100 && decimal.Round(score.Value, 2) == score;

    public static ThesisDefenseDecision? FinalDecision(ThesisDefenseDecision? decision) =>
        decision == ThesisDefenseDecision.Revise ? ThesisDefenseDecision.Passed : decision;

    public static void Transition(GraduationThesisProject project, ThesisProgress progress)
    {
        project.Progress = progress;
        project.Revision = Guid.NewGuid();
    }

    public static decimal DefenseScore(decimal advisor, decimal reviewer, decimal defense,
        int advisorWeight, int reviewerWeight, int defenseWeight) =>
        decimal.Round((advisor * advisorWeight + reviewer * reviewerWeight + defense * defenseWeight) / 100m,
            2, MidpointRounding.AwayFromZero);
}
