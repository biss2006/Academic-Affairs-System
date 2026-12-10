using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
[Route("api/graduation-audits/batches/{batchId:guid}/retake-grade-reminder")]
public sealed class GraduationRetakeGradeRemindersController(
    AppDbContext db, TimeProvider timeProvider) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Get(Guid batchId, CancellationToken token)
    {
        if (!await BatchExistsAsync(batchId, token)) return NotFound();
        var reminder = await Find(batchId).AsNoTracking().SingleOrDefaultAsync(token);
        return reminder is null ? NoContent() : Ok(new
        {
            reminder.AcademicTermId,
            SendAt = DateTime.SpecifyKind(reminder.SendAt, DateTimeKind.Utc),
            ProcessedAt = reminder.ProcessedAt is { } value
                ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : (DateTime?)null,
            reminder.NotificationCount
        });
    }

    [HttpPut]
    public async Task<ActionResult> Save(Guid batchId, GraduationRetakeGradeReminderRequest request, CancellationToken token)
    {
        if (!await BatchExistsAsync(batchId, token)) return NotFound();
        var sendAt = request.SendAt.UtcDateTime;
        if (sendAt <= timeProvider.GetUtcNow().UtcDateTime)
            return ValidationProblem(detail: SharedResourceText.Get("GraduationRetakeGradeReminders.Messages.FutureTimeRequired"));
        if (!await db.AcademicTerms.AnyAsync(term => term.Id == request.AcademicTermId && !term.IsArchived, token))
            return ValidationProblem(detail: SharedResourceText.Get("GraduationRetakeGradeReminders.Messages.ActiveTermRequired"));

        var reminder = Find(batchId);
        var updated = await reminder.Where(x => x.ProcessedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.AcademicTermId, request.AcademicTermId)
                .SetProperty(x => x.SendAt, sendAt), token);
        if (updated > 0) return NoContent();
        var existing = await reminder.AsNoTracking().SingleOrDefaultAsync(token);
        if (existing is not null)
        {
            if (existing.ProcessedAt.HasValue) return AlreadyProcessed();
            if (existing.AcademicTermId == request.AcademicTermId && existing.SendAt == sendAt)
                return NoContent();
            return SettingsChanged();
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
            return SettingsChanged();
        }
        finally
        {
            db.Entry(newReminder).State = EntityState.Detached;
        }
        return NoContent();
    }

    [HttpDelete]
    public async Task<ActionResult> Cancel(Guid batchId, CancellationToken token)
    {
        if (!await BatchExistsAsync(batchId, token)) return NotFound();
        var reminder = Find(batchId);
        var deleted = await reminder.Where(x => x.ProcessedAt == null).ExecuteDeleteAsync(token);
        return deleted > 0 || !await reminder.AnyAsync(token) ? NoContent() : AlreadyProcessed();
    }

    private IQueryable<GraduationRetakeGradeReminder> Find(Guid batchId) =>
        db.GraduationRetakeGradeReminders.Where(x => x.GraduationAuditBatchId == batchId);

    private Task<bool> BatchExistsAsync(Guid batchId, CancellationToken token) =>
        db.GraduationAuditBatches.AnyAsync(x => x.Id == batchId, token);

    private ConflictObjectResult AlreadyProcessed() => Conflict(new ProblemDetails
    {
        Detail = SharedResourceText.Get("GraduationRetakeGradeReminders.Messages.AlreadyProcessed")
    });

    private ConflictObjectResult SettingsChanged() => Conflict(new ProblemDetails
    {
        Detail = SharedResourceText.Get("GraduationRetakeGradeReminders.Messages.SettingsChanged")
    });

}

public sealed record GraduationRetakeGradeReminderRequest(Guid AcademicTermId, DateTimeOffset SendAt);
