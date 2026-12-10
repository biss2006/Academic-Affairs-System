using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using System.Security.Claims;
using System.Text.Json;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController, Authorize, Route("api/tuition")]
public sealed class TuitionController(AppDbContext db) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;

    [HttpGet("terms"), Authorize(Roles = Managers)]
    public async Task<ActionResult> Terms(CancellationToken ct) => Ok(await db.AcademicTerms.AsNoTracking().OrderByDescending(x => x.StartDate).Select(x => new { x.Id, x.Name, x.IsCurrent, Setting = db.TuitionTermSettings.Where(s => s.AcademicTermId == x.Id).Select(s => new { s.CreditUnitPrice, s.Status, s.CreditsLockedAt }).FirstOrDefault() }).ToListAsync(ct));

    [HttpPut("terms/{termId:guid}/credit-price"), Authorize(Roles = Managers)]
    public async Task<ActionResult> SetCreditPrice(Guid termId, TuitionPriceRequest request, CancellationToken ct)
    {
        if (request.CreditUnitPrice < 0) return BadRequest(new { message = SharedResourceText.Get("Tuition.Messages.NegativeCreditPrice") });
        if (!await db.AcademicTerms.AnyAsync(x => x.Id == termId, ct)) return NotFound();
        var setting = await db.TuitionTermSettings.SingleOrDefaultAsync(x => x.AcademicTermId == termId, ct);
        if (setting is null) { setting = new TuitionTermSetting { AcademicTermId = termId, CreditUnitPrice = request.CreditUnitPrice }; db.TuitionTermSettings.Add(setting); }
        else if (setting.Status is TuitionTermStatus.Closed or TuitionTermStatus.Reconciliation) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.CreditPriceLocked") });
        else setting.CreditUnitPrice = request.CreditUnitPrice;
        await db.SaveChangesAsync(ct); return NoContent();
    }

    [HttpGet("terms/{termId:guid}/import-template.xlsx"), Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult Template(Guid termId) => File(ExcelWorkbookHelper.Create("学费名单导入", ["学号", "基础学费", "住宿费"], [], ["按学号匹配学生；仅覆盖未缴的基础学费和住宿费。", "已缴项目的差额不会覆盖，将自动记为期末多退少补调整项。"], validateTemplate: true), ExcelWorkbookHelper.ContentType, DownloadFileName.Template("学费名单", ".xlsx"));

    [HttpPost("terms/{termId:guid}/import"), Authorize(Roles = Managers)]
    [TrackExcelImport("tuition", "term", "termId")]
    public async Task<ActionResult> Import(Guid termId, IFormFile file, CancellationToken ct)
    {
        IReadOnlyList<ExcelRow> rows; try { rows = await ExcelWorkbookHelper.ReadAsync(file, ["学号", "基础学费", "住宿费"], ct); } catch (InvalidDataException ex) { return BadRequest(new { message = ex.Message }); }
        if (!await db.AcademicTerms.AnyAsync(x => x.Id == termId, ct)) return NotFound();
        if (rows.Count == 0) return BadRequest(new { message = SharedResourceText.Get("Tuition.Messages.NoImportRows") });
        var errors = new List<string>();
        var inputs = new List<(int RowNumber, string Number, decimal Base, decimal Accommodation)>();
        foreach (var row in rows)
        {
            var number = row["学号"];
            if (string.IsNullOrWhiteSpace(number)) { errors.Add(SharedResourceText.Get("ExcelImport.Row.StudentNumberRequired", row.RowNumber)); continue; }
            if (!decimal.TryParse(row["基础学费"], out var baseTuition) || baseTuition < 0)
                errors.Add(SharedResourceText.Get("Tuition.Import.InvalidBaseTuition", row.RowNumber));
            if (!decimal.TryParse(row["住宿费"], out var accommodation) || accommodation < 0)
                errors.Add(SharedResourceText.Get("Tuition.Import.InvalidHousingFee", row.RowNumber));
            if (baseTuition >= 0 && accommodation >= 0) inputs.Add((row.RowNumber, number, baseTuition, accommodation));
        }
        if (errors.Count > 0) return BadRequest(new { message = string.Join("；", errors.Take(20)) });
        if (inputs.GroupBy(x => x.Number).Any(x => x.Count() > 1)) return BadRequest(new { message = SharedResourceText.Get("Tuition.Messages.DuplicateImportStudentNumbers") });
        var students = await db.Students.Where(x => inputs.Select(i => i.Number).Contains(x.StudentNumber)).ToDictionaryAsync(x => x.StudentNumber, ct);
        var missingNumbers = inputs.Where(x => !students.ContainsKey(x.Number)).Select(x => $"第 {x.RowNumber} 行（{x.Number}）").Take(20).ToArray();
        if (missingNumbers.Length > 0) return BadRequest(new { message = SharedResourceText.Get("Tuition.Messages.UnmatchedStudentNumbers", string.Join(", ", missingNumbers)) });
        foreach (var input in inputs)
        {
            var bill = await db.TuitionBills.SingleOrDefaultAsync(x => x.AcademicTermId == termId && x.StudentId == students[input.Number].Id, ct);
            if (bill is null) { bill = new TuitionBill { AcademicTermId = termId, StudentId = students[input.Number].Id, BaseTuition = input.Base, AccommodationFee = input.Accommodation }; db.TuitionBills.Add(bill); continue; }
            if (bill.BasePaid == 0) bill.BaseTuition = input.Base; else bill.ReconciliationAdjustment += input.Base - bill.BaseTuition;
            if (bill.AccommodationPaid == 0) bill.AccommodationFee = input.Accommodation; else bill.ReconciliationAdjustment += input.Accommodation - bill.AccommodationFee;
        }
        await db.SaveChangesAsync(ct); return Ok(new { imported = inputs.Count });
    }

    [HttpPost("terms/{termId:guid}/lock-credits"), Authorize(Roles = Managers)]
    public async Task<ActionResult> LockCredits(Guid termId, CancellationToken ct)
    {
        var setting = await db.TuitionTermSettings.SingleOrDefaultAsync(x => x.AcademicTermId == termId, ct);
        if (setting is null) return BadRequest(new { message = SharedResourceText.Get("Tuition.Messages.CreditPriceRequired") });
        if (setting.Status is TuitionTermStatus.Closed or TuitionTermStatus.Reconciliation) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.RecalculationUnavailable") });
        if (await db.CourseSelectionRounds.AnyAsync(x => x.AcademicTermId == termId && x.Status != CourseSelectionRoundStatus.Closed, ct)) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.OpenEnrollmentRounds") });
        // Students take both class-assigned courses and individually selected courses.
        // A selection-only sum omits most of a student's regular course load.
        var classCourses = await (
            from teachingClass in db.TeachingTaskClasses
            join student in db.Students on teachingClass.AdministrativeClassId equals student.AdministrativeClassId
            where teachingClass.TeachingTask!.AcademicTermId == termId &&
                  teachingClass.TeachingTask.Status != TeachingTaskStatus.Draft
            select new
            {
                StudentId = student.Id,
                CourseId = teachingClass.TeachingTask!.CourseId,
                Credits = teachingClass.TeachingTask.Course!.Credits,
                CourseCode = teachingClass.TeachingTask.Course.Code,
                CourseName = teachingClass.TeachingTask.Course.Name,
                Source = "Class"
            })
            .ToListAsync(ct);

        // A course can appear in more than one selection round or teaching task.
        // Charge its credits once per student, even if multiple rows exist.
        var enrolledCourses = await db.CourseEnrollments
            .Where(x => x.CourseSelectionOffering!.CourseSelectionRound!.AcademicTermId == termId && x.Status == CourseEnrollmentStatus.Enrolled)
            .Select(x => new
            {
                x.StudentId,
                CourseId = x.CourseSelectionOffering!.TeachingTask!.CourseId,
                Credits = x.CourseSelectionOffering.TeachingTask.Course!.Credits,
                CourseCode = x.CourseSelectionOffering.TeachingTask.Course.Code,
                CourseName = x.CourseSelectionOffering.TeachingTask.Course.Name,
                Source = "Selection"
            })
            .ToListAsync(ct);

        var coursesByStudent = classCourses.Concat(enrolledCourses)
            .GroupBy(x => new { x.StudentId, x.CourseId })
            .Select(group => new
            {
                group.Key.StudentId,
                Course = new CreditSnapshotCourse(group.First().CourseCode, group.First().CourseName,
                    group.Max(x => x.Credits), group.Select(x => x.Source).Distinct().OrderBy(x => x).ToArray())
            })
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.Select(item => item.Course).OrderBy(course => course.CourseCode).ToArray());
        var bills = await db.TuitionBills.Where(x => x.AcademicTermId == termId).ToDictionaryAsync(x => x.StudentId, ct);
        foreach (var studentId in coursesByStudent.Keys.Where(id => !bills.ContainsKey(id)))
        {
            var bill = new TuitionBill { AcademicTermId = termId, StudentId = studentId };
            db.TuitionBills.Add(bill);
            bills.Add(studentId, bill);
        }
        var calculatedAt = DateTime.UtcNow;
        Guid? calculatedBy = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId) ? operatorId : null;
        foreach (var bill in bills.Values)
        {
            var courses = coursesByStudent.GetValueOrDefault(bill.StudentId) ?? [];
            bill.CreditCount = courses.Sum(x => x.Credits);
            bill.CreditFee = decimal.Round(bill.CreditCount * setting.CreditUnitPrice, 2, MidpointRounding.AwayFromZero);
            var snapshot = new TuitionCreditSnapshot
            {
                TuitionBillId = bill.Id, CreditCount = bill.CreditCount, CreditFee = bill.CreditFee,
                CreditUnitPrice = setting.CreditUnitPrice, CalculatedAt = calculatedAt,
                CalculatedByUserId = calculatedBy, CoursesJson = JsonSerializer.Serialize(courses)
            };
            bill.CurrentCreditSnapshotId = snapshot.Id;
            db.TuitionCreditSnapshots.Add(snapshot);
        }
        if (setting.Status == TuitionTermStatus.Draft) setting.Status = TuitionTermStatus.CreditsLocked;
        setting.CreditsLockedAt = calculatedAt;
        setting.CreditsLockedByUserId = calculatedBy;
        await db.SaveChangesAsync(ct); return Ok(new { locked = coursesByStudent.Count });
    }

    [HttpPost("terms/{termId:guid}/open-payment"), Authorize(Roles = Managers)]
    public async Task<ActionResult> OpenPayment(Guid termId, CancellationToken ct) { var setting = await db.TuitionTermSettings.SingleOrDefaultAsync(x => x.AcademicTermId == termId, ct); if (setting is null || setting.Status != TuitionTermStatus.CreditsLocked) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.CreditFeesNotLocked") }); setting.Status = TuitionTermStatus.OpenForPayment; await db.SaveChangesAsync(ct); return NoContent(); }

    [HttpGet("bills"), Authorize(Roles = Managers)]
    public async Task<ActionResult> Bills(Guid termId, [FromQuery] string? keyword, [FromQuery] int? grade = null,
        [FromQuery] Guid? collegeId = null, [FromQuery] Guid? majorId = null,
        [FromQuery] Guid? administrativeClassId = null, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20, CancellationToken ct = default)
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
        return Ok(new PagedResult<object>(items.Cast<object>().ToList(), total, page, pageSize));
    }

    [HttpGet("payments"), Authorize(Roles = Managers)]
    public async Task<ActionResult<CursorPagedResult<object>>> Payments(
        Guid? termId = null, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null, string? cursor = null,
        int pageSize = 30, CancellationToken ct = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<TuitionPaymentCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get("Tuition.Messages.InvalidPaymentCursor"));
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
        return Ok(new CursorPagedResult<object>(items.Cast<object>().ToArray(),
            hasMore && last is not null ? CursorToken.Encode(new TuitionPaymentCursor(last.ConfirmedAt, last.Id)) : null,
            hasMore, pageSize, total));
    }

    private sealed record TuitionPaymentCursor(DateTime ConfirmedAt, Guid Id);

    [HttpGet("bills/{billId:guid}/credit-details"), Authorize(Roles = Managers + "," + SystemRoles.Student)]
    public async Task<ActionResult> CreditDetails(Guid billId, CancellationToken ct)
    {
        var bill = await db.TuitionBills.AsNoTracking()
            .Where(x => x.Id == billId)
            .Select(x => new { x.AcademicTermId, x.StudentId, x.CreditCount, x.CreditFee, x.Student!.UserId, x.Student.AdministrativeClassId, x.CurrentCreditSnapshotId })
            .SingleOrDefaultAsync(ct);
        if (bill is null) return NotFound();
        var isStudent = User.IsInRole(SystemRoles.Student);
        if (isStudent)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || bill.UserId != userId)
                return Forbid();
        }
        else if (!User.IsInRole(SystemRoles.SuperAdmin) && !User.IsInRole(SystemRoles.AcademicAdmin)) return Forbid();

        var snapshot = bill.CurrentCreditSnapshotId is null ? null : await db.TuitionCreditSnapshots.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == bill.CurrentCreditSnapshotId && x.TuitionBillId == billId, ct);
        return Ok(new
        {
            bill.CreditCount, bill.CreditFee,
            HasSnapshot = snapshot is not null,
            snapshot?.CreditUnitPrice, snapshot?.CalculatedAt,
            Courses = snapshot is null ? [] : JsonSerializer.Deserialize<CreditSnapshotCourse[]>(snapshot.CoursesJson) ?? []
        });
    }

    private sealed record CreditSnapshotCourse(string CourseCode, string CourseName, decimal Credits, string[] Sources);

    [HttpGet("bills/{billId:guid}/credit-history"), Authorize(Roles = Managers)]
    public async Task<ActionResult> CreditHistory(Guid billId, CancellationToken ct)
    {
        if (!await db.TuitionBills.AnyAsync(x => x.Id == billId, ct)) return NotFound();
        var snapshots = await db.TuitionCreditSnapshots.AsNoTracking().Where(x => x.TuitionBillId == billId)
            .OrderByDescending(x => x.CalculatedAt).ToListAsync(ct);
        return Ok(snapshots.Select(x => new
        {
            x.Id, x.CreditCount, x.CreditFee, x.CreditUnitPrice, x.CalculatedAt, x.CalculatedByUserId,
            Courses = JsonSerializer.Deserialize<CreditSnapshotCourse[]>(x.CoursesJson) ?? []
        }));
    }

    [HttpPost("bills/{billId:guid}/reconcile"), Authorize(Roles = Managers)]
    public async Task<ActionResult> Reconcile(Guid billId, ReconcileRequest request, CancellationToken ct) { var bill = await db.TuitionBills.FindAsync([billId], ct); if (bill is null) return NotFound(); bill.ReconciliationAdjustment += request.Amount; await db.SaveChangesAsync(ct); return NoContent(); }

    [HttpGet("mine"), Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        return Ok(await db.TuitionBills.AsNoTracking().Where(x => x.Student!.UserId == userId).OrderByDescending(x => x.AcademicTerm!.StartDate).Select(x => new { x.Id, TermName = x.AcademicTerm!.Name, x.BaseTuition, x.AccommodationFee, x.CreditCount, x.CreditFee, x.ReconciliationAdjustment, x.BasePaid, x.AccommodationPaid, x.CreditPaid, x.AdjustmentPaid, IsPayable = db.TuitionTermSettings.Any(s => s.AcademicTermId == x.AcademicTermId && s.Status == TuitionTermStatus.OpenForPayment) }).ToListAsync(ct));
    }

    [HttpGet("mine/payments"), Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> MyPayments(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        return Ok(await db.TuitionPayments.AsNoTracking().Where(x => x.TuitionBill!.Student!.UserId == userId)
            .OrderByDescending(x => x.ConfirmedAt)
            .Select(x => new { x.Id, TermName = x.TuitionBill!.AcademicTerm!.Name, x.Item, x.Amount, x.Method, x.ConfirmedAt }).ToListAsync(ct));
    }

    [HttpPost("bills/{billId:guid}/items/{item}/pay-balance"), Authorize(Roles = SystemRoles.Student)]
    public Task<ActionResult> PayBalance(Guid billId, TuitionFeeItem item, CancellationToken ct) => ChargeBalance(billId, item, true, ct);

    [HttpPost("bills/{billId:guid}/items/{item}/charge-balance"), Authorize(Roles = Managers)]
    public Task<ActionResult> ChargeStudentBalance(Guid billId, TuitionFeeItem item, CancellationToken ct) => ChargeBalance(billId, item, false, ct);

    private async Task<ActionResult> ChargeBalance(Guid billId, TuitionFeeItem item, bool student, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        if (!Enum.IsDefined(item)) return BadRequest();
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var bill = await db.TuitionBills.AsNoTracking().Include(x => x.Student).SingleOrDefaultAsync(x => x.Id == billId && (!student || x.Student!.UserId == userId), ct);
            if (bill is null) return NotFound();
            if (!await db.TuitionTermSettings.AnyAsync(x => x.AcademicTermId == bill.AcademicTermId && x.Status == TuitionTermStatus.OpenForPayment, ct)) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.PaymentsNotOpen") });
            var due = Due(bill, item);
            if (due <= 0) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.NoAmountDue") });
            var now = DateTime.UtcNow;
            var changed = await MarkPaidAsync(bill, item, due, ct);
            if (changed != 1) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.BillChanged") });
            var wallet = await WalletDebit.TryDebitAsync(db, bill.StudentId, due, userId, $"学费缴纳：{ItemName(item)}", ct);
            if (!wallet) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.InsufficientBalance") });
            db.TuitionPayments.Add(new TuitionPayment { TuitionBillId = bill.Id, Item = item, Amount = due, Method = TuitionPaymentMethod.Balance, ConfirmedByUserId = userId, ConfirmedAt = now });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return NoContent();
        }, ct);
    }

    [HttpPost("bills/{billId:guid}/items/{item}/confirm-offline"), Authorize(Roles = Managers)]
    public async Task<ActionResult> ConfirmOffline(Guid billId, TuitionFeeItem item, OfflineTuitionPaymentRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        if (!Enum.IsDefined(item)) return BadRequest();
        if (request.ReferenceNumber?.Trim().Length > 100) return BadRequest(new { message = SharedResourceText.Get("Tuition.Messages.ReceiptNumberTooLong") });
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var bill = await db.TuitionBills.AsNoTracking().SingleOrDefaultAsync(x => x.Id == billId, ct);
            if (bill is null) return NotFound();
            var due = Due(bill, item);
            if (due <= 0) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.NoAmountDue") });
            if (await MarkPaidAsync(bill, item, due, ct) != 1) return Conflict(new { message = SharedResourceText.Get("Tuition.Messages.BillChanged") });
            db.TuitionPayments.Add(new TuitionPayment { TuitionBillId = bill.Id, Item = item, Amount = due, Method = TuitionPaymentMethod.Offline, ReferenceNumber = request.ReferenceNumber?.Trim(), ConfirmedByUserId = userId, ConfirmedAt = DateTime.UtcNow });
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return NoContent();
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

    private static string ItemName(TuitionFeeItem item) => item switch
    {
        TuitionFeeItem.BaseTuition => "基础学费", TuitionFeeItem.CreditFee => "学分费",
        TuitionFeeItem.AccommodationFee => "住宿费", TuitionFeeItem.ReconciliationAdjustment => "结算调整", _ => "学费"
    };
    private static decimal Due(TuitionBill b, TuitionFeeItem item) => item switch { TuitionFeeItem.BaseTuition => b.BaseTuition - b.BasePaid, TuitionFeeItem.AccommodationFee => b.AccommodationFee - b.AccommodationPaid, TuitionFeeItem.CreditFee => b.CreditFee - b.CreditPaid, TuitionFeeItem.ReconciliationAdjustment => b.ReconciliationAdjustment - b.AdjustmentPaid, _ => 0 };
}

public sealed record TuitionPriceRequest(decimal CreditUnitPrice);
public sealed record ReconcileRequest(decimal Amount, string? Reason);
public sealed record OfflineTuitionPaymentRequest(string? ReferenceNumber);
