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
            ("申请编号", id.ToString()), ("姓名", item.Name), ("学号", item.StudentNumber), ("行政班", item.ClassName),
            ("请假类型", item.Type switch { StudentLeaveType.Sick => "病假", StudentLeaveType.Personal => "事假", StudentLeaveType.Official => "公假", StudentLeaveType.Bereavement => "丧假", _ => "其他" }),
            ("开始时间（UTC）", item.StartAt.ToString("yyyy-MM-dd HH:mm")), ("结束时间（UTC）", item.EndAt.ToString("yyyy-MM-dd HH:mm")),
            ("请假事由", item.Reason), ("申请时间（UTC）", item.CreatedAt.ToString("yyyy-MM-dd HH:mm")),
            ("审核结果", item.Status switch { StudentLeaveStatus.Approved => "通过", StudentLeaveStatus.Rejected => "驳回", StudentLeaveStatus.Withdrawn => "已撤回", _ => "待审核" }),
            ("审核意见", item.ReviewComment ?? ""), ("审核人", reviewer ?? ""), ("审核时间（UTC）", item.ReviewedAt?.ToString("yyyy-MM-dd HH:mm") ?? "")
        };
        var departments = await ApprovalArchiveSettingsController.ReadAsync(db, "StudentLeave", ct);
        return File(ApprovalFormWordGenerator.Generate(branding?.InstitutionName ?? "", "学生请假申请表", fields, DateTimeOffset.UtcNow, departments),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "学生请假申请表.docx");
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> Mine(CancellationToken ct) => Ok(await db.StudentLeaves.AsNoTracking()
        .Where(x => x.Student!.UserId == scope.Current.UserId)
        .OrderByDescending(x => x.CreatedAt).Take(200)
        .Select(x => new { x.Id, x.Type, x.StartAt, x.EndAt, x.Reason, x.Status, x.CreatedAt, x.ReviewedAt, x.ReviewComment })
        .ToListAsync(ct));

    [HttpPost]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("StudentLeave")]
    public async Task<IActionResult> Create(CreateStudentLeaveRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Type) || request.StartAt == default || request.EndAt == default || request.EndAt <= request.StartAt || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "请填写有效的请假类型、起止时间和事由。" });
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return Forbid();
        var leave = new StudentLeave { StudentId = studentId.Value, Type = request.Type, StartAt = request.StartAt.UtcDateTime,
            EndAt = request.EndAt.UtcDateTime, Reason = request.Reason.Trim() };
        db.StudentLeaves.Add(leave);
        await db.SaveChangesAsync(ct);
        return Ok(new { leave.Id });
    }

    [HttpGet("pending")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Pending(CancellationToken ct, Guid? id = null) => Ok(await Scoped()
        .Where(x => x.Status == StudentLeaveStatus.Submitted && (id == null || x.Id == id))
        .OrderBy(x => x.CreatedAt).Take(200)
        .Select(x => new { x.Id, StudentName = x.Student!.Name, x.Student.StudentNumber, x.Type, x.StartAt, x.EndAt, x.Reason, x.CreatedAt })
        .ToListAsync(ct));

    [HttpPost("{id:guid}/review")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Review(Guid id, ReviewStudentLeaveRequest request, CancellationToken ct)
    {
        if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment))
            return BadRequest(new { message = "驳回时请填写审核意见。" });
        var now = DateTime.UtcNow;
        var status = request.Approved ? StudentLeaveStatus.Approved : StudentLeaveStatus.Rejected;
        var comment = request.Comment?.Trim();
        return await db.ExecuteInRetriableTransactionAsync<IActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var updated = await Scoped().Where(x => x.Id == id && x.Status == StudentLeaveStatus.Submitted)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status).SetProperty(x => x.ReviewComment, comment)
                    .SetProperty(x => x.ReviewedAt, now).SetProperty(x => x.ReviewedByUserId, scope.Current.UserId)
                    .SetProperty(x => x.UpdatedAt, now), ct);
            if (updated != 1) return Conflict(new { message = "申请不存在、无权审核或已处理。" });
            db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "StudentLeave", ApprovalId = id, ReviewerUserId = scope.Current.UserId, ReviewedAt = now, Approved = request.Approved, Comment = comment });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return NoContent();
        }, ct);
    }

    [HttpPost("{id:guid}/withdraw")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> Withdraw(Guid id, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var updated = await db.StudentLeaves.Where(x => x.Id == id && x.Student!.UserId == scope.Current.UserId && x.Status == StudentLeaveStatus.Submitted)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, StudentLeaveStatus.Withdrawn).SetProperty(x => x.UpdatedAt, now), ct);
        return updated == 1 ? NoContent() : Conflict(new { message = "申请不存在或已处理。" });
    }

    private IQueryable<StudentLeave> Scoped()
    {
        var query = db.StudentLeaves.AsNoTracking();
        if (scope.Current.Scope == DataScope.All) return query;
        var collegeId = scope.Current.RestrictedCollegeId;
        return collegeId.HasValue ? query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) : query.Where(x => false);
    }
}

public sealed record CreateStudentLeaveRequest(StudentLeaveType Type, DateTimeOffset StartAt, DateTimeOffset EndAt, [Required, MaxLength(500)] string Reason);
public sealed record ReviewStudentLeaveRequest(bool Approved, [MaxLength(500)] string? Comment);
