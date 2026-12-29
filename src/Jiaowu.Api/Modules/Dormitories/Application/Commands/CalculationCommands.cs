using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;

namespace Jiaowu.Api.Modules.Dormitories.Application.Commands;

internal sealed class CalculationCommands(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<DormitoryResult> CreateCalculation(CreateDormitoryHygieneCalculationRequest request,
        CancellationToken ct)
    {
        var batchIds = request.BatchIds.Distinct().ToArray();
        if (batchIds.Length == 0 || batchIds.Length > 500)
            return new Invalid(SharedResourceText.Get("DormitoryHygiene.Summary.BatchCountRange"));
        var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.AcademicTermId, ct);
        if (term is null) return new Invalid(SharedResourceText.Get("DormitoryHygiene.Term.NotFound"));
        var validBatchCount = await db.DormitoryHygieneBatches.CountAsync(x => batchIds.Contains(x.Id) &&
            x.Status == DormitoryHygieneBatchStatus.Published &&
            x.InspectionDate >= term.StartDate && x.InspectionDate <= term.EndDate, ct);
        if (validBatchCount != batchIds.Length)
            return new Invalid(SharedResourceText.Get("DormitoryHygiene.Summary.PublishedBatchesInTermOnly"));
        var unfinished = await db.DormitoryHygieneCalculations.AnyAsync(x => x.AcademicTermId == request.AcademicTermId &&
            (x.Status == DormitoryHygieneCalculationStatus.Queued || x.Status == DormitoryHygieneCalculationStatus.Running), ct);
        if (unfinished) return new Blocked(SharedResourceText.Get("DormitoryHygiene.Summary.AlreadyRunning"));

        var calculation = new DormitoryHygieneCalculation
        {
            AcademicTermId = request.AcademicTermId,
            CreatedByUserId = scope.Current.UserId,
            SelectedBatchCount = batchIds.Length
        };
        db.DormitoryHygieneCalculations.Add(calculation);
        db.DormitoryHygieneCalculationBatches.AddRange(batchIds.Select(batchId =>
            new DormitoryHygieneCalculationBatch
            {
                DormitoryHygieneCalculationId = calculation.Id,
                DormitoryHygieneBatchId = batchId
            }));
        db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
            BackgroundJobKind.DormitoryHygieneCalculation, calculation.Id));
        await db.SaveChangesAsync(ct);
        return new Queued(new { calculation.Id, calculation.Status, calculation.SelectedBatchCount });
    }
}
