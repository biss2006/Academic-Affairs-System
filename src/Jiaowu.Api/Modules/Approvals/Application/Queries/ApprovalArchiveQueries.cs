using Jiaowu.Api.Modules.Approvals.Contracts;
using System.Text.Json;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal static class ApprovalArchiveQueries
{
    public static IReadOnlyList<string> Types { get; } =
    [
        "CourseExemption", "DeferredExam", "CourseSubstitution", "StudentLeave",
        "StudentStatusChange", "DormitoryApplication", "AssessmentDeclaration", "GradeModification",
        "CourseAdjustment", "TeacherCourseApplication", "GradeSheet", "GradeSubmissionBatch",
        "ExperimentGradeSheet", "GradeAppeal"
    ];

    public static async Task<ApprovalArchiveDepartments[]> ListAsync(AppDbContext db, CancellationToken ct)
    {
        var settings = await db.ApprovalArchiveSettings.AsNoTracking()
            .Select(x => new { x.ApprovalType, x.DepartmentsJson })
            .ToDictionaryAsync(x => x.ApprovalType, x => x.DepartmentsJson, ct);
        return Types.Select(type => new ApprovalArchiveDepartments(type, Parse(settings.GetValueOrDefault(type)))).ToArray();
    }

    public static async Task<string[]> ReadAsync(AppDbContext db, string type, CancellationToken ct) =>
        Parse(await db.ApprovalArchiveSettings.AsNoTracking().Where(x => x.ApprovalType == type).Select(x => x.DepartmentsJson).SingleOrDefaultAsync(ct));

    private static string[] Parse(string? json) => json is null ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];
}
