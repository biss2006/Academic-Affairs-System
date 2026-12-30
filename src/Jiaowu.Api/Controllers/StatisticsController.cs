using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Statistics.Application.Queries;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = ViewerRoles)]
[Route("api/statistics")]
public sealed class StatisticsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache appCache) : ControllerBase
{
    private const string ViewerRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Leader;

    private readonly StatisticsReader reader = new(db, currentUserDataScope.Current, appCache);

    [HttpGet("students/summary")]
    public Task<ActionResult<object>> GetStudentSummary(
        Guid? collegeId, Guid? majorId, Guid? classId,
        int? grade, int? enrollmentYear,
        CancellationToken cancellationToken) =>
        SummaryAsync(new StudentStatisticsQuery(collegeId, majorId, classId, grade, enrollmentYear), cancellationToken);

    [HttpGet("students/export")]
    public Task<IActionResult> ExportStudents(
        Guid? collegeId, Guid? majorId, Guid? classId,
        int? grade, int? enrollmentYear,
        CancellationToken cancellationToken) =>
        ExportAsync(new StudentStatisticsQuery(collegeId, majorId, classId, grade, enrollmentYear), cancellationToken);

    [HttpGet("courses/summary")]
    public Task<ActionResult<object>> GetCourseSummary(
        Guid? collegeId, Guid? categoryId, CourseNature? nature,
        CancellationToken cancellationToken) =>
        SummaryAsync(new CourseStatisticsQuery(collegeId, categoryId, nature), cancellationToken);

    [HttpGet("courses/export")]
    public Task<IActionResult> ExportCourses(
        Guid? collegeId, Guid? categoryId, CourseNature? nature,
        CancellationToken cancellationToken) =>
        ExportAsync(new CourseStatisticsQuery(collegeId, categoryId, nature), cancellationToken);

    [HttpGet("grades/summary")]
    public Task<ActionResult<object>> GetGradeSummary(
        Guid? academicTermId, Guid? collegeId, Guid? majorId, Guid? classId,
        Guid? courseId, CancellationToken cancellationToken) =>
        SummaryAsync(new GradeStatisticsQuery(academicTermId, collegeId, majorId, classId, courseId), cancellationToken);

    [HttpGet("grades/export")]
    public Task<IActionResult> ExportGrades(
        Guid? academicTermId, Guid? collegeId, Guid? majorId, Guid? classId,
        Guid? courseId, CancellationToken cancellationToken) =>
        ExportAsync(new GradeStatisticsQuery(academicTermId, collegeId, majorId, classId, courseId), cancellationToken);

    [HttpGet("pass-rates/summary")]
    public Task<ActionResult<object>> GetPassRateSummary(
        Guid? academicTermId, Guid? collegeId, Guid? courseId,
        CancellationToken cancellationToken) =>
        SummaryAsync(new PassRateStatisticsQuery(academicTermId, collegeId, courseId), cancellationToken);

    [HttpGet("pass-rates/export")]
    public Task<IActionResult> ExportPassRates(
        Guid? academicTermId, Guid? collegeId, Guid? courseId,
        CancellationToken cancellationToken) =>
        ExportAsync(new PassRateStatisticsQuery(academicTermId, collegeId, courseId), cancellationToken);

    [HttpGet("teacher-workload/summary")]
    public Task<ActionResult<object>> GetTeacherWorkloadSummary(
        Guid? academicTermId, Guid? collegeId,
        CancellationToken cancellationToken) =>
        SummaryAsync(new TeacherWorkloadStatisticsQuery(academicTermId, collegeId), cancellationToken);

    [HttpGet("teacher-workload/export")]
    public Task<IActionResult> ExportTeacherWorkload(
        Guid? academicTermId, Guid? collegeId,
        CancellationToken cancellationToken) =>
        ExportAsync(new TeacherWorkloadStatisticsQuery(academicTermId, collegeId), cancellationToken);

    [HttpGet("classroom-utilization/summary")]
    public Task<ActionResult<object>> GetClassroomUtilizationSummary(
        Guid? academicTermId, Guid? buildingId, Guid? campusId,
        CancellationToken cancellationToken) =>
        SummaryAsync(new ClassroomUtilizationStatisticsQuery(academicTermId, buildingId, campusId), cancellationToken);

    [HttpGet("classroom-utilization/export")]
    public Task<IActionResult> ExportClassroomUtilization(
        Guid? academicTermId, Guid? buildingId, Guid? campusId,
        CancellationToken cancellationToken) =>
        ExportAsync(new ClassroomUtilizationStatisticsQuery(academicTermId, buildingId, campusId), cancellationToken);

    private async Task<ActionResult<object>> SummaryAsync(StatisticsQuery query, CancellationToken cancellationToken)
    {
        var data = await reader.SummaryAsync(query, cancellationToken);
        if (!data.HasValue) return Forbid();
        return data.Value;
    }

    private async Task<IActionResult> ExportAsync(StatisticsQuery query, CancellationToken cancellationToken)
    {
        var report = await reader.ExportAsync(query, cancellationToken);
        if (report is null) return Forbid();
        var bytes = StatisticsWorkbook.Create(report.BuildSheets());
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            DownloadFileName.Export(SharedResourceText.Get(query.TitleKey), ".xlsx"));
    }
}
