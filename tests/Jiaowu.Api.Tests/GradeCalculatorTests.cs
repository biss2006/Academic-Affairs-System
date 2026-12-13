using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Modules.Grades.Domain;

namespace Jiaowu.Api.Tests;

public sealed class GradeCalculatorTests
{
    [Theory]
    [InlineData(30, 0, 70, true)]
    [InlineData(20, 20, 60, true)]
    [InlineData(30, 20, 40, false)]
    [InlineData(-10, 40, 70, false)]
    public void Weights_must_be_non_negative_and_total_one_hundred(
        decimal regular,
        decimal midterm,
        decimal final,
        bool expected)
    {
        Assert.Equal(
            expected,
            GradeCalculator.AreWeightsValid(
                regular,
                final,
                [new GradeItem { Name = "期中成绩", Weight = midterm }]));
    }

    [Fact]
    public void Total_uses_configured_weights_and_one_decimal_rounding()
    {
        var total = GradeCalculator.CalculateTotal(
            83,
            91,
            [],
            30,
            70,
            [],
            GradeExamStatus.Normal);

        Assert.Equal(88.6m, total);
        Assert.Equal(3.7m, GradeCalculator.CalculateGradePoint(total));
    }

    [Fact]
    public void Missing_required_component_keeps_total_unresolved()
    {
        Assert.Null(GradeCalculator.CalculateTotal(
            83,
            null,
            [],
            30,
            70,
            [],
            GradeExamStatus.Normal));
    }

    [Theory]
    [InlineData(GradeExamStatus.Absent)]
    [InlineData(GradeExamStatus.Exempt)]
    public void Exceptional_exam_status_has_no_numeric_total(GradeExamStatus status)
    {
        Assert.Null(GradeCalculator.CalculateTotal(90, 90, [], 30, 70, [], status));
    }

    [Fact]
    public void Deferred_exam_uses_regular_and_final_scores_like_normal_exam()
    {
        var total = GradeCalculator.CalculateTotal(
            83, 91, [], 30, 70, [], GradeExamStatus.Deferred);

        Assert.Equal(88.6m, total);
    }

    [Theory]
    [InlineData(GradeResult.A, 4, true)]
    [InlineData(GradeResult.B, 3, true)]
    [InlineData(GradeResult.C, 2, true)]
    [InlineData(GradeResult.D, 1, true)]
    [InlineData(GradeResult.E, 0, false)]
    public void Letter_grades_map_to_gpa_and_pass_state(
        GradeResult result,
        decimal expectedGradePoint,
        bool expectedPassed)
    {
        Assert.Equal(expectedGradePoint, GradeCalculator.CalculateGradePoint(
            GradeEvaluationMethod.LetterGrade, 75, result));
        Assert.Equal(expectedPassed, GradeCalculator.CalculatePassed(
            GradeEvaluationMethod.LetterGrade, 75, result));
    }

    [Theory]
    [InlineData(GradeResult.Pass, true)]
    [InlineData(GradeResult.Fail, false)]
    public void Pass_fail_sets_pass_state_but_does_not_create_gpa(
        GradeResult result,
        bool expectedPassed)
    {
        Assert.Null(GradeCalculator.CalculateGradePoint(
            GradeEvaluationMethod.PassFail, 90, result));
        Assert.Equal(expectedPassed, GradeCalculator.CalculatePassed(
            GradeEvaluationMethod.PassFail, 90, result));
    }

    [Fact]
    public void Evaluation_result_must_match_the_selected_method()
    {
        Assert.True(GradeCalculator.IsResultValid(
            GradeEvaluationMethod.Percentage, null));
        Assert.True(GradeCalculator.IsResultValid(
            GradeEvaluationMethod.PassFail, GradeResult.Pass));
        Assert.True(GradeCalculator.IsResultValid(
            GradeEvaluationMethod.LetterGrade, GradeResult.E));
        Assert.False(GradeCalculator.IsResultValid(
            GradeEvaluationMethod.PassFail, GradeResult.A));
    }
}
