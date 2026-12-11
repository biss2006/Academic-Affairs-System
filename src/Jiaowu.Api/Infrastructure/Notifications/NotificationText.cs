using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Infrastructure.Notifications;

public readonly struct NotificationText
{
    private readonly string? literal;
    private readonly Func<CultureInfo, string>? translate;

    private NotificationText(string literal) => this.literal = literal;
    private NotificationText(Func<CultureInfo, string> translate) => this.translate = translate;

    public static implicit operator NotificationText(string literal) => new(literal);

    public static NotificationText Resource(string key, params object?[] arguments) =>
        new(culture => SharedResourceText.GetForCulture(culture, key, arguments
            .Select(argument => argument is NotificationText message ? message.Render(culture) : argument)
            .ToArray()));

    public static NotificationText Rendered(Func<CultureInfo, string> translate) => new(translate);

    public string Render(CultureInfo culture) => translate?.Invoke(culture) ?? literal ?? string.Empty;

    internal static Notification Create(
        Guid userId, NotificationText title, NotificationText content,
        string? linkUrl, NotificationCategory category)
    {
        var notification = new Notification
        {
            UserId = userId,
            Title = title.Render(CultureInfo.InvariantCulture),
            Content = content.Render(CultureInfo.InvariantCulture),
            LinkUrl = linkUrl,
            Category = category
        };
        if (title.translate is null && content.translate is null) return notification;

        foreach (var culture in AppCultures.Supported.Where(x => x.Name != AppCultures.Default))
        {
            notification.Translations.Add(new NotificationTranslation
            {
                Culture = culture.Name,
                Title = title.Render(culture),
                Content = content.Render(culture)
            });
        }
        return notification;
    }
}
