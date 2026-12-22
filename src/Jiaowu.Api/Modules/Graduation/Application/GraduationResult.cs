using System.Globalization;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Graduation.Application;

internal enum GraduationStatus { Found, Created, Queued, Saved, Invalid, Missing, Forbidden, Conflict, Failed }

internal sealed record GraduationResult(GraduationStatus Status, object? Value = null, string? Detail = null)
{
    public static GraduationResult Found(object? value) => new(GraduationStatus.Found, value);
    public static GraduationResult Missing() => new(GraduationStatus.Missing);
    public static GraduationResult Invalid(string message) => new(GraduationStatus.Invalid, Detail: message);
    public static GraduationResult Conflict(string key) => new(GraduationStatus.Conflict, Detail: SharedResourceText.Get(key));
}

internal sealed record GraduationExport(int GraduationYear, int EnrollmentYear, List<IReadOnlyList<object?>> Rows);

internal static class GraduationText
{
    public const string ManagerRequired = "GraduationAudits.Job.ManagerRequired";
    public const string RetryLimit = "GraduationAudits.Job.RetryLimit";
    public const string Referenced = "GraduationAudits.Job.Referenced";
    public static bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    public static string? Error(string? value) => value is ManagerRequired or RetryLimit or Referenced
        ? SharedResourceText.Get(value) : value;

    public static string Limit(string value, int length) => value.Length <= length ? value :
        value[..(char.IsHighSurrogate(value[length - 1]) ? length - 1 : length)];
}
