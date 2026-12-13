using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Grades.Contracts;

internal interface IGradeCorrectionPolicy
{
    bool IsResultValid(GradeEvaluationMethod method, GradeResult? result);
    void Apply(GradeRecord record, decimal requestedScore, GradeResult? requestedResult);
}
