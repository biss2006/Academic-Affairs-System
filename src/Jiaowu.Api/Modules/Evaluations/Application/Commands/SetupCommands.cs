using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Evaluations.Contracts;

namespace Jiaowu.Api.Modules.Evaluations.Application.Commands;

internal sealed class SetupCommands(AppDbContext db)
{
    internal async Task<EvaluationResult> CreateSetup(
        EvaluationSetupRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Dimensions.Count == 0)
            return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.DimensionRequired"));
        if (request.Dimensions.Sum(d => d.MaxScore) != 100)
            return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.DimensionTotal"));

        var termExists = await db.AcademicTerms.AnyAsync(
            x => x.Id == request.AcademicTermId, cancellationToken);
        if (!termExists) return new EvaluationResult.Invalid(SharedResourceText.Get("DormitoryHygiene.Term.NotFound"));

        var existing = await db.EvaluationSetups
            .AnyAsync(x => x.AcademicTermId == request.AcademicTermId, cancellationToken);
        if (existing) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.TermPlanExists"));

        var setup = new EvaluationSetup
        {
            AcademicTermId = request.AcademicTermId,
            Name = request.Name.Trim(),
            Status = EvaluationSetupStatus.Draft,
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            Dimensions = request.Dimensions.Select((d, i) => new EvaluationDimension
            {
                Name = d.Name.Trim(),
                MaxScore = d.MaxScore,
                SortOrder = i
            }).ToList()
        };
        db.EvaluationSetups.Add(setup);
        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Created(setup.Id);
    }

    internal async Task<EvaluationResult> UpdateSetup(
        Guid id,
        EvaluationSetupRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Dimensions.Count == 0)
            return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.DimensionRequired"));
        if (request.Dimensions.Sum(d => d.MaxScore) != 100)
            return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.DimensionTotal"));

        var setup = await db.EvaluationSetups
            .Include(x => x.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (setup is null) return new EvaluationResult.Missing();
        if (setup.Status == EvaluationSetupStatus.Closed)
            return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.ClosedCannotEdit"));

        setup.Name = request.Name.Trim();
        setup.StartsAt = request.StartsAt;
        setup.EndsAt = request.EndsAt;

        db.EvaluationDimensions.RemoveRange(setup.Dimensions);
        setup.Dimensions = request.Dimensions.Select((d, i) => new EvaluationDimension
        {
            EvaluationSetupId = setup.Id,
            Name = d.Name.Trim(),
            MaxScore = d.MaxScore,
            SortOrder = i
        }).ToList();

        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Saved();
    }

    internal async Task<EvaluationResult> OpenSetup(Guid id, CancellationToken cancellationToken)
    {
        var setup = await db.EvaluationSetups.FindAsync([id], cancellationToken);
        if (setup is null) return new EvaluationResult.Missing();
        if (setup.Status == EvaluationSetupStatus.Closed)
            return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.ClosedCannotReopen"));
        setup.Status = EvaluationSetupStatus.Open;
        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Saved();
    }

    internal async Task<EvaluationResult> CloseSetup(Guid id, CancellationToken cancellationToken)
    {
        var setup = await db.EvaluationSetups.FindAsync([id], cancellationToken);
        if (setup is null) return new EvaluationResult.Missing();
        setup.Status = EvaluationSetupStatus.Closed;
        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Saved();
    }

    internal async Task<EvaluationResult> DeleteSetup(Guid id, CancellationToken cancellationToken)
    {
        var setup = await db.EvaluationSetups
            .Include(x => x.Records)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (setup is null) return new EvaluationResult.Missing();
        if (setup.Records.Count > 0)
            return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.RecordedPlanCannotDelete"));
        db.EvaluationSetups.Remove(setup);
        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Saved();
    }
}
