using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.OfficialDocuments;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Modules.Grades.Application;
using Jiaowu.Api.Modules.Grades.Application.Queries;
using Jiaowu.Api.Modules.Grades.Application.Commands;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = AnalyticsUsers)]
[Route("api/grade-analytics")]
public sealed class GradeAnalyticsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    OfficialDocumentOptions officialDocumentOptions,
    BrandingOptions brandingOptions,
    IAppCache? cache = null) : ControllerBase
{
    private const string AnalyticsUsers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Leader + "," +
        SystemRoles.Teacher;
    private const string ScheduleManagers =
        SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;
    private const string OverallAnalyticsUsers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Leader;

    [HttpGet("courses/{courseId:guid}/comments")]
    public async Task<ActionResult> GetComments(
        Guid courseId,
        DateTime? beforeCreatedAt,
        Guid? beforeId,
        int pageSize = 30,
        CancellationToken cancellationToken = default) =>
        Map(await new AnalyticsCommentQueries(db, currentUserDataScope).GetComments(courseId, beforeCreatedAt, beforeId, pageSize, cancellationToken));

    [HttpPost("courses/{courseId:guid}/comments")]
    public async Task<ActionResult> CreateComment(
        Guid courseId,
        CreateGradeAnalyticsCommentRequest request,
        CancellationToken cancellationToken) =>
        Map(await new AnalyticsCommentCommands(db, currentUserDataScope).CreateComment(courseId, request, cancellationToken));

    [HttpGet("courses/{courseId:guid}/comments/{commentId:guid}/replies")]
    public async Task<ActionResult> GetReplies(
        Guid courseId, Guid commentId, DateTime? afterCreatedAt, Guid? afterId,
        int pageSize = 30, CancellationToken cancellationToken = default) =>
        Map(await new AnalyticsCommentQueries(db, currentUserDataScope).GetReplies(courseId, commentId, afterCreatedAt, afterId, pageSize, cancellationToken));

    [HttpPost("courses/{courseId:guid}/comments/{commentId:guid}/replies")]
    public async Task<ActionResult> CreateReply(Guid courseId, Guid commentId,
        CreateGradeAnalyticsCommentRequest request, CancellationToken cancellationToken) =>
        Map(await new AnalyticsCommentCommands(db, currentUserDataScope).CreateReply(courseId, commentId, request, cancellationToken));

    [HttpPost("courses/{courseId:guid}/comments/{commentId:guid}/reactions/{reaction}")]
    public async Task<ActionResult> ToggleReaction(Guid courseId, Guid commentId, string reaction, CancellationToken cancellationToken) =>
        Map(await new AnalyticsCommentCommands(db, currentUserDataScope).ToggleReaction(courseId, commentId, reaction, cancellationToken));

    [HttpDelete("comments/{id:guid}")]
    public async Task<ActionResult> DeleteComment(Guid id, CancellationToken cancellationToken) =>
        Map(await new AnalyticsCommentCommands(db, currentUserDataScope).DeleteComment(id, cancellationToken));

    [HttpGet("refresh-schedule")]
    [Authorize(Roles = ScheduleManagers)]
    public async Task<ActionResult> GetRefreshSchedule(CancellationToken cancellationToken) =>
        Map(await new AnalyticsScheduleQuery(db).GetRefreshSchedule(cancellationToken));

    [HttpPut("refresh-schedule")]
    [Authorize(Roles = ScheduleManagers)]
    public async Task<ActionResult> SaveRefreshSchedule(
        SaveGradeStatisticsRefreshScheduleRequest request,
        CancellationToken cancellationToken) =>
        Map(await new AnalyticsRefreshCommands(db, currentUserDataScope).SaveRefreshSchedule(request, cancellationToken));

    [HttpGet("courses")]
    [Authorize(Roles = OverallAnalyticsUsers)]
    public async Task<ActionResult> GetCourseOverviews(
        Guid? academicTermId,
        string? keyword,
        Guid? collegeId = null,
        bool? riskOnly = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Map(await new CourseAnalyticsQueries(db, currentUserDataScope).GetCourseOverviews(academicTermId, keyword, collegeId, riskOnly, page, pageSize, cancellationToken));

    [HttpGet("courses/{courseId:guid}")]
    [Authorize(Roles = OverallAnalyticsUsers)]
    public async Task<ActionResult> GetCourseOverview(
        Guid courseId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var report = await new CourseAnalyticsQueries(db, currentUserDataScope).BuildCourseOverallAnalysisReportAsync(
            courseId, academicTermId, cancellationToken);
        return report is null ? NotFound() : Ok(report);
    }

    [HttpGet("courses/{courseId:guid}/report.docx")]
    [Authorize(Roles = OverallAnalyticsUsers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    public async Task<ActionResult> ExportCourseOverallAnalysisReport(
        Guid courseId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var report = await new CourseAnalyticsQueries(db, currentUserDataScope).BuildCourseOverallAnalysisReportAsync(
            courseId, academicTermId, cancellationToken);
        if (report is null) return NotFound();

        var content = GradeAnalysisWordReportGenerator.Generate(
            report, DateTime.Now, brandingOptions.ProductName, officialDocumentOptions.FontPath);
        var fileName = DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.CourseGradeReport"), ".docx",
            report.Summary.CourseCode, academicTermId.HasValue ? "指定学期" : "全部学期");
        return File(content,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            fileName);
    }

    [HttpGet("teaching-classes")]
    public async Task<ActionResult> GetTeachingClasses(
        Guid? academicTermId,
        string? keyword,
        Guid? collegeId = null,
        string? teacherKeyword = null,
        bool? riskOnly = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Map(await new TeachingClassListQuery(db, currentUserDataScope).GetTeachingClasses(academicTermId, keyword, collegeId, teacherKeyword, riskOnly, page, pageSize, cancellationToken));

    [HttpGet("teaching-classes/{gradeSheetId:guid}")]
    public async Task<ActionResult> GetTeachingClassAnalysis(
        Guid gradeSheetId,
        CancellationToken cancellationToken)
    {
        var report = await new TeachingClassReportQuery(db, currentUserDataScope, cache).GetAsync(gradeSheetId, cancellationToken);
        return report is null ? NotFound() : Ok(report);
    }

    [HttpGet("teaching-classes/{gradeSheetId:guid}/report.docx")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    public async Task<ActionResult> ExportTeachingClassAnalysisReport(
        Guid gradeSheetId,
        CancellationToken cancellationToken)
    {
        var report = await new TeachingClassReportQuery(db, currentUserDataScope, cache).GetAsync(gradeSheetId, cancellationToken);
        if (report is null) return NotFound();
        if (report.IsRefreshing || report.Summary is null)
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("GradeAnalytics.Messages.StatisticsNotReady"),
                Detail = SharedResourceText.Get("GradeAnalytics.Messages.RecalculateBeforeExport"),
                Status = StatusCodes.Status409Conflict
            });

        var content = GradeAnalysisWordReportGenerator.Generate(
            report, DateTime.Now, brandingOptions.ProductName, officialDocumentOptions.FontPath);
        var fileName = DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.GradeReport"), ".docx", report.CourseCode, report.TaskNumber);
        return File(
            content,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            fileName);
    }

    [HttpPost("teaching-classes/{gradeSheetId:guid}/refresh")]
    public async Task<ActionResult> RefreshTeachingClassAnalysis(
        Guid gradeSheetId,
        CancellationToken cancellationToken) =>
        Map(await new AnalyticsRefreshCommands(db, currentUserDataScope).RefreshTeachingClassAnalysis(gradeSheetId, cancellationToken));

    private ActionResult Map(AnalyticsResult result) => result switch
    {
        AnalyticsResult.Data data => Ok(data.Value),
        AnalyticsResult.BadInput input => BadRequest(input.Message),
        AnalyticsResult.Invalid invalid => ValidationProblem(invalid.Detail),
        AnalyticsResult.InvalidSchedule schedule => BadRequest(new ProblemDetails
        {
            Title = schedule.Title,
            Status = StatusCodes.Status400BadRequest
        }),
        AnalyticsResult.CommentCreated created => CreatedAtAction(nameof(GetComments), new { courseId = created.CourseId }),
        AnalyticsResult.Queued job => Accepted(new { job.Id }),
        AnalyticsResult.Missing => NotFound(),
        AnalyticsResult.Denied => Forbid(),
        AnalyticsResult.Saved => NoContent(),
        _ => throw new InvalidOperationException()
    };
}
