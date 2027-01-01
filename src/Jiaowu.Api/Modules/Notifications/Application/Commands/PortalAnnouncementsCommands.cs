using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal sealed class PortalAnnouncementsCommands(AppDbContext db)
{
    private static readonly string[] Categories = ["General", "Teaching", "Exams"];

    public async Task<AnnouncementChange> CreateAsync(PortalAnnouncementRequest request, CancellationToken ct)
    {
        var error = Validate(request);
        if (error != null) return new AnnouncementChange.Invalid(error);
        var item = new PortalAnnouncement { Title = request.Title.Trim(), Content = request.Content.Trim(), Category = request.Category, Publisher = request.Publisher.Trim() };
        Apply(item, request);
        db.PortalAnnouncements.Add(item);
        await db.SaveChangesAsync(ct);
        return new AnnouncementChange.Created(item.Id);
    }

    public async Task<AnnouncementChange> UpdateAsync(Guid id, PortalAnnouncementRequest request, CancellationToken ct)
    {
        var error = Validate(request);
        if (error != null) return new AnnouncementChange.Invalid(error);
        var item = await db.PortalAnnouncements.FindAsync([id], ct);
        if (item == null) return new AnnouncementChange.Missing();
        item.Title = request.Title.Trim();
        item.Content = request.Content.Trim();
        item.Category = request.Category;
        item.Publisher = request.Publisher.Trim();
        Apply(item, request);
        await db.SaveChangesAsync(ct);
        return new AnnouncementChange.Saved();
    }

    private static string? Validate(PortalAnnouncementRequest r) =>
        string.IsNullOrWhiteSpace(r.Title) || string.IsNullOrWhiteSpace(r.Content) || string.IsNullOrWhiteSpace(r.Publisher) ||
        !Categories.Contains(r.Category) || (r.StartsAt.HasValue && r.EndsAt.HasValue && r.StartsAt >= r.EndsAt)
            ? SharedResourceText.Get("PortalAnnouncements.InvalidInput") : null;
    private static void Apply(PortalAnnouncement item, PortalAnnouncementRequest r) {
        item.IsRichText = r.IsRichText;
        item.IsPublished = r.IsPublished;
        item.IsPinned = r.IsPinned;
        item.StartsAt = r.StartsAt;
        item.EndsAt = r.EndsAt;
        item.UpdatedAt = DateTime.UtcNow;
    }
}
