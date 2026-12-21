using System.Globalization;
using System.Text.Json;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;

namespace Jiaowu.Api.Modules.Scheduling.Application;

internal static class ScheduleJobText
{
    // Existing jobs contain plain text. Keep localized snapshots in the same string fields.
    private const string Prefix = "schedule:v1:";
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private static readonly JsonSerializerOptions SnapshotOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };

    public static string Store(NotificationText text) =>
        Prefix + JsonSerializer.Serialize(new[] { text.Render(CultureInfo.InvariantCulture), text.Render(English) }, SnapshotOptions);

    public static string Failure(Exception exception)
    {
        var message = exception is ScheduleJobException validation
            ? Store(validation.Detail) : Store(NotificationText.Resource("Schedules.Job.ExecutionFailed"));
        return message.Length <= 2000 ? message : Store(NotificationText.Resource("Schedules.Job.ExecutionFailed"));
    }

    public static string Read(string message)
    {
        if (!message.StartsWith(Prefix, StringComparison.Ordinal)) return message;
        try
        {
            if (JsonSerializer.Deserialize<string[]>(message[Prefix.Length..]) is [string zh, string en])
                return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en" ? en : zh;
        }
        catch (JsonException)
        {
            return SharedResourceText.Get("Schedules.Job.ExecutionFailed");
        }
        return SharedResourceText.Get("Schedules.Job.ExecutionFailed");
    }
}

internal sealed class ScheduleJobException(NotificationText detail)
    : InvalidOperationException(detail.Render(CultureInfo.InvariantCulture))
{
    public NotificationText Detail { get; } = detail;
}
