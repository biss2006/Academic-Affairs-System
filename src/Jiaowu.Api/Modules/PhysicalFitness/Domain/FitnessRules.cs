using System.Text.RegularExpressions;

namespace Jiaowu.Api.Modules.PhysicalFitness.Domain;

internal static class FitnessRules
{
    internal static bool TryParseAcademicYear(string? value, out int start)
    {
        start = 0;
        var match = Regex.Match(value ?? "", @"^(\d{4})-(\d{4})$");
        return match.Success && int.TryParse(match.Groups[1].Value, out start) &&
            int.TryParse(match.Groups[2].Value, out var end) && end == start + 1;
    }

    internal static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
