using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal static class ApprovalWindowQueries
{
    public static IReadOnlyList<string> Types { get; } =
    [
        "CourseExemption", "DeferredExam", "CourseSubstitution", "StudentLeave",
        "StudentStatusChange", "DormitoryApplication", "AssessmentDeclaration", "AssessmentAppeal",
        "GradeModification", "CourseAdjustment", "TeacherCourseApplication", "GradeSheet",
        "GradeSubmissionBatch", "ExperimentGradeSheet", "GradeAppeal", "AttendanceAppeal",
        "ClassroomReservation", "CampusRegistration", "StudentDiscipline", "TeachingImprovement"
    ];

    public static async Task<ApprovalWindowSetting[]> ListAsync(AppDbContext db, CancellationToken ct)
    {
        var settings = await db.ApprovalApplicationWindows.AsNoTracking()
            .Select(x => new { x.ApprovalType, x.StartsAtUtc, x.EndsAtUtc })
            .ToDictionaryAsync(x => x.ApprovalType, ct);
        return Types.Select(type =>
        {
            var item = settings.GetValueOrDefault(type);
            return new ApprovalWindowSetting(type, AsOffset(item?.StartsAtUtc), AsOffset(item?.EndsAtUtc));
        }).ToArray();
    }

    private static DateTimeOffset? AsOffset(DateTime? value) =>
        value is null ? null : new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc));

    public static async Task<bool> IsOpenAsync(AppDbContext db, string type, DateTime nowUtc, CancellationToken ct)
    {
        var window = await db.ApprovalApplicationWindows.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
        return window is null || ((!window.StartsAtUtc.HasValue || nowUtc >= window.StartsAtUtc.Value) &&
                                  (!window.EndsAtUtc.HasValue || nowUtc < window.EndsAtUtc.Value));
    }
}
