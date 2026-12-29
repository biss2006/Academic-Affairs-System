namespace Jiaowu.Api.Modules.Attendance.Domain;

internal static class ExamEligibilityRules
{
    internal static bool EligibleForReview(int absent, int leave, int totalHours) =>
        absent > 3 || (totalHours > 0 && leave * 3L > totalHours * 2L);
}
