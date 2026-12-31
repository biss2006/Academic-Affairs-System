using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Domain;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed class MoodleCourseCommands(AppDbContext db, ICurrentUserDataScope scope)
{
    private readonly TeachingTaskAccess access = new(db, scope);

    internal async Task<ScheduleResult> Set(Guid id, string? value, CancellationToken cancellationToken)
    {
        var task = await access.ScopedTasks().Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (task is null) return ScheduleResult.Missing();
        if (!access.CanManage(task.Course!)) return new ScheduleResult(ScheduleStatus.Denied);
        var url = ScheduleRules.Normalize(value);
        if (url is not null && !IsValid(url)) return InvalidUrl();
        task.MoodleCourseUrl = url;
        await db.SaveChangesAsync(cancellationToken);
        return ScheduleResult.Updated();
    }

    internal async Task<ScheduleResult> SetBatch(
        Guid termId, Guid courseId, string? value, CancellationToken cancellationToken)
    {
        var error = await access.MoodleCourseError(courseId, cancellationToken);
        if (error is not null) return error;
        var url = ScheduleRules.Normalize(value);
        if (url is null || !IsValid(url)) return InvalidUrl();
        var updated = await access.PublishedTasks(termId, courseId)
            .Where(x => x.MoodleCourseUrl == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.MoodleCourseUrl, url), cancellationToken);
        return ScheduleResult.Updated(new { updated });
    }

    private static bool IsValid(string url) =>
        url.Length <= 2048 && Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo);

    private static ScheduleResult InvalidUrl() =>
        ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.InvalidMoodleUrl"));
}
