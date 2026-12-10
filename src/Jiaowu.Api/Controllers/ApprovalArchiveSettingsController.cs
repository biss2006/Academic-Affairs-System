using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin)]
[Route("api/approval-archive-settings")]
public sealed class ApprovalArchiveSettingsController(AppDbContext db) : ControllerBase
{
    public static readonly string[] Types = ["CourseExemption", "DeferredExam", "CourseSubstitution", "StudentLeave", "StudentStatusChange", "DormitoryApplication", "AssessmentDeclaration", "GradeModification", "CourseAdjustment", "TeacherCourseApplication", "GradeSheet", "GradeSubmissionBatch", "ExperimentGradeSheet", "GradeAppeal"];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var settings = await db.ApprovalArchiveSettings.AsNoTracking().ToListAsync(ct);
        return Ok(Types.Select(type => new { Type = type, Departments = Parse(settings.FirstOrDefault(x => x.ApprovalType == type)?.DepartmentsJson) }));
    }

    [HttpPut("{type}")]
    public async Task<IActionResult> Put(string type, ApprovalArchiveSettingsRequest request, CancellationToken ct)
    {
        if (!Types.Contains(type, StringComparer.Ordinal)) return NotFound();
        if (request.Departments is null || request.Departments.Any(x => x is null || x.Trim().Length > 100) || request.Departments.Count > 20)
            return BadRequest(new { message = SharedResourceText.Get("ApprovalArchiveSettings.Messages.DepartmentLimits") });
        var departments = request.Departments.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var json = JsonSerializer.Serialize(departments);
        if (json.Length > 2000) return BadRequest(new { message = SharedResourceText.Get("ApprovalArchiveSettings.Messages.DepartmentNamesTooLong") });
        var item = await db.ApprovalArchiveSettings.SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
        if (item is null) { item = new ApprovalArchiveSetting { ApprovalType = type, DepartmentsJson = json }; db.ApprovalArchiveSettings.Add(item); }
        else item.DepartmentsJson = json;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    public static async Task<string[]> ReadAsync(AppDbContext db, string type, CancellationToken ct) =>
        Parse(await db.ApprovalArchiveSettings.AsNoTracking().Where(x => x.ApprovalType == type).Select(x => x.DepartmentsJson).SingleOrDefaultAsync(ct));

    private static string[] Parse(string? json) => json is null ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];
}

public sealed record ApprovalArchiveSettingsRequest([Required] List<string> Departments);
