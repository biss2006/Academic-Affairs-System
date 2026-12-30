using Jiaowu.Api.Modules.Grades.Domain;

namespace Jiaowu.Api.Tests;

public sealed class GradeAnalyticsMathTests
{
    [Fact]
    public void WeightedAverage_UsesEnrollmentCountsAndRoundsAfterAggregation()
    {
        Assert.Equal(73.3m, GradeAnalyticsMath.WeightedAverage([(60m, 1), (80m, 2), (100m, 0)]));
        Assert.Equal(66.67m, GradeAnalyticsMath.Percentage(2, 3));
    }

    [Fact]
    public void EmptyCohort_HasZeroAverageAndRate()
    {
        Assert.Equal(0m, GradeAnalyticsMath.WeightedAverage([(80m, 0)]));
        Assert.Equal(0m, GradeAnalyticsMath.Percentage(0, 0));
    }
}
