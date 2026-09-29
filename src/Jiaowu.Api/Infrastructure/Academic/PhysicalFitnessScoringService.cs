using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Infrastructure.Academic;

public sealed record PhysicalFitnessMeasurements(
    decimal HeightCm,
    decimal WeightKg,
    decimal VitalCapacityMl,
    decimal Sprint50MSeconds,
    decimal SitAndReachCm,
    decimal StandingLongJumpCm,
    decimal StrengthCount,
    decimal EnduranceRunSeconds);

public sealed record PhysicalFitnessScoreResult(
    decimal StandardScore,
    decimal BonusScore,
    decimal TotalScore,
    PhysicalTestGrade Grade,
    IReadOnlyList<PhysicalFitnessItemScore> Items);

public sealed record PhysicalFitnessItemScore(
    PhysicalTestItemCode ItemCode,
    decimal Value,
    string Unit,
    decimal? Score,
    decimal BonusScore,
    decimal Weight,
    decimal? WeightedScore);

public static class PhysicalFitnessScoringService
{
    public const string StandardVersion = "国家学生体质健康标准（2014年修订）";

    private static readonly decimal[] Scores =
        [100, 95, 90, 85, 80, 78, 76, 74, 72, 70, 68, 66, 64, 62, 60, 50, 40, 30, 20, 10];

    public static PhysicalFitnessScoreResult Calculate(
        Gender gender,
        int gradeLevel,
        PhysicalFitnessMeasurements values)
    {
        if (gender is not (Gender.Male or Gender.Female))
            throw new ArgumentException("学生性别未维护，无法匹配体测评分标准。");
        if (gradeLevel is < 1 or > 4)
            throw new ArgumentOutOfRangeException(nameof(gradeLevel), "大学体测年级必须在 1 到 4 之间。");
        Validate(values);

        var senior = gradeLevel >= 3;
        var male = gender == Gender.Male;
        var bmi = decimal.Round(values.WeightKg / ((values.HeightCm / 100m) * (values.HeightCm / 100m)), 1, MidpointRounding.AwayFromZero);
        var bmiScore = ScoreBmi(male, bmi);
        var vitalScore = ScoreHigher(values.VitalCapacityMl, Thresholds(male, senior, Metric.VitalCapacity));
        var sprintScore = ScoreLower(values.Sprint50MSeconds, Thresholds(male, senior, Metric.Sprint));
        var reachScore = ScoreHigher(values.SitAndReachCm, Thresholds(male, senior, Metric.Reach));
        var jumpScore = ScoreHigher(values.StandingLongJumpCm, Thresholds(male, senior, Metric.Jump));
        var strengthThresholds = Thresholds(male, senior, Metric.Strength);
        var strengthScore = ScoreHigher(values.StrengthCount, strengthThresholds);
        var enduranceThresholds = Thresholds(male, senior, Metric.Endurance);
        var enduranceScore = ScoreLower(values.EnduranceRunSeconds, enduranceThresholds);
        var strengthBonus = BonusHigher(male, values.StrengthCount - strengthThresholds[0]);
        var enduranceBonus = BonusLower(male, enduranceThresholds[0] - values.EnduranceRunSeconds);

        var items = new List<PhysicalFitnessItemScore>
        {
            new(PhysicalTestItemCode.Height, values.HeightCm, "cm", null, 0, 0, null),
            new(PhysicalTestItemCode.Weight, values.WeightKg, "kg", null, 0, 0, null),
            Item(PhysicalTestItemCode.Bmi, bmi, "kg/m²", bmiScore, 0.15m),
            Item(PhysicalTestItemCode.VitalCapacity, values.VitalCapacityMl, "ml", vitalScore, 0.15m),
            Item(PhysicalTestItemCode.Sprint50M, values.Sprint50MSeconds, "s", sprintScore, 0.20m),
            Item(PhysicalTestItemCode.SitAndReach, values.SitAndReachCm, "cm", reachScore, 0.10m),
            Item(PhysicalTestItemCode.StandingLongJump, values.StandingLongJumpCm, "cm", jumpScore, 0.10m),
            Item(PhysicalTestItemCode.Strength, values.StrengthCount, "count", strengthScore, 0.10m, strengthBonus),
            Item(PhysicalTestItemCode.EnduranceRun, values.EnduranceRunSeconds, "s", enduranceScore, 0.20m, enduranceBonus)
        };
        var standard = decimal.Round(items.Sum(x => x.WeightedScore ?? 0), 1, MidpointRounding.AwayFromZero);
        var bonus = strengthBonus + enduranceBonus;
        var total = standard + bonus;
        var grade = total >= 90 ? PhysicalTestGrade.Excellent
            : total >= 80 ? PhysicalTestGrade.Good
            : total >= 60 ? PhysicalTestGrade.Pass
            : PhysicalTestGrade.Fail;
        return new PhysicalFitnessScoreResult(standard, bonus, total, grade, items);
    }

    private static PhysicalFitnessItemScore Item(
        PhysicalTestItemCode code, decimal value, string unit, decimal score,
        decimal weight, decimal bonus = 0) =>
        new(code, value, unit, score, bonus, weight,
            decimal.Round(score * weight, 1, MidpointRounding.AwayFromZero));

    private static decimal ScoreBmi(bool male, decimal bmi)
    {
        var lower = male ? 17.9m : 17.2m;
        if (bmi >= lower && bmi <= 23.9m) return 100;
        if (bmi < lower || bmi <= 27.9m) return 80;
        return 60;
    }

    private static decimal ScoreHigher(decimal value, decimal[] thresholds)
    {
        for (var index = 0; index < Scores.Length; index++)
            if (value >= thresholds[index]) return Scores[index];
        return 0;
    }

    private static decimal ScoreLower(decimal value, decimal[] thresholds)
    {
        for (var index = 0; index < Scores.Length; index++)
            if (value <= thresholds[index]) return Scores[index];
        return 0;
    }

    private static decimal BonusHigher(bool male, decimal improvement)
    {
        decimal[] thresholds = male ? [1,2,3,4,5,6,7,8,9,10] : [2,4,6,7,8,9,10,11,12,13];
        return BonusFromImprovement(improvement, thresholds);
    }

    private static decimal BonusLower(bool male, decimal improvement)
    {
        decimal[] thresholds = male ? [4,8,12,16,20,23,26,29,32,35] : [5,10,15,20,25,30,35,40,45,50];
        return BonusFromImprovement(improvement, thresholds);
    }

    private static decimal BonusFromImprovement(decimal improvement, decimal[] thresholds)
    {
        var bonus = 0;
        for (var index = 0; index < thresholds.Length; index++)
            if (improvement >= thresholds[index]) bonus = index + 1;
        return bonus;
    }

    private static void Validate(PhysicalFitnessMeasurements value)
    {
        if (value.HeightCm is < 80 or > 250) throw new ArgumentOutOfRangeException(nameof(value.HeightCm), "身高必须在 80 到 250 厘米之间。");
        if (value.WeightKg is < 20 or > 300) throw new ArgumentOutOfRangeException(nameof(value.WeightKg), "体重必须在 20 到 300 千克之间。");
        if (value.VitalCapacityMl is < 100 or > 10000) throw new ArgumentOutOfRangeException(nameof(value.VitalCapacityMl), "肺活量必须在 100 到 10000 毫升之间。");
        if (value.Sprint50MSeconds is < 4 or > 30) throw new ArgumentOutOfRangeException(nameof(value.Sprint50MSeconds), "50 米跑成绩必须在 4 到 30 秒之间。");
        if (value.SitAndReachCm is < -40 or > 60) throw new ArgumentOutOfRangeException(nameof(value.SitAndReachCm), "坐位体前屈必须在 -40 到 60 厘米之间。");
        if (value.StandingLongJumpCm is < 50 or > 400) throw new ArgumentOutOfRangeException(nameof(value.StandingLongJumpCm), "立定跳远必须在 50 到 400 厘米之间。");
        if (value.StrengthCount is < 0 or > 200) throw new ArgumentOutOfRangeException(nameof(value.StrengthCount), "力量项目次数必须在 0 到 200 之间。");
        if (value.EnduranceRunSeconds is < 120 or > 1200) throw new ArgumentOutOfRangeException(nameof(value.EnduranceRunSeconds), "耐力跑必须在 120 到 1200 秒之间。");
    }

    private enum Metric { VitalCapacity, Sprint, Reach, Jump, Strength, Endurance }

    private static decimal[] Thresholds(bool male, bool senior, Metric metric) => (male, senior, metric) switch
    {
        (true, false, Metric.VitalCapacity) => [5040,4920,4800,4550,4300,4180,4060,3940,3820,3700,3580,3460,3340,3220,3100,2940,2780,2620,2460,2300],
        (true, true, Metric.VitalCapacity) => [5140,5020,4900,4650,4400,4280,4160,4040,3920,3800,3680,3560,3440,3320,3200,3030,2860,2690,2520,2350],
        (false, false, Metric.VitalCapacity) => [3400,3350,3300,3150,3000,2900,2800,2700,2600,2500,2400,2300,2200,2100,2000,1960,1920,1880,1840,1800],
        (false, true, Metric.VitalCapacity) => [3450,3400,3350,3200,3050,2950,2850,2750,2650,2550,2450,2350,2250,2150,2050,2010,1970,1930,1890,1850],
        (true, false, Metric.Sprint) => [6.7m,6.8m,6.9m,7.0m,7.1m,7.3m,7.5m,7.7m,7.9m,8.1m,8.3m,8.5m,8.7m,8.9m,9.1m,9.3m,9.5m,9.7m,9.9m,10.1m],
        (true, true, Metric.Sprint) => [6.6m,6.7m,6.8m,6.9m,7.0m,7.2m,7.4m,7.6m,7.8m,8.0m,8.2m,8.4m,8.6m,8.8m,9.0m,9.2m,9.4m,9.6m,9.8m,10.0m],
        (false, false, Metric.Sprint) => [7.5m,7.6m,7.7m,8.0m,8.3m,8.5m,8.7m,8.9m,9.1m,9.3m,9.5m,9.7m,9.9m,10.1m,10.3m,10.5m,10.7m,10.9m,11.1m,11.3m],
        (false, true, Metric.Sprint) => [7.4m,7.5m,7.6m,7.9m,8.2m,8.4m,8.6m,8.8m,9.0m,9.2m,9.4m,9.6m,9.8m,10.0m,10.2m,10.4m,10.6m,10.8m,11.0m,11.2m],
        (true, false, Metric.Reach) => [24.9m,23.1m,21.3m,19.5m,17.7m,16.3m,14.9m,13.5m,12.1m,10.7m,9.3m,7.9m,6.5m,5.1m,3.7m,2.7m,1.7m,0.7m,-0.3m,-1.3m],
        (true, true, Metric.Reach) => [25.1m,23.3m,21.5m,19.9m,18.2m,16.8m,15.4m,14.0m,12.6m,11.2m,9.8m,8.4m,7.0m,5.6m,4.2m,3.2m,2.2m,1.2m,0.2m,-0.8m],
        (false, false, Metric.Reach) => [25.8m,24.0m,22.2m,20.6m,19.0m,17.7m,16.4m,15.1m,13.8m,12.5m,11.2m,9.9m,8.6m,7.3m,6.0m,5.2m,4.4m,3.6m,2.8m,2.0m],
        (false, true, Metric.Reach) => [26.3m,24.4m,22.4m,21.0m,19.5m,18.2m,16.9m,15.6m,14.3m,13.0m,11.7m,10.4m,9.1m,7.8m,6.5m,5.7m,4.9m,4.1m,3.3m,2.5m],
        (true, false, Metric.Jump) => [273,268,263,256,248,244,240,236,232,228,224,220,216,212,208,203,198,193,188,183],
        (true, true, Metric.Jump) => [275,270,265,258,250,246,242,238,234,230,226,222,218,214,210,205,200,195,190,185],
        (false, false, Metric.Jump) => [207,201,195,188,181,178,175,172,169,166,163,160,157,154,151,146,141,136,131,126],
        (false, true, Metric.Jump) => [208,202,196,189,182,179,176,173,170,167,164,161,158,155,152,147,142,137,132,127],
        (true, false, Metric.Strength) => [19,18,17,16,15,15,14,14,13,13,12,12,11,11,10,9,8,7,6,5],
        (true, true, Metric.Strength) => [20,19,18,17,16,16,15,15,14,14,13,13,12,12,11,10,9,8,7,6],
        (false, false, Metric.Strength) => [56,54,52,49,46,44,42,40,38,36,34,32,30,28,26,24,22,20,18,16],
        (false, true, Metric.Strength) => [57,55,53,50,47,45,43,41,39,37,35,33,31,29,27,25,23,21,19,17],
        (true, false, Metric.Endurance) => Seconds(["3:17","3:22","3:27","3:34","3:42","3:47","3:52","3:57","4:02","4:07","4:12","4:17","4:22","4:27","4:32","4:52","5:12","5:32","5:52","6:12"]),
        (true, true, Metric.Endurance) => Seconds(["3:15","3:20","3:25","3:32","3:40","3:45","3:50","3:55","4:00","4:05","4:10","4:15","4:20","4:25","4:30","4:50","5:10","5:30","5:50","6:10"]),
        (false, false, Metric.Endurance) => Seconds(["3:18","3:24","3:30","3:37","3:44","3:49","3:54","3:59","4:04","4:09","4:14","4:19","4:24","4:29","4:34","4:44","4:54","5:04","5:14","5:24"]),
        (false, true, Metric.Endurance) => Seconds(["3:16","3:22","3:28","3:35","3:42","3:47","3:52","3:57","4:02","4:07","4:12","4:17","4:22","4:27","4:32","4:42","4:52","5:02","5:12","5:22"]),
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    private static decimal[] Seconds(IReadOnlyList<string> values) => values
        .Select(value => value.Split(':'))
        .Select(parts => decimal.Parse(parts[0]) * 60 + decimal.Parse(parts[1]))
        .ToArray();
}
