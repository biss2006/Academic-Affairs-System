using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin)]
[Route("api/approval-attachment-policies")]
public sealed class ApprovalAttachmentPoliciesController(AppDbContext db) : ControllerBase
{
    public static readonly string[] Types =
    [
        "CourseExemption", "DeferredExam", "CourseSubstitution", "GradeModification",
        "StudentStatusChange", "StudentLeave", "TeacherCourseApplication", "ClassroomReservation",
        "CourseAdjustment", "DormitoryApplication", "GradeSheet", "GradeSubmissionBatch",
        "ExperimentGradeSheet", "AssessmentDeclaration", "AssessmentAppeal",
        "CampusRegistration", "AttendanceAppeal"
    ];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var policies = await db.ApprovalAttachmentPolicies.AsNoTracking().ToListAsync(ct);
        return Ok(Types.Select(type => policies.FirstOrDefault(p => p.ApprovalType == type) ?? Default(type)));
    }

    [HttpPut("{type}")]
    public async Task<IActionResult> Put(string type, ApprovalAttachmentPolicyRequest request, CancellationToken ct)
    {
        if (!Types.Contains(type, StringComparer.Ordinal)) return NotFound();
        var extensions = (request.AllowedExtensions ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToArray();
        if (extensions.Length == 0 || extensions.Any(x => !Regex.IsMatch(x, @"^\.[a-z0-9]{1,10}$")) ||
            string.Join(',', extensions).Length > 500 || request.MaxFileBytes is < 1 or > 104_857_600 || request.MaxFileCount is < 1 or > 20)
            return BadRequest(new { message = "请填写有效的扩展名、文件大小（最多 100 MiB）和数量（最多 20 个）。" });
        var policy = await db.ApprovalAttachmentPolicies.SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
        if (policy is null) { policy = Default(type); db.ApprovalAttachmentPolicies.Add(policy); }
        policy.AllowedExtensions = string.Join(',', extensions);
        policy.MaxFileBytes = request.MaxFileBytes;
        policy.MaxFileCount = request.MaxFileCount;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    public static ApprovalAttachmentPolicy Default(string type) => new()
    {
        ApprovalType = type, AllowedExtensions = ".pdf,.jpg,.jpeg,.png", MaxFileBytes = 10 * 1024 * 1024, MaxFileCount = 5
    };
}

public sealed record ApprovalAttachmentPolicyRequest([Required] string AllowedExtensions, long MaxFileBytes, int MaxFileCount);
