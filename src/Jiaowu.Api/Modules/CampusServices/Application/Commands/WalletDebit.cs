using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal static class WalletDebit
{
    public static async Task<bool> TryDebitAsync(AppDbContext db, Guid studentId, decimal amount, Guid userId, string reason, CancellationToken ct, Guid? paymentOrderId = null)
    {
        var count = await db.CampusWalletAccounts.Where(x => x.StudentId == studentId && x.Balance >= amount)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Balance, x => x.Balance - amount).SetProperty(x => x.UpdatedAt, DateTime.UtcNow), ct);
        if (count == 0) return false;
        var wallet = await db.CampusWalletAccounts.AsNoTracking().SingleAsync(x => x.StudentId == studentId, ct);
        db.CampusWalletTransactions.Add(new CampusWalletTransaction { WalletAccountId = wallet.Id, Amount = -amount, BalanceAfter = wallet.Balance, Type = CampusWalletTransactionType.Payment, Reason = reason, PaymentOrderId = paymentOrderId, OperatedByUserId = userId });
        return true;
    }
}
