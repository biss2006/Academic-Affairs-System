using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Modules.Grades.Domain;

namespace Jiaowu.Api.Modules.Grades.Application;

internal sealed class MakeupGradePolicy : IMakeupGradePolicy
{
    public void Apply(GradeRecord record, MakeupReason reason, decimal score)
    {
        var sheet = record.GradeSheet ?? throw new InvalidOperationException("Missing grade sheet.");
        if (reason == MakeupReason.DeferredApproved)
        {
            record.ExamStatus = GradeExamStatus.Deferred;
            record.FinalScore = score;
            record.TotalScore = GradeRecordRules.CalculateTotal(sheet, record);
            record.Notes = SharedResourceText.Get("MakeupExams.Grades.DeferredNote", score);
        }
        else
        {
            record.ExamStatus = GradeExamStatus.Makeup;
            record.TotalScore = Math.Min(score, 60m);
            record.Notes = SharedResourceText.Get(score >= 60
                ? "MakeupExams.Grades.PassedNote" : "MakeupExams.Grades.FailedNote", score);
        }

        record.Result = sheet.EvaluationMethod switch
        {
            GradeEvaluationMethod.PassFail => record.TotalScore >= 60
                ? GradeResult.Pass : GradeResult.Fail,
            GradeEvaluationMethod.LetterGrade => record.TotalScore switch
            {
                >= 90 => GradeResult.A,
                >= 80 => GradeResult.B,
                >= 70 => GradeResult.C,
                >= 60 => GradeResult.D,
                _ => GradeResult.E
            },
            _ => null
        };
        GradeRecordRules.ApplyTotal(sheet, record, record.TotalScore);
    }
}
