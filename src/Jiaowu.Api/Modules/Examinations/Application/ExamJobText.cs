using System.Globalization;
using System.Text.Json;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;

namespace Jiaowu.Api.Modules.Examinations.Application;

internal static class ExamJobText
{
    private const string Prefix = "exam:v1:";
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };

    // Keep complete summaries in both languages. Drop trailing detail lines if the column would overflow.
    public static string Store(NotificationText summary, IReadOnlyList<NotificationText>? details = null)
    {
        for (var count = Math.Min(details?.Count ?? 0, 10); count >= 0; count--)
        {
            string Render(CultureInfo culture) => string.Join(" ",
                (details ?? []).Take(count).Prepend(summary).Select(x => x.Render(culture)));
            var value = Prefix + JsonSerializer.Serialize(new[]
            {
                Render(CultureInfo.InvariantCulture), Render(CultureInfo.GetCultureInfo("en-US"))
            }, Options);
            if (value.Length <= 2000) return value;
        }
        throw new InvalidOperationException("Exam job summary exceeds storage limit.");
    }

    public static string? Read(string? value)
    {
        if (value is "Exams.Job.ArrangeQueued" or "Exams.Job.PublishQueued" or
            "Exams.Job.ArrangeRunning" or "Exams.Job.MakeupRunning" or "Exams.Job.PublishRunning" or
            "Exams.Job.ArrangeDone" or "Exams.Job.PublishDone" or "Exams.Job.ArrangeFailed" or
            "Exams.Job.SignInQueued" or "Exams.Job.SignInRunning" or "Exams.Job.SignInDone" or
            "Exams.Job.SignInFailed" or "Exams.Job.SignInEmpty" or "Exams.Job.Missing" or
            "Exams.Job.ManagerRequired" or "Exams.Job.Invalid" or "Exams.Export.NoSessions" or
            "Exams.Job.PublishFailed" or "Exams.Job.Stopped" or "Exams.Job.RetryLimit")
            return SharedResourceText.Get(value);
        if (value is null || !value.StartsWith(Prefix, StringComparison.Ordinal)) return value;
        try
        {
            if (JsonSerializer.Deserialize<string[]>(value[Prefix.Length..]) is [string zh, string en])
                return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en" ? en : zh;
        }
        catch (JsonException)
        {
            return SharedResourceText.Get("Exams.Job.Invalid");
        }
        return SharedResourceText.Get("Exams.Job.Invalid");
    }
}
