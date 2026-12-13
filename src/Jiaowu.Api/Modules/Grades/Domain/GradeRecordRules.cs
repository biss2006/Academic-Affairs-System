using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Grades.Domain;

internal static class GradeRecordRules
{
    public static void Recalculate(GradeSheet sheet, GradeRecord record)
    {
        record.TotalScore = GradeCalculator.CalculateTotal(
            record.RegularScore,
            record.FinalScore,
            record.ItemScores.ToList(),
            sheet.RegularWeight,
            sheet.FinalWeight,
            sheet.Items.ToList(),
            record.ExamStatus);
        if (record.ExamStatus is not (GradeExamStatus.Normal or GradeExamStatus.Deferred or GradeExamStatus.Makeup))
            record.Result = null;
        record.IsPassed = GradeCalculator.CalculatePassed(
            sheet.EvaluationMethod, record.TotalScore, record.Result);
        record.GradePoint = GradeCalculator.CalculateGradePoint(
            sheet.EvaluationMethod, record.TotalScore, record.Result);
    }

    public static bool ValidScore(decimal? score) =>
        !score.HasValue || score.Value is >= 0 and <= 100;

    public static bool HasSubmission(
        GradeRecord record,
        GradeScoreComponentType componentType,
        Guid gradeItemId = default) =>
        record.ScoreSubmissions.Any(submission =>
            submission.ComponentType == componentType &&
            submission.GradeItemId == gradeItemId);
}
