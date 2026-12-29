using Jiaowu.Api.Modules.Attendance.Domain;

namespace Jiaowu.Api.Tests;

public sealed class AttendanceEligibilityRulesTests
{
    [Theory]
    [InlineData(3, 20, 30, false)]
    [InlineData(4, 0, 30, true)]
    [InlineData(0, 21, 30, true)]
    [InlineData(0, 1, 0, false)]
    public void ReviewRequiresMoreThanThreeAbsencesOrTwoThirdsLeave(
        int absent, int leave, int hours, bool expected)
    {
        Assert.Equal(expected, ExamEligibilityRules.EligibleForReview(absent, leave, hours));
    }
}
