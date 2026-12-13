using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Modules.Grades.Domain;

namespace Jiaowu.Api.Modules.Grades.Application;

internal sealed class GradeCorrectionPolicy : IGradeCorrectionPolicy
{
    public bool IsResultValid(GradeEvaluationMethod method, GradeResult? result) =>
        GradeCalculator.IsResultValid(method, result);

    public void Apply(GradeRecord record, decimal requestedScore, GradeResult? requestedResult)
    {
        var method = record.GradeSheet!.EvaluationMethod;
        if (method == GradeEvaluationMethod.Percentage)
        {
            record.TotalScore = requestedScore;
            record.Result = null;
        }
        else
        {
            record.Result = requestedResult;
        }
        record.GradePoint = GradeCalculator.CalculateGradePoint(method, record.TotalScore, record.Result);
        record.IsPassed = GradeCalculator.CalculatePassed(method, record.TotalScore, record.Result);
    }
}
