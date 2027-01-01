using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal sealed class CampusOrderCommands(AppDbContext db, CurrentUserScope current)
{
    private readonly CampusRegistrationAccess access = new(db, current);
    private bool CanManageProject(CampusRegistrationProject project) => access.CanManageCollege(project.CollegeId);

    public async Task<CampusResult> Cancel(Guid id, CancellationToken ct)
    {
        var application = await db.CampusRegistrationApplications.Include(x => x.Project).Include(x => x.PaymentOrder).SingleOrDefaultAsync(x => x.Id == id && x.Student!.UserId == current.UserId, ct);
        if (application is null) return CampusResult.Missing();
        if (application.Status is CampusRegistrationApplicationStatus.Confirmed or CampusRegistrationApplicationStatus.Rejected or CampusRegistrationApplicationStatus.Cancelled) return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.CannotCancel") });
        application.Status = CampusRegistrationApplicationStatus.Cancelled; application.CancelledAt = DateTime.UtcNow;
        if (application.PaymentOrder?.Status == CampusPaymentOrderStatus.Pending) application.PaymentOrder.Status = CampusPaymentOrderStatus.Cancelled;
        try
        {
            await db.SaveChangesAsync(ct);
            return CampusResult.Saved();
        }
        catch (DbUpdateConcurrencyException)
        {
            return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.RegistrationAlreadyHandled") });
        }
    }

    public async Task<CampusResult> ConfirmOffline(Guid id, OfflinePaymentRequest request, CancellationToken ct)
    {
        var order = await db.CampusPaymentOrders.Include(x => x.Application).ThenInclude(x => x!.Project).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return CampusResult.Missing(); if (!CanManageProject(order.Application!.Project!)) return CampusResult.Forbidden();
        if (order.Status != CampusPaymentOrderStatus.Pending || order.PaymentMethod != CampusPaymentMethod.Offline) return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.OfflineConfirmationUnavailable") });
        if (await access.ConfirmedCountAsync(order.Application.ProjectId, ct) >= order.Application.Project!.Capacity) { order.Application.Status = CampusRegistrationApplicationStatus.Waitlisted; await db.SaveChangesAsync(ct); return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.Waitlisted") }); }
        order.Status = CampusPaymentOrderStatus.Paid; order.ConfirmedAt = DateTime.UtcNow; order.ConfirmedByUserId = current.UserId; order.ReferenceNumber = TrimOrNull(request.ReferenceNumber); order.Note = TrimOrNull(request.Note);
        order.Application.Status = CampusRegistrationApplicationStatus.Confirmed; order.Application.ConfirmedAt = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
            return CampusResult.Saved();
        }
        catch (DbUpdateConcurrencyException)
        {
            return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.OrderAlreadyHandled") });
        }
    }

    public async Task<CampusResult> PayByBalance(Guid id, CancellationToken ct)
    {
        var order = await db.CampusPaymentOrders.Include(x => x.Application).ThenInclude(x => x!.Project)
            .SingleOrDefaultAsync(x => x.Id == id && x.Application!.Student!.UserId == current.UserId, ct);
        if (order is null) return CampusResult.Missing();
        if (order.Status != CampusPaymentOrderStatus.Pending || order.Application!.Status != CampusRegistrationApplicationStatus.PendingPayment)
            return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.BalancePaymentUnavailable") });
        if (await access.ConfirmedCountAsync(order.Application.ProjectId, ct) >= order.Application.Project!.Capacity)
        {
            order.Application.Status = CampusRegistrationApplicationStatus.Waitlisted;
            await db.SaveChangesAsync(ct);
            return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.Waitlisted") });
        }
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var reason = SharedResourceText.GetDefault("CampusRegistrations.Wallet.Payment", order.Application.Project!.Name);
        if (!await WalletDebit.TryDebitAsync(db, order.Application.StudentId, order.Amount, current.UserId, reason, ct, order.Id))
        {
            await transaction.RollbackAsync(ct);
            return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.InsufficientBalance") });
        }
        order.Status = CampusPaymentOrderStatus.Paid; order.PaymentMethod = CampusPaymentMethod.Balance;
        order.ConfirmedAt = DateTime.UtcNow; order.ConfirmedByUserId = current.UserId;
        order.Application.Status = CampusRegistrationApplicationStatus.Confirmed; order.Application.ConfirmedAt = DateTime.UtcNow;
        try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return CampusResult.Saved(); }
        catch (DbUpdateConcurrencyException) { return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.OrderOrBalanceChanged") }); }
        catch (DbUpdateException) { return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.OrderPaidOrBalanceChanged") }); }
    }

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
