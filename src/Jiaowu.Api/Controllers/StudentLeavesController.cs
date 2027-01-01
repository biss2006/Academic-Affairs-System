using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Approvals;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/student-leaves")]
public sealed class StudentLeavesController(AppDbContext db, ICurrentUserDataScope scope, BrandingOptions? branding = null) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin;

    [HttpGet("{id:guid}/form.docx")]
    public async Task<IActionResult> DownloadForm(Guid id, CancellationToken ct)
    {
        var current = scope.Current;
        var manager = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        var item = await db.StudentLeaves.AsNoTracking().Where(x => x.Id == id &&
                (x.Student!.UserId == current.UserId || (manager &&
                    (current.Scope == DataScope.All || (current.RestrictedCollegeId != null && x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId)))))
            .Select(x => new { x.Student!.Name, x.Student.StudentNumber, ClassName = x.Student.AdministrativeClass!.Name,
                x.Type, x.StartAt, x.EndAt, x.Reason, x.Status, x.CreatedAt, x.ReviewedAt, x.ReviewComment, x.ReviewedByUserId }).FirstOrDefaultAsync(ct);
        if (item is null) return NotFound();
        var reviewer = item.ReviewedByUserId is null ? null : await db.Users.AsNoTracking()
            .Where(x => x.Id == item.ReviewedByUserId).Select(x => x.DisplayName).FirstOrDefaultAsync(ct);
        var fields = new List<(string, string)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber), ("ApprovalForms.Fields.AdministrativeClass", item.ClassName),
            ("ApprovalForms.Fields.LeaveType", item.Type switch { StudentLeaveType.Sick => SharedResourceText.Get("ApprovalForms.Values.SickLeave"), StudentLeaveType.Personal => SharedResourceText.Get("ApprovalForms.Values.PersonalLeave"), StudentLeaveType.Official => SharedResourceText.Get("ApprovalForms.Values.OfficialLeave"), StudentLeaveType.Bereavement => SharedResourceText.Get("ApprovalForms.Values.BereavementLeave"), _ => SharedResourceText.Get("ApprovalForms.Values.OtherLeave") }),
            ("ApprovalForms.Fields.StartUtc", item.StartAt.ToString("yyyy-MM-dd HH:mm")), ("ApprovalForms.Fields.EndUtc", item.EndAt.ToString("yyyy-MM-dd HH:mm")),
            ("ApprovalForms.Fields.LeaveReason", item.Reason), ("ApprovalForms.Fields.SubmittedUtc", item.CreatedAt.ToString("yyyy-MM-dd HH:mm")),
            ("ApprovalForms.Fields.ReviewResult", item.Status switch { StudentLeaveStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approval"), StudentLeaveStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejection"), StudentLeaveStatus.Withdrawn => SharedResourceText.Get("ApprovalForms.Values.Withdrawn"), _ => SharedResourceText.Get("ApprovalForms.Values.PendingReview") }),
            ("ApprovalForms.Fields.ReviewComment", item.ReviewComment ?? ""), ("ApprovalForms.Fields.Reviewer", reviewer ?? ""), ("ApprovalForms.Fields.ReviewedUtc", item.ReviewedAt?.ToString("yyyy-MM-dd HH:mm") ?? "")
        };
        var departments = await ApprovalArchiveSettingsController.ReadAsync(db, "StudentLeave", ct);
        return File(ApprovalFormWordGenerator.Generate(branding?.InstitutionName ?? "", "ApprovalForms.Titles.StudentLeave", fields, DateTimeOffset.UtcNow, departments),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get("ApprovalForms.Titles.StudentLeave") + ".docx");
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> Mine(CancellationToken ct) => Ok(await db.StudentLeaves.AsNoTracking()
        .Where(x => x.Student!.UserId == scope.Current.UserId)
        .OrderByDescending(x => x.CreatedAt).Take(200)
        .Select(x => new { x.Id, x.Type, x.StartAt, x.EndAt, x.Reason, x.Status, x.CreatedAt, x.ReviewedAt, x.ReviewComment })
        .ToListAsync(ct));

    private StudentLeaveCommands Commands => new(db, scope);

    [HttpPost]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("StudentLeave")]
    public async Task<IActionResult> Create(CreateStudentLeaveRequest request, CancellationToken ct) =>
        this.ApprovalMessageResponse(await Commands.CreateAsync(request, ct));

    [HttpGet("pending")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Pending(CancellationToken ct, Guid? id = null) => Ok(await Commands.Scoped()
        .Where(x => x.Status == StudentLeaveStatus.Submitted && (id == null || x.Id == id))
        .OrderBy(x => x.CreatedAt).Take(200)
        .Select(x => new { x.Id, StudentName = x.Student!.Name, x.Student.StudentNumber, x.Type, x.StartAt, x.EndAt, x.Reason, x.CreatedAt })
        .ToListAsync(ct));

    [HttpPost("{id:guid}/review")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Review(Guid id, ReviewStudentLeaveRequest request, CancellationToken ct) =>
        this.ApprovalMessageResponse(await Commands.ReviewAsync(id, request, ct));

    [HttpPost("{id:guid}/withdraw")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> Withdraw(Guid id, CancellationToken ct) =>
        this.ApprovalMessageResponse(await Commands.WithdrawAsync(id, ct));
}
