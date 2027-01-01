using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal sealed class CampusWalletCommands(AppDbContext db, CurrentUserScope current)
{
    private readonly CampusRegistrationAccess access = new(db, current);

    public async Task<CampusResult> AdjustWallet(Guid studentId, WalletAdjustmentRequest request, CancellationToken ct)
    {
        if (request.Amount == 0 || string.IsNullOrWhiteSpace(request.Reason))
            return CampusResult.Invalid(new { message = SharedResourceText.Get("CampusRegistrations.Messages.InvalidBalanceAdjustment") });
        var student = await db.Students.Include(x => x.AdministrativeClass).ThenInclude(x => x!.Major)
            .SingleOrDefaultAsync(x => x.Id == studentId, ct);
        if (student is null) return CampusResult.Missing();
        if (!access.CanManageCollege(student.AdministrativeClass!.Major!.CollegeId)) return CampusResult.Forbidden();
        var wallet = await db.CampusWalletAccounts.SingleOrDefaultAsync(x => x.StudentId == studentId, ct)
            ?? new CampusWalletAccount { StudentId = studentId };
        if (wallet.Balance + request.Amount < 0)
            return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.NegativeBalance") });
        Adjust(wallet, request.Amount, request.Reason.Trim());
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.BalanceChanged") }); }
        return CampusResult.Found(new { balance = wallet.Balance });
    }

    private void Adjust(CampusWalletAccount wallet, decimal amount, string reason)
    {
        if (db.Entry(wallet).State == EntityState.Detached) db.CampusWalletAccounts.Add(wallet);
        wallet.Balance += amount;
        db.CampusWalletTransactions.Add(new CampusWalletTransaction
        {
            WalletAccount = wallet, Amount = amount, BalanceAfter = wallet.Balance,
            Type = CampusWalletTransactionType.AdministratorAdjustment,
            Reason = reason, OperatedByUserId = current.UserId
        });
    }

    public static IReadOnlyList<string> Columns { get; } = ["StudentNumber", "AdjustmentAmount", "AdjustmentReason"];
    public static IReadOnlyList<string> Headers { get; } = Columns.Select(key => SharedResourceText.GetDefault("Exports.Columns." + key)).ToArray();

    public async Task<CampusResult> ImportAsync(IReadOnlyList<ExcelRow> rows, CancellationToken ct)
    {
        var errors = new List<string>();
        var inputs = new List<(string Number, decimal Amount, string Reason)>();
        foreach (var row in rows)
        {
            if (!decimal.TryParse(row[Headers[1]], out var amount) || amount == 0 ||
                string.IsNullOrWhiteSpace(row[Headers[0]]) || string.IsNullOrWhiteSpace(row[Headers[2]]))
                errors.Add(SharedResourceText.Get("CampusRegistrations.Import.AdjustmentFieldsRequired", row.RowNumber));
            else inputs.Add((row[Headers[0]], amount, row[Headers[2]].Trim()));
        }

        var numbers = inputs.Select(i => i.Number).Distinct().ToArray();
        var students = await db.Students.AsNoTracking().Where(x => numbers.Contains(x.StudentNumber))
            .Select(x => new { x.StudentNumber, x.Id, x.AdministrativeClass!.Major!.CollegeId })
            .ToDictionaryAsync(x => x.StudentNumber, ct);
        foreach (var input in inputs)
            if (!students.TryGetValue(input.Number, out var student) || !access.CanManageCollege(student.CollegeId))
                errors.Add(SharedResourceText.Get("CampusRegistrations.Import.StudentOutsideScope", input.Number));
        if (errors.Count > 0) return CampusResult.Invalid(new { message = string.Join("；", errors.Take(20)) });

        var ids = students.Values.Select(x => x.Id).ToArray();
        var accounts = await db.CampusWalletAccounts.Where(x => ids.Contains(x.StudentId)).ToDictionaryAsync(x => x.StudentId, ct);
        var balances = accounts.ToDictionary(x => x.Key, x => x.Value.Balance);
        foreach (var input in inputs)
        {
            var id = students[input.Number].Id;
            var next = balances.GetValueOrDefault(id) + input.Amount;
            if (next < 0) errors.Add(SharedResourceText.Get("CampusRegistrations.Import.NegativeBalance", input.Number));
            else balances[id] = next;
        }
        if (errors.Count > 0) return CampusResult.Invalid(new { message = string.Join("；", errors) });

        foreach (var input in inputs)
        {
            var id = students[input.Number].Id;
            if (!accounts.TryGetValue(id, out var account))
                accounts[id] = account = new CampusWalletAccount { StudentId = id };
            Adjust(account, input.Amount, input.Reason);
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return CampusResult.Conflict(new { message = SharedResourceText.Get("CampusRegistrations.Messages.BalanceImportChanged") }); }
        return CampusResult.Found(new { adjusted = inputs.Count });
    }
}
