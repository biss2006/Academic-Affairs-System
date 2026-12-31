using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Graduation.Contracts;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal sealed class RetakeReminderCommands(AppDbContext db, TimeProvider timeProvider)
{
    private readonly RetakeReminderStore store = new(db);

    internal async Task<GraduationResult> Save(Guid batchId, GraduationRetakeGradeReminderRequest request, CancellationToken token)
    {
        if (!await store.BatchExistsAsync(batchId, token)) return GraduationResult.Missing();
        var sendAt = request.SendAt.UtcDateTime;
        if (sendAt <= timeProvider.GetUtcNow().UtcDateTime)
            return GraduationResult.Invalid(SharedResourceText.Get("GraduationRetakeGradeReminders.Messages.FutureTimeRequired"));
        if (!await db.AcademicTerms.AnyAsync(term => term.Id == request.AcademicTermId && !term.IsArchived, token))
            return GraduationResult.Invalid(SharedResourceText.Get("GraduationRetakeGradeReminders.Messages.ActiveTermRequired"));

        var reminder = store.Find(batchId);
        var updated = await reminder.Where(x => x.ProcessedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.AcademicTermId, request.AcademicTermId)
                .SetProperty(x => x.SendAt, sendAt), token);
        if (updated > 0) return new GraduationResult(GraduationStatus.Saved);
        var existing = await reminder.AsNoTracking().SingleOrDefaultAsync(token);
        if (existing is not null)
        {
            if (existing.ProcessedAt.HasValue) return GraduationResult.Conflict("GraduationRetakeGradeReminders.Messages.AlreadyProcessed");
            if (existing.AcademicTermId == request.AcademicTermId && existing.SendAt == sendAt)
                return new GraduationResult(GraduationStatus.Saved);
            return GraduationResult.Conflict("GraduationRetakeGradeReminders.Messages.SettingsChanged");
        }

        var newReminder = new GraduationRetakeGradeReminder
        {
            GraduationAuditBatchId = batchId,
            AcademicTermId = request.AcademicTermId,
            SendAt = sendAt
        };
        db.GraduationRetakeGradeReminders.Add(newReminder);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException)
        {
            if (!await reminder.AnyAsync(token)) throw;
            return GraduationResult.Conflict("GraduationRetakeGradeReminders.Messages.SettingsChanged");
        }
        finally
        {
            db.Entry(newReminder).State = EntityState.Detached;
        }
        return new GraduationResult(GraduationStatus.Saved);
    }

    internal async Task<GraduationResult> Cancel(Guid batchId, CancellationToken token)
    {
        if (!await store.BatchExistsAsync(batchId, token)) return GraduationResult.Missing();
        var reminder = store.Find(batchId);
        var deleted = await reminder.Where(x => x.ProcessedAt == null).ExecuteDeleteAsync(token);
        return deleted > 0 || !await reminder.AnyAsync(token)
            ? new GraduationResult(GraduationStatus.Saved)
            : GraduationResult.Conflict("GraduationRetakeGradeReminders.Messages.AlreadyProcessed");
    }
}
