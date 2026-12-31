using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application;

internal sealed class RetakeReminderStore(AppDbContext db)
{
    internal IQueryable<GraduationRetakeGradeReminder> Find(Guid batchId) =>
        db.GraduationRetakeGradeReminders.Where(x => x.GraduationAuditBatchId == batchId);

    internal Task<bool> BatchExistsAsync(Guid batchId, CancellationToken token) =>
        db.GraduationAuditBatches.AnyAsync(x => x.Id == batchId, token);
}
