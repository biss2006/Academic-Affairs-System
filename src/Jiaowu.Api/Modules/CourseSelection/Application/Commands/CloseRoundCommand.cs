using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Commands;

internal sealed class CloseRoundCommand(AppDbContext db)
{
    public async Task<EnrollmentResult> CloseRound(Guid id, CancellationToken cancellationToken)
    {
        return await db.ExecuteInRetriableTransactionAsync<EnrollmentResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var round = await db.CourseSelectionRounds
                    .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
                if (round is null) return new EnrollmentResult.Missing();
                if (round.Status != CourseSelectionRoundStatus.Open)
                    return new EnrollmentResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.OnlyOpenEnrollmentRoundsCanBeClosed"));

                var enrollments = await db.CourseEnrollments
                    .Include(x => x.Student)
                    .Include(x => x.CourseSelectionOffering)
                    .ThenInclude(x => x!.TeachingTask)
                    .ThenInclude(x => x!.Course)
                    .Where(x =>
                        x.CourseSelectionOffering!.CourseSelectionRoundId == id)
                    .ToListAsync(cancellationToken);
                var waitlisted = enrollments
                    .Where(x => x.Status == CourseEnrollmentStatus.Waitlisted)
                    .ToList();
                var now = DateTime.UtcNow;
                foreach (var enrollment in waitlisted)
                {
                    enrollment.Status = CourseEnrollmentStatus.Expired;
                    enrollment.WithdrawnAt = now;
                    enrollment.WaitlistResolvedAt = now;
                    enrollment.WaitlistResolutionReason = WaitlistReason.RoundClosed;
                }

                var participantGroups = enrollments
                    .Where(x => x.Student!.UserId.HasValue)
                    .GroupBy(x => new
                    {
                        x.StudentId,
                        UserId = x.Student!.UserId!.Value
                    })
                    .ToList();
                foreach (var participant in participantGroups)
                {
                    var selectedCourses = participant
                        .Where(x => x.Status == CourseEnrollmentStatus.Enrolled)
                        .Select(x => x.CourseSelectionOffering!.TeachingTask!.Course!.Name)
                        .Distinct()
                        .OrderBy(x => x)
                        .ToArray();
                    var unsuccessfulCourses = participant
                        .Where(x => x.Status == CourseEnrollmentStatus.Expired)
                        .Select(x => x.CourseSelectionOffering!.TeachingTask!.Course!.Name)
                        .Distinct()
                        .OrderBy(x => x)
                        .ToArray();
                    db.Notifications.Add(NotificationText.Create(participant.Key.UserId,
                        NotificationText.Resource("Notifications.Templates.CourseSelection.RoundResult.Title", round.Name),
                        BuildRoundResultContent(
                            round.Name,
                            selectedCourses,
                            unsuccessfulCourses),
                        "/course-selections", NotificationCategory.CourseSelection));
                }

                round.Status = CourseSelectionRoundStatus.Closed;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new EnrollmentResult.Closed(waitlisted.Count, participantGroups.Count);
            },
            cancellationToken,
            IsolationLevel.Serializable);
    }

    private static NotificationText BuildRoundResultContent(
        string roundName,
        IReadOnlyCollection<string> selectedCourses,
        IReadOnlyCollection<string> unsuccessfulCourses)
    {
        var parts = new List<NotificationText> { NotificationText.Resource("Notifications.Templates.CourseSelection.RoundResult.Closed", roundName) };
        parts.Add(selectedCourses.Count == 0
            ? NotificationText.Resource("Notifications.Templates.CourseSelection.RoundResult.NoneSelected")
            : NotificationText.Resource("Notifications.Templates.CourseSelection.RoundResult.Selected", selectedCourses.Count, FormatCourseNames(selectedCourses)));
        if (unsuccessfulCourses.Count > 0)
        {
            parts.Add(
                NotificationText.Resource("Notifications.Templates.CourseSelection.RoundResult.NotSelected", unsuccessfulCourses.Count, FormatCourseNames(unsuccessfulCourses)));
        }

        return NotificationText.Rendered(culture => string.Concat(parts.Select(part => part.Render(culture))));
    }

    private static NotificationText FormatCourseNames(IReadOnlyCollection<string> courses)
    {
        const int visibleCount = 8;
        const int visibleNameLength = 40;
        var names = courses.Take(visibleCount)
            .Select(name => name.Length <= visibleNameLength
                ? NotificationText.Resource("Notifications.Templates.CourseSelection.RoundResult.CourseName", name)
                : NotificationText.Resource("Notifications.Templates.CourseSelection.RoundResult.TruncatedCourseName", name[..visibleNameLength]));
        var result = NotificationText.Rendered(culture => string.Join(
            SharedResourceText.GetForCulture(culture, "ApprovalForms.Formatting.ListSeparator"),
            names.Select(name => name.Render(culture))));
        return courses.Count > visibleCount
            ? NotificationText.Resource("Notifications.Templates.CourseSelection.RoundResult.PartialCourseList", result, courses.Count)
            : result;
    }
}
