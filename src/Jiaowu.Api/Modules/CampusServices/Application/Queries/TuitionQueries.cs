using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.Json;

namespace Jiaowu.Api.Modules.CampusServices.Application.Queries;

internal sealed class TuitionQueries(AppDbContext db, ClaimsPrincipal user)
{
    public async Task<CampusResult> Terms(CancellationToken ct) => CampusResult.Found(await db.AcademicTerms.AsNoTracking().OrderByDescending(x => x.StartDate).Select(x => new { x.Id, x.Name, x.IsCurrent, Setting = db.TuitionTermSettings.Where(s => s.AcademicTermId == x.Id).Select(s => new { s.CreditUnitPrice, s.Status, s.CreditsLockedAt }).FirstOrDefault() }).ToListAsync(ct));

    public async Task<CampusResult> Bills(Guid termId, string? keyword, int? grade = null,
        Guid? collegeId = null, Guid? majorId = null,
        Guid? administrativeClassId = null, int page = 1,
        int pageSize = 20, CancellationToken ct = default)
    {
        var source = db.TuitionBills.AsNoTracking().Where(x => x.AcademicTermId == termId);
        if (grade.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Grade == grade.Value);
        if (collegeId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) source = source.Where(x => x.Student!.AdministrativeClassId == administrativeClassId.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var search = keyword.Trim();
            source = source.Where(x => x.Student!.StudentNumber.Contains(search) || x.Student.Name.Contains(search));
        }
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.Student!.StudentNumber).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.Id, x.StudentId, x.Student!.StudentNumber, StudentName = x.Student.Name, x.BaseTuition, x.AccommodationFee, x.CreditCount, x.CreditFee, x.ReconciliationAdjustment, x.BasePaid, x.AccommodationPaid, x.CreditPaid, x.AdjustmentPaid })
            .ToListAsync(ct);
        return CampusResult.Found(new PagedResult<object>(items.Cast<object>().ToList(), total, page, pageSize));
    }

    public async Task<CampusResult> Payments(
        Guid? termId = null, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null, string? cursor = null,
        int pageSize = 30, CancellationToken ct = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<TuitionPaymentCursor>(cursor, out var after))
            return CampusResult.Invalid(SharedResourceText.Get("Tuition.Messages.InvalidPaymentCursor"));
        var source = db.TuitionPayments.AsNoTracking();
        if (termId.HasValue) source = source.Where(x => x.TuitionBill!.AcademicTermId == termId.Value);
        if (grade.HasValue) source = source.Where(x => x.TuitionBill!.Student!.AdministrativeClass!.Grade == grade.Value);
        if (collegeId.HasValue) source = source.Where(x => x.TuitionBill!.Student!.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.TuitionBill!.Student!.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) source = source.Where(x => x.TuitionBill!.Student!.AdministrativeClassId == administrativeClassId.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var search = keyword.Trim();
            source = source.Where(x => x.TuitionBill!.Student!.StudentNumber.Contains(search) ||
                                       x.TuitionBill.Student.Name.Contains(search));
        }
        var total = await source.CountAsync(ct);
        if (after is not null)
            source = source.Where(x => x.ConfirmedAt < after.ConfirmedAt ||
                x.ConfirmedAt == after.ConfirmedAt && x.Id.CompareTo(after.Id) < 0);
        var rows = await source.OrderByDescending(x => x.ConfirmedAt).ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Id,
                StudentNumber = x.TuitionBill!.Student!.StudentNumber,
                StudentName = x.TuitionBill.Student.Name,
                TermName = x.TuitionBill.AcademicTerm!.Name,
                x.Item,
                x.Amount,
                x.Method,
                x.ReferenceNumber,
                x.ConfirmedAt
            })
            .ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return CampusResult.Found(new CursorPagedResult<object>(items.Cast<object>().ToArray(),
            hasMore && last is not null ? CursorToken.Encode(new TuitionPaymentCursor(last.ConfirmedAt, last.Id)) : null,
            hasMore, pageSize, total));
    }

    public async Task<CampusResult> CreditDetails(Guid billId, CancellationToken ct)
    {
        var bill = await db.TuitionBills.AsNoTracking()
            .Where(x => x.Id == billId)
            .Select(x => new { x.AcademicTermId, x.StudentId, x.CreditCount, x.CreditFee, x.Student!.UserId, x.Student.AdministrativeClassId, x.CurrentCreditSnapshotId })
            .SingleOrDefaultAsync(ct);
        if (bill is null) return CampusResult.Missing();
        var isStudent = user.IsInRole(SystemRoles.Student);
        if (isStudent)
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || bill.UserId != userId)
                return CampusResult.Forbidden();
        }
        else if (!user.IsInRole(SystemRoles.SuperAdmin) && !user.IsInRole(SystemRoles.AcademicAdmin)) return CampusResult.Forbidden();

        var snapshot = bill.CurrentCreditSnapshotId is null ? null : await db.TuitionCreditSnapshots.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == bill.CurrentCreditSnapshotId && x.TuitionBillId == billId, ct);
        return CampusResult.Found(new
        {
            bill.CreditCount, bill.CreditFee,
            HasSnapshot = snapshot is not null,
            snapshot?.CreditUnitPrice, snapshot?.CalculatedAt,
            Courses = snapshot is null ? [] : JsonSerializer.Deserialize<CreditSnapshotCourse[]>(snapshot.CoursesJson) ?? []
        });
    }

    public async Task<CampusResult> CreditHistory(Guid billId, CancellationToken ct)
    {
        if (!await db.TuitionBills.AnyAsync(x => x.Id == billId, ct)) return CampusResult.Missing();
        var snapshots = await db.TuitionCreditSnapshots.AsNoTracking().Where(x => x.TuitionBillId == billId)
            .OrderByDescending(x => x.CalculatedAt).ToListAsync(ct);
        return CampusResult.Found(snapshots.Select(x => new
        {
            x.Id, x.CreditCount, x.CreditFee, x.CreditUnitPrice, x.CalculatedAt, x.CalculatedByUserId,
            Courses = JsonSerializer.Deserialize<CreditSnapshotCourse[]>(x.CoursesJson) ?? []
        }));
    }

    public async Task<CampusResult> Mine(CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return CampusResult.Forbidden();
        return CampusResult.Found(await db.TuitionBills.AsNoTracking().Where(x => x.Student!.UserId == userId).OrderByDescending(x => x.AcademicTerm!.StartDate).Select(x => new { x.Id, TermName = x.AcademicTerm!.Name, x.BaseTuition, x.AccommodationFee, x.CreditCount, x.CreditFee, x.ReconciliationAdjustment, x.BasePaid, x.AccommodationPaid, x.CreditPaid, x.AdjustmentPaid, IsPayable = db.TuitionTermSettings.Any(s => s.AcademicTermId == x.AcademicTermId && s.Status == TuitionTermStatus.OpenForPayment) }).ToListAsync(ct));
    }

    public async Task<CampusResult> MyPayments(CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return CampusResult.Forbidden();
        return CampusResult.Found(await db.TuitionPayments.AsNoTracking().Where(x => x.TuitionBill!.Student!.UserId == userId)
            .OrderByDescending(x => x.ConfirmedAt)
            .Select(x => new { x.Id, TermName = x.TuitionBill!.AcademicTerm!.Name, x.Item, x.Amount, x.Method, x.ConfirmedAt }).ToListAsync(ct));
    }

    private sealed record TuitionPaymentCursor(DateTime ConfirmedAt, Guid Id);
}
