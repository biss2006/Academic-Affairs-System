using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal sealed class TuitionTermCommands(AppDbContext db)
{
    public async Task<CampusResult> SetCreditPrice(Guid termId, TuitionPriceRequest request, CancellationToken ct)
    {
        if (request.CreditUnitPrice < 0) return CampusResult.Invalid(new { message = SharedResourceText.Get("Tuition.Messages.NegativeCreditPrice") });
        if (!await db.AcademicTerms.AnyAsync(x => x.Id == termId, ct)) return CampusResult.Missing();
        var setting = await db.TuitionTermSettings.SingleOrDefaultAsync(x => x.AcademicTermId == termId, ct);
        if (setting is null) { setting = new TuitionTermSetting { AcademicTermId = termId, CreditUnitPrice = request.CreditUnitPrice }; db.TuitionTermSettings.Add(setting); }
        else if (setting.Status is TuitionTermStatus.Closed or TuitionTermStatus.Reconciliation) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.CreditPriceLocked") });
        else setting.CreditUnitPrice = request.CreditUnitPrice;
        await db.SaveChangesAsync(ct);
        return CampusResult.Saved();
    }

    public async Task<CampusResult> OpenPayment(Guid termId, CancellationToken ct)
    {
        var setting = await db.TuitionTermSettings.SingleOrDefaultAsync(x => x.AcademicTermId == termId, ct);
        if (setting is null || setting.Status != TuitionTermStatus.CreditsLocked) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.CreditFeesNotLocked") });
        setting.Status = TuitionTermStatus.OpenForPayment;
        await db.SaveChangesAsync(ct);
        return CampusResult.Saved();
    }

    public async Task<CampusResult> Reconcile(Guid billId, ReconcileRequest request, CancellationToken ct)
    {
        var bill = await db.TuitionBills.FindAsync([billId], ct);
        if (bill is null) return CampusResult.Missing();
        bill.ReconciliationAdjustment += request.Amount;
        await db.SaveChangesAsync(ct);
        return CampusResult.Saved();
    }
}
