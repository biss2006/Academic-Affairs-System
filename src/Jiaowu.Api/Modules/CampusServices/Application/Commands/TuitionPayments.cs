using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal sealed class TuitionPayments(AppDbContext db, ClaimsPrincipal user)
{
    public async Task<CampusResult> ConfirmOffline(Guid billId, TuitionFeeItem item, OfflineTuitionPaymentRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return CampusResult.Forbidden();
        if (!Enum.IsDefined(item)) return CampusResult.Invalid();
        if (request.ReferenceNumber?.Trim().Length > 100) return CampusResult.Invalid(new { message = SharedResourceText.Get("Tuition.Messages.ReceiptNumberTooLong") });
        return await db.ExecuteInRetriableTransactionAsync<CampusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var bill = await db.TuitionBills.AsNoTracking().SingleOrDefaultAsync(x => x.Id == billId, ct);
            if (bill is null) return CampusResult.Missing();
            var due = Due(bill, item);
            if (due <= 0) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.NoAmountDue") });
            if (await MarkPaidAsync(bill, item, due, ct) != 1) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.BillChanged") });
            db.TuitionPayments.Add(new TuitionPayment { TuitionBillId = bill.Id, Item = item, Amount = due, Method = TuitionPaymentMethod.Offline, ReferenceNumber = request.ReferenceNumber?.Trim(), ConfirmedByUserId = userId, ConfirmedAt = DateTime.UtcNow });
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return CampusResult.Saved();
        }, ct);
    }

    public async Task<CampusResult> ChargeBalance(Guid billId, TuitionFeeItem item, bool student, CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return CampusResult.Forbidden();
        if (!Enum.IsDefined(item)) return CampusResult.Invalid();
        return await db.ExecuteInRetriableTransactionAsync<CampusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var bill = await db.TuitionBills.AsNoTracking().Include(x => x.Student).SingleOrDefaultAsync(x => x.Id == billId && (!student || x.Student!.UserId == userId), ct);
            if (bill is null) return CampusResult.Missing();
            if (!await db.TuitionTermSettings.AnyAsync(x => x.AcademicTermId == bill.AcademicTermId && x.Status == TuitionTermStatus.OpenForPayment, ct)) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.PaymentsNotOpen") });
            var due = Due(bill, item);
            if (due <= 0) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.NoAmountDue") });
            var now = DateTime.UtcNow;
            var changed = await MarkPaidAsync(bill, item, due, ct);
            if (changed != 1) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.BillChanged") });
            var wallet = await WalletDebit.TryDebitAsync(db, bill.StudentId, due, userId, SharedResourceText.GetDefault("Tuition.Wallet." + item), ct);
            if (!wallet) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.InsufficientBalance") });
            db.TuitionPayments.Add(new TuitionPayment { TuitionBillId = bill.Id, Item = item, Amount = due, Method = TuitionPaymentMethod.Balance, ConfirmedByUserId = userId, ConfirmedAt = now });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return CampusResult.Saved();
        }, ct);
    }

    private Task<int> MarkPaidAsync(TuitionBill bill, TuitionFeeItem item, decimal due, CancellationToken ct)
    {
        var bills = db.TuitionBills.Where(x => x.Id == bill.Id);
        var now = DateTime.UtcNow;
        return item switch
        {
            TuitionFeeItem.BaseTuition => bills.Where(x => x.BaseTuition == bill.BaseTuition && x.BasePaid == bill.BasePaid).ExecuteUpdateAsync(s => s.SetProperty(x => x.BasePaid, x => x.BasePaid + due).SetProperty(x => x.UpdatedAt, now), ct),
            TuitionFeeItem.CreditFee => bills.Where(x => x.CreditFee == bill.CreditFee && x.CreditPaid == bill.CreditPaid).ExecuteUpdateAsync(s => s.SetProperty(x => x.CreditPaid, x => x.CreditPaid + due).SetProperty(x => x.UpdatedAt, now), ct),
            TuitionFeeItem.AccommodationFee => bills.Where(x => x.AccommodationFee == bill.AccommodationFee && x.AccommodationPaid == bill.AccommodationPaid).ExecuteUpdateAsync(s => s.SetProperty(x => x.AccommodationPaid, x => x.AccommodationPaid + due).SetProperty(x => x.UpdatedAt, now), ct),
            TuitionFeeItem.ReconciliationAdjustment => bills.Where(x => x.ReconciliationAdjustment == bill.ReconciliationAdjustment && x.AdjustmentPaid == bill.AdjustmentPaid).ExecuteUpdateAsync(s => s.SetProperty(x => x.AdjustmentPaid, x => x.AdjustmentPaid + due).SetProperty(x => x.UpdatedAt, now), ct),
            _ => Task.FromResult(0)
        };
    }
    private static decimal Due(TuitionBill b, TuitionFeeItem item) => item switch { TuitionFeeItem.BaseTuition => b.BaseTuition - b.BasePaid, TuitionFeeItem.AccommodationFee => b.AccommodationFee - b.AccommodationPaid, TuitionFeeItem.CreditFee => b.CreditFee - b.CreditPaid, TuitionFeeItem.ReconciliationAdjustment => b.ReconciliationAdjustment - b.AdjustmentPaid, _ => 0 };
}
