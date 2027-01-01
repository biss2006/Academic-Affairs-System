using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal sealed class VenueDisplayAnnouncementsCommands(AppDbContext db)
{
    public async Task<AnnouncementChange> CreateAsync(UpsertVenueDisplayAnnouncementRequest request, CancellationToken cancellationToken)
    {
        var announcement = new VenueDisplayAnnouncement { Title = request.Title.Trim(), Content = request.Content.Trim() };
        var error = Validate(announcement, request);
        if (error is not null) return new AnnouncementChange.Invalid(error);
        if (!await TargetExistsAsync(request.Scope, request.TargetId, cancellationToken)) return new AnnouncementChange.Invalid(SharedResourceText.Get("VenueDisplayAnnouncements.Messages.DisplayTargetUnavailable"));
        Apply(announcement, request);
        db.VenueDisplayAnnouncements.Add(announcement);
        await db.SaveChangesAsync(cancellationToken);
        return new AnnouncementChange.Created(announcement.Id);
    }

    public async Task<AnnouncementChange> UpdateAsync(Guid id, UpsertVenueDisplayAnnouncementRequest request, CancellationToken cancellationToken)
    {
        var announcement = await db.VenueDisplayAnnouncements.FindAsync([id], cancellationToken);
        if (announcement is null) return new AnnouncementChange.Missing();
        announcement.Title = request.Title.Trim();
        announcement.Content = request.Content.Trim();
        var error = Validate(announcement, request);
        if (error is not null) return new AnnouncementChange.Invalid(error);
        if (!await TargetExistsAsync(request.Scope, request.TargetId, cancellationToken)) return new AnnouncementChange.Invalid(SharedResourceText.Get("VenueDisplayAnnouncements.Messages.DisplayTargetUnavailable"));
        Apply(announcement, request);
        await db.SaveChangesAsync(cancellationToken);
        return new AnnouncementChange.Saved();
    }

    public async Task<AnnouncementChange> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var announcement = await db.VenueDisplayAnnouncements.FindAsync([id], cancellationToken);
        if (announcement is null) return new AnnouncementChange.Missing();
        db.VenueDisplayAnnouncements.Remove(announcement);
        await db.SaveChangesAsync(cancellationToken);
        return new AnnouncementChange.Saved();
    }

    private static string? Validate(VenueDisplayAnnouncement announcement, UpsertVenueDisplayAnnouncementRequest request)
    {
        if (announcement.Title.Length is < 1 or > 120) return SharedResourceText.Get("VenueDisplay.Announcements.TitleLength");
        if (announcement.Content.Length is < 1 or > 1000) return SharedResourceText.Get("VenueDisplay.Announcements.ContentLength");
        if (request.Scope != VenueDisplayAnnouncementScope.School && !request.TargetId.HasValue) return SharedResourceText.Get("VenueDisplay.Announcements.ScopeTargetRequired");
        if (request.Scope == VenueDisplayAnnouncementScope.School && request.TargetId.HasValue) return SharedResourceText.Get("VenueDisplay.Announcements.SchoolTargetNotAllowed");
        if (request.EndsAt.HasValue && request.StartsAt.HasValue && request.EndsAt <= request.StartsAt) return SharedResourceText.Get("VenueDisplay.Announcements.EndAfterStart");
        return null;
    }

    private static void Apply(VenueDisplayAnnouncement announcement, UpsertVenueDisplayAnnouncementRequest request)
    {
        announcement.Scope = request.Scope;
        announcement.TargetId = request.Scope == VenueDisplayAnnouncementScope.School ? null : request.TargetId;
        announcement.IsPublished = request.IsPublished;
        announcement.IsPinned = request.IsPinned;
        announcement.IsUrgent = request.IsUrgent;
        announcement.Priority = request.Priority;
        announcement.StartsAt = request.StartsAt;
        announcement.EndsAt = request.EndsAt;
        announcement.UpdatedAt = DateTime.UtcNow;
    }

    private Task<bool> TargetExistsAsync(VenueDisplayAnnouncementScope scope, Guid? targetId, CancellationToken cancellationToken) => scope switch
    {
        VenueDisplayAnnouncementScope.School => Task.FromResult(true),
        VenueDisplayAnnouncementScope.Campus => db.Campuses.AnyAsync(x => x.Id == targetId && x.IsEnabled, cancellationToken),
        VenueDisplayAnnouncementScope.Building => db.Buildings.AnyAsync(x => x.Id == targetId && x.IsEnabled, cancellationToken),
        VenueDisplayAnnouncementScope.Classroom => db.Classrooms.AnyAsync(x => x.Id == targetId && x.IsEnabled, cancellationToken),
        _ => Task.FromResult(false)
    };
}
