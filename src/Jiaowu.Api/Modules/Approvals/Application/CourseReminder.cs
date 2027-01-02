using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Approvals;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application;

internal sealed class CourseReminder(AppDbContext db, Guid userId)
{
    private const int CooldownHours = 24;
    private sealed record Target(DateTime Submitted, string? Role, Guid CollegeId);

    private static string Receipt(string type, Guid id) => $"/approvals?tab=mine&progressType={type}&progressId={id}&reminder=1";

    private async Task<Target?> FindAsync(string type, Guid id, CancellationToken ct) => type switch
    {
        CourseApprovalRouting.Exemption => await db.CourseExemptions
            .Where(x => x.Id == id && x.Student!.UserId == userId && x.Status == ApprovalStatus.Submitted)
            .Select(x => new Target(x.SubmittedAt, x.ReviewerRoleSnapshot, x.TeachingTask!.Course!.CollegeId)).SingleOrDefaultAsync(ct),
        CourseApprovalRouting.Deferred => await db.DeferredExams
            .Where(x => x.Id == id && x.Student!.UserId == userId && x.Status == ApprovalStatus.Submitted)
            .Select(x => new Target(x.SubmittedAt, x.ReviewerRoleSnapshot, x.TeachingTask!.Course!.CollegeId)).SingleOrDefaultAsync(ct),
        CourseApprovalRouting.Substitution => await db.CourseSubstitutions
            .Where(x => x.Id == id && x.Student!.UserId == userId && x.Status == ApprovalStatus.Submitted)
            .Select(x => new Target(x.SubmittedAt, x.ReviewerRoleSnapshot, x.Student!.AdministrativeClass!.Major!.CollegeId)).SingleOrDefaultAsync(ct),
        _ => null
    };

    public async Task<CourseReminderInfo?> GetAsync(string type, Guid id, CancellationToken ct)
    {
        var target = await FindAsync(type, id, ct);
        return target is null ? null : await StatusAsync(type, id, target, ct);
    }

    private async Task<CourseReminderInfo?> StatusAsync(string type, Guid id, Target target, CancellationToken ct)
    {
        if (!await db.SystemFeatureSettings.AnyAsync(x => x.Key == "ApprovalTimeliness" && x.IsEnabled, ct)) return null;
        var holidays = await ApprovalTimeliness.HolidaysAsync(db, ct);
        var deadline = ApprovalTimeliness.DeadlineUtc(target.Submitted, holidays);
        var link = Receipt(type, id);
        var last = await db.Notifications.Where(x => x.UserId == userId && x.Category == NotificationCategory.Approval &&
            x.LinkUrl == link && x.CreatedAt >= target.Submitted).MaxAsync(x => (DateTime?)x.CreatedAt, ct);
        var previous = last.HasValue ? DateTime.SpecifyKind(last.Value, DateTimeKind.Utc) : (DateTime?)null;
        var next = previous?.AddHours(CooldownHours) ?? deadline;
        if (next < deadline) next = deadline;
        return new(deadline, previous, next, DateTime.UtcNow >= next,
            ApprovalTimeliness.MissingHolidayYears(target.Submitted, deadline, holidays));
    }

    public Task<ApprovalCommandResult> SendAsync(string type, Guid id, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var target = await FindAsync(type, id, ct);
            if (target is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            var status = await StatusAsync(type, id, target, ct);
            if (status?.CanSend != true)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("Approvals.Reminder.Unavailable"));
            var label = NotificationText.Resource(type switch
            {
                CourseApprovalRouting.Exemption => "Approvals.Course.Exemption",
                CourseApprovalRouting.Deferred => "Approvals.Course.Deferred",
                CourseApprovalRouting.Substitution => "Approvals.Course.Substitution",
                _ => throw new ArgumentOutOfRangeException(nameof(type))
            });
            var title = NotificationText.Resource("Notifications.Templates.Approvals.ReminderTitle", label);
            var count = await new CourseApprovalRouting(db).QueueAsync(type, id, target.Role ?? "AnyManager",
                target.CollegeId, title, NotificationText.Resource("Notifications.Templates.Approvals.ReminderBody"), ct, userId);
            if (count == 0)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("Approvals.Reminder.NoReviewer"));
            var receipt = NotificationText.Create(userId, title,
                NotificationText.Resource("Notifications.Templates.Approvals.ReminderSent"), Receipt(type, id), NotificationCategory.Approval);
            receipt.ExternalDeliveryPlannedAt = DateTime.UtcNow;
            db.Notifications.Add(receipt);
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);
}
