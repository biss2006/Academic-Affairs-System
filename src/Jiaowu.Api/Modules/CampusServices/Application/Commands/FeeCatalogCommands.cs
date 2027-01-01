using static Jiaowu.Api.Modules.CampusServices.Application.FeeAmounts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.Json;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal sealed class FeeCatalogCommands(AppDbContext db, ClaimsPrincipal user)
{
    public async Task<CampusResult> Create(FeeItemRequest request, CancellationToken ct)
    {
        var error = Validate(request); if (error is not null) return CampusResult.Invalid(new { message = error });
        var item = new FeeCatalogItem { Name = request.Name.Trim(), Description = request.Description?.Trim(), PresetAmountsJson = JsonSerializer.Serialize(request.PresetAmounts.Distinct().Order()), AllowCustomAmount = request.AllowCustomAmount, IsEnabled = request.IsEnabled };
        db.FeeCatalogItems.Add(item); await db.SaveChangesAsync(ct); return CampusResult.Found(new { item.Id });
    }

    public async Task<CampusResult> Update(Guid id, FeeItemRequest request, CancellationToken ct)
    {
        var error = Validate(request); if (error is not null) return CampusResult.Invalid(new { message = error });
        var item = await db.FeeCatalogItems.FindAsync([id], ct); if (item is null) return CampusResult.Missing();
        item.Name = request.Name.Trim(); item.Description = request.Description?.Trim(); item.PresetAmountsJson = JsonSerializer.Serialize(request.PresetAmounts.Distinct().Order()); item.AllowCustomAmount = request.AllowCustomAmount; item.IsEnabled = request.IsEnabled;
        await db.SaveChangesAsync(ct); return CampusResult.Saved();
    }

    public async Task<CampusResult> Pay(Guid id, FeePayRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return CampusResult.Forbidden();
        if (request.RequestId == Guid.Empty || !ValidMoney(request.Amount)) return CampusResult.Invalid(new { message = SharedResourceText.Get("FeeCatalog.Messages.InvalidAmount") });
        var studentId = await db.Students.Where(x => x.UserId == userId).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (studentId is null) return CampusResult.Missing();
        try
        {
            return await db.ExecuteInRetriableTransactionAsync<CampusResult>(async transaction =>
            {
                db.ChangeTracker.Clear();
                var previous = await db.FeeCatalogPayments.AsNoTracking().SingleOrDefaultAsync(x => x.StudentId == studentId && x.RequestId == request.RequestId, ct);
                if (previous is not null) return previous.FeeCatalogItemId == id && previous.Amount == request.Amount ? CampusResult.Found(new { previous.Id }) : CampusResult.Conflict(new { message = SharedResourceText.Get("FeeCatalog.Messages.PaymentRequestAlreadyUsed") });
                var item = await db.FeeCatalogItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsEnabled, ct);
                if (item is null) return CampusResult.Missing();
                if (!item.AllowCustomAmount && !Amounts(item.PresetAmountsJson).Contains(request.Amount)) return CampusResult.Invalid(new { message = SharedResourceText.Get("FeeCatalog.Messages.SelectPresetAmount") });
                if (!await WalletDebit.TryDebitAsync(db, studentId.Value, request.Amount, userId, SharedResourceText.GetDefault("FeeCatalog.Wallet.Payment", item.Name), ct)) return CampusResult.Conflict(new { message = SharedResourceText.Get("FeeCatalog.Messages.InsufficientBalance") });
                var payment = new FeeCatalogPayment { FeeCatalogItemId = id, StudentId = studentId.Value, RequestId = request.RequestId, ItemName = item.Name, Amount = request.Amount };
                db.FeeCatalogPayments.Add(payment); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return CampusResult.Found(new { payment.Id });
            }, ct);
        }
        catch (DbUpdateException) { return CampusResult.Conflict(new { message = SharedResourceText.Get("FeeCatalog.Messages.PaymentChanged") }); }
    }

    private static string? Validate(FeeItemRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100) return SharedResourceText.Get("FeeCatalog.Validation.NameLength");
        if (request.Description?.Length > 500) return SharedResourceText.Get("FeeCatalog.Validation.DescriptionLength");
        if (request.PresetAmounts is null || request.PresetAmounts.Length > 20 || request.PresetAmounts.Any(x => !ValidMoney(x))) return SharedResourceText.Get("FeeCatalog.Validation.InvalidPresetAmounts");
        if (request.PresetAmounts.Length == 0 && !request.AllowCustomAmount) return SharedResourceText.Get("FeeCatalog.Validation.AmountOptionRequired");
        return null;
    }
}
