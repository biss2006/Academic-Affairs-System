using Jiaowu.Api.Modules.CampusServices.Application.Commands;
using Jiaowu.Api.Modules.CampusServices.Application.Queries;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController, Authorize, Route("api/tuition")]
public sealed class TuitionController(AppDbContext db) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;

    [HttpGet("terms"), Authorize(Roles = Managers)]
    public async Task<ActionResult> Terms(CancellationToken ct) =>
        this.Respond(await new TuitionQueries(db, User).Terms(ct));

    [HttpGet("bills"), Authorize(Roles = Managers)]
    public async Task<ActionResult> Bills(Guid termId, [FromQuery] string? keyword, [FromQuery] int? grade = null,
        [FromQuery] Guid? collegeId = null, [FromQuery] Guid? majorId = null,
        [FromQuery] Guid? administrativeClassId = null, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        this.Respond(await new TuitionQueries(db, User).Bills(termId, keyword, grade, collegeId, majorId, administrativeClassId, page, pageSize, ct));

    [HttpGet("payments"), Authorize(Roles = Managers)]
    public async Task<ActionResult<CursorPagedResult<object>>> Payments(
        Guid? termId = null, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null, string? cursor = null,
        int pageSize = 30, CancellationToken ct = default) =>
        this.Respond(await new TuitionQueries(db, User).Payments(termId, keyword, grade, collegeId, majorId, administrativeClassId, cursor, pageSize, ct));

    [HttpGet("bills/{billId:guid}/credit-details"), Authorize(Roles = Managers + "," + SystemRoles.Student)]
    public async Task<ActionResult> CreditDetails(Guid billId, CancellationToken ct) =>
        this.Respond(await new TuitionQueries(db, User).CreditDetails(billId, ct));

    [HttpGet("bills/{billId:guid}/credit-history"), Authorize(Roles = Managers)]
    public async Task<ActionResult> CreditHistory(Guid billId, CancellationToken ct) =>
        this.Respond(await new TuitionQueries(db, User).CreditHistory(billId, ct));

    [HttpGet("mine"), Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct) =>
        this.Respond(await new TuitionQueries(db, User).Mine(ct));

    [HttpGet("mine/payments"), Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> MyPayments(CancellationToken ct) =>
        this.Respond(await new TuitionQueries(db, User).MyPayments(ct));

    [HttpPut("terms/{termId:guid}/credit-price"), Authorize(Roles = Managers)]
    public async Task<ActionResult> SetCreditPrice(Guid termId, TuitionPriceRequest request, CancellationToken ct) =>
        this.Respond(await new TuitionTermCommands(db).SetCreditPrice(termId, request, ct));

    [HttpPost("terms/{termId:guid}/open-payment"), Authorize(Roles = Managers)]
    public async Task<ActionResult> OpenPayment(Guid termId, CancellationToken ct) =>
        this.Respond(await new TuitionTermCommands(db).OpenPayment(termId, ct));

    [HttpPost("bills/{billId:guid}/reconcile"), Authorize(Roles = Managers)]
    public async Task<ActionResult> Reconcile(Guid billId, ReconcileRequest request, CancellationToken ct) =>
        this.Respond(await new TuitionTermCommands(db).Reconcile(billId, request, ct));

    [HttpPost("terms/{termId:guid}/lock-credits"), Authorize(Roles = Managers)]
    public async Task<ActionResult> LockCredits(Guid termId, CancellationToken ct) =>
        this.Respond(await new TuitionCreditCalculation(db, User).LockCredits(termId, ct));

    [HttpGet("terms/{termId:guid}/import-template.xlsx"), Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult Template(Guid termId) => File(TuitionImport.Template(), ExcelWorkbookHelper.ContentType,
        DownloadFileName.Document(SharedResourceText.Get("ExcelImport.Tuition.File"), ".xlsx"));

    [HttpPost("terms/{termId:guid}/import"), Authorize(Roles = Managers)]
    [TrackExcelImport("tuition", "term", "termId")]
    public async Task<ActionResult> Import(Guid termId, IFormFile file, CancellationToken ct)
    {
        IReadOnlyList<ExcelRow> rows;
        try
        {
            rows = await ExcelWorkbookHelper.ReadAsync(file, TuitionImport.Headers, ct,
                localizedHeaderKeys: TuitionImport.Columns);
        }
        catch (InvalidDataException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        return this.Respond(await new TuitionImport(db).Import(termId, rows, ct));
    }

    [HttpPost("bills/{billId:guid}/items/{item}/pay-balance"), Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> PayBalance(Guid billId, TuitionFeeItem item, CancellationToken ct) =>
        this.Respond(await new TuitionPayments(db, User).ChargeBalance(billId, item, true, ct));

    [HttpPost("bills/{billId:guid}/items/{item}/charge-balance"), Authorize(Roles = Managers)]
    public async Task<ActionResult> ChargeStudentBalance(Guid billId, TuitionFeeItem item, CancellationToken ct) =>
        this.Respond(await new TuitionPayments(db, User).ChargeBalance(billId, item, false, ct));

    [HttpPost("bills/{billId:guid}/items/{item}/confirm-offline"), Authorize(Roles = Managers)]
    public async Task<ActionResult> ConfirmOffline(Guid billId, TuitionFeeItem item, OfflineTuitionPaymentRequest request, CancellationToken ct) =>
        this.Respond(await new TuitionPayments(db, User).ConfirmOffline(billId, item, request, ct));
}
