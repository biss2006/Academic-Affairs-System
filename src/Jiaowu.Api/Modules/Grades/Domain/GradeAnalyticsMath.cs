namespace Jiaowu.Api.Modules.Grades.Domain;

internal static class GradeAnalyticsMath
{
    internal static decimal WeightedAverage(IEnumerable<(decimal Value, int Weight)> source)
    {
        var values = source.ToArray();
        var weight = values.Sum(x => x.Weight);
        return weight == 0 ? 0m : Math.Round(values.Sum(x => x.Value * x.Weight) / weight, 1);
    }

    internal static decimal Percentage(int numerator, int denominator) => denominator == 0
        ? 0m
        : Math.Round((decimal)numerator / denominator * 100m, 2);
}
