using Jiaowu.Api.Infrastructure.Localization;
using System.Security.Claims;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

internal static class WalletDebit
{
    public static async Task<bool> TryDebitAsync(AppDbContext db, Guid studentId, decimal amount, Guid userId, string reason, CancellationToken ct)
    {
        var count = await db.CampusWalletAccounts.Where(x => x.StudentId == studentId && x.Balance >= amount)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Balance, x => x.Balance - amount).SetProperty(x => x.UpdatedAt, DateTime.UtcNow), ct);
        if (count == 0) return false;
        var wallet = await db.CampusWalletAccounts.AsNoTracking().SingleAsync(x => x.StudentId == studentId, ct);
        db.CampusWalletTransactions.Add(new CampusWalletTransaction { WalletAccountId = wallet.Id, Amount = -amount, BalanceAfter = wallet.Balance, Type = CampusWalletTransactionType.Payment, Reason = reason, OperatedByUserId = userId });
        return true;
    }
}

[ApiController, Authorize, Route("api/fee-catalog")]
public sealed class FeeCatalogController(AppDbContext db) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;
    private static decimal[] Amounts(string json) => JsonSerializer.Deserialize<decimal[]>(json) ?? [];
    private static bool ValidMoney(decimal amount) => amount > 0 && amount <= 99999999.99m && decimal.Round(amount, 2) == amount;

    [HttpGet]
    [Authorize(Roles = Managers + "," + SystemRoles.Student)]
    public async Task<ActionResult> List(CancellationToken ct)
    {
        var query = db.FeeCatalogItems.AsNoTracking();
        if (!User.IsInRole(SystemRoles.SuperAdmin) && !User.IsInRole(SystemRoles.AcademicAdmin)) query = query.Where(x => x.IsEnabled);
        var rows = await query.OrderBy(x => x.Name).ToListAsync(ct);
        return Ok(rows.Select(x => new { x.Id, x.Name, x.Description, PresetAmounts = Amounts(x.PresetAmountsJson), x.AllowCustomAmount, x.IsEnabled }));
    }

    [HttpPost, Authorize(Roles = Managers)]
    public async Task<ActionResult> Create(FeeItemRequest request, CancellationToken ct)
    {
        var error = Validate(request); if (error is not null) return BadRequest(new { message = error });
        var item = new FeeCatalogItem { Name = request.Name.Trim(), Description = request.Description?.Trim(), PresetAmountsJson = JsonSerializer.Serialize(request.PresetAmounts.Distinct().Order()), AllowCustomAmount = request.AllowCustomAmount, IsEnabled = request.IsEnabled };
        db.FeeCatalogItems.Add(item); await db.SaveChangesAsync(ct); return Ok(new { item.Id });
    }

    [HttpPut("{id:guid}"), Authorize(Roles = Managers)]
    public async Task<ActionResult> Update(Guid id, FeeItemRequest request, CancellationToken ct)
    {
        var error = Validate(request); if (error is not null) return BadRequest(new { message = error });
        var item = await db.FeeCatalogItems.FindAsync([id], ct); if (item is null) return NotFound();
        item.Name = request.Name.Trim(); item.Description = request.Description?.Trim(); item.PresetAmountsJson = JsonSerializer.Serialize(request.PresetAmounts.Distinct().Order()); item.AllowCustomAmount = request.AllowCustomAmount; item.IsEnabled = request.IsEnabled;
        await db.SaveChangesAsync(ct); return NoContent();
    }

    private static string? Validate(FeeItemRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100) return SharedResourceText.Get("FeeCatalog.Validation.NameLength");
        if (request.Description?.Length > 500) return SharedResourceText.Get("FeeCatalog.Validation.DescriptionLength");
        if (request.PresetAmounts is null || request.PresetAmounts.Length > 20 || request.PresetAmounts.Any(x => !ValidMoney(x))) return SharedResourceText.Get("FeeCatalog.Validation.InvalidPresetAmounts");
        if (request.PresetAmounts.Length == 0 && !request.AllowCustomAmount) return SharedResourceText.Get("FeeCatalog.Validation.AmountOptionRequired");
        return null;
    }

    [HttpPost("{id:guid}/pay"), Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Pay(Guid id, FeePayRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        if (request.RequestId == Guid.Empty || !ValidMoney(request.Amount)) return BadRequest(new { message = SharedResourceText.Get("FeeCatalog.Messages.InvalidAmount") });
        var studentId = await db.Students.Where(x => x.UserId == userId).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (studentId is null) return NotFound();
        try
        {
            return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
            {
                db.ChangeTracker.Clear();
                var previous = await db.FeeCatalogPayments.AsNoTracking().SingleOrDefaultAsync(x => x.StudentId == studentId && x.RequestId == request.RequestId, ct);
                if (previous is not null) return previous.FeeCatalogItemId == id && previous.Amount == request.Amount ? Ok(new { previous.Id }) : Conflict(new { message = SharedResourceText.Get("FeeCatalog.Messages.PaymentRequestAlreadyUsed") });
                var item = await db.FeeCatalogItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsEnabled, ct);
                if (item is null) return NotFound();
                if (!item.AllowCustomAmount && !Amounts(item.PresetAmountsJson).Contains(request.Amount)) return BadRequest(new { message = SharedResourceText.Get("FeeCatalog.Messages.SelectPresetAmount") });
                if (!await WalletDebit.TryDebitAsync(db, studentId.Value, request.Amount, userId, $"项目缴费：{item.Name}", ct)) return Conflict(new { message = SharedResourceText.Get("FeeCatalog.Messages.InsufficientBalance") });
                var payment = new FeeCatalogPayment { FeeCatalogItemId = id, StudentId = studentId.Value, RequestId = request.RequestId, ItemName = item.Name, Amount = request.Amount };
                db.FeeCatalogPayments.Add(payment); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return Ok(new { payment.Id });
            }, ct);
        }
        catch (DbUpdateException) { return Conflict(new { message = SharedResourceText.Get("FeeCatalog.Messages.PaymentChanged") }); }
    }

    [HttpGet("payments"), Authorize(Roles = Managers + "," + SystemRoles.Student)]
    public async Task<ActionResult> Payments(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        var query = db.FeeCatalogPayments.AsNoTracking();
        if (!User.IsInRole(SystemRoles.SuperAdmin) && !User.IsInRole(SystemRoles.AcademicAdmin)) query = query.Where(x => x.Student!.UserId == userId);
        return Ok(await query.OrderByDescending(x => x.CreatedAt).Take(500).Select(x => new { x.Id, x.ItemName, x.Amount, x.CreatedAt, x.Student!.StudentNumber, StudentName = x.Student.Name }).ToListAsync(ct));
    }
}

public sealed record FeeItemRequest(string Name, string? Description, decimal[] PresetAmounts, bool AllowCustomAmount, bool IsEnabled);
public sealed record FeePayRequest(decimal Amount, Guid RequestId);
