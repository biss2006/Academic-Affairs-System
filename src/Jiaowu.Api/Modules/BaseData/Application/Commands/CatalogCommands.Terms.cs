using Jiaowu.Api.Modules.BaseData.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Academic;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed partial class CatalogCommands
{
    internal async Task<CatalogResult> CreateTerm(
        TermRequest request,
        CancellationToken cancellationToken)
    {
        if (request.EndDate <= request.StartDate)
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Term.DateRangeInvalid"));
        if (request.IsCurrent && !request.IsEnabled)
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Term.CurrentMustBeEnabled"));

        var hasCurrentTerm = await db.AcademicTerms
            .AnyAsync(x => x.IsCurrent, cancellationToken);
        var shouldBeCurrent = request.IsCurrent || (!hasCurrentTerm && request.IsEnabled);
        if (shouldBeCurrent)
        {
            var currentTerms = await db.AcademicTerms
                .Where(x => x.IsCurrent)
                .ToListAsync(cancellationToken);
            foreach (var currentTerm in currentTerms)
                currentTerm.IsCurrent = false;
        }

        var entity = new AcademicTerm
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            AcademicYear = request.AcademicYear.Trim(),
            Season = request.Season,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            IsCurrent = shouldBeCurrent,
            IsEnabled = request.IsEnabled
        };
        return await CreateAsync(entity, cancellationToken);
    }

    internal async Task<CatalogResult> UpdateTerm(
        Guid id,
        TermRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.AcademicTerms.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        if (request.EndDate <= request.StartDate)
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Term.DateRangeInvalid"));
        if (entity.IsCurrent && !request.IsCurrent)
            return CatalogResult.Conflict(SharedResourceText.Get("BaseData.Term.CurrentCannotDisable"));
        if (entity.IsArchived)
            return CatalogResult.Conflict(SharedResourceText.Get("BaseData.Term.ArchivedCannotEdit"));
        if (request.IsCurrent && !request.IsEnabled)
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Term.CurrentMustBeEnabled"));
        if (request.IsCurrent)
        {
            var currentTerms = await db.AcademicTerms
                .Where(x => x.Id != id && x.IsCurrent)
                .ToListAsync(cancellationToken);
            foreach (var currentTerm in currentTerms)
                currentTerm.IsCurrent = false;
        }
        ApplyCatalog(entity, request);
        entity.AcademicYear = request.AcademicYear.Trim();
        entity.Season = request.Season;
        entity.StartDate = request.StartDate;
        entity.EndDate = request.EndDate;
        entity.IsCurrent = request.IsCurrent;
        await SaveAndInvalidateAsync(cancellationToken);
        return CatalogResult.Found(entity);
    }

    internal async Task<CatalogResult> SetCurrentTerm(
        Guid id,
        CancellationToken cancellationToken)
    {
        var entity = await db.AcademicTerms.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        if (entity.IsArchived)
            return CatalogResult.Conflict(SharedResourceText.Get("BaseData.Term.ArchivedCannotBeCurrent"));
        if (!entity.IsEnabled)
            return CatalogResult.Conflict(SharedResourceText.Get("BaseData.Term.DisabledCannotBeCurrent"));
        if (entity.IsCurrent) return CatalogResult.Found(entity);

        var currentTerms = await db.AcademicTerms
            .Where(x => x.Id != id && x.IsCurrent)
            .ToListAsync(cancellationToken);
        foreach (var currentTerm in currentTerms)
            currentTerm.IsCurrent = false;
        entity.IsCurrent = true;
        await SaveAndInvalidateAsync(cancellationToken);
        return CatalogResult.Found(entity);
    }

    internal async Task<CatalogResult> ArchiveTerm(
        Guid id,
        CancellationToken cancellationToken)
    {
        var entity = await db.AcademicTerms.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        if (entity.IsCurrent)
            return CatalogResult.Conflict(SharedResourceText.Get("BaseData.Term.CurrentCannotArchive"));
        if (entity.IsArchived) return CatalogResult.Found(entity);

        return await ChangeTermArchiveAsync(id, true, cancellationToken);
    }

    internal Task<CatalogResult> UnarchiveTerm(Guid id, CancellationToken cancellationToken) =>
        ChangeTermArchiveAsync(id, false, cancellationToken);

    private async Task<CatalogResult> ChangeTermArchiveAsync(Guid id, bool archived, CancellationToken ct)
    {
        if (!await db.AcademicTerms.AnyAsync(x => x.Id == id, ct)) return CatalogResult.Missing();
        var service = new ArchiveService(db, scope);
        try
        {
            var reason = archived
                ? SharedResourceText.Get("BaseData.Term.ArchiveReason")
                : SharedResourceText.Get("BaseData.Term.RestoreReason");
            var result = await service.ChangeAsync("terms", id, archived, reason, ct);
            if (!result.Success) return CatalogResult.Conflict(result.Message);
            await cache.RemoveByTagAsync(AppCacheTags.BaseData, ct);
            await cache.RemoveByTagAsync(AppCacheTags.Timetables, ct);
            return CatalogResult.Found((await db.AcademicTerms.FindAsync([id], ct))!);
        }
        catch (DbUpdateException) { return CatalogResult.Conflict(SharedResourceText.Get("BaseData.Term.Changed")); }
    }
}
