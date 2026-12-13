using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using Jiaowu.Api.Modules.Approvals.Application;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Infrastructure.Notifications;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Approvals;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.Grades.Domain;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/approvals")]
public sealed partial class ApprovalsController(
    AppDbContext db,
    ICurrentUserDataScope scope,
    StudentAcademicStatisticsService? studentAcademicStatistics = null,
    IStringLocalizer<SharedResource>? localizer = null,
    BrandingOptions? brandingOptions = null) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin;
    private const string Teachers = Managers + "," + SystemRoles.Teacher;
    private const string Students = Managers + "," + SystemRoles.Student;
    private CourseApprovalRouting Routing => new(db);
    private CourseApplicationCommand Applications => new(db, scope.Current.UserId);

    private ActionResult ApplicationResponse(ApplicationResult result) => result switch
    {
        ApplicationResult.Created created => Created(string.Empty, new { created.Id }),
        ApplicationResult.StudentMissing => StudentNotFound(),
        ApplicationResult.Conflict conflict => ConflictProblem(conflict.Detail),
        ApplicationResult.InvalidFile error => BadRequest(new { message = error.Detail }),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ApprovalQueryScope QueryScope => new(db, scope.Current);
    private ApprovalProgressQueries ProgressQueries => new(db, QueryScope);
    private ApprovalPendingQueries PendingQueries => new(db, QueryScope);
    private CourseReviewCommand CourseReview => new(db, scope.Current);

    private ActionResult ReviewResponse(CourseReviewResult result) => result switch
    {
        CourseReviewResult.Saved => NoContent(),
        CourseReviewResult.Missing => NotFound(),
        CourseReviewResult.Forbidden => Forbid(),
        CourseReviewResult.Processed => ConflictProblem(SharedResourceText.Get("Approvals.Request.AlreadyProcessed")),
        CourseReviewResult.PublishedGrade => ConflictProblem(SharedResourceText.Get("Approvals.Course.PublishedGrade")),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    [HttpGet("workflow-settings")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetWorkflowSettings(CancellationToken ct) =>
        Ok(await Routing.SettingsAsync(ct));

    [HttpPut("workflow-settings/{type}")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult> UpdateWorkflowSetting(string type, ApprovalRouteSettingRequest request, CancellationToken ct) =>
        await Routing.UpdateAsync(type, request.ReviewerRole, ct)
            ? NoContent()
            : ValidationProblem(SharedResourceText.Get("Approvals.Workflow.TypeOrRoleInvalid"));

    [HttpGet("forms/{type}/{id:guid}.docx")]
    public async Task<IActionResult> DownloadApprovalForm(string type, Guid id, CancellationToken ct)
    {
        if (type is not ("CourseExemption" or "DeferredExam" or "CourseSubstitution" or "StudentStatusChange" or "DormitoryApplication" or "AssessmentDeclaration" or "GradeModification" or "CourseAdjustment" or "TeacherCourseApplication" or "GradeSheet" or "GradeSubmissionBatch" or "ExperimentGradeSheet")) return NotFound();
        // Use exactly the same access rules as the approval progress endpoint.
        var progressData = await ProgressQueries.GetAsync(type, id, ct);
        if (progressData is null) return NotFound();
        if (type == "StudentStatusChange") return await DownloadStatusChangeForm(id, progressData, ct);
        if (type == "DormitoryApplication") return await DownloadDormitoryForm(id, progressData, ct);
        if (type == "AssessmentDeclaration") return await DownloadAssessmentDeclarationForm(id, progressData, ct);
        if (type == "GradeModification") return await DownloadGradeModificationForm(id, progressData, ct);
        if (type == "CourseAdjustment") return await DownloadCourseAdjustmentForm(id, progressData, ct);
        if (type == "TeacherCourseApplication") return await DownloadTeacherCourseForm(id, progressData, ct);
        if (type is "GradeSheet" or "GradeSubmissionBatch" or "ExperimentGradeSheet") return await DownloadGradeApprovalForm(type, id, progressData, ct);

        var item = type switch
        {
            "CourseExemption" => await db.CourseExemptions.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new ApprovalFormData(x.Student!.Name, x.Student.StudentNumber,
                    x.Student.AdministrativeClass!.Name, x.TeachingTask!.Course!.Name, null,
                    x.Reason, x.SubmittedAt, x.ReviewedAt, x.Status, x.ReviewComment, x.ReviewedByUserId, x.TeachingTaskId)).FirstOrDefaultAsync(ct),
            "DeferredExam" => await db.DeferredExams.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new ApprovalFormData(x.Student!.Name, x.Student.StudentNumber,
                    x.Student.AdministrativeClass!.Name, x.TeachingTask!.Course!.Name, null,
                    x.Reason, x.SubmittedAt, x.ReviewedAt, x.Status, x.ReviewComment, x.ReviewedByUserId, x.TeachingTaskId)).FirstOrDefaultAsync(ct),
            _ => await db.CourseSubstitutions.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new ApprovalFormData(x.Student!.Name, x.Student.StudentNumber,
                    x.Student.AdministrativeClass!.Name, x.OriginalCourse!.Name, x.SubstituteCourse!.Name,
                    x.Reason, x.SubmittedAt, x.ReviewedAt, x.Status, x.ReviewComment, x.ReviewedByUserId, null)).FirstOrDefaultAsync(ct)
        };
        if (item is null) return NotFound();
        var title = type switch { "CourseExemption" => "ApprovalForms.Titles.CourseExemption", "DeferredExam" => "ApprovalForms.Titles.DeferredExam", _ => "ApprovalForms.Titles.CourseSubstitution" };
        var fields = new List<(string Label, string Value)>
        {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.Number),
            ("ApprovalForms.Fields.AdministrativeClass", item.ClassName), (type == "CourseSubstitution" ? "ApprovalForms.Fields.OriginalCourse" : "ApprovalForms.Fields.Course", item.Course),
        };
        if (item.TeachingTaskId is { } taskId)
        {
            var task = await db.TeachingTasks.AsNoTracking().Where(x => x.Id == taskId)
                .Select(x => new { x.TaskNumber, TaskName = x.Name, Term = x.AcademicTerm!.Name,
                    CourseCode = x.Course!.Code, x.Course.Credits, x.Course.TotalHours,
                    x.Course.LectureHours, x.Course.PracticeHours,
                    Teachers = x.Teachers.OrderByDescending(t => t.IsPrimary).ThenBy(t => t.Teacher!.Name)
                        .Select(t => t.Teacher!.Name).ToList() }).FirstOrDefaultAsync(ct);
            if (task is not null)
            {
                fields.Add(("ApprovalForms.Fields.CourseCode", task.CourseCode));
                fields.Add(("ApprovalForms.Fields.Credits", task.Credits.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                fields.Add(("ApprovalForms.Fields.Hours", SharedResourceText.Get("ApprovalForms.Formatting.Hours", task.TotalHours, task.LectureHours, task.PracticeHours)));
                fields.Add(("ApprovalForms.Fields.Teachers", string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), task.Teachers)));
                fields.Add(("ApprovalForms.Fields.ClassCode", task.TaskNumber));
                fields.Add(("ApprovalForms.Fields.ClassName", task.TaskName));
                fields.Add(("ApprovalForms.Fields.TeachingTerm", task.Term));
            }
        }
        if (item.SubstituteCourse is not null) fields.Add(("ApprovalForms.Fields.SubstituteCourse", item.SubstituteCourse));
        fields.Add(("ApprovalForms.Fields.Reason", item.Reason));
        fields.Add(("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"));
        fields.Add(("ApprovalForms.Fields.ReviewResult", item.Status switch { ApprovalStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approval"), ApprovalStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejection"), _ => SharedResourceText.Get("ApprovalForms.Values.PendingReview") }));
        fields.Add(("ApprovalForms.Fields.ReviewComment", item.Comment ?? ""));
        var reviewer = item.ReviewerId is null ? null : await db.Users.AsNoTracking()
            .Where(x => x.Id == item.ReviewerId).Select(x => x.DisplayName).FirstOrDefaultAsync(ct);
        fields.Add(("ApprovalForms.Fields.Reviewer", reviewer ?? ""));
        fields.Add(("ApprovalForms.Fields.ReviewedAt", item.ReviewedAt is { } reviewedAt ? reviewedAt.ToString("yyyy-MM-dd HH:mm") + " UTC" : ""));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", title, fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, type, ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get(title) + ".docx");
    }

    private sealed record ApprovalFormData(string Name, string Number, string ClassName, string Course,
        string? SubstituteCourse, string Reason, DateTime SubmittedAt, DateTime? ReviewedAt,
        ApprovalStatus Status, string? Comment, Guid? ReviewerId, Guid? TeachingTaskId);

    private sealed record GradeApprovalFormData(string Course, string CourseCode, string TaskNumber, string Term,
        string Status, int RecordCount, string? ProjectName, string? ProjectCode);

    private async Task<IActionResult> DownloadGradeApprovalForm(string type, Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = type switch
        {
            "GradeSheet" => await db.GradeSheets.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new GradeApprovalFormData(x.TeachingTask!.Course!.Name, x.TeachingTask.Course.Code, x.TeachingTask.TaskNumber,
                    x.TeachingTask.AcademicTerm!.Name, x.Status.ToString(), x.Records.Count, null, null)).FirstOrDefaultAsync(ct),
            "GradeSubmissionBatch" => await db.GradeSubmissionBatches.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new GradeApprovalFormData(x.GradeSheet!.TeachingTask!.Course!.Name, x.GradeSheet.TeachingTask.Course.Code, x.GradeSheet.TeachingTask.TaskNumber,
                    x.GradeSheet.TeachingTask.AcademicTerm!.Name, x.Status.ToString(), x.Records.Count, null, null)).FirstOrDefaultAsync(ct),
            _ => await db.ExperimentGradeSheets.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new GradeApprovalFormData(x.ExperimentProject!.TeachingTask!.Course!.Name, x.ExperimentProject.TeachingTask.Course.Code,
                    x.ExperimentProject.TeachingTask.TaskNumber, x.ExperimentProject.TeachingTask.AcademicTerm!.Name,
                    x.Status.ToString(), x.Records.Count, x.ExperimentProject.Name, x.ExperimentProject.Code)).FirstOrDefaultAsync(ct)
        };
        if (item is null) return NotFound();
        var title = type switch { "GradeSheet" => "ApprovalForms.Titles.GradeSheet", "GradeSubmissionBatch" => "ApprovalForms.Titles.GradeSubmissionBatch", _ => "ApprovalForms.Titles.ExperimentGrade" };
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Course", item.Course), ("ApprovalForms.Fields.CourseCode", item.CourseCode), ("ApprovalForms.Fields.ClassCode", item.TaskNumber),
            ("ApprovalForms.Fields.TeachingTerm", item.Term)
        };
        if (item.ProjectName is not null) { fields.Add(("ApprovalForms.Fields.LabProject", item.ProjectName)); fields.Add(("ApprovalForms.Fields.ProjectCode", item.ProjectCode ?? "")); }
        fields.Add(("ApprovalForms.Fields.RecordCount", item.RecordCount.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        fields.Add(("ApprovalForms.Fields.CurrentStatus", item.Status switch { "Draft" => SharedResourceText.Get("ApprovalForms.Values.EnteringGrades"), "Submitted" => SharedResourceText.Get("ApprovalForms.Values.PendingReview"), "Returned" => SharedResourceText.Get("ApprovalForms.Values.Returned"), "Approved" => SharedResourceText.Get("ApprovalForms.Values.Approved"), "Published" => SharedResourceText.Get("ApprovalForms.Values.Published"), _ => item.Status }));
        foreach (var step in progress.Steps)
        {
            var label = step.Kind switch { "created" => "ApprovalForms.Fields.CreatedAt", "submitted" => "ApprovalForms.Fields.ReviewSubmittedAt", "approved" => "ApprovalForms.Fields.ReviewApprovedAt", "returned" => "ApprovalForms.Fields.ReviewReturnedAt", "published" => "ApprovalForms.Fields.PublishedAt", _ => "ApprovalForms.Fields.WorkflowRecord" };
            fields.Add((label, $"{step.Comment ?? ""}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.CurrentGradeCycle")));
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.History", SharedResourceText.Get("ApprovalForms.Values.ReviewHistoryIncomplete")));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", title, fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, type, ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get(title) + ".docx");
    }

    private async Task<IActionResult> DownloadTeacherCourseForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.TeacherCourseApplications.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { TeacherName = x.Teacher!.Name, x.Teacher.TeacherNumber, College = x.Teacher.College!.Name, TeacherTitle = x.Teacher.Title,
                Course = x.Course!.Name, CourseCode = x.Course.Code, x.Course.Credits, x.Course.TotalHours, x.Course.LectureHours, x.Course.PracticeHours,
                Term = x.AcademicTerm!.Name, x.Statement, x.Status, x.SubmittedAt, x.ReviewedAt, x.ReviewedByUserId, x.ReviewComment }).FirstOrDefaultAsync(ct);
        if (item is null) return NotFound();
        var reviewer = item.ReviewedByUserId is null ? null : await db.Users.AsNoTracking().Where(x => x.Id == item.ReviewedByUserId).Select(x => x.DisplayName).FirstOrDefaultAsync(ct);
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.TeacherName", item.TeacherName), ("ApprovalForms.Fields.EmployeeNumber", item.TeacherNumber),
            ("ApprovalForms.Fields.College", item.College), ("ApprovalForms.Fields.TeacherTitle", item.TeacherTitle ?? ""), ("ApprovalForms.Fields.Course", item.Course),
            ("ApprovalForms.Fields.CourseCode", item.CourseCode), ("ApprovalForms.Fields.Credits", item.Credits.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("ApprovalForms.Fields.Hours", SharedResourceText.Get("ApprovalForms.Formatting.Hours", item.TotalHours, item.LectureHours, item.PracticeHours)), ("ApprovalForms.Fields.TeachingTerm", item.Term),
            ("ApprovalForms.Fields.Statement", item.Statement ?? ""), ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("ApprovalForms.Fields.CurrentStatus", item.Status switch { TeacherCourseApplicationStatus.Pending => SharedResourceText.Get("ApprovalForms.Values.PendingReview"), TeacherCourseApplicationStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), TeacherCourseApplicationStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejected"), _ => SharedResourceText.Get("ApprovalForms.Values.Withdrawn") })
        };
        if (item.ReviewedAt is { } reviewed && item.Status is TeacherCourseApplicationStatus.Approved or TeacherCourseApplicationStatus.Rejected)
            fields.Add(("ApprovalForms.Fields.ReviewComment", $"{item.ReviewComment ?? ""}  {reviewer ?? ""}  {reviewed:yyyy-MM-dd HH:mm} UTC".Trim()));
        fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.CurrentRequestCycle")));
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "ApprovalForms.Titles.TeacherCourseApplication", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "TeacherCourseApplication", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get("ApprovalForms.Titles.TeacherCourseApplication") + ".docx");
    }

    private async Task<IActionResult> DownloadCourseAdjustmentForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.CourseAdjustments.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Type, x.Status, x.Reason, x.ApplicantUserId, x.SubmittedAt, x.ReviewedAt, x.ReviewedByUserId, x.ReviewComment,
                Course = x.TeachingTask!.Course!.Name, CourseCode = x.TeachingTask.Course.Code,
                x.TeachingTask.TaskNumber, Term = x.TeachingTask.AcademicTerm!.Name,
                x.SourceDate, x.SourceWeek, x.SourceStartPeriod, x.SourcePeriodCount, x.SourceClassroomId,
                x.TargetDate, x.StartPeriod, x.PeriodCount, TargetClassroom = x.Classroom != null ? x.Classroom.Name : null,
                SubstituteTeacher = x.SubstituteTeacher != null ? x.SubstituteTeacher.Name : null, x.CancelDate, x.CancelWeek }).FirstOrDefaultAsync(ct);
        if (item is null) return NotFound();
        var sourceClassroom = item.SourceClassroomId is { } classroomId
            ? await db.Classrooms.AsNoTracking().Where(x => x.Id == classroomId).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var ids = new[] { (Guid?)item.ApplicantUserId, item.ReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        string Name(Guid? userId) => userId is { } value && names.TryGetValue(value, out var name) ? name : "";
        string Period(int? start, int? count) => start.HasValue && count.HasValue ? SharedResourceText.Get("ApprovalForms.Formatting.PeriodRange", start.Value, count.Value) : "";
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.AdjustmentType", ApprovalLabels.Adjustment(item.Type)), ("ApprovalForms.Fields.Course", item.Course),
            ("ApprovalForms.Fields.CourseCode", item.CourseCode), ("ApprovalForms.Fields.ClassCode", item.TaskNumber), ("ApprovalForms.Fields.TeachingTerm", item.Term),
            ("ApprovalForms.Fields.OriginalDate", item.SourceDate?.ToString("yyyy-MM-dd") ?? ""),
            ("ApprovalForms.Fields.OriginalWeek", item.SourceWeek?.ToString() ?? ""), ("ApprovalForms.Fields.OriginalPeriod", Period(item.SourceStartPeriod, item.SourcePeriodCount)),
            ("ApprovalForms.Fields.OriginalRoom", sourceClassroom ?? "")
        };
        if (item.Type is CourseAdjustmentType.Reschedule or CourseAdjustmentType.Makeup)
        {
            fields.Add(("ApprovalForms.Fields.NewDate", item.TargetDate?.ToString("yyyy-MM-dd") ?? ""));
            fields.Add(("ApprovalForms.Fields.NewPeriod", Period(item.StartPeriod, item.PeriodCount)));
            fields.Add(("ApprovalForms.Fields.NewRoom", item.TargetClassroom ?? sourceClassroom ?? ""));
        }
        if (item.Type == CourseAdjustmentType.Substitute) fields.Add(("ApprovalForms.Fields.SubstituteTeacher", item.SubstituteTeacher ?? ""));
        if (item.Type == CourseAdjustmentType.Cancel)
        {
            fields.Add(("ApprovalForms.Fields.CancelledDate", item.CancelDate?.ToString("yyyy-MM-dd") ?? ""));
            fields.Add(("ApprovalForms.Fields.CancelledWeek", item.CancelWeek?.ToString() ?? ""));
        }
        fields.Add(("ApprovalForms.Fields.Applicant", Name(item.ApplicantUserId)));
        fields.Add(("ApprovalForms.Fields.Reason", item.Reason));
        fields.Add(("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt is { } submitted ? submitted.ToString("yyyy-MM-dd HH:mm") + " UTC" : SharedResourceText.Get("ApprovalForms.Values.NotSubmitted")));
        fields.Add(("ApprovalForms.Fields.CurrentStatus", item.Status switch { CourseAdjustmentStatus.Draft => SharedResourceText.Get("ApprovalForms.Values.Draft"), CourseAdjustmentStatus.Submitted => SharedResourceText.Get("ApprovalForms.Values.PendingReview"), CourseAdjustmentStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), _ => SharedResourceText.Get("ApprovalForms.Values.Rejected") }));
        if (item.ReviewedAt is { } reviewedAt && item.Status is CourseAdjustmentStatus.Approved or CourseAdjustmentStatus.Rejected)
            fields.Add(("ApprovalForms.Fields.ReviewComment", $"{item.ReviewComment ?? ""}  {Name(item.ReviewedByUserId)}  {reviewedAt:yyyy-MM-dd HH:mm} UTC".Trim()));
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "ApprovalForms.Titles.CourseAdjustment", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "CourseAdjustment", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get("ApprovalForms.Titles.CourseAdjustment") + ".docx");
    }

    private async Task<IActionResult> DownloadGradeModificationForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.GradeModifications.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.GradeRecord!.Student!.Name, x.GradeRecord.Student.StudentNumber,
                ClassName = x.GradeRecord.Student.AdministrativeClass!.Name,
                Course = x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name,
                CourseCode = x.GradeRecord.GradeSheet.TeachingTask.Course.Code,
                TaskNumber = x.GradeRecord.GradeSheet.TeachingTask.TaskNumber,
                Term = x.GradeRecord.GradeSheet.TeachingTask.AcademicTerm!.Name,
                x.GradeRecord.GradeSheet.EvaluationMethod, x.CurrentScore, x.RequestedScore, x.CurrentResult, x.RequestedResult,
                x.Status, x.Reason, x.SubmittedAt, x.ApplicantUserId, x.CollegeReviewedByUserId, x.FinalReviewedByUserId }).FirstOrDefaultAsync(ct);
        if (item is null) return NotFound();
        string Result(GradeResult? result) => result switch { GradeResult.Pass => SharedResourceText.Get("ApprovalForms.Values.Approval"), GradeResult.Fail => SharedResourceText.Get("ApprovalForms.Values.Fail"), null => SharedResourceText.Get("ApprovalForms.Values.NotRecorded"), _ => result.ToString()! };
        string Score(decimal score, GradeResult? result) => item.EvaluationMethod == GradeEvaluationMethod.Percentage
            ? score.ToString(System.Globalization.CultureInfo.InvariantCulture) : Result(result);
        var ids = new[] { (Guid?)item.ApplicantUserId, item.CollegeReviewedByUserId, item.FinalReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        string Name(Guid? userId) => userId is { } value && names.TryGetValue(value, out var name) ? name : "";
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber), ("ApprovalForms.Fields.AdministrativeClass", item.ClassName),
            ("ApprovalForms.Fields.Course", item.Course), ("ApprovalForms.Fields.CourseCode", item.CourseCode), ("ApprovalForms.Fields.ClassCode", item.TaskNumber), ("ApprovalForms.Fields.TeachingTerm", item.Term),
            ("ApprovalForms.Fields.OriginalGrade", Score(item.CurrentScore, item.CurrentResult)), ("ApprovalForms.Fields.RequestedGrade", Score(item.RequestedScore, item.RequestedResult)),
            ("ApprovalForms.Fields.Applicant", Name(item.ApplicantUserId)), ("ApprovalForms.Fields.Reason", item.Reason), ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("ApprovalForms.Fields.CurrentStatus", item.Status switch { GradeModificationStatus.TeacherSubmitted => SharedResourceText.Get("ApprovalForms.Values.PendingCollege"), GradeModificationStatus.CollegeApproved => SharedResourceText.Get("ApprovalForms.Values.PendingFinal"), GradeModificationStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), _ => SharedResourceText.Get("ApprovalForms.Values.Rejected") })
        };
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var college = step.Kind.StartsWith("college", StringComparison.Ordinal);
            var label = step.Kind switch { "collegeApproved" => "ApprovalForms.Fields.CollegeApproved", "collegeRejected" => "ApprovalForms.Fields.CollegeRejected", "finalApproved" => "ApprovalForms.Fields.FinalApproved", "finalRejected" => "ApprovalForms.Fields.FinalRejected", _ => "ApprovalForms.Fields.ReviewRecord" };
            fields.Add((label, $"{step.Comment ?? ""}  {Name(college ? item.CollegeReviewedByUserId : item.FinalReviewedByUserId)}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "ApprovalForms.Titles.GradeModification", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "GradeModification", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get("ApprovalForms.Titles.GradeModification") + ".docx");
    }

    private async Task<IActionResult> DownloadAssessmentDeclarationForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Student!.Name, x.Student.StudentNumber, ClassName = x.Student.AdministrativeClass!.Name,
                Batch = x.Batch!.Name, Dimension = x.Dimension!.Name, x.Title, x.Category, x.Level, x.OccurredOn,
                x.EvidenceDescription, x.ClaimedScore, x.ApprovedScore, x.Status, x.SubmittedAt, x.CreatedAt,
                x.CounselorReviewedByUserId, x.CollegeReviewedByUserId }).FirstOrDefaultAsync(ct);
        if (item is null) return NotFound();
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber), ("ApprovalForms.Fields.AdministrativeClass", item.ClassName),
            ("ApprovalForms.Fields.AssessmentBatch", item.Batch), ("ApprovalForms.Fields.AssessmentDimension", item.Dimension), ("ApprovalForms.Fields.ItemName", item.Title),
            ("ApprovalForms.Fields.ItemCategory", item.Category), ("ApprovalForms.Fields.ItemLevel", item.Level), ("ApprovalForms.Fields.OccurredOn", item.OccurredOn.ToString("yyyy-MM-dd")),
            ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt is { } submitted ? submitted.ToString("yyyy-MM-dd HH:mm") + " UTC" : SharedResourceText.Get("ApprovalForms.Values.NotSubmitted")),
            ("ApprovalForms.Fields.ClaimedScore", item.ClaimedScore.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("ApprovalForms.Fields.ApprovedScore", item.ApprovedScore?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""),
            ("ApprovalForms.Fields.Evidence", item.EvidenceDescription ?? ""),
            ("ApprovalForms.Fields.CurrentStatus", item.Status switch { ComprehensiveAssessmentDeclarationStatus.Draft => SharedResourceText.Get("ApprovalForms.Values.Draft"), ComprehensiveAssessmentDeclarationStatus.Submitted => SharedResourceText.Get("ApprovalForms.Values.PendingCounselor"), ComprehensiveAssessmentDeclarationStatus.CounselorApproved => SharedResourceText.Get("ApprovalForms.Values.PendingCollege"), ComprehensiveAssessmentDeclarationStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), ComprehensiveAssessmentDeclarationStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejected"), _ => SharedResourceText.Get("ApprovalForms.Values.Withdrawn") })
        };
        var ids = new[] { item.CounselorReviewedByUserId, item.CollegeReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind is not ("submitted" or "created")))
        {
            var counselor = step.Kind.StartsWith("counselor", StringComparison.Ordinal);
            var actorId = counselor ? item.CounselorReviewedByUserId : item.CollegeReviewedByUserId;
            var actor = actorId is { } userId && names.TryGetValue(userId, out var name) ? name : "";
            var label = step.Kind switch { "counselorApproved" => "ApprovalForms.Fields.CounselorApproved", "counselorRejected" => "ApprovalForms.Fields.CounselorRejected", "collegeApproved" => "ApprovalForms.Fields.CollegeApproved", "collegeRejected" => "ApprovalForms.Fields.CollegeRejected", _ => "ApprovalForms.Fields.ReviewRecord" };
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "ApprovalForms.Titles.AssessmentDeclaration", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "AssessmentDeclaration", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get("ApprovalForms.Titles.AssessmentDeclaration") + ".docx");
    }

    private async Task<IActionResult> DownloadDormitoryForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.DormitoryApplications.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Student!.Name, x.Student.StudentNumber, ClassName = x.Student.AdministrativeClass!.Name,
                x.Type, x.Status, x.Reason, x.SubmittedAt, x.CurrentBedId, x.TargetBedId,
                Building = x.PreferredBuilding != null ? x.PreferredBuilding.Name : null,
                Room = x.PreferredRoom != null ? x.PreferredRoom.RoomNumber : null,
                x.CounselorReviewedByUserId, x.FinalReviewedByUserId }).FirstOrDefaultAsync(ct);
        if (item is null) return NotFound();
        var beds = await db.DormitoryBeds.AsNoTracking().Where(x => x.Id == item.CurrentBedId || x.Id == item.TargetBedId)
            .Select(x => new { x.Id, x.BedNumber, Room = x.DormitoryRoom!.RoomNumber, Building = x.DormitoryRoom.DormitoryBuilding!.Name }).ToListAsync(ct);
        string Bed(Guid? bedId)
        {
            var bed = beds.FirstOrDefault(x => x.Id == bedId);
            return bed is null ? "" : $"{bed.Building} {bed.Room} {bed.BedNumber}";
        }
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber), ("ApprovalForms.Fields.AdministrativeClass", item.ClassName),
            ("ApprovalForms.Fields.RequestType", item.Type == DormitoryApplicationType.Transfer ? SharedResourceText.Get("ApprovalForms.Values.TransferBed") : SharedResourceText.Get("ApprovalForms.Values.CheckOut")),
            ("ApprovalForms.Fields.OriginalBed", Bed(item.CurrentBedId)), ("ApprovalForms.Fields.PreferredBuilding", item.Building ?? ""), ("ApprovalForms.Fields.PreferredRoom", item.Room ?? ""),
            ("ApprovalForms.Fields.Reason", item.Reason), ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("ApprovalForms.Fields.CurrentStatus", item.Status switch { DormitoryApplicationStatus.Submitted => SharedResourceText.Get("ApprovalForms.Values.PendingCounselor"), DormitoryApplicationStatus.CounselorApproved => SharedResourceText.Get("ApprovalForms.Values.PendingHousing"), DormitoryApplicationStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), DormitoryApplicationStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejected"), _ => SharedResourceText.Get("ApprovalForms.Values.Withdrawn") })
        };
        if (item.TargetBedId is not null) fields.Add(("ApprovalForms.Fields.AssignedBed", Bed(item.TargetBedId)));
        var ids = new[] { item.CounselorReviewedByUserId, item.FinalReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var counselor = step.Kind.StartsWith("counselor", StringComparison.Ordinal);
            var actorId = counselor ? item.CounselorReviewedByUserId : item.FinalReviewedByUserId;
            var actor = actorId is { } userId && names.TryGetValue(userId, out var name) ? name : "";
            var label = step.Kind switch { "counselorApproved" => "ApprovalForms.Fields.CounselorApproved", "counselorRejected" => "ApprovalForms.Fields.CounselorRejected", "dormitoryApproved" => "ApprovalForms.Fields.DormitoryApproved", "dormitoryRejected" => "ApprovalForms.Fields.DormitoryRejected", _ => "ApprovalForms.Fields.ReviewRecord" };
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "ApprovalForms.Titles.DormitoryApplication", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "DormitoryApplication", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get("ApprovalForms.Titles.DormitoryApplication") + ".docx");
    }

    private async Task<IActionResult> DownloadStatusChangeForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.StudentStatusChanges.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Student!.Name, x.Student.StudentNumber,
                OriginalClass = x.OriginalClass != null ? x.OriginalClass.Name : null,
                TargetClass = x.TargetClass != null ? x.TargetClass.Name : null,
                Term = x.AffectedTerm != null ? x.AffectedTerm.Name : null,
                x.Type, x.State, x.Reason, x.SubmittedAt, x.ServiceStartDate, x.DischargeDate,
                x.ReceivingCollegeReviewerId, x.ReceivingCollegeReviewedAt }).FirstOrDefaultAsync(ct);
        if (item is null) return NotFound();
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber),
            ("ApprovalForms.Fields.OriginalClass", item.OriginalClass ?? SharedResourceText.Get("ApprovalForms.Values.NotRecorded")), ("ApprovalForms.Fields.StatusChangeType", ApprovalLabels.StatusChange(item.Type)),
            ("ApprovalForms.Fields.TargetClass", item.TargetClass ?? ""), ("ApprovalForms.Fields.AffectedTerm", item.Term ?? ""),
            ("ApprovalForms.Fields.Reason", item.Reason), ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC")
        };
        if (item.ServiceStartDate is { } start) fields.Add(("ApprovalForms.Fields.ServiceStart", start.ToString("yyyy-MM-dd")));
        if (item.DischargeDate is { } discharge) fields.Add(("ApprovalForms.Fields.DischargeDate", discharge.ToString("yyyy-MM-dd")));
        var events = await db.StudentStatusChangeEvents.AsNoTracking().Where(x => x.StudentStatusChangeId == id)
            .Select(x => new { x.OccurredAt, x.ActorUserId }).ToListAsync(ct);
        var actorIds = events.Select(x => x.ActorUserId).ToList();
        if (item.ReceivingCollegeReviewerId is { } receivingId) actorIds.Add(receivingId);
        var actors = await db.Users.AsNoTracking().Where(x => actorIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var label = step.Kind switch {
                "counselorApproved" => "ApprovalForms.Fields.CounselorApproved", "counselorRejected" => "ApprovalForms.Fields.CounselorRejected",
                "collegeApproved" => "ApprovalForms.Fields.CollegeApproved", "collegeRejected" => "ApprovalForms.Fields.CollegeRejected",
                "receivingCollegeApproved" => "ApprovalForms.Fields.ReceivingCollegeApproved", "receivingCollegeRejected" => "ApprovalForms.Fields.ReceivingCollegeRejected",
                "finalApproved" => "ApprovalForms.Fields.FinalApproved", "finalRejected" => "ApprovalForms.Fields.FinalRejected",
                "cancelled" => "ApprovalForms.Fields.ApplicationWithdrawn", _ => "ApprovalForms.Fields.HistoricalReview"
            };
            var actorId = step.Kind.StartsWith("receivingCollege", StringComparison.Ordinal) && item.ReceivingCollegeReviewedAt == step.Time
                ? item.ReceivingCollegeReviewerId : events.FirstOrDefault(x => x.OccurredAt == step.Time)?.ActorUserId;
            var actor = actorId is { } aid && actors.TryGetValue(aid, out var name) ? name : "";
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "ApprovalForms.Titles.StudentStatusChange", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "StudentStatusChange", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", SharedResourceText.Get("ApprovalForms.Titles.StudentStatusChange") + ".docx");
    }


    [HttpGet("progress/{type}/{id:guid}")]
    public async Task<ActionResult<ApprovalProgressResponse>> GetProgress(string type, Guid id, CancellationToken ct)
    {
        var progress = await ProgressQueries.GetAsync(type, id, ct);
        return progress is null ? NotFound() : Ok(progress);
    }

    // This list is based on saved reviewer identities, never on the current
    // status alone: a later reviewer may already have advanced the workflow.
    [HttpGet("reviewed")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalReviewedResult>> GetReviewed(int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)page * pageSize > 100000)
            return ValidationProblem(SharedResourceText.Get("Approvals.Pagination.Invalid"));

        return Ok(await new ApprovalReviewedQueries(db, QueryScope).GetAsync(page, pageSize, ct));
    }

    [HttpGet("pending")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalPendingResult>> GetPending(
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default,
        bool oldestFirst = false,
        string? type = null,
        int? overdueHours = null)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)page * pageSize > 100000)
            return ValidationProblem(SharedResourceText.Get("Approvals.Pagination.Invalid"));
        if (overdueHours is < 1 or > 8760)
            return ValidationProblem(SharedResourceText.Get("Approvals.Settings.WaitDurationRange"));

        return Ok(await PendingQueries.ListAsync(page, pageSize, oldestFirst, type, overdueHours, ct));
    }

    [HttpGet("pending/{type}/{id:guid}")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalItem>> GetPendingItem(
        string type,
        Guid id,
        CancellationToken ct,
        Guid? secondaryId = null)
    {
        var item = await PendingQueries.FindAsync(type, id, secondaryId, ct);
        return item is null ? NotFound() : Ok(item);
    }

    // ═══════════════ Course Exemption ═══════════════
    [HttpGet("exemptions/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyExemptions(CancellationToken ct)
    {
        var studentId = await GetStudentIdAsync(ct);
        if (studentId is null) return StudentNotFound();
        return Ok(await db.CourseExemptions.AsNoTracking()
            .Where(x => x.StudentId == studentId).OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Id, x.Status, x.Reason, x.ReviewComment, x.SubmittedAt, CourseName = x.TeachingTask!.Course!.Name })
            .ToListAsync(ct));
    }

    [HttpPost("exemptions")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("CourseExemption")]
    public Task<ActionResult> ApplyExemption(ExemptionRequest req, CancellationToken ct) => ApplyExemptionCore(req, null, null, ct);

    [HttpPost("exemptions-with-attachments")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    [ApprovalWindow("CourseExemption")]
    public Task<ActionResult> ApplyExemptionWithAttachments([FromForm] CourseApplicationWithAttachments req,
        [FromServices] IConfiguration configuration, [FromServices] IWebHostEnvironment environment,
        [FromServices] ILogger<ApprovalsController> logger, CancellationToken ct) =>
        ApplyExemptionCore(new ExemptionRequest(req.TeachingTaskId, req.Reason), req.Files,
            new PreparedApprovalAttachments(configuration, environment, logger), ct);

    private async Task<ActionResult> ApplyExemptionCore(ExemptionRequest req, IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken ct) =>
        ApplicationResponse(await Applications.ApplyAsync(TaskApplicationKind.Exemption,
            req.TeachingTaskId, req.Reason, files, upload, ct));

    [HttpPost("exemptions/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveExemption(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null) =>
        ReviewResponse(await CourseReview.Exemption(id, true, body?.Comment, ct));

    [HttpPost("exemptions/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectExemption(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        ReviewResponse(await CourseReview.Exemption(id, false, body.Comment, ct));

    // ═══════════════ Deferred Exam ═══════════════
    [HttpGet("deferred/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyDeferred(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        return Ok(await db.DeferredExams.AsNoTracking().Where(x => x.StudentId == sid).OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Id, x.Status, x.Reason, x.ReviewComment, x.SubmittedAt, CourseName = x.TeachingTask!.Course!.Name }).ToListAsync(ct));
    }

    [HttpPost("deferred")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("DeferredExam")]
    public Task<ActionResult> ApplyDeferred(ExemptionRequest req, CancellationToken ct) => ApplyDeferredCore(req, null, null, ct);

    [HttpPost("deferred-with-attachments")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    [ApprovalWindow("DeferredExam")]
    public Task<ActionResult> ApplyDeferredWithAttachments([FromForm] CourseApplicationWithAttachments req,
        [FromServices] IConfiguration configuration, [FromServices] IWebHostEnvironment environment,
        [FromServices] ILogger<ApprovalsController> logger, CancellationToken ct) =>
        ApplyDeferredCore(new ExemptionRequest(req.TeachingTaskId, req.Reason), req.Files,
            new PreparedApprovalAttachments(configuration, environment, logger), ct);

    private async Task<ActionResult> ApplyDeferredCore(ExemptionRequest req, IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken ct) =>
        ApplicationResponse(await Applications.ApplyAsync(TaskApplicationKind.Deferred,
            req.TeachingTaskId, req.Reason, files, upload, ct));

    [HttpPost("deferred/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveDeferred(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null) =>
        ReviewResponse(await CourseReview.Deferred(id, true, body?.Comment, ct));

    [HttpPost("deferred/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectDeferred(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        ReviewResponse(await CourseReview.Deferred(id, false, body.Comment, ct));

    // ═══════════════ Grade Modification (3-level) ═══════════════
    [HttpPost("grade-modifications")]
    [Authorize(Roles = Teachers)]
    [ApprovalWindow("GradeModification")]
    public async Task<ActionResult> ApplyGradeMod(GradeModRequest req, CancellationToken ct)
    {
        var record = await db.GradeRecords.Include(x => x.GradeSheet).FirstOrDefaultAsync(x => x.Id == req.GradeRecordId, ct);
        if (record is null) return NotFound();
        if (!record.PublishedAt.HasValue &&
            record.GradeSheet!.Status != GradeSheetStatus.Published)
            return ConflictProblem(SharedResourceText.Get("Approvals.GradeModification.PublishedOnly"));
        if (record.GradeSheet!.EvaluationMethod == GradeEvaluationMethod.Percentage &&
            req.RequestedScore is not (>= 0 and <= 100))
            return ValidationProblem(SharedResourceText.Get("Approvals.GradeModification.ScoreRange"));
        if (record.GradeSheet.EvaluationMethod != GradeEvaluationMethod.Percentage &&
            (!req.RequestedResult.HasValue ||
             !GradeCalculator.IsResultValid(record.GradeSheet.EvaluationMethod, req.RequestedResult)))
            return ValidationProblem(SharedResourceText.Get("Approvals.GradeModification.FinalResultRequired"));
        if (await db.GradeModifications.AnyAsync(x => x.GradeRecordId == req.GradeRecordId &&
            (x.Status == GradeModificationStatus.TeacherSubmitted ||
             x.Status == GradeModificationStatus.CollegeApproved), ct))
            return ConflictProblem(SharedResourceText.Get("Approvals.GradeModification.AlreadyPending"));
        var gm = new GradeModification
        {
            GradeRecordId = req.GradeRecordId,
            CurrentScore = record.TotalScore ?? 0,
            RequestedScore = req.RequestedScore ?? record.TotalScore ?? 0,
            CurrentResult = record.Result,
            RequestedResult = req.RequestedResult,
            Reason = req.Reason.Trim(),
            ApplicantUserId = scope.Current.UserId
        };
        db.GradeModifications.Add(gm);
        await db.SaveChangesAsync(ct);
        var gmInfo = await db.GradeModifications.Where(x => x.Id == gm.Id)
            .Select(x => new { StudentName = x.GradeRecord!.Student!.Name, CourseName = x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, x.CurrentScore, x.RequestedScore })
            .FirstAsync(ct);
        await NotificationService.SendToRoleAsync(db, SystemRoles.CollegeAdmin, NotificationText.Resource("Notifications.Templates.Approvals.GradeChangePending"),
            $"{gmInfo.StudentName} — 《{gmInfo.CourseName}》{gmInfo.CurrentScore}→{gmInfo.RequestedScore}",
            linkUrl: $"/approvals?tab=pending&type=GradeModification&id={gm.Id}",
            cancellationToken: ct,
            category: NotificationCategory.Grade);
        return Created("", new { gm.Id });
    }

    [HttpPost("grade-modifications/{id:guid}/college-approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CollegeApproveGradeMod(Guid id, CancellationToken ct)
    {
        var gm = await QueryScope.GradeModifications.Where(x => x.Id == id).AsTracking()
            .Include(x => x.GradeRecord).ThenInclude(x => x!.Student)
            .Include(x => x.GradeRecord).ThenInclude(x => x!.GradeSheet).ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(ct);
        if (gm is null) return NotFound();
        if (gm.Status != GradeModificationStatus.TeacherSubmitted) return ConflictProblem(SharedResourceText.Get("Approvals.GradeModification.InvalidState"));
        gm.Status = GradeModificationStatus.CollegeApproved; gm.CollegeReviewedAt = DateTime.UtcNow; gm.CollegeReviewedByUserId = scope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeModification", ApprovalId = gm.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = gm.CollegeReviewedAt.Value, Approved = true, Stage = "college" });
        await db.SaveChangesAsync(ct);
        await NotificationService.SendToRoleAsync(
            db,
            SystemRoles.AcademicAdmin,
            NotificationText.Resource("Notifications.Templates.Approvals.GradeChangePendingFinal"),
            $"{gm.GradeRecord!.Student!.Name} — 《{gm.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name}》",
            linkUrl: $"/approvals?tab=pending&type=GradeModification&id={gm.Id}",
            cancellationToken: ct,
            category: NotificationCategory.Grade);
        return NoContent();
    }

    [HttpPost("grade-modifications/{id:guid}/approve")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> FinalApproveGradeMod(Guid id, CancellationToken ct)
    {
        var gm = await QueryScope.GradeModifications.Where(x => x.Id == id).AsTracking()
            .Include(x => x.GradeRecord)
            .ThenInclude(x => x!.Student)
            .Include(x => x.GradeRecord)
            .ThenInclude(x => x!.GradeSheet)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(ct);
        if (gm is null) return NotFound();
        if (gm.Status != GradeModificationStatus.CollegeApproved) return ConflictProblem(SharedResourceText.Get("Approvals.GradeModification.CollegeApprovalRequired"));
        gm.Status = GradeModificationStatus.Approved; gm.FinalReviewedAt = DateTime.UtcNow; gm.FinalReviewedByUserId = scope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeModification", ApprovalId = gm.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = gm.FinalReviewedAt.Value, Approved = true, Stage = "final" });
        // Auto-apply: update grade record
        var evaluationMethod = gm.GradeRecord!.GradeSheet!.EvaluationMethod;
        if (evaluationMethod == GradeEvaluationMethod.Percentage)
        {
            gm.GradeRecord.TotalScore = gm.RequestedScore;
            gm.GradeRecord.Result = null;
        }
        else
        {
            gm.GradeRecord.Result = gm.RequestedResult;
        }
        gm.GradeRecord.GradePoint = GradeCalculator.CalculateGradePoint(
            evaluationMethod, gm.GradeRecord.TotalScore, gm.GradeRecord.Result);
        gm.GradeRecord.IsPassed = GradeCalculator.CalculatePassed(
            evaluationMethod, gm.GradeRecord.TotalScore, gm.GradeRecord.Result);
        var linkedAppeal = await db.GradeAppeals.FirstOrDefaultAsync(
            x => x.GradeModificationId == gm.Id, ct);
        if (linkedAppeal is not null) linkedAppeal.Status = GradeAppealStatus.Resolved;
        await db.SaveChangesAsync(ct);
        await RefreshGradeChangeImpactsAsync(gm.GradeRecord, ct);
        await NotificationService.SendAsync(
            db,
            gm.ApplicantUserId,
            NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeApproved"),
            NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeApprovedDetail"),
            "/approvals",
            ct,
            NotificationCategory.Grade);
        var studentUserId = gm.GradeRecord.Student?.UserId;
        if (studentUserId.HasValue &&
            studentUserId.Value != gm.ApplicantUserId)
        {
            await NotificationService.SendAsync(
                db,
                studentUserId.Value,
                NotificationText.Resource("Notifications.Templates.Approvals.GradeUpdated"),
                NotificationText.Resource("Notifications.Templates.Approvals.GradeUpdatedDetail", gm.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, gm.CurrentScore, gm.RequestedScore),
                "/grades",
                ct,
                NotificationCategory.Grade);
        }
        return NoContent();
    }

    [HttpPost("grade-modifications/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectGradeMod(Guid id, [FromBody] ReviewBody body, CancellationToken ct)
    {
        var gm = await QueryScope.GradeModifications.Where(x => x.Id == id).AsTracking().FirstOrDefaultAsync(ct);
        if (gm is null) return NotFound();
        if (gm.Status != GradeModificationStatus.TeacherSubmitted &&
            (gm.Status != GradeModificationStatus.CollegeApproved ||
             !(scope.Current.IsInRole(SystemRoles.AcademicAdmin) || scope.Current.IsInRole(SystemRoles.SuperAdmin))))
            return ConflictProblem(SharedResourceText.Get("Approvals.Request.RejectionNotAllowed"));
        var previousStatus = gm.Status;
        gm.Status = GradeModificationStatus.Rejected; gm.ReviewComment = body.Comment?.Trim();
        if (previousStatus == GradeModificationStatus.TeacherSubmitted) { gm.CollegeReviewedAt = DateTime.UtcNow; gm.CollegeReviewedByUserId = scope.Current.UserId; }
        else { gm.FinalReviewedAt = DateTime.UtcNow; gm.FinalReviewedByUserId = scope.Current.UserId; }
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeModification", ApprovalId = gm.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = (previousStatus == GradeModificationStatus.TeacherSubmitted ? gm.CollegeReviewedAt : gm.FinalReviewedAt)!.Value, Approved = false, Comment = gm.ReviewComment, Stage = previousStatus == GradeModificationStatus.TeacherSubmitted ? "college" : "final" });
        var linkedAppeal = await db.GradeAppeals.FirstOrDefaultAsync(
            x => x.GradeModificationId == gm.Id, ct);
        if (linkedAppeal is not null) linkedAppeal.Status = GradeAppealStatus.ModificationRejected;
        await db.SaveChangesAsync(ct);
        await NotificationService.SendAsync(
            db,
            gm.ApplicantUserId,
            NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeRejected"),
            gm.ReviewComment ?? NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeRejectedDetail"),
            "/approvals",
            ct,
            NotificationCategory.Grade);
        if (linkedAppeal is not null)
        {
            var studentUserId = await db.Students.AsNoTracking()
                .Where(x => x.Id == linkedAppeal.StudentId)
                .Select(x => x.UserId)
                .FirstOrDefaultAsync(ct);
            if (studentUserId.HasValue)
                await NotificationService.SendAsync(db, studentUserId.Value,
                    NotificationText.Resource("Notifications.Templates.Approvals.GradeAppealCorrectionRejected"), gm.ReviewComment ?? NotificationText.Resource("Notifications.Templates.Approvals.GradeAppealCorrectionRejectedDetail"),
                    "/grades", ct, NotificationCategory.Grade);
        }
        return NoContent();
    }

    private async Task RefreshGradeChangeImpactsAsync(
        GradeRecord record,
        CancellationToken cancellationToken)
    {
        if (studentAcademicStatistics is not null)
            await studentAcademicStatistics.RefreshAsync([record.StudentId], cancellationToken);

        var existingRefresh = await db.CourseGradeStatisticsRefreshJobs
            .FirstOrDefaultAsync(x => x.GradeSheetId == record.GradeSheetId &&
                x.Status != CourseGradeStatisticsRefreshJobStatus.Succeeded &&
                x.Status != CourseGradeStatisticsRefreshJobStatus.Failed, cancellationToken);
        if (existingRefresh is null)
        {
            var job = new CourseGradeStatisticsRefreshJob
            {
                GradeSheetId = record.GradeSheetId,
                Status = CourseGradeStatisticsRefreshJobStatus.Queued
            };
            db.CourseGradeStatisticsRefreshJobs.Add(job);
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.CourseGradeStatisticsRefresh, job.Id));
        }

        var enrollmentYear = await db.Students.AsNoTracking()
            .Where(x => x.Id == record.StudentId)
            .Select(x => x.EnrollmentYear)
            .FirstAsync(cancellationToken);
        var graduationBatches = await db.GraduationAuditBatches
            .Where(x => x.EnrollmentYear == enrollmentYear &&
                x.Status == GraduationAuditBatchStatus.Draft &&
                x.CalculationStatus != AuditCalculationStatus.Queued &&
                x.CalculationStatus != AuditCalculationStatus.Running)
            .ToListAsync(cancellationToken);
        foreach (var batch in graduationBatches)
        {
            batch.CalculationStatus = AuditCalculationStatus.Queued;
            batch.CalculationError = null;
            await ResetOutboxAsync(BackgroundJobKind.GraduationAuditCalculation, batch.Id,
                cancellationToken);
        }
        var degreeBatches = await db.DegreeAwardBatches
            .Where(x => x.EnrollmentYear == enrollmentYear &&
                x.Status == DegreeAwardBatchStatus.Draft &&
                x.CalculationStatus != AuditCalculationStatus.Queued &&
                x.CalculationStatus != AuditCalculationStatus.Running)
            .ToListAsync(cancellationToken);
        foreach (var batch in degreeBatches)
        {
            batch.CalculationStatus = AuditCalculationStatus.Queued;
            batch.CalculationError = null;
            await ResetOutboxAsync(BackgroundJobKind.DegreeAwardCalculation, batch.Id,
                cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ResetOutboxAsync(
        BackgroundJobKind kind,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var existing = await db.BackgroundJobOutboxMessages.FirstOrDefaultAsync(x =>
            x.JobKind == kind && x.JobId == jobId, cancellationToken);
        if (existing is null)
        {
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(kind, jobId));
            return;
        }
        existing.State = BackgroundJobOutboxState.Pending;
        existing.CompletedAt = null;
        existing.ProcessingToken = null;
        existing.LeaseExpiresAt = null;
        existing.LastError = null;
    }

    // ═══════════════ Course Substitution ═══════════════
    [HttpGet("substitutions/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMySubstitutions(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        return Ok(await db.CourseSubstitutions.AsNoTracking()
            .Where(x => x.StudentId == sid)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new StudentCourseSubstitutionRecord(
                x.Id,
                x.Status,
                x.Reason,
                x.ReviewComment,
                x.SubmittedAt,
                x.OriginalCourse!.Code,
                x.OriginalCourse.Name,
                x.SubstituteCourse!.Code,
                x.SubstituteCourse.Name))
            .ToListAsync(ct));
    }

    [HttpPost("substitutions")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("CourseSubstitution")]
    public async Task<ActionResult> ApplySubstitution(SubstitutionRequest req, CancellationToken ct) =>
        ApplicationResponse(await Applications.SubstituteAsync(req.OriginalCourseId, req.SubstituteCourseId, req.Reason, ct));

    [HttpPost("substitutions/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveSubstitution(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null) =>
        ReviewResponse(await CourseReview.Substitution(id, true, body?.Comment, ct));

    [HttpPost("substitutions/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectSubstitution(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        ReviewResponse(await CourseReview.Substitution(id, false, body.Comment, ct));

    // ═══════════════ Student course options ═══════════════
    [HttpGet("my-courses")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyEnrolledCourses(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        var courses = await new CourseApplicationQueries(db).AvailableTasks(sid.Value)
            .OrderByDescending(x => x.AcademicTerm!.IsCurrent)
            .ThenByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .Select(x => new StudentApprovalCourseOption(
                x.Id,
                x.CourseId,
                x.TaskNumber,
                x.Course!.Code,
                x.Course.Name,
                x.Course.Credits,
                x.AcademicTerm!.Name,
                x.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .ThenBy(item => item.Teacher!.Name)
                    .Select(item => item.Teacher!.Name),
                db.ScheduleEntries.Any(entry =>
                    entry.TeachingTaskId == x.Id &&
                    entry.SchedulePlan!.Status == SchedulePlanStatus.Published),
                x.SchedulingMode))
            .ToListAsync(ct);
        return Ok(courses);
    }

    [HttpGet("my-grades")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyGrades(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        var grades = await db.GradeRecords.AsNoTracking()
            .Where(x => x.StudentId == sid &&
                        (x.PublishedAt != null ||
                         x.GradeSheet!.Status == GradeSheetStatus.Published))
            .OrderByDescending(x => x.PublishedAt ?? x.GradeSheet!.PublishedAt)
            .Select(x => new StudentApprovalGradeOption(
                x.GradeSheet!.TeachingTask!.CourseId,
                x.GradeSheet.TeachingTask.Course!.Code,
                x.GradeSheet.TeachingTask.Course.Name,
                x.GradeSheet.TeachingTask.Course.Credits,
                x.TotalScore,
                x.GradePoint,
                x.ExamStatus,
                x.GradeSheet.TeachingTask.AcademicTerm!.Name,
                x.GradeSheet.TeachingTask.TaskNumber,
                x.PublishedAt ?? x.GradeSheet.PublishedAt))
            .ToListAsync(ct);
        return Ok(grades);
    }

    [HttpGet("grade-records")]
    [Authorize(Roles = Teachers)]
    public async Task<ActionResult> GetGradeRecordsForMod(CancellationToken ct)
    {
        var userId = scope.Current.UserId;
        var records = await db.GradeRecords.AsNoTracking()
            .Where(x => (x.PublishedAt != null ||
                         x.GradeSheet!.Status == GradeSheetStatus.Published) &&
                        x.GradeSheet!.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == userId))
            .Select(x => new { x.Id, StudentName = x.Student!.Name, StudentNumber = x.Student.StudentNumber, CourseName = x.GradeSheet!.TeachingTask!.Course!.Name, x.TotalScore })
            .ToListAsync(ct);
        return Ok(records);
    }

    // ═══════════════ Helpers ═══════════════
    private async Task<Guid?> GetStudentIdAsync(CancellationToken ct) => await db.Students.Where(s => s.UserId == scope.Current.UserId).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
    private ActionResult StudentNotFound() => Conflict(new ProblemDetails { Title = SharedResourceText.Get("Approvals.Messages.StudentNotLinked"), Detail = SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"), Status = 409 });

    private async Task NotifyCollege(GradeModification gm, CancellationToken ct) { await NotificationService.SendToRoleAsync(db, SystemRoles.CollegeAdmin, NotificationText.Resource("Notifications.Templates.Approvals.GradeChangePending"), NotificationText.Resource("Notifications.Templates.Approvals.GradeChangePendingDetail", gm.GradeRecord!.Student!.Name, gm.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, gm.CurrentScore, gm.RequestedScore), cancellationToken: ct, category: NotificationCategory.Grade); }
    private async Task NotifyRole(string role, NotificationText title, NotificationText content, CancellationToken ct) { await NotificationService.SendToRoleAsync(db, role, title, content, cancellationToken: ct, category: NotificationCategory.Approval); }

    private ActionResult ConflictProblem(string d) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "Approvals.Errors.Title"),
        Detail = d,
        Status = 409
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);

}

public sealed record ApprovalRouteSettingRequest([Required] string ReviewerRole);
public sealed record StudentApprovalCourseOption(
    Guid TeachingTaskId,
    Guid CourseId,
    string TaskNumber,
    string CourseCode,
    string CourseName,
    decimal Credits,
    string AcademicTermName,
    IEnumerable<string> TeacherNames,
    bool HasPublishedSchedule,
    TeachingTaskSchedulingMode SchedulingMode);
public sealed record StudentApprovalGradeOption(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    decimal Credits,
    decimal? TotalScore,
    decimal? GradePoint,
    GradeExamStatus ExamStatus,
    string AcademicTermName,
    string TaskNumber,
    DateTime? PublishedAt);
public sealed record StudentCourseSubstitutionRecord(
    Guid Id,
    ApprovalStatus Status,
    string Reason,
    string? ReviewComment,
    DateTime SubmittedAt,
    string OriginalCourseCode,
    string OriginalCourseName,
    string SubstituteCourseCode,
    string SubstituteCourseName);
public sealed record ExemptionRequest(Guid TeachingTaskId, [Required, MaxLength(500)] string Reason);
public sealed class CourseApplicationWithAttachments
{
    public Guid TeachingTaskId { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = "";
    public List<IFormFile> Files { get; init; } = [];
}
public sealed record GradeModRequest(
    Guid GradeRecordId,
    decimal? RequestedScore,
    [Required, MaxLength(500)] string Reason,
    GradeResult? RequestedResult = null);
public sealed record SubstitutionRequest(Guid OriginalCourseId, Guid SubstituteCourseId, [Required, MaxLength(500)] string Reason);
public sealed record ReviewBody([MaxLength(500)] string? Comment);
