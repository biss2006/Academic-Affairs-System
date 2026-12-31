using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

internal sealed class RetakeReminderQueries(RetakeReminderStore store)
{
    internal async Task<GraduationResult> Get(Guid batchId, CancellationToken token)
    {
        if (!await store.BatchExistsAsync(batchId, token)) return GraduationResult.Missing();
        var reminder = await store.Find(batchId).AsNoTracking().SingleOrDefaultAsync(token);
        return GraduationResult.Found(reminder is null ? null : new
        {
            reminder.AcademicTermId,
            SendAt = DateTime.SpecifyKind(reminder.SendAt, DateTimeKind.Utc),
            ProcessedAt = reminder.ProcessedAt is { } value
                ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : (DateTime?)null,
            reminder.NotificationCount
        });
    }
}
