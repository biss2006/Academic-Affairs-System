using System.Globalization;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.CourseSelection.Application;

internal static class WaitlistReason
{
    public const string Promoted = "CourseSelection.Waitlist.Promoted";
    public const string OtherClass = "CourseSelection.Waitlist.OtherClass";
    public const string RoundClosed = "CourseSelection.Waitlist.RoundClosed";
    public const string StatusChange = "CourseSelection.Waitlist.StatusChange";

    // Eligibility arguments are numeric limits, credit totals or overlap percentages.
    public static string Encode(string key, object?[] arguments) =>
        arguments.Length == 0 ? key : string.Join('|', new[] { key }.Concat(
            arguments.Select(value => Convert.ToString(value, CultureInfo.InvariantCulture))));

    public static string? Display(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return stored;
        if (!stored.StartsWith("CourseSelection.", StringComparison.Ordinal) &&
            !stored.StartsWith("CourseSelections.", StringComparison.Ordinal))
        {
            // Existing audit rows contain rendered snapshots.
            foreach (var key in new[] { Promoted, OtherClass, RoundClosed, StatusChange })
                if (SharedResourceText.MatchesTranslation(stored, key))
                    return SharedResourceText.Get(key);
            return stored;
        }

        var parts = stored.Split('|');
        var args = new object?[parts.Length - 1];
        for (var i = 1; i < parts.Length; i++)
        {
            if (!decimal.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return stored;
            args[i - 1] = value;
        }
        return SharedResourceText.Get(parts[0], args);
    }
}
