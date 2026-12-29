using System.Net;
using System.Text.RegularExpressions;

namespace Jiaowu.Api.Modules.Notifications.Domain;

internal static class NotificationRules
{
    internal const int MaximumSelectedRecipients = 500;

    internal static bool ValidQuietHours(int start, int end) =>
        start is >= 0 and < 1440 && end is >= 0 and < 1440 && start != end;

    internal static string PlainText(string html)
    {
        var withoutTags = Regex.Replace(html, "<[^>]+>", " ");
        return WebUtility.HtmlDecode(withoutTags).Trim();
    }
}
