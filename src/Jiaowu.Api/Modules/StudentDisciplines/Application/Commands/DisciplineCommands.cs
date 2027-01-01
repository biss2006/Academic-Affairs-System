using Jiaowu.Api.Infrastructure.Localization;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.StudentDisciplines.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.StudentDisciplines.Application.Commands;

internal sealed class DisciplineCommands(AppDbContext db, CurrentUserScope scope)
{
    private readonly DisciplineAccess access = new(db, scope);

    public async Task<DisciplineResult> SetTypes(string[] names, CancellationToken token)
    {
        if (names is null || names.Length > 100 || names.Any(x => string.IsNullOrWhiteSpace(x) || x.Trim().Length > 100))
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.TypeLimits"));
        var normalized = names.Select(x => x.Trim()).ToArray();
        if (normalized.Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Length)
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.TypeDuplicate"));
        var existing = await db.StudentDisciplineTypes.ToListAsync(token);
        foreach (var type in existing) type.IsEnabled = normalized.Contains(type.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var name in normalized.Where(name => !existing.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))))
            db.StudentDisciplineTypes.Add(new StudentDisciplineType { Name = name });
        await db.SaveChangesAsync(token);
        return DisciplineResult.Saved();
    }

    public async Task<DisciplineResult> Create(DisciplineInput input, CancellationToken token)
    {
        if (!await access.Students().AnyAsync(x => x.Id == input.StudentId && !x.IsArchived, token))
            return DisciplineResult.Missing();
        if (!await db.StudentDisciplineTypes.AnyAsync(x => x.IsEnabled && x.Name == input.DisciplineType.Trim(), token))
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.TypeNotActive"));
        if (input.DecisionDate == default || input.EffectiveDate == default || input.EffectiveDate < input.DecisionDate)
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.InvalidDates"));
        var item = new StudentDiscipline
        {
            StudentId = input.StudentId,
            DisciplineType = input.DisciplineType.Trim(),
            Facts = input.Facts.Trim(),
            Basis = input.Basis.Trim(),
            DecisionNumber = input.DecisionNumber.Trim(),
            DecisionAuthority = input.DecisionAuthority.Trim(),
            DecisionDate = input.DecisionDate,
            EffectiveDate = input.EffectiveDate,
            CreatedByUserId = scope.UserId
        };
        db.StudentDisciplines.Add(item);
        await db.SaveChangesAsync(token);
        return DisciplineResult.Found(new { item.Id });
    }

    public async Task<DisciplineResult> Transition(Guid id, TransitionInput input, CancellationToken token)
    {
        var item = await access.Records().SingleOrDefaultAsync(x => x.Id == id, token);
        if (item is null) return DisciplineResult.Missing();
        var school = scope.IsInRole(SystemRoles.StudentAffairsAdmin) || scope.IsInRole(SystemRoles.AcademicAdmin) || scope.IsInRole(SystemRoles.SuperAdmin);
        var college = scope.IsInRole(SystemRoles.CollegeAdmin) || scope.IsInRole(SystemRoles.SuperAdmin);
        var allowed = (item.State, input.State) switch
        {
            (StudentDisciplineState.Draft or StudentDisciplineState.Rejected or StudentDisciplineState.Withdrawn, StudentDisciplineState.Submitted) => item.CreatedByUserId == scope.UserId,
            (StudentDisciplineState.Submitted, StudentDisciplineState.Withdrawn) => item.CreatedByUserId == scope.UserId,
            (StudentDisciplineState.Submitted, StudentDisciplineState.CollegeApproved or StudentDisciplineState.Rejected) => college,
            (StudentDisciplineState.CollegeApproved, StudentDisciplineState.Effective or StudentDisciplineState.Rejected) => school,
            (StudentDisciplineState.Effective, StudentDisciplineState.Lifted or StudentDisciplineState.Revoked) => school,
            _ => false
        };
        if (!allowed)
            return DisciplineResult.Conflict(SharedResourceText.Get("StudentDisciplines.Messages.TransitionNotAllowed"));
        if (input.State == StudentDisciplineState.Effective && item.EffectiveDate > DateOnly.FromDateTime(DateTime.Now))
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.EffectiveDateNotReached"));
        if (input.State is StudentDisciplineState.Rejected or StudentDisciplineState.Lifted or StudentDisciplineState.Revoked && string.IsNullOrWhiteSpace(input.Comment))
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.ReasonRequired"));
        var now = DateTime.UtcNow;
        RecordEvent(item, input.State, now, input.Comment?.Trim());
        item.State = input.State;
        if (input.State == StudentDisciplineState.Submitted) item.SubmittedAt = now;
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException)
        {
            return DisciplineResult.Conflict(SharedResourceText.Get("StudentDisciplines.Messages.RecordChanged"));
        }
        return DisciplineResult.Saved();
    }

    public async Task<DisciplineResult> Update(Guid id, DisciplineInput input, CancellationToken token)
    {
        var item = await access.Records().SingleOrDefaultAsync(x => x.Id == id, token);
        if (item is null) return DisciplineResult.Missing();
        if (!access.CanEdit(item))
            return DisciplineResult.Conflict(SharedResourceText.Get("StudentDisciplines.Messages.EditNotAllowed"));
        if (item.StudentId != input.StudentId || input.DecisionDate == default || input.EffectiveDate == default || input.EffectiveDate < input.DecisionDate)
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.InvalidStudentOrDates"));
        if (input.DisciplineType.Trim() != item.DisciplineType && !await db.StudentDisciplineTypes.AnyAsync(x => x.IsEnabled && x.Name == input.DisciplineType.Trim(), token))
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.TypeNotActive"));
        RecordEvent(item, item.State, DateTime.UtcNow, null);
        item.DisciplineType = input.DisciplineType.Trim();
        item.Facts = input.Facts.Trim();
        item.Basis = input.Basis.Trim();
        item.DecisionNumber = input.DecisionNumber.Trim();
        item.DecisionAuthority = input.DecisionAuthority.Trim();
        item.DecisionDate = input.DecisionDate;
        item.EffectiveDate = input.EffectiveDate;
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException)
        {
            return DisciplineResult.Conflict(SharedResourceText.Get("StudentDisciplines.Messages.RecordChanged"));
        }
        return DisciplineResult.Saved();
    }

    public async Task<DisciplineResult> Upload(Guid id, List<IFormFile> files,
        IConfiguration configuration, IWebHostEnvironment environment, ILogger logger, CancellationToken token)
    {
        var item = await access.Records().SingleOrDefaultAsync(x => x.Id == id, token);
        if (item is null) return DisciplineResult.Missing();
        if (!access.CanEdit(item))
            return DisciplineResult.Conflict(SharedResourceText.Get("StudentDisciplines.Messages.AttachmentUploadNotAllowed"));
        if (files.Count == 0)
            return DisciplineResult.Invalid(SharedResourceText.Get("StudentDisciplines.Messages.AttachmentRequired"));
        var count = await db.ApprovalAttachments.CountAsync(x => x.ApprovalType == "StudentDiscipline" && x.ApprovalId == id, token);
        await using var prepared = new PreparedApprovalAttachments(configuration, environment, logger);
        var error = await prepared.PrepareAsync(db, "StudentDiscipline", id, scope.UserId, files, token, count);
        if (error is not null) return DisciplineResult.Invalid(error);
        item.UpdatedAt = DateTime.UtcNow;
        prepared.MarkSaveStarted();
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException)
        {
            return DisciplineResult.Conflict(SharedResourceText.Get("StudentDisciplines.Messages.RecordChanged"));
        }
        prepared.MarkSaved();
        return DisciplineResult.Saved();
    }

    private void RecordEvent(StudentDiscipline item, StudentDisciplineState next, DateTime now, string? comment)
    {
        db.StudentDisciplineEvents.Add(new StudentDisciplineEvent
        {
            StudentDisciplineId = item.Id,
            FromState = item.State,
            ToState = next,
            ActorUserId = scope.UserId,
            OccurredAt = now,
            Comment = comment,
            SnapshotJson = JsonSerializer.Serialize(new
            {
                item.DisciplineType, item.Facts, item.Basis, item.DecisionNumber,
                item.DecisionAuthority, item.DecisionDate, item.EffectiveDate
            })
        });
    }
}
