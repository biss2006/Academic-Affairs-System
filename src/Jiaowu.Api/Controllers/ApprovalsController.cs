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
    private static readonly IReadOnlyDictionary<string, string> ApprovalsErrorKeys = new Dictionary<string, string>
    {
        ["审批类型或审核角色无效。"] = "Approvals.Workflow.TypeOrRoleInvalid",
        ["page 必须大于 0，pageSize 必须在 1 到 100 之间，且分页窗口不能超过 100000 条。"] = "Approvals.Pagination.Invalid",
        ["等待时长必须在 1 到 8760 小时之间。"] = "Approvals.Settings.WaitDurationRange",
        ["该课程不在您当前或已发布课表的修读课程中，请刷新课程列表后重试。"] = "Approvals.Course.NotInCurrentSchedule",
        ["该课程已有免修申请在审核中。"] = "Approvals.Exemption.AlreadyPending",
        ["申请已处理，不能重复审核。"] = "Approvals.Request.AlreadyProcessed",
        ["该课程已有缓考申请在审核中。"] = "Approvals.DeferredExam.AlreadyPending",
        ["只能修改已发布的成绩。"] = "Approvals.GradeModification.PublishedOnly",
        ["百分制调整后成绩必须在 0 到 100 之间。"] = "Approvals.GradeModification.ScoreRange",
        ["调整等级制或通过/不通过制成绩时必须填写有效的最终评价。"] = "Approvals.GradeModification.FinalResultRequired",
        ["该成绩已有修改申请在审批中。"] = "Approvals.GradeModification.AlreadyPending",
        ["状态不正确。"] = "Approvals.GradeModification.InvalidState",
        ["需先通过学院审核。"] = "Approvals.GradeModification.CollegeApprovalRequired",
        ["当前角色或阶段不能驳回该申请。"] = "Approvals.Request.RejectionNotAllowed",
        ["被替代课程和替代课程不能相同。"] = "Approvals.Substitution.CoursesMustDiffer",
        ["被替代课程必须是当前或已发布课表的修读课程，或已有未通过成绩的课程。"] = "Approvals.Substitution.OriginalCourseRequired",
        ["替代课程必须具有已发布且及格的成绩。"] = "Approvals.Substitution.PassingPublishedGradeRequired",
        ["该课程组合未配置适用的等价课程规则，暂不能申请替代。"] = "Approvals.Substitution.EquivalencyRuleMissing",
        ["该课程已有替代申请在审核中。"] = "Approvals.Substitution.AlreadyPending",
    };

    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin;
    private const string Teachers = Managers + "," + SystemRoles.Teacher;
    private const string Students = Managers + "," + SystemRoles.Student;
    private static readonly string[] ConfigurableTypes = ["CourseExemption", "DeferredExam", "CourseSubstitution"];

    [HttpGet("workflow-settings")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetWorkflowSettings(CancellationToken ct)
    {
        var settings = await db.ApprovalRouteSettings.AsNoTracking().ToListAsync(ct);
        return Ok(ConfigurableTypes.Select(type => new
        {
            Type = type,
            ReviewerRole = settings.FirstOrDefault(x => x.Type == type)?.ReviewerRole ?? "AnyManager"
        }));
    }

    [HttpPut("workflow-settings/{type}")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult> UpdateWorkflowSetting(string type, ApprovalRouteSettingRequest request, CancellationToken ct)
    {
        if (!ConfigurableTypes.Contains(type) || request.ReviewerRole is not ("AnyManager" or SystemRoles.CollegeAdmin or SystemRoles.AcademicAdmin))
            return ValidationProblem("审批类型或审核角色无效。");
        var setting = await db.ApprovalRouteSettings.FirstOrDefaultAsync(x => x.Type == type, ct);
        if (setting is null)
        {
            setting = new ApprovalRouteSetting { Type = type, ReviewerRole = request.ReviewerRole };
            db.ApprovalRouteSettings.Add(setting);
        }
        else setting.ReviewerRole = request.ReviewerRole;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("forms/{type}/{id:guid}.docx")]
    public async Task<IActionResult> DownloadApprovalForm(string type, Guid id, CancellationToken ct)
    {
        if (type is not ("CourseExemption" or "DeferredExam" or "CourseSubstitution" or "StudentStatusChange" or "DormitoryApplication" or "AssessmentDeclaration" or "GradeModification" or "CourseAdjustment" or "TeacherCourseApplication" or "GradeSheet" or "GradeSubmissionBatch" or "ExperimentGradeSheet")) return NotFound();
        // Use exactly the same access rules as the approval progress endpoint.
        var progress = await GetProgress(type, id, ct);
        if (progress.Result is not OkObjectResult { Value: ApprovalProgressResponse progressData }) return NotFound();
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
        var title = type switch { "CourseExemption" => "课程免修申请表", "DeferredExam" => "缓考申请表", _ => "课程替代申请表" };
        var fields = new List<(string Label, string Value)>
        {
            ("申请编号", id.ToString()), ("姓名", item.Name), ("学号", item.Number),
            ("行政班", item.ClassName), (type == "CourseSubstitution" ? "被替代课程" : "课程", item.Course),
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
                fields.Add(("课程编号", task.CourseCode));
                fields.Add(("学分", task.Credits.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                fields.Add(("学时", $"{task.TotalHours}（理论 {task.LectureHours}，实践 {task.PracticeHours}）"));
                fields.Add(("授课教师", string.Join("、", task.Teachers)));
                fields.Add(("教学班编号", task.TaskNumber));
                fields.Add(("教学班名称", task.TaskName));
                fields.Add(("开课学期", task.Term));
            }
        }
        if (item.SubstituteCourse is not null) fields.Add(("替代课程", item.SubstituteCourse));
        fields.Add(("申请理由", item.Reason));
        fields.Add(("申请时间", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"));
        fields.Add(("审核结果", item.Status switch { ApprovalStatus.Approved => "通过", ApprovalStatus.Rejected => "驳回", _ => "待审核" }));
        fields.Add(("审核意见", item.Comment ?? ""));
        var reviewer = item.ReviewerId is null ? null : await db.Users.AsNoTracking()
            .Where(x => x.Id == item.ReviewerId).Select(x => x.DisplayName).FirstOrDefaultAsync(ct);
        fields.Add(("审核人", reviewer ?? ""));
        fields.Add(("审核时间", item.ReviewedAt is { } reviewedAt ? reviewedAt.ToString("yyyy-MM-dd HH:mm") + " UTC" : ""));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", title, fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, type, ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", $"{title}.docx");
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
        var title = type switch { "GradeSheet" => "课程成绩审核申请表", "GradeSubmissionBatch" => "部分成绩审核申请表", _ => "实验成绩审核申请表" };
        var fields = new List<(string Label, string Value)> {
            ("申请编号", id.ToString()), ("课程", item.Course), ("课程编号", item.CourseCode), ("教学班编号", item.TaskNumber),
            ("开课学期", item.Term)
        };
        if (item.ProjectName is not null) { fields.Add(("实验项目", item.ProjectName)); fields.Add(("项目编号", item.ProjectCode ?? "")); }
        fields.Add(("记录数量", item.RecordCount.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        fields.Add(("当前状态", item.Status switch { "Draft" => "录入中", "Submitted" => "待审核", "Returned" => "已退回", "Approved" => "已通过", "Published" => "已发布", _ => item.Status }));
        foreach (var step in progress.Steps)
        {
            var label = step.Kind switch { "created" => "创建时间", "submitted" => "提交时间", "approved" => "审核通过", "returned" => "审核退回", "published" => "发布时间", _ => "流程记录" };
            fields.Add((label, $"{step.Comment ?? ""}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        fields.Add(("记录说明", "仅展示当前一轮流程及当前记录数量；本表不包含成绩明细。"));
        if (progress.HistoryIncomplete) fields.Add(("历史记录", "审核历史不完整，表中仅列出系统已保存的记录。"));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", title, fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, type, ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", $"{title}.docx");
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
            ("申请编号", id.ToString()), ("教师姓名", item.TeacherName), ("教师工号", item.TeacherNumber),
            ("所属学院", item.College), ("职称", item.TeacherTitle ?? ""), ("课程", item.Course),
            ("课程编号", item.CourseCode), ("学分", item.Credits.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("学时", $"{item.TotalHours}（理论 {item.LectureHours}，实践 {item.PracticeHours}）"), ("开课学期", item.Term),
            ("申报说明", item.Statement ?? ""), ("申请时间", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("当前状态", item.Status switch { TeacherCourseApplicationStatus.Pending => "待审核", TeacherCourseApplicationStatus.Approved => "已通过", TeacherCourseApplicationStatus.Rejected => "已驳回", _ => "已撤回" })
        };
        if (item.ReviewedAt is { } reviewed && item.Status is TeacherCourseApplicationStatus.Approved or TeacherCourseApplicationStatus.Rejected)
            fields.Add(("审核意见", $"{item.ReviewComment ?? ""}  {reviewer ?? ""}  {reviewed:yyyy-MM-dd HH:mm} UTC".Trim()));
        fields.Add(("记录说明", "仅展示当前一轮申报和审核记录。"));
        if (progress.HistoryIncomplete) fields.Add(("记录说明", "历史审核记录不完整，表中仅列出系统已保存的记录。"));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "教师课程申请表", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "TeacherCourseApplication", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "教师课程申请表.docx");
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
        string Period(int? start, int? count) => start.HasValue && count.HasValue ? $"第 {start} 节起，共 {count} 节" : "";
        var fields = new List<(string Label, string Value)> {
            ("申请编号", id.ToString()), ("调整类型", CALabel(item.Type)), ("课程", item.Course),
            ("课程编号", item.CourseCode), ("教学班编号", item.TaskNumber), ("开课学期", item.Term),
            ("原上课日期", item.SourceDate?.ToString("yyyy-MM-dd") ?? ""),
            ("原上课周次", item.SourceWeek?.ToString() ?? ""), ("原上课节次", Period(item.SourceStartPeriod, item.SourcePeriodCount)),
            ("原上课教室", sourceClassroom ?? "")
        };
        if (item.Type is CourseAdjustmentType.Reschedule or CourseAdjustmentType.Makeup)
        {
            fields.Add(("调整后日期", item.TargetDate?.ToString("yyyy-MM-dd") ?? ""));
            fields.Add(("调整后节次", Period(item.StartPeriod, item.PeriodCount)));
            fields.Add(("调整后教室", item.TargetClassroom ?? ""));
        }
        if (item.Type == CourseAdjustmentType.Substitute) fields.Add(("代课教师", item.SubstituteTeacher ?? ""));
        if (item.Type == CourseAdjustmentType.Cancel)
        {
            fields.Add(("停课日期", item.CancelDate?.ToString("yyyy-MM-dd") ?? ""));
            fields.Add(("停课周次", item.CancelWeek?.ToString() ?? ""));
        }
        fields.Add(("申请人", Name(item.ApplicantUserId)));
        fields.Add(("申请理由", item.Reason));
        fields.Add(("申请时间", item.SubmittedAt is { } submitted ? submitted.ToString("yyyy-MM-dd HH:mm") + " UTC" : "未提交"));
        fields.Add(("当前状态", item.Status switch { CourseAdjustmentStatus.Draft => "草稿", CourseAdjustmentStatus.Submitted => "待审核", CourseAdjustmentStatus.Approved => "已通过", _ => "已驳回" }));
        if (item.ReviewedAt is { } reviewedAt && item.Status is CourseAdjustmentStatus.Approved or CourseAdjustmentStatus.Rejected)
            fields.Add(("审核意见", $"{item.ReviewComment ?? ""}  {Name(item.ReviewedByUserId)}  {reviewedAt:yyyy-MM-dd HH:mm} UTC".Trim()));
        if (progress.HistoryIncomplete) fields.Add(("记录说明", "历史审核记录不完整，表中仅列出系统已保存的记录。"));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "课程调整申请表", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "CourseAdjustment", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "课程调整申请表.docx");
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
        string Result(GradeResult? result) => result switch { GradeResult.Pass => "通过", GradeResult.Fail => "不通过", null => "未记录", _ => result.ToString()! };
        string Score(decimal score, GradeResult? result) => item.EvaluationMethod == GradeEvaluationMethod.Percentage
            ? score.ToString(System.Globalization.CultureInfo.InvariantCulture) : Result(result);
        var ids = new[] { (Guid?)item.ApplicantUserId, item.CollegeReviewedByUserId, item.FinalReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        string Name(Guid? userId) => userId is { } value && names.TryGetValue(value, out var name) ? name : "";
        var fields = new List<(string Label, string Value)> {
            ("申请编号", id.ToString()), ("姓名", item.Name), ("学号", item.StudentNumber), ("行政班", item.ClassName),
            ("课程", item.Course), ("课程编号", item.CourseCode), ("教学班编号", item.TaskNumber), ("开课学期", item.Term),
            ("修改前成绩", Score(item.CurrentScore, item.CurrentResult)), ("申请后成绩", Score(item.RequestedScore, item.RequestedResult)),
            ("申请人", Name(item.ApplicantUserId)), ("申请理由", item.Reason), ("申请时间", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("当前状态", item.Status switch { GradeModificationStatus.TeacherSubmitted => "待学院审核", GradeModificationStatus.CollegeApproved => "待最终审核", GradeModificationStatus.Approved => "已通过", _ => "已驳回" })
        };
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var college = step.Kind.StartsWith("college", StringComparison.Ordinal);
            var label = step.Kind switch { "collegeApproved" => "学院审核通过", "collegeRejected" => "学院审核驳回", "finalApproved" => "最终审核通过", "finalRejected" => "最终审核驳回", _ => "审核记录" };
            fields.Add((label, $"{step.Comment ?? ""}  {Name(college ? item.CollegeReviewedByUserId : item.FinalReviewedByUserId)}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("记录说明", "历史审核记录不完整，表中仅列出系统已保存的记录。"));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "成绩修改申请表", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "GradeModification", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "成绩修改申请表.docx");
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
            ("申请编号", id.ToString()), ("姓名", item.Name), ("学号", item.StudentNumber), ("行政班", item.ClassName),
            ("测评批次", item.Batch), ("测评维度", item.Dimension), ("项目名称", item.Title),
            ("项目类别", item.Category), ("项目级别", item.Level), ("发生日期", item.OccurredOn.ToString("yyyy-MM-dd")),
            ("申请时间", item.SubmittedAt is { } submitted ? submitted.ToString("yyyy-MM-dd HH:mm") + " UTC" : "未提交"),
            ("申报分值", item.ClaimedScore.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("核定分值", item.ApprovedScore?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""),
            ("证明说明", item.EvidenceDescription ?? ""),
            ("当前状态", item.Status switch { ComprehensiveAssessmentDeclarationStatus.Draft => "草稿", ComprehensiveAssessmentDeclarationStatus.Submitted => "待辅导员审核", ComprehensiveAssessmentDeclarationStatus.CounselorApproved => "待学院审核", ComprehensiveAssessmentDeclarationStatus.Approved => "已通过", ComprehensiveAssessmentDeclarationStatus.Rejected => "已驳回", _ => "已撤回" })
        };
        var ids = new[] { item.CounselorReviewedByUserId, item.CollegeReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind is not ("submitted" or "created")))
        {
            var counselor = step.Kind.StartsWith("counselor", StringComparison.Ordinal);
            var actorId = counselor ? item.CounselorReviewedByUserId : item.CollegeReviewedByUserId;
            var actor = actorId is { } userId && names.TryGetValue(userId, out var name) ? name : "";
            var label = step.Kind switch { "counselorApproved" => "辅导员通过", "counselorRejected" => "辅导员驳回", "collegeApproved" => "学院审核通过", "collegeRejected" => "学院审核驳回", _ => "审核记录" };
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("记录说明", "历史审核记录不完整，表中仅列出系统已保存的记录。"));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "综合测评材料申请表", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "AssessmentDeclaration", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "综合测评材料申请表.docx");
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
            ("申请编号", id.ToString()), ("姓名", item.Name), ("学号", item.StudentNumber), ("行政班", item.ClassName),
            ("申请类型", item.Type == DormitoryApplicationType.Transfer ? "调宿" : "退宿"),
            ("原床位", Bed(item.CurrentBedId)), ("期望楼栋", item.Building ?? ""), ("期望房间", item.Room ?? ""),
            ("申请理由", item.Reason), ("申请时间", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("当前状态", item.Status switch { DormitoryApplicationStatus.Submitted => "待辅导员审核", DormitoryApplicationStatus.CounselorApproved => "待宿舍管理审核", DormitoryApplicationStatus.Approved => "已通过", DormitoryApplicationStatus.Rejected => "已驳回", _ => "已撤回" })
        };
        if (item.TargetBedId is not null) fields.Add(("分配床位", Bed(item.TargetBedId)));
        var ids = new[] { item.CounselorReviewedByUserId, item.FinalReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var counselor = step.Kind.StartsWith("counselor", StringComparison.Ordinal);
            var actorId = counselor ? item.CounselorReviewedByUserId : item.FinalReviewedByUserId;
            var actor = actorId is { } userId && names.TryGetValue(userId, out var name) ? name : "";
            var label = step.Kind switch { "counselorApproved" => "辅导员通过", "counselorRejected" => "辅导员驳回", "dormitoryApproved" => "宿管审核通过", "dormitoryRejected" => "宿管审核驳回", _ => "审核记录" };
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("记录说明", "历史审核记录不完整，表中仅列出系统已保存的记录。"));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "住宿申请表", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "DormitoryApplication", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "住宿申请表.docx");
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
            ("申请编号", id.ToString()), ("姓名", item.Name), ("学号", item.StudentNumber),
            ("原行政班", item.OriginalClass ?? "未记录"), ("异动类型", SSCLabel(item.Type)),
            ("目标行政班", item.TargetClass ?? ""), ("涉及学期", item.Term ?? ""),
            ("申请理由", item.Reason), ("申请时间", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC")
        };
        if (item.ServiceStartDate is { } start) fields.Add(("入伍日期", start.ToString("yyyy-MM-dd")));
        if (item.DischargeDate is { } discharge) fields.Add(("退役日期", discharge.ToString("yyyy-MM-dd")));
        var events = await db.StudentStatusChangeEvents.AsNoTracking().Where(x => x.StudentStatusChangeId == id)
            .Select(x => new { x.OccurredAt, x.ActorUserId }).ToListAsync(ct);
        var actorIds = events.Select(x => x.ActorUserId).ToList();
        if (item.ReceivingCollegeReviewerId is { } receivingId) actorIds.Add(receivingId);
        var actors = await db.Users.AsNoTracking().Where(x => actorIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var label = step.Kind switch {
                "counselorApproved" => "辅导员通过", "counselorRejected" => "辅导员驳回",
                "collegeApproved" => "学院审核通过", "collegeRejected" => "学院审核驳回",
                "receivingCollegeApproved" => "接收学院通过", "receivingCollegeRejected" => "接收学院驳回",
                "finalApproved" => "最终审核通过", "finalRejected" => "最终审核驳回",
                "cancelled" => "申请撤回", _ => "历史审核"
            };
            var actorId = step.Kind.StartsWith("receivingCollege", StringComparison.Ordinal) && item.ReceivingCollegeReviewedAt == step.Time
                ? item.ReceivingCollegeReviewerId : events.FirstOrDefault(x => x.OccurredAt == step.Time)?.ActorUserId;
            var actor = actorId is { } aid && actors.TryGetValue(aid, out var name) ? name : "";
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("记录说明", "历史审核记录不完整，表中仅列出系统已保存的记录。"));
        return File(ApprovalFormWordGenerator.Generate(brandingOptions?.InstitutionName ?? "", "学籍异动申请表", fields, DateTimeOffset.UtcNow, await ApprovalArchiveSettingsController.ReadAsync(db, "StudentStatusChange", ct)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "学籍异动申请表.docx");
    }


    [HttpGet("progress/{type}/{id:guid}")]
    public async Task<ActionResult<ApprovalProgressResponse>> GetProgress(string type, Guid id, CancellationToken ct)
    {
        var current = scope.Current;
        var manager = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        var userId = current.UserId;
        var steps = new List<ApprovalProgressStep>();
        var historyIncomplete = false;

        switch (type)
        {
            case "CourseExemption":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.CourseExemptions.AsNoTracking().Where(x => x.Id == id &&
                        (x.Student!.UserId == userId || (manager && (allColleges || x.TeachingTask!.Course!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    AddSingleApprovalSteps(steps, item.SubmittedAt, item.ReviewedAt, item.Status, item.ReviewComment);
                    break;
                }
            case "DeferredExam":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.DeferredExams.AsNoTracking().Where(x => x.Id == id &&
                        (x.Student!.UserId == userId || (manager && (allColleges || x.TeachingTask!.Course!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    AddSingleApprovalSteps(steps, item.SubmittedAt, item.ReviewedAt, item.Status, item.ReviewComment);
                    break;
                }
            case "CourseSubstitution":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.CourseSubstitutions.AsNoTracking().Where(x => x.Id == id &&
                        (x.Student!.UserId == userId || (manager && (allColleges || x.Student.AdministrativeClass!.Major!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    AddSingleApprovalSteps(steps, item.SubmittedAt, item.ReviewedAt, item.Status, item.ReviewComment);
                    break;
                }
            case "GradeModification":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.GradeModifications.AsNoTracking().Where(x => x.Id == id &&
                        (x.ApplicantUserId == userId || (manager && (allColleges || x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    steps.Add(new("submitted", item.SubmittedAt, item.Reason));
                    if (item.CollegeReviewedAt is { } collegeTime)
                    {
                        var rejected = item.Status == GradeModificationStatus.Rejected && item.FinalReviewedAt is null;
                        steps.Add(new(rejected ? "collegeRejected" : "collegeApproved", collegeTime, rejected ? item.ReviewComment : null));
                    }
                    if (item.FinalReviewedAt is { } finalTime)
                        steps.Add(new(item.Status == GradeModificationStatus.Rejected ? "finalRejected" : "finalApproved", finalTime, item.ReviewComment));
                    break;
                }
            case "TeacherCourseApplication":
                {
                    var query = db.TeacherCourseApplications.AsNoTracking().Where(x => x.Id == id);
                    if (manager)
                    {
                        if (current.RestrictedCollegeId is { } collegeId)
                            query = query.Where(x => x.Teacher!.CollegeId == collegeId || x.Teacher.UserId == userId);
                    }
                    else query = query.Where(x => x.Teacher!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    steps.Add(new("started", item.SubmittedAt, null));
                    if (item.ReviewedAt is { } time && item.Status is TeacherCourseApplicationStatus.Approved or TeacherCourseApplicationStatus.Rejected)
                        steps.Add(new(item.Status == TeacherCourseApplicationStatus.Approved ? "approved" : "rejected", time, item.ReviewComment));
                    if ((item.Status is TeacherCourseApplicationStatus.Approved or TeacherCourseApplicationStatus.Rejected) && item.ReviewedAt is null ||
                        item.Status == TeacherCourseApplicationStatus.Withdrawn)
                        historyIncomplete = true;
                    break;
                }
            case "ClassroomReservation":
                {
                    var collegeId = current.CollegeId;
                    var canReview = current.IsInRole(SystemRoles.CollegeAdmin) && collegeId.HasValue;
                    var item = await db.ClassroomReservations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id &&
                        (x.ApplicantUserId == userId || (canReview && x.ApplicantCollegeId == collegeId)), ct);
                    if (item is null) return NotFound();
                    steps.Add(new("submitted", item.CreatedAt, null));
                    if (item.ReviewedAt is { } time && item.Status is ClassroomReservationStatus.Approved or ClassroomReservationStatus.Rejected or ClassroomReservationStatus.Cancelled)
                        steps.Add(new(item.Status == ClassroomReservationStatus.Rejected ? "rejected" : "approved", time, item.ReviewComment));
                    if (item.CancelledAt is { } cancelledAt && item.Status == ClassroomReservationStatus.Cancelled)
                        steps.Add(new("cancelled", cancelledAt, null));
                    if ((item.Status is ClassroomReservationStatus.Approved or ClassroomReservationStatus.Rejected) && item.ReviewedAt is null ||
                        item.Status == ClassroomReservationStatus.Cancelled && item.CancelledAt is null)
                        historyIncomplete = true;
                    break;
                }
            case "CourseAdjustment":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.CourseAdjustments.AsNoTracking().Where(x => x.Id == id &&
                        (x.ApplicantUserId == userId || (manager && (allColleges || x.TeachingTask!.Course!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    if (item.SubmittedAt is { } submittedAt) steps.Add(new("submitted", submittedAt, null));
                    else if (item.Status == CourseAdjustmentStatus.Draft) steps.Add(new("created", item.CreatedAt, null));
                    else historyIncomplete = true;
                    if (item.ReviewedAt is { } reviewedAt && item.Status is CourseAdjustmentStatus.Approved or CourseAdjustmentStatus.Rejected)
                        steps.Add(new(item.Status == CourseAdjustmentStatus.Approved ? "approved" : "rejected", reviewedAt, item.ReviewComment));
                    else if (item.Status is CourseAdjustmentStatus.Approved or CourseAdjustmentStatus.Rejected) historyIncomplete = true;
                    break;
                }
            case "DormitoryApplication":
                {
                    var viewer = manager || current.IsInRole(SystemRoles.DormitoryAdmin) || current.IsInRole(SystemRoles.Counselor);
                    var query = db.DormitoryApplications.AsNoTracking().Where(x => x.Id == id);
                    if (!viewer) query = query.Where(x => x.Student!.UserId == userId);
                    else if (!current.IsInRole(SystemRoles.DormitoryAdmin) && current.Scope == DataScope.College)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
                    else if (!current.IsInRole(SystemRoles.DormitoryAdmin) && current.Scope == DataScope.Class)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.CounselorUserId == userId);
                    else if (!current.IsInRole(SystemRoles.DormitoryAdmin) && current.Scope != DataScope.All)
                        query = query.Where(x => x.Student!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    steps.Add(new("submitted", item.SubmittedAt, null));
                    if (item.CounselorReviewedAt is { } counselorAt)
                    {
                        var rejected = item.Status == DormitoryApplicationStatus.Rejected && item.FinalReviewedAt is null;
                        steps.Add(new(rejected ? "counselorRejected" : "counselorApproved", counselorAt, item.CounselorComment));
                    }
                    if (item.FinalReviewedAt is { } finalAt && item.Status is DormitoryApplicationStatus.Approved or DormitoryApplicationStatus.Rejected)
                        steps.Add(new(item.Status == DormitoryApplicationStatus.Approved ? "dormitoryApproved" : "dormitoryRejected", finalAt, item.FinalComment));
                    if (item.Status == DormitoryApplicationStatus.Cancelled ||
                        item.Status == DormitoryApplicationStatus.CounselorApproved && item.CounselorReviewedAt is null ||
                        item.Status == DormitoryApplicationStatus.Approved && (item.CounselorReviewedAt is null || item.FinalReviewedAt is null) ||
                        item.Status == DormitoryApplicationStatus.Rejected && item.CounselorReviewedAt is null)
                        historyIncomplete = true;
                    break;
                }
            case "GradeSheet":
                {
                    var tasks = AccessibleGradeProgressTasks();
                    var item = await db.GradeSheets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id &&
                        tasks.Any(task => task.Id == x.TeachingTaskId), ct);
                    if (item is null) return NotFound();
                    historyIncomplete = AddGradeProgressSteps(steps, item.Status.ToString(), item.CreatedAt,
                        item.SubmittedAt, item.ReviewedAt, item.PublishedAt, item.ReviewComment);
                    break;
                }
            case "GradeSubmissionBatch":
                {
                    var tasks = AccessibleGradeProgressTasks();
                    var item = await db.GradeSubmissionBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id &&
                        tasks.Any(task => task.Id == x.GradeSheet!.TeachingTaskId), ct);
                    if (item is null) return NotFound();
                    historyIncomplete = AddGradeProgressSteps(steps, item.Status.ToString(), item.CreatedAt,
                        item.SubmittedAt, item.ReviewedAt, item.PublishedAt, item.ReviewComment);
                    break;
                }
            case "ExperimentGradeSheet":
                {
                    var projects = AccessibleExperimentProgressProjects();
                    var item = await db.ExperimentGradeSheets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id &&
                        projects.Any(project => project.Id == x.ExperimentProjectId), ct);
                    if (item is null) return NotFound();
                    historyIncomplete = AddGradeProgressSteps(steps, item.Status.ToString(), item.CreatedAt,
                        item.SubmittedAt, item.ReviewedAt, item.PublishedAt, item.ReviewComment);
                    break;
                }
            case "AssessmentDeclaration":
                {
                    var viewer = manager || current.IsInRole(SystemRoles.StudentAffairsAdmin) || current.IsInRole(SystemRoles.Counselor);
                    var query = db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Id == id);
                    if (!viewer) query = query.Where(x => x.Student!.UserId == userId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope == DataScope.College)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope == DataScope.Class)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.CounselorUserId == userId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope != DataScope.All)
                        query = query.Where(x => x.Student!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    if (item.SubmittedAt is { } submittedAt) steps.Add(new("submitted", submittedAt, null));
                    else if (item.Status == ComprehensiveAssessmentDeclarationStatus.Draft) steps.Add(new("created", item.CreatedAt, null));
                    else historyIncomplete = true;
                    if (item.CounselorReviewedAt is { } counselorAt && item.Status is ComprehensiveAssessmentDeclarationStatus.CounselorApproved or ComprehensiveAssessmentDeclarationStatus.Approved or ComprehensiveAssessmentDeclarationStatus.Rejected)
                    {
                        var rejected = item.Status == ComprehensiveAssessmentDeclarationStatus.Rejected && item.CollegeReviewedAt is null;
                        steps.Add(new(rejected ? "counselorRejected" : "counselorApproved", counselorAt, item.CounselorComment));
                    }
                    if (item.CollegeReviewedAt is { } collegeAt && item.Status is ComprehensiveAssessmentDeclarationStatus.Approved or ComprehensiveAssessmentDeclarationStatus.Rejected)
                        steps.Add(new(item.Status == ComprehensiveAssessmentDeclarationStatus.Approved ? "collegeApproved" : "collegeRejected", collegeAt, item.CollegeComment));
                    if (item.Status == ComprehensiveAssessmentDeclarationStatus.Withdrawn ||
                        item.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved && item.CounselorReviewedAt is null ||
                        item.Status == ComprehensiveAssessmentDeclarationStatus.Approved && (item.CounselorReviewedAt is null || item.CollegeReviewedAt is null) ||
                        item.Status == ComprehensiveAssessmentDeclarationStatus.Rejected && item.CounselorReviewedAt is null)
                        historyIncomplete = true;
                    break;
                }
            case "AssessmentAppeal":
                {
                    var viewer = manager || current.IsInRole(SystemRoles.StudentAffairsAdmin) || current.IsInRole(SystemRoles.Counselor);
                    var query = db.ComprehensiveAssessmentAppeals.AsNoTracking().Where(x => x.Id == id);
                    if (!viewer) query = query.Where(x => x.Student!.UserId == userId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope == DataScope.College)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope == DataScope.Class)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.CounselorUserId == userId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope != DataScope.All)
                        query = query.Where(x => x.Student!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    steps.Add(new("submitted", item.CreatedAt, null));
                    if (item.ReviewedAt is { } reviewedAt && item.Status is ComprehensiveAssessmentAppealStatus.Approved or ComprehensiveAssessmentAppealStatus.Rejected)
                        steps.Add(new(item.Status == ComprehensiveAssessmentAppealStatus.Approved ? "approved" : "rejected", reviewedAt, item.ReviewComment));
                    else if (item.Status is ComprehensiveAssessmentAppealStatus.Approved or ComprehensiveAssessmentAppealStatus.Rejected) historyIncomplete = true;
                    break;
                }
            case "StudentStatusChange":
                {
                    var query = db.StudentStatusChanges.AsNoTracking().Where(x => x.Id == id);
                    if (manager || current.IsInRole(SystemRoles.Counselor))
                    {
                        if (current.Scope == DataScope.College)
                            query = query.Where(x => x.Student!.UserId == userId || (x.OriginalClass != null
                                ? x.OriginalClass.Major!.CollegeId == current.RestrictedCollegeId
                                : x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId) ||
                                current.IsInRole(SystemRoles.CollegeAdmin) && x.Type == StudentStatusChangeType.MajorTransfer && x.TargetClass!.Major!.CollegeId == current.RestrictedCollegeId &&
                                (x.State == StudentStatusChangeState.CollegeApproved || x.State == StudentStatusChangeState.Approved || x.State == StudentStatusChangeState.Rejected));
                        else if (current.Scope == DataScope.Class)
                            query = query.Where(x => x.Student!.UserId == userId ||
                                (x.OriginalClass != null ? x.OriginalClass.CounselorUserId : x.Student.AdministrativeClass!.CounselorUserId) == userId ||
                                x.State == StudentStatusChangeState.Approved && x.TargetClass != null && x.TargetClass.CounselorUserId == userId);
                        else if (current.Scope != DataScope.All)
                            query = query.Where(x => x.Student!.UserId == userId);
                    }
                    else query = query.Where(x => x.Student!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return NotFound();
                    steps.Add(new("submitted", item.SubmittedAt, null));
                    var events = await db.StudentStatusChangeEvents.AsNoTracking()
                        .Where(x => x.StudentStatusChangeId == id)
                        .OrderBy(x => x.FromState).ThenBy(x => x.OccurredAt).ThenBy(x => x.Id).ToListAsync(ct);
                    var expected = StudentStatusChangeState.Submitted;
                    foreach (var entry in events)
                    {
                        if (entry.FromState != expected) historyIncomplete = true;
                        if (entry.FromState == StudentStatusChangeState.CollegeApproved && item.ReceivingCollegeReviewedAt is { } receivingAt && entry.ToState == StudentStatusChangeState.Approved)
                            steps.Add(new("receivingCollegeApproved", receivingAt, item.ReceivingCollegeReviewComment));
                        var kind = entry.ToState switch
                        {
                            StudentStatusChangeState.CounselorApproved => "counselorApproved",
                            StudentStatusChangeState.CollegeApproved => "collegeApproved",
                            StudentStatusChangeState.Approved => "finalApproved",
                            StudentStatusChangeState.Cancelled => "cancelled",
                            StudentStatusChangeState.Rejected when entry.FromState == StudentStatusChangeState.Submitted => "counselorRejected",
                            StudentStatusChangeState.Rejected when entry.FromState == StudentStatusChangeState.CounselorApproved => "collegeRejected",
                            StudentStatusChangeState.Rejected when entry.FromState == StudentStatusChangeState.CollegeApproved && item.ReceivingCollegeReviewerId == entry.ActorUserId && item.ReceivingCollegeReviewedAt == entry.OccurredAt => "receivingCollegeRejected",
                            StudentStatusChangeState.Rejected when entry.FromState == StudentStatusChangeState.CollegeApproved => "finalRejected",
                            _ => "legacyReviewed"
                        };
                        steps.Add(new(kind, entry.OccurredAt, entry.Comment));
                        expected = entry.ToState;
                    }
                    if (item.State == StudentStatusChangeState.CollegeApproved && item.ReceivingCollegeReviewedAt is { } receivingReviewAt)
                        steps.Add(new("receivingCollegeApproved", receivingReviewAt, item.ReceivingCollegeReviewComment));
                    if (expected != item.State) historyIncomplete = true;
                    if (events.Count == 0 && item.ReviewedAt is { } lastReview && item.State != StudentStatusChangeState.Submitted)
                        steps.Add(new(item.State == StudentStatusChangeState.Cancelled ? "cancelled" : "legacyReviewed", lastReview, item.ReviewComment));
                    break;
                }
            default:
                return NotFound();
        }
        return Ok(new ApprovalProgressResponse(type, id, steps, historyIncomplete));
    }

    private static void AddSingleApprovalSteps(List<ApprovalProgressStep> steps, DateTime submittedAt, DateTime? reviewedAt, ApprovalStatus status, string? comment)
    {
        steps.Add(new("submitted", submittedAt, null));
        if (reviewedAt is { } time && status is ApprovalStatus.Approved or ApprovalStatus.Rejected)
            steps.Add(new(status == ApprovalStatus.Approved ? "approved" : "rejected", time, comment));
    }

    private static bool AddGradeProgressSteps(List<ApprovalProgressStep> steps, string status, DateTime createdAt,
        DateTime? submittedAt, DateTime? reviewedAt, DateTime? publishedAt, string? comment)
    {
        var incomplete = false;
        if (submittedAt is { } submission) steps.Add(new("submitted", submission, null));
        else if (status == "Draft") steps.Add(new("created", createdAt, null));
        else incomplete = true;
        if (status is "Returned" or "Approved" or "Published")
        {
            if (reviewedAt is { } review && (!submittedAt.HasValue || review >= submittedAt.Value))
                steps.Add(new(status == "Returned" ? "returned" : "approved", review, comment));
            else incomplete = true;
        }
        if (status == "Submitted" && reviewedAt.HasValue) incomplete = true;
        if (status == "Published")
        {
            if (publishedAt is { } published && (!submittedAt.HasValue || published >= submittedAt.Value) &&
                (!reviewedAt.HasValue || published >= reviewedAt.Value))
                steps.Add(new("published", published, null));
            else incomplete = true;
        }
        return incomplete;
    }

    private IQueryable<TeachingTask> AccessibleGradeProgressTasks()
    {
        var current = scope.Current;
        var tasks = db.TeachingTasks.AsNoTracking();
        if (!current.IsInRole(SystemRoles.SuperAdmin) && !current.IsInRole(SystemRoles.AcademicAdmin) &&
            !current.IsInRole(SystemRoles.CollegeAdmin) && !current.IsInRole(SystemRoles.Counselor) && !current.IsInRole(SystemRoles.Teacher))
            return tasks.Where(_ => false);
        if (current.Scope == DataScope.All) return tasks;
        if (current.Scope == DataScope.College)
            return tasks.Where(x => x.Course!.CollegeId == current.RestrictedCollegeId);
        if (current.IsInRole(SystemRoles.Counselor))
            return tasks.Where(x => x.Classes.Any(c => c.AdministrativeClass!.CounselorUserId == current.UserId) ||
                db.CourseEnrollments.Any(e => e.CourseSelectionOffering!.TeachingTaskId == x.Id &&
                    e.Status == CourseEnrollmentStatus.Enrolled && e.Student!.AdministrativeClass!.CounselorUserId == current.UserId));
        if (current.IsInRole(SystemRoles.Teacher))
            return tasks.Where(x => x.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
        return tasks.Where(_ => false);
    }

    private IQueryable<ExperimentProject> AccessibleExperimentProgressProjects()
    {
        var current = scope.Current;
        var projects = db.ExperimentProjects.AsNoTracking();
        if (!current.IsInRole(SystemRoles.SuperAdmin) && !current.IsInRole(SystemRoles.AcademicAdmin) &&
            !current.IsInRole(SystemRoles.CollegeAdmin) && !current.IsInRole(SystemRoles.Teacher))
            return projects.Where(_ => false);
        if (current.Scope == DataScope.Self && current.IsInRole(SystemRoles.Teacher))
            return projects.Where(x => (x.ArrangementMode == ExperimentArrangementMode.Centralized &&
                                         x.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId)) ||
                                        (x.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
                                         x.Sessions.Any(s => s.Instructors.Any(t => t.Teacher!.UserId == current.UserId))));
        if (current.Scope == DataScope.All) return projects;
        if (current.Scope == DataScope.College)
            return projects.Where(x => x.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId ||
                                       x.TeachingTask.Teachers.Any(t => t.Teacher!.CollegeId == current.RestrictedCollegeId));
        if (current.IsInRole(SystemRoles.Teacher))
            return projects.Where(x => x.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
        return projects.Where(_ => false);
    }

    // This list is based on saved reviewer identities, never on the current
    // status alone: a later reviewer may already have advanced the workflow.
    [HttpGet("reviewed")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalReviewedResult>> GetReviewed(int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)page * pageSize > 100000)
            return ValidationProblem("page 必须大于 0，pageSize 必须在 1 到 100 之间，且分页窗口不能超过 100000 条。");

        var userId = scope.Current.UserId;
        var take = page * pageSize;
        var total = 0;
        var items = new List<ApprovalReviewedItem>();
        async Task Add(IQueryable<ApprovalReviewedItem> query)
        {
            total += await query.CountAsync(ct);
            // Once we have enough candidates, older rows cannot enter this page.
            // Include equal timestamps so the final Type/Id tie-break remains correct.
            if (items.Count == take)
            {
                var cutoff = items[^1].Time;
                query = query.Where(x => x.Time >= cutoff);
            }
            var candidates = await query.OrderByDescending(x => x.Time).ThenBy(x => x.Id).Take(take).ToListAsync(ct);
            if (candidates.Count == 0) return;
            items.AddRange(candidates);
            items = items.OrderByDescending(x => x.Time).ThenBy(x => x.Type).ThenBy(x => x.Id)
                .Take(take).ToList();
        }

        await Add(Scoped<CourseExemption>(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "CourseExemption", Title = x.Student!.Name + " — " + x.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(Scoped<DeferredExam>(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "DeferredExam", Title = x.Student!.Name + " — " + x.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(Scoped<CourseSubstitution>(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "CourseSubstitution", Title = x.Student!.Name + " — " + x.SubstituteCourse!.Name + " → " + x.OriginalCourse!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(Scoped<GradeModification>(x => x.CollegeReviewedByUserId == userId && x.CollegeReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "GradeModification" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.CollegeReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "GradeModification", Title = x.GradeRecord!.Student!.Name + " — " + x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, Time = x.CollegeReviewedAt!.Value, Comment = null }));
        await Add(Scoped<GradeModification>(x => x.FinalReviewedByUserId == userId && x.FinalReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "GradeModification" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.FinalReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "GradeModification", Title = x.GradeRecord!.Student!.Name + " — " + x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, Time = x.FinalReviewedAt!.Value, Comment = null }));
        await Add(Scoped<CourseAdjustment>(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "CourseAdjustment", Title = x.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(Scoped<GradeSheet>(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "GradeSheet" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "GradeSheet", Title = x.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(Scoped<GradeSubmissionBatch>(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "GradeSubmissionBatch" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "GradeSubmissionBatch", Title = x.GradeSheet!.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(Scoped<ExperimentGradeSheet>(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "ExperimentGradeSheet" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "ExperimentGradeSheet", Title = x.ExperimentProject!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.AttendanceRecords.AsNoTracking().Where(x => x.AppealReviewedByUserId == userId && x.AppealReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "AttendanceAppeal" && e.ApprovalId == x.StudentId && e.SecondaryId == x.AttendanceSheetId && e.ReviewerUserId == userId && e.ReviewedAt == x.AppealReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.StudentId, Type = "AttendanceAppeal", Title = x.Student!.Name + " — " + x.AttendanceSheet!.TeachingTask!.Course!.Name, Time = x.AppealReviewedAt!.Value, Comment = x.AppealReviewComment }));
        var events = db.ApprovalReviewEvents.AsNoTracking().Where(x => x.ReviewerUserId == userId);
        await Add(from e in events.Where(x => x.Type == "GradeModification")
                  join g in Scoped<GradeModification>(x => true) on e.ApprovalId equals g.Id
                  select new ApprovalReviewedItem { Id = g.Id, Type = e.Type, Title = g.GradeRecord!.Student!.Name + " — " + g.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "GradeSheet")
                  join s in Scoped<GradeSheet>(x => true) on e.ApprovalId equals s.Id
                  select new ApprovalReviewedItem { Id = s.Id, Type = e.Type, Title = s.TeachingTask!.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "GradeSubmissionBatch")
                  join b in Scoped<GradeSubmissionBatch>(x => true) on e.ApprovalId equals b.Id
                  select new ApprovalReviewedItem { Id = b.Id, Type = e.Type, Title = b.GradeSheet!.TeachingTask!.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "ExperimentGradeSheet")
                  join s in Scoped<ExperimentGradeSheet>(x => true) on e.ApprovalId equals s.Id
                  select new ApprovalReviewedItem { Id = s.Id, Type = e.Type, Title = s.ExperimentProject!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "AttendanceAppeal")
                  join a in db.AttendanceRecords.AsNoTracking() on new { StudentId = e.ApprovalId, SheetId = e.SecondaryId } equals new { a.StudentId, SheetId = (Guid?)a.AttendanceSheetId }
                  select new ApprovalReviewedItem { Id = a.StudentId, Type = e.Type, Title = a.Student!.Name + " — " + a.AttendanceSheet!.TeachingTask!.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "TeacherCourseApplication")
                  join a in db.TeacherCourseApplications.AsNoTracking().Where(x => scope.Current.Scope == DataScope.All || x.Teacher!.CollegeId == scope.Current.RestrictedCollegeId) on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { Id = a.Id, Type = e.Type, Title = a.Teacher!.Name + " — " + a.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "AssessmentDeclaration")
                  join a in db.ComprehensiveAssessmentDeclarations.AsNoTracking() on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { Id = a.Id, Type = e.Type, Title = a.Student!.Name + " — " + a.Title, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "DormitoryApplication")
                  join a in db.DormitoryApplications.AsNoTracking() on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { Id = a.Id, Type = e.Type, Title = a.Student!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "AssessmentAppeal")
                  join a in db.ComprehensiveAssessmentAppeals.AsNoTracking() on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { Id = a.Id, Type = e.Type, Title = a.Student!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "CampusRegistration")
                  join a in Scoped<CampusRegistrationApplication>(x => true) on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { Id = a.Id, Type = e.Type, Title = a.Student!.Name + " — " + a.Project!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(db.TeacherCourseApplications.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && (scope.Current.Scope == DataScope.All || x.Teacher!.CollegeId == scope.Current.RestrictedCollegeId) && !db.ApprovalReviewEvents.Any(e => e.Type == "TeacherCourseApplication" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "TeacherCourseApplication", Title = x.Teacher!.Name + " — " + x.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.ClassroomReservations.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && (scope.Current.Scope == DataScope.All || x.ApplicantCollegeId == scope.Current.RestrictedCollegeId))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "ClassroomReservation", Title = x.ApplicantName + " — " + x.Classroom!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(Scoped<CampusRegistrationApplication>(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "CampusRegistration" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "CampusRegistration", Title = x.Student!.Name + " — " + x.Project!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.StudentLeaves.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "StudentLeave", Title = x.Student!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.DormitoryApplications.AsNoTracking().Where(x => x.CounselorReviewedByUserId == userId && x.CounselorReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "DormitoryApplication" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.CounselorReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "DormitoryApplication", Title = x.Student!.Name, Time = x.CounselorReviewedAt!.Value, Comment = x.CounselorComment }));
        await Add(db.DormitoryApplications.AsNoTracking().Where(x => x.FinalReviewedByUserId == userId && x.FinalReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "DormitoryApplication" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.FinalReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "DormitoryApplication", Title = x.Student!.Name, Time = x.FinalReviewedAt!.Value, Comment = x.FinalComment }));
        await Add(db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.CounselorReviewedByUserId == userId && x.CounselorReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "AssessmentDeclaration" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.CounselorReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "AssessmentDeclaration", Title = x.Student!.Name + " — " + x.Title, Time = x.CounselorReviewedAt!.Value, Comment = x.CounselorComment }));
        await Add(db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.CollegeReviewedByUserId == userId && x.CollegeReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "AssessmentDeclaration" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.CollegeReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "AssessmentDeclaration", Title = x.Student!.Name + " — " + x.Title, Time = x.CollegeReviewedAt!.Value, Comment = x.CollegeComment }));
        await Add(db.ComprehensiveAssessmentAppeals.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "AssessmentAppeal" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "AssessmentAppeal", Title = x.Student!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.GradeAppeals.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "GradeAppeal", Title = x.Student!.Name + " — " + x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.TeacherResponse }));
        await Add(db.TeachingImprovementReviews.AsNoTracking().Where(x => x.ReviewerUserId == userId)
            .Select(x => new ApprovalReviewedItem { Id = x.TeachingImprovementPlanId, Type = "TeachingImprovement", Title = x.TeachingImprovementPlan.Teacher.Name + " — " + x.TeachingImprovementPlan.TeachingTask.Course!.Name, Time = x.ReviewedAt, Comment = x.Comment }));
        await Add(db.GraduationClearanceRecords.AsNoTracking().Where(x => x.CompletedByUserId == userId && x.CompletedAt != null)
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "GraduationClearance", Title = x.Student!.Name + " — " + x.GraduationClearanceItem!.Name, Time = x.CompletedAt!.Value, Comment = x.Notes }));
        await Add(db.StudentStatusChangeEvents.AsNoTracking().Where(x => x.ActorUserId == userId && (x.ToState == StudentStatusChangeState.CounselorApproved || x.ToState == StudentStatusChangeState.CollegeApproved || x.ToState == StudentStatusChangeState.Approved || x.ToState == StudentStatusChangeState.Rejected))
            .Select(x => new ApprovalReviewedItem { Id = x.StudentStatusChangeId, Type = "StudentStatusChange", Title = x.StudentStatusChange!.Student!.Name, Time = x.OccurredAt, Comment = x.Comment }));
        // An approval by the receiving college does not change the status and
        // is stored on the request. Rejections already have an event above.
        await Add(db.StudentStatusChanges.AsNoTracking().Where(x => x.ReceivingCollegeReviewerId == userId && x.ReceivingCollegeReviewedAt != null &&
                !db.StudentStatusChangeEvents.Any(e => e.StudentStatusChangeId == x.Id && e.ActorUserId == userId && e.OccurredAt == x.ReceivingCollegeReviewedAt && e.ToState == StudentStatusChangeState.Rejected))
            .Select(x => new ApprovalReviewedItem { Id = x.Id, Type = "StudentStatusChange", Title = x.Student!.Name, Time = x.ReceivingCollegeReviewedAt!.Value, Comment = x.ReceivingCollegeReviewComment, Approved = true }));
        await Add(db.StudentDisciplineEvents.AsNoTracking().Where(x => x.ActorUserId == userId &&
                ((x.FromState == StudentDisciplineState.Submitted && (x.ToState == StudentDisciplineState.CollegeApproved || x.ToState == StudentDisciplineState.Rejected)) ||
                 (x.FromState == StudentDisciplineState.CollegeApproved && (x.ToState == StudentDisciplineState.Effective || x.ToState == StudentDisciplineState.Rejected))))
            .Select(x => new ApprovalReviewedItem { Id = x.StudentDisciplineId, Type = "StudentDiscipline", Title = x.StudentDiscipline!.Student!.Name + " — " + x.StudentDiscipline.DisciplineType, Time = x.OccurredAt, Comment = x.Comment, Approved = x.ToState != StudentDisciplineState.Rejected }));

        return Ok(new ApprovalReviewedResult(items.OrderByDescending(x => x.Time).ThenBy(x => x.Type).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToList(), total));
    }

    // ═══════════════ Aggregated pending ═══════════════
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
            return ValidationProblem("page 必须大于 0，pageSize 必须在 1 到 100 之间，且分页窗口不能超过 100000 条。");
        if (overdueHours is < 1 or > 8760)
            return ValidationProblem("等待时长必须在 1 到 8760 小时之间。");

        var timelinessEnabled = await db.SystemFeatureSettings.AsNoTracking().AnyAsync(x => x.Key == "ApprovalTimeliness" && x.IsEnabled, ct);
        if (timelinessEnabled) oldestFirst = true;
        var cutoff = overdueHours.HasValue ? DateTime.UtcNow.AddHours(-overdueHours.Value) : (DateTime?)null;
        var take = checked(page * pageSize);
        var total = 0;
        var counts = new Dictionary<string, int>();
        void AddCount(string type, int count)
        {
            total += count;
            if (count > 0) counts[type] = counts.GetValueOrDefault(type) + count;
        }
        var items = new List<ApprovalItem>(Math.Min(take * 8, 10000));
        var current = scope.Current;
        var isManager = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        if (isManager)
        {
            var leaves = db.StudentLeaves.AsNoTracking().Where(x => x.Status == StudentLeaveStatus.Submitted);
            if (current.Scope != DataScope.All)
            {
                var collegeId = current.RestrictedCollegeId;
                leaves = collegeId.HasValue ? leaves.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) : leaves.Where(x => false);
            }
            items.AddRange(await leaves.WhereApprovalBefore(x => x.CreatedAt, cutoff).OrderByApprovalTime(x => x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "StudentLeave", "学生请假", x.Student!.Name, x.Reason, x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name)).ToListAsync(ct));
            AddCount("StudentLeave", await leaves.WhereApprovalBefore(x => x.CreatedAt, cutoff).CountAsync(ct));
        }

        {
            var school = current.IsInRole(SystemRoles.StudentAffairsAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.SuperAdmin);
            var college = current.IsInRole(SystemRoles.CollegeAdmin) || current.IsInRole(SystemRoles.SuperAdmin);
            var disciplines = db.StudentDisciplines.AsNoTracking().Where(x => (college && x.State == StudentDisciplineState.Submitted) || (school && x.State == StudentDisciplineState.CollegeApproved));
            if (!current.IsInRole(SystemRoles.StudentAffairsAdmin))
            {
                if (current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin))
                {
                    if (current.Scope != DataScope.All) disciplines = disciplines.Where(x => false);
                }
                else if (current.Scope == DataScope.College && current.IsInRole(SystemRoles.CollegeAdmin))
                {
                    var collegeId = current.RestrictedCollegeId;
                    disciplines = disciplines.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
                }
                else disciplines = disciplines.Where(x => false);
            }
            items.AddRange(await disciplines.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt ?? x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "StudentDiscipline", "学生处分", x.Student!.Name, x.DisciplineType, x.SubmittedAt ?? x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, x.State == StudentDisciplineState.Submitted ? "college" : "final")).ToListAsync(ct));
            AddCount("StudentDiscipline", await disciplines.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).CountAsync(ct));
        }
        if (isManager)
        {
            var super = current.IsInRole(SystemRoles.SuperAdmin);
            var college = current.IsInRole(SystemRoles.CollegeAdmin);
            var academic = current.IsInRole(SystemRoles.AcademicAdmin);
            var exemptions = Scoped<CourseExemption>(x => x.Status == ApprovalStatus.Submitted && (super || x.ReviewerRoleSnapshot == null || x.ReviewerRoleSnapshot == "AnyManager" || (college && x.ReviewerRoleSnapshot == SystemRoles.CollegeAdmin) || (academic && x.ReviewerRoleSnapshot == SystemRoles.AcademicAdmin)));
            var deferred = Scoped<DeferredExam>(x => x.Status == ApprovalStatus.Submitted && (super || x.ReviewerRoleSnapshot == null || x.ReviewerRoleSnapshot == "AnyManager" || (college && x.ReviewerRoleSnapshot == SystemRoles.CollegeAdmin) || (academic && x.ReviewerRoleSnapshot == SystemRoles.AcademicAdmin)));
            var substitutions = Scoped<CourseSubstitution>(x => x.Status == ApprovalStatus.Submitted && (super || x.ReviewerRoleSnapshot == null || x.ReviewerRoleSnapshot == "AnyManager" || (college && x.ReviewerRoleSnapshot == SystemRoles.CollegeAdmin) || (academic && x.ReviewerRoleSnapshot == SystemRoles.AcademicAdmin)));

            items.AddRange(await exemptions
                .WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "CourseExemption", "免修", $"{x.Student!.Name} — 《{x.TeachingTask!.Course!.Name}》", x.Reason, x.SubmittedAt, x.TeachingTask.Course!.College!.Name))
                .ToListAsync(ct));
            AddCount("CourseExemption", await exemptions.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));

            items.AddRange(await deferred
                .WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "DeferredExam", "缓考", $"{x.Student!.Name} — 《{x.TeachingTask!.Course!.Name}》", x.Reason, x.SubmittedAt, x.TeachingTask.Course!.College!.Name))
                .ToListAsync(ct));
            AddCount("DeferredExam", await deferred.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));

            var canFinalReview = scope.Current.IsInRole(SystemRoles.SuperAdmin) || scope.Current.IsInRole(SystemRoles.AcademicAdmin);
            items.AddRange(await Scoped<GradeModification>(x => x.Status == GradeModificationStatus.TeacherSubmitted || (canFinalReview && x.Status == GradeModificationStatus.CollegeApproved))
                .WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "GradeModification", "成绩修改", $"{x.GradeRecord!.Student!.Name} — 《{x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name}》", $"{x.CurrentScore} → {x.RequestedScore}：{x.Reason}", x.SubmittedAt, x.GradeRecord.GradeSheet.TeachingTask.Course!.College!.Name, x.Status == GradeModificationStatus.TeacherSubmitted ? "college" : "final"))
                .ToListAsync(ct));
            AddCount("GradeModification", await Scoped<GradeModification>(x => x.Status == GradeModificationStatus.TeacherSubmitted || (canFinalReview && x.Status == GradeModificationStatus.CollegeApproved)).WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));

            items.AddRange(await substitutions
                .WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "CourseSubstitution", "课程替代", $"{x.Student!.Name}：{x.SubstituteCourse!.Name} → {x.OriginalCourse!.Name}", x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name))
                .ToListAsync(ct));
            AddCount("CourseSubstitution", await substitutions.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));

            var canCollegeReview = scope.Current.IsInRole(SystemRoles.CollegeAdmin);
            var statusChanges = Scoped<StudentStatusChange>(x => (canCollegeReview && x.State == StudentStatusChangeState.CounselorApproved) || (canFinalReview && x.State == StudentStatusChangeState.CollegeApproved && (x.Type != StudentStatusChangeType.MajorTransfer || x.OriginalClass == null || x.TargetClass == null || x.OriginalClass.Major!.CollegeId == x.TargetClass.Major!.CollegeId || (x.ReceivingCollegeReviewedAt != null && x.ReceivingCollegeId == x.TargetClass.Major!.CollegeId))));
            items.AddRange(await statusChanges
                .WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "StudentStatusChange", "学籍异动", $"{x.Student!.Name} — {SSCLabel(x.Type)}", x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name, x.State == StudentStatusChangeState.CounselorApproved ? "college" : "final"))
                .ToListAsync(ct));
            AddCount("StudentStatusChange", await statusChanges.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));

            if (canCollegeReview)
            {
                var receiving = db.StudentStatusChanges.AsNoTracking().Where(x => x.Type == StudentStatusChangeType.MajorTransfer && x.State == StudentStatusChangeState.CollegeApproved && x.ReceivingCollegeReviewedAt == null && x.OriginalClass != null && x.TargetClass != null && x.OriginalClass.Major!.CollegeId != x.TargetClass.Major!.CollegeId);
                if (current.Scope != DataScope.All)
                {
                    var receivingCollegeId = current.RestrictedCollegeId;
                    receiving = current.Scope == DataScope.College && receivingCollegeId.HasValue ? receiving.Where(x => x.TargetClass!.Major!.CollegeId == receivingCollegeId) : receiving.Where(x => false);
                }
                items.AddRange(await receiving.WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                    .Select(x => new ApprovalItem(x.Id, "StudentStatusChange", "学籍异动", $"{x.Student!.Name} — 转入 {x.TargetClass!.Major!.Name} / {x.TargetClass.Name}", x.Reason, x.SubmittedAt, x.TargetClass.Major.College!.Name, "receivingCollege")).ToListAsync(ct));
                AddCount("StudentStatusChange", await receiving.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));
            }

            items.AddRange(await Scoped<CourseAdjustment>(x => x.Status == CourseAdjustmentStatus.Submitted)
                .WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt ?? x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "CourseAdjustment", CALabel(x.Type), $"《{x.TeachingTask!.Course!.Name}》", x.Reason, x.SubmittedAt ?? x.CreatedAt, x.TeachingTask.Course.College!.Name))
                .ToListAsync(ct));
            AddCount("CourseAdjustment", await Scoped<CourseAdjustment>(x => x.Status == CourseAdjustmentStatus.Submitted).WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).CountAsync(ct));

            items.AddRange(await Scoped<GradeSheet>(x => x.Status == GradeSheetStatus.Submitted)
                .WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt ?? x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "GradeSheet", "成绩审核", $"《{x.TeachingTask!.Course!.Name}》— {x.Records.Count}人", "教师已提交成绩", x.SubmittedAt ?? x.CreatedAt, x.TeachingTask.Course.College!.Name))
                .ToListAsync(ct));
            AddCount("GradeSheet", await Scoped<GradeSheet>(x => x.Status == GradeSheetStatus.Submitted).WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).CountAsync(ct));

            var attendance = db.AttendanceRecords.AsNoTracking().Where(x => x.AppealStatus == AttendanceAppealStatus.Pending && x.AttendanceSheet!.TeachingTask!.Status == TeachingTaskStatus.Published);
            if (!canFinalReview)
                attendance = attendance.Where(x => x.AttendanceSheet!.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
            items.AddRange(await attendance
                .WhereApprovalBefore(x => x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt, cutoff).OrderByApprovalTime(x => x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt, oldestFirst).ThenBy(x => x.StudentId).ThenBy(x => x.AttendanceSheetId).Take(take)
                .Select(x => new ApprovalItem(x.StudentId, "AttendanceAppeal", "考勤申诉", $"{x.Student!.Name} — 《{x.AttendanceSheet!.TeachingTask!.Course!.Name}》", x.AppealReason ?? "", x.AppealSubmittedAt ?? x.AttendanceSheet.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, null, x.AttendanceSheetId))
                .ToListAsync(ct));
            AddCount("AttendanceAppeal", await attendance.WhereApprovalBefore(x => x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt, cutoff).CountAsync(ct));

            var applications = db.TeacherCourseApplications.AsNoTracking()
                .Where(x => x.Status == TeacherCourseApplicationStatus.Pending);
            if (scope.Current.RestrictedCollegeId is { } teacherCollegeId)
                applications = applications.Where(x => x.Teacher!.CollegeId == teacherCollegeId);
            items.AddRange(await applications.WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "TeacherCourseApplication", "课程申报",
                    $"{x.Teacher!.Name} — 《{x.Course!.Name}》", x.Statement ?? "",
                    x.SubmittedAt, x.Teacher.College!.Name)).ToListAsync(ct));
            AddCount("TeacherCourseApplication", await applications.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));

            // This workflow is restricted to the applicant's college even for users
            // who also hold a system-wide role.
            if (scope.Current.IsInRole(SystemRoles.CollegeAdmin) && scope.Current.CollegeId is { } collegeId)
            {
                var reservations = db.ClassroomReservations.AsNoTracking().Where(x =>
                    x.Status == ClassroomReservationStatus.Submitted && x.ApplicantCollegeId == collegeId);
                items.AddRange(await reservations.WhereApprovalBefore(x => x.CreatedAt, cutoff).OrderByApprovalTime(x => x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                    .Select(x => new ApprovalItem(x.Id, "ClassroomReservation", "教室借用",
                        $"{x.ApplicantName} — {x.Classroom!.Name}", x.Purpose,
                        x.CreatedAt, x.ApplicantCollege!.Name)).ToListAsync(ct));
                AddCount("ClassroomReservation", await reservations.WhereApprovalBefore(x => x.CreatedAt, cutoff).CountAsync(ct));
            }

            var gradeBatches = Scoped<GradeSubmissionBatch>(x => x.Status == GradeSheetStatus.Submitted);
            items.AddRange(await gradeBatches.WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "GradeSubmissionBatch", "部分成绩审核",
                    $"《{x.GradeSheet!.TeachingTask!.Course!.Name}》", "部分学生成绩待审核",
                    x.SubmittedAt, x.GradeSheet.TeachingTask.Course.College!.Name, null, x.GradeSheetId)).ToListAsync(ct));
            AddCount("GradeSubmissionBatch", await gradeBatches.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));

            var experimentGrades = Scoped<ExperimentGradeSheet>(x => x.Status == ExperimentGradeSheetStatus.Submitted && x.ExperimentProject!.TeachingTask!.Status == TeachingTaskStatus.Published);
            items.AddRange(await experimentGrades.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt ?? x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "ExperimentGradeSheet", "实验成绩审核",
                    x.ExperimentProject!.Name, "实验成绩待审核", x.SubmittedAt ?? x.CreatedAt,
                    x.ExperimentProject.TeachingTask!.Course!.College!.Name)).ToListAsync(ct));
            AddCount("ExperimentGradeSheet", await experimentGrades.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).CountAsync(ct));

            var campusApplications = Scoped<CampusRegistrationApplication>(x => x.Status == CampusRegistrationApplicationStatus.PendingReview);
            items.AddRange(await campusApplications.WhereApprovalBefore(x => x.CreatedAt, cutoff).OrderByApprovalTime(x => x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "CampusRegistration", "校园报名审核",
                    $"{x.Student!.Name} — {x.Project!.Name}", x.ApplicantNote ?? "", x.CreatedAt,
                    x.Project.College != null ? x.Project.College.Name : "全校")).ToListAsync(ct));
            AddCount("CampusRegistration", await campusApplications.WhereApprovalBefore(x => x.CreatedAt, cutoff).CountAsync(ct));

            {
                var canDormFinal = canFinalReview;
                var dormApplications = Scoped<DormitoryApplication>(x => x.Status == DormitoryApplicationStatus.Submitted || (canDormFinal && x.Status == DormitoryApplicationStatus.CounselorApproved));
                items.AddRange(await dormApplications.WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                    .Select(x => new ApprovalItem(x.Id, "DormitoryApplication", "住宿申请",
                        x.Student!.Name, x.Reason, x.SubmittedAt,
                        x.Student.AdministrativeClass!.Major!.College!.Name, x.Status == DormitoryApplicationStatus.Submitted ? "counselor" : "dormitory")).ToListAsync(ct));
                AddCount("DormitoryApplication", await dormApplications.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));
            }

            if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) || canFinalReview)
            {
                var declarations = Scoped<ComprehensiveAssessmentDeclaration>(x => x.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved);
                items.AddRange(await declarations.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt ?? x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                    .Select(x => new ApprovalItem(x.Id, "AssessmentDeclaration", "综合测评材料复核",
                        $"{x.Student!.Name} — {x.Title}", x.Category, x.SubmittedAt ?? x.CreatedAt,
                        x.Student.AdministrativeClass!.Major!.College!.Name, "college")).ToListAsync(ct));
                AddCount("AssessmentDeclaration", await declarations.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).CountAsync(ct));

                var assessmentAppeals = Scoped<ComprehensiveAssessmentAppeal>(x => x.Status == ComprehensiveAssessmentAppealStatus.Submitted);
                items.AddRange(await assessmentAppeals.WhereApprovalBefore(x => x.CreatedAt, cutoff).OrderByApprovalTime(x => x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                    .Select(x => new ApprovalItem(x.Id, "AssessmentAppeal", "综合测评申诉",
                        x.Student!.Name, x.Reason, x.CreatedAt,
                        x.Student.AdministrativeClass!.Major!.College!.Name)).ToListAsync(ct));
                AddCount("AssessmentAppeal", await assessmentAppeals.WhereApprovalBefore(x => x.CreatedAt, cutoff).CountAsync(ct));
            }
        }

        if (current.IsInRole(SystemRoles.Counselor))
        {
            var userId = current.UserId;
            var changes = db.StudentStatusChanges.AsNoTracking().Where(x => x.State == StudentStatusChangeState.Submitted && x.Student!.AdministrativeClass!.CounselorUserId == userId);
            items.AddRange(await changes.WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "StudentStatusChange", "学籍异动", $"{x.Student!.Name} — {SSCLabel(x.Type)}", x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "counselor")).ToListAsync(ct));
            AddCount("StudentStatusChange", await changes.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));
            var declarations = db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Status == ComprehensiveAssessmentDeclarationStatus.Submitted && x.Student!.AdministrativeClass!.CounselorUserId == userId);
            items.AddRange(await declarations.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt ?? x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "AssessmentDeclaration", "综合测评材料初审", $"{x.Student!.Name} — {x.Title}", x.Category, x.SubmittedAt ?? x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "counselor")).ToListAsync(ct));
            AddCount("AssessmentDeclaration", await declarations.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).CountAsync(ct));
            if (!isManager)
            {
                var dorm = db.DormitoryApplications.AsNoTracking().Where(x => x.Status == DormitoryApplicationStatus.Submitted && x.Student!.AdministrativeClass!.CounselorUserId == userId);
                items.AddRange(await dorm.WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                    .Select(x => new ApprovalItem(x.Id, "DormitoryApplication", "住宿申请", x.Student!.Name, x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "counselor")).ToListAsync(ct));
                AddCount("DormitoryApplication", await dorm.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));
            }
        }

        if ((current.IsInRole(SystemRoles.Teacher) || current.IsInRole(SystemRoles.Counselor)) && !isManager)
        {
            var userId = current.UserId;
            var teacherAttendance = db.AttendanceRecords.AsNoTracking().Where(x => x.AppealStatus == AttendanceAppealStatus.Pending && x.AttendanceSheet!.TeachingTask!.Status == TeachingTaskStatus.Published && x.AttendanceSheet.TeachingTask.Teachers.Any(t => t.Teacher!.UserId == userId));
            items.AddRange(await teacherAttendance.WhereApprovalBefore(x => x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt, cutoff).OrderByApprovalTime(x => x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt, oldestFirst).ThenBy(x => x.StudentId).ThenBy(x => x.AttendanceSheetId).Take(take)
                .Select(x => new ApprovalItem(x.StudentId, "AttendanceAppeal", "考勤申诉", $"{x.Student!.Name} — 《{x.AttendanceSheet!.TeachingTask!.Course!.Name}》", x.AppealReason ?? "", x.AppealSubmittedAt ?? x.AttendanceSheet.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, null, x.AttendanceSheetId)).ToListAsync(ct));
            AddCount("AttendanceAppeal", await teacherAttendance.WhereApprovalBefore(x => x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt, cutoff).CountAsync(ct));
        }

        if (current.IsInRole(SystemRoles.Teacher) || isManager)
        {
            var gradeAppeals = db.GradeAppeals.AsNoTracking().Where(x => x.Status == GradeAppealStatus.Submitted && x.GradeRecord!.GradeSheet!.TeachingTask!.Status != TeachingTaskStatus.Closed);
            if (!isManager)
                gradeAppeals = gradeAppeals.Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
            else if (current.Scope == DataScope.College && current.RestrictedCollegeId is { } gradeCollegeId)
                gradeAppeals = gradeAppeals.Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId == gradeCollegeId);
            else if (current.Scope != DataScope.All)
                gradeAppeals = gradeAppeals.Where(x => false);
            items.AddRange(await gradeAppeals.WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "GradeAppeal", "成绩异议", $"{x.Student!.Name} — 《{x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.Name}》", x.Reason, x.SubmittedAt, x.GradeRecord.GradeSheet.TeachingTask.Course.College!.Name)).ToListAsync(ct));
            AddCount("GradeAppeal", await gradeAppeals.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));
        }

        if (current.IsInRole(SystemRoles.DormitoryAdmin) &&
            !current.IsInRole(SystemRoles.SuperAdmin) && !current.IsInRole(SystemRoles.AcademicAdmin))
        {
            var dorm = db.DormitoryApplications.AsNoTracking().Where(x => x.Status == DormitoryApplicationStatus.CounselorApproved);
            items.AddRange(await dorm.WhereApprovalBefore(x => x.SubmittedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "DormitoryApplication", "住宿申请", x.Student!.Name, x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "dormitory")).ToListAsync(ct));
            AddCount("DormitoryApplication", await dorm.WhereApprovalBefore(x => x.SubmittedAt, cutoff).CountAsync(ct));
        }
        if (current.IsInRole(SystemRoles.StudentAffairsAdmin) &&
            !current.IsInRole(SystemRoles.SuperAdmin) && !current.IsInRole(SystemRoles.AcademicAdmin))
        {
            var declarations = db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved);
            items.AddRange(await declarations.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).OrderByApprovalTime(x => x.SubmittedAt ?? x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "AssessmentDeclaration", "综合测评材料复核", $"{x.Student!.Name} — {x.Title}", x.Category, x.SubmittedAt ?? x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "college")).ToListAsync(ct));
            AddCount("AssessmentDeclaration", await declarations.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, cutoff).CountAsync(ct));
            var appeals = db.ComprehensiveAssessmentAppeals.AsNoTracking().Where(x => x.Status == ComprehensiveAssessmentAppealStatus.Submitted);
            items.AddRange(await appeals.WhereApprovalBefore(x => x.CreatedAt, cutoff).OrderByApprovalTime(x => x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "AssessmentAppeal", "综合测评申诉", x.Student!.Name, x.Reason, x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name)).ToListAsync(ct));
            AddCount("AssessmentAppeal", await appeals.WhereApprovalBefore(x => x.CreatedAt, cutoff).CountAsync(ct));
        }

        if (isManager || current.IsInRole(SystemRoles.Leader))
        {
            var plans = Scoped<TeachingImprovementPlan>(x => x.Status == ImprovementPlanStatus.Completed);
            items.AddRange(await plans.WhereApprovalBefore(x => x.UpdatedAt, cutoff).OrderByApprovalTime(x => x.UpdatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "TeachingImprovement", "教学改进复评", $"{x.Teacher.Name} — 《{x.TeachingTask.Course!.Name}》", x.ProblemSummary, x.UpdatedAt, x.TeachingTask.Course.College!.Name)).ToListAsync(ct));
            AddCount("TeachingImprovement", await plans.WhereApprovalBefore(x => x.UpdatedAt, cutoff).CountAsync(ct));
        }

        if (isManager || current.IsInRole(SystemRoles.Counselor))
        {
            var isSuper = current.IsInRole(SystemRoles.SuperAdmin);
            var isAcademic = current.IsInRole(SystemRoles.AcademicAdmin);
            var isCollege = current.IsInRole(SystemRoles.CollegeAdmin);
            var isCounselor = current.IsInRole(SystemRoles.Counselor);
            var collegeId = current.CollegeId;
            var userId = current.UserId;
            var clearances = db.GraduationClearanceRecords.AsNoTracking().Where(x =>
                x.Status == GraduationClearanceRecordStatus.Pending &&
                x.GraduationClearanceItem!.GraduationClearanceBatch!.Status == GraduationClearanceBatchStatus.Open &&
                (isSuper ||
                 (isAcademic && x.GraduationClearanceItem.ResponsibleRole == SystemRoles.AcademicAdmin) ||
                 (isCollege && x.GraduationClearanceItem.ResponsibleRole == SystemRoles.CollegeAdmin && x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) ||
                 (isCounselor && x.GraduationClearanceItem.ResponsibleRole == SystemRoles.Counselor && x.Student!.AdministrativeClass!.CounselorUserId == userId)));
            items.AddRange(await clearances.WhereApprovalBefore(x => x.CreatedAt, cutoff).OrderByApprovalTime(x => x.CreatedAt, oldestFirst).ThenBy(x => x.Id).Take(take)
                .Select(x => new ApprovalItem(x.Id, "GraduationClearance", "毕业离校办理", $"{x.Student!.Name} — {x.GraduationClearanceItem!.Name}", x.GraduationClearanceItem.ResponsibleUnit, x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name)).ToListAsync(ct));
            AddCount("GraduationClearance", await clearances.WhereApprovalBefore(x => x.CreatedAt, cutoff).CountAsync(ct));
        }

        var filtered = string.IsNullOrWhiteSpace(type) ? items : items.Where(x => x.Type == type);
        if (!string.IsNullOrWhiteSpace(type)) total = counts.GetValueOrDefault(type);
        var ordered = oldestFirst ? filtered.OrderBy(x => x.Time) : filtered.OrderByDescending(x => x.Time);
        var pageItems = ordered
            .ThenBy(x => x.Type)
            .ThenBy(x => x.Id)
            .ThenBy(x => x.SecondaryId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToArray();
        if (timelinessEnabled && pageItems.Length > 0)
        {
            var holidays = await db.AcademicCalendarEvents.AsNoTracking()
                .Where(x => x.IsEnabled && x.Source == AcademicCalendarEventSource.HolidayCn && x.IsOffDay != null)
                .ToListAsync(ct);
            pageItems = pageItems.Select(x =>
            {
                var deadline = ApprovalTimeliness.DeadlineUtc(x.Time, holidays);
                return x with { DeadlineUtc = deadline, MissingHolidayYears = ApprovalTimeliness.MissingHolidayYears(x.Time, deadline, holidays) };
            }).ToArray();
        }
        return Ok(new ApprovalPendingResult(pageItems, total, page, pageSize, counts, timelinessEnabled));
    }

    [HttpGet("pending/{type}/{id:guid}")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalItem>> GetPendingItem(
        string type,
        Guid id,
        CancellationToken ct,
        Guid? secondaryId = null)
    {
        var current = scope.Current;
        var isManager = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        if (type == "ClassroomReservation")
        {
            if (!current.IsInRole(SystemRoles.CollegeAdmin) || current.CollegeId is not { } collegeId) return NotFound();
            var reservation = await db.ClassroomReservations.AsNoTracking().Where(x => x.Id == id && x.Status == ClassroomReservationStatus.Submitted && x.ApplicantCollegeId == collegeId)
                .Select(x => new ApprovalItem(x.Id, "ClassroomReservation", "教室借用", x.ApplicantName + " — " + x.Classroom!.Name, x.Purpose, x.CreatedAt, x.ApplicantCollege!.Name)).FirstOrDefaultAsync(ct);
            return reservation is null ? NotFound() : Ok(reservation);
        }
        if (type == "AttendanceAppeal")
        {
            if (!secondaryId.HasValue || !(isManager || current.IsInRole(SystemRoles.Teacher) || current.IsInRole(SystemRoles.Counselor))) return NotFound();
            var attendance = db.AttendanceRecords.AsNoTracking().Where(x => x.StudentId == id && x.AttendanceSheetId == secondaryId.Value && x.AppealStatus == AttendanceAppealStatus.Pending && x.AttendanceSheet!.TeachingTask!.Status == TeachingTaskStatus.Published);
            if (!(current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin)))
                attendance = attendance.Where(x => x.AttendanceSheet!.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
            var appeal = await attendance.Select(x => new ApprovalItem(x.StudentId, "AttendanceAppeal", "考勤申诉", x.Student!.Name + " — 《" + x.AttendanceSheet!.TeachingTask!.Course!.Name + "》", x.AppealReason ?? "", x.AppealSubmittedAt ?? x.AttendanceSheet.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, null, x.AttendanceSheetId)).FirstOrDefaultAsync(ct);
            return appeal is null ? NotFound() : Ok(appeal);
        }
        if (!isManager) return NotFound();
        var canFinalReview = scope.Current.IsInRole(SystemRoles.SuperAdmin) || scope.Current.IsInRole(SystemRoles.AcademicAdmin);
        var super = scope.Current.IsInRole(SystemRoles.SuperAdmin);
        var college = scope.Current.IsInRole(SystemRoles.CollegeAdmin);
        var academic = scope.Current.IsInRole(SystemRoles.AcademicAdmin);
        ApprovalItem? item = type switch
        {
            "CourseExemption" => await Scoped<CourseExemption>(x =>
                    x.Id == id && x.Status == ApprovalStatus.Submitted && (super || x.ReviewerRoleSnapshot == null || x.ReviewerRoleSnapshot == "AnyManager" || (college && x.ReviewerRoleSnapshot == SystemRoles.CollegeAdmin) || (academic && x.ReviewerRoleSnapshot == SystemRoles.AcademicAdmin)))
                .Select(x => new ApprovalItem(x.Id, "CourseExemption", "免修",
                    $"{x.Student!.Name} — 《{x.TeachingTask!.Course!.Name}》", x.Reason,
                    x.SubmittedAt, x.TeachingTask.Course!.College!.Name))
                .FirstOrDefaultAsync(ct),
            "DeferredExam" => await Scoped<DeferredExam>(x =>
                    x.Id == id && x.Status == ApprovalStatus.Submitted && (super || x.ReviewerRoleSnapshot == null || x.ReviewerRoleSnapshot == "AnyManager" || (college && x.ReviewerRoleSnapshot == SystemRoles.CollegeAdmin) || (academic && x.ReviewerRoleSnapshot == SystemRoles.AcademicAdmin)))
                .Select(x => new ApprovalItem(x.Id, "DeferredExam", "缓考",
                    $"{x.Student!.Name} — 《{x.TeachingTask!.Course!.Name}》", x.Reason,
                    x.SubmittedAt, x.TeachingTask.Course!.College!.Name))
                .FirstOrDefaultAsync(ct),
            "CourseSubstitution" => await Scoped<CourseSubstitution>(x =>
                    x.Id == id && x.Status == ApprovalStatus.Submitted && (super || x.ReviewerRoleSnapshot == null || x.ReviewerRoleSnapshot == "AnyManager" || (college && x.ReviewerRoleSnapshot == SystemRoles.CollegeAdmin) || (academic && x.ReviewerRoleSnapshot == SystemRoles.AcademicAdmin)))
                .Select(x => new ApprovalItem(x.Id, "CourseSubstitution", "课程替代",
                    $"{x.Student!.Name} — 《{x.SubstituteCourse!.Name}》→《{x.OriginalCourse!.Name}》",
                    x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name))
                .FirstOrDefaultAsync(ct),
            "GradeModification" => await Scoped<GradeModification>(x =>
                    x.Id == id && (x.Status == GradeModificationStatus.TeacherSubmitted ||
                                   (canFinalReview && x.Status == GradeModificationStatus.CollegeApproved)))
                .Select(x => new ApprovalItem(x.Id, "GradeModification", "成绩修改",
                    $"{x.GradeRecord!.Student!.Name} — 《{x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name}》",
                    $"{x.CurrentScore} → {x.RequestedScore}：{x.Reason}", x.SubmittedAt,
                    x.GradeRecord.GradeSheet.TeachingTask.Course!.College!.Name,
                    x.Status == GradeModificationStatus.TeacherSubmitted ? "college" : "final"))
                .FirstOrDefaultAsync(ct),
            _ => null
        };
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

    private async Task<ActionResult> ApplyExemptionCore(ExemptionRequest req, IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken ct)
    {
        await using var prepared = upload;
        var studentId = await GetStudentIdAsync(ct);
        if (studentId is null) return StudentNotFound();
        if (!await IsStudentCourseAvailableForApplicationAsync(
                studentId.Value, req.TeachingTaskId, ct))
            return ConflictProblem("该课程不在您当前或已发布课表的修读课程中，请刷新课程列表后重试。");
        if (await db.CourseExemptions.AnyAsync(x => x.StudentId == studentId && x.TeachingTaskId == req.TeachingTaskId && x.Status == ApprovalStatus.Submitted, ct))
            return ConflictProblem("该课程已有免修申请在审核中。");
        var ex = new CourseExemption { StudentId = studentId.Value, TeachingTaskId = req.TeachingTaskId, Reason = req.Reason.Trim(), ReviewerRoleSnapshot = await ReviewerRoleForNewRequest("CourseExemption", ct) };
        if (prepared is not null && files is not null)
        {
            var error = await prepared.PrepareAsync(db, "CourseExemption", ex.Id, scope.Current.UserId, files, ct);
            if (error is not null) return BadRequest(new { message = error });
        }
        db.CourseExemptions.Add(ex);
        prepared?.MarkSaveStarted();
        await db.SaveChangesAsync(ct);
        prepared?.MarkSaved();
        // Reload to get nav properties for notification
        var info = await db.CourseExemptions.Where(x => x.Id == ex.Id)
            .Select(x => new { StudentName = x.Student!.Name, CourseName = x.TeachingTask!.Course!.Name })
            .FirstAsync(ct);
        await NotifyManagers("CourseExemption", ex.Id, "免修申请", $"{info.StudentName} 申请免修《{info.CourseName}》", ex.ReviewerRoleSnapshot, ct);
        return Created("", new { ex.Id });
    }

    [HttpPost("exemptions/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveExemption(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null)
    {
        var ex = await Scoped<CourseExemption>(x => x.Id == id).AsTracking().Include(x => x.TeachingTask).ThenInclude(x => x!.Course).FirstOrDefaultAsync(ct);
        if (ex is null) return NotFound();
        if (!CanReviewSnapshot(ex.ReviewerRoleSnapshot)) return Forbid();
        if (ex.Status != ApprovalStatus.Submitted) return ConflictProblem("申请已处理，不能重复审核。");
        ex.Status = ApprovalStatus.Approved; ex.ReviewedAt = DateTime.UtcNow; ex.ReviewedByUserId = scope.Current.UserId; ex.ReviewComment = body?.Comment?.Trim();
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "CourseExemption", ApprovalId = ex.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = ex.ReviewedAt.Value, Approved = true, Comment = ex.ReviewComment });
        var eligibility = await db.ExamEligibilityDecisions.FirstOrDefaultAsync(x => x.TeachingTaskId == ex.TeachingTaskId && x.StudentId == ex.StudentId && x.Cancelled, ct);
        if (eligibility is not null) { eligibility.PreviousExamStatus = GradeExamStatus.Exempt; eligibility.PreviousGradeResult = null; }
        // Auto-apply: mark grade record as exempt
        var sheet = await db.GradeSheets.FirstOrDefaultAsync(x => x.TeachingTaskId == ex.TeachingTaskId, ct);
        if (sheet is not null)
        {
            var record = await db.GradeRecords.FirstOrDefaultAsync(x => x.GradeSheetId == sheet.Id && x.StudentId == ex.StudentId, ct);
            if (record is not null && record.ExamStatus != GradeExamStatus.Disqualified) { record.ExamStatus = GradeExamStatus.Exempt; record.RegularScore = null; record.FinalScore = null; record.TotalScore = null; record.GradePoint = null; }
        }
        await db.SaveChangesAsync(ct);
        await NotifyStudent(ex.StudentId, "免修申请已通过", $"《{ex.TeachingTask!.Course!.Name}》免修已批准。", ct);
        return NoContent();
    }

    [HttpPost("exemptions/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectExemption(Guid id, [FromBody] ReviewBody body, CancellationToken ct)
    {
        var ex = await Scoped<CourseExemption>(x => x.Id == id).AsTracking().FirstOrDefaultAsync(ct);
        if (ex is null) return NotFound();
        if (!CanReviewSnapshot(ex.ReviewerRoleSnapshot)) return Forbid();
        if (ex.Status != ApprovalStatus.Submitted) return ConflictProblem("申请已处理，不能重复审核。");
        ex.Status = ApprovalStatus.Rejected; ex.ReviewedAt = DateTime.UtcNow; ex.ReviewComment = body.Comment?.Trim(); ex.ReviewedByUserId = scope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "CourseExemption", ApprovalId = ex.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = ex.ReviewedAt.Value, Approved = false, Comment = ex.ReviewComment });
        await db.SaveChangesAsync(ct);
        await NotifyStudent(ex.StudentId, "免修申请已驳回", ex.ReviewComment ?? "审核未通过。", ct);
        return NoContent();
    }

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

    private async Task<ActionResult> ApplyDeferredCore(ExemptionRequest req, IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken ct)
    {
        await using var prepared = upload;
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        if (!await IsStudentCourseAvailableForApplicationAsync(
                sid.Value, req.TeachingTaskId, ct))
            return ConflictProblem("该课程不在您当前或已发布课表的修读课程中，请刷新课程列表后重试。");
        if (await db.DeferredExams.AnyAsync(x => x.StudentId == sid && x.TeachingTaskId == req.TeachingTaskId && x.Status == ApprovalStatus.Submitted, ct))
            return ConflictProblem("该课程已有缓考申请在审核中。");
        var d = new DeferredExam { StudentId = sid.Value, TeachingTaskId = req.TeachingTaskId, Reason = req.Reason.Trim(), ReviewerRoleSnapshot = await ReviewerRoleForNewRequest("DeferredExam", ct) };
        if (prepared is not null && files is not null)
        {
            var error = await prepared.PrepareAsync(db, "DeferredExam", d.Id, scope.Current.UserId, files, ct);
            if (error is not null) return BadRequest(new { message = error });
        }
        db.DeferredExams.Add(d);
        prepared?.MarkSaveStarted();
        await db.SaveChangesAsync(ct);
        prepared?.MarkSaved();
        var info = await db.DeferredExams.Where(x => x.Id == d.Id)
            .Select(x => new { StudentName = x.Student!.Name, CourseName = x.TeachingTask!.Course!.Name })
            .FirstAsync(ct);
        await NotifyManagers("DeferredExam", d.Id, "缓考申请", $"{info.StudentName} 申请《{info.CourseName}》缓考", d.ReviewerRoleSnapshot, ct);
        return Created("", new { d.Id });
    }

    [HttpPost("deferred/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveDeferred(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null)
    {
        var d = await Scoped<DeferredExam>(x => x.Id == id).AsTracking().Include(x => x.TeachingTask).ThenInclude(x => x!.Course).FirstOrDefaultAsync(ct);
        if (d is null) return NotFound();
        if (!CanReviewSnapshot(d.ReviewerRoleSnapshot)) return Forbid();
        if (d.Status != ApprovalStatus.Submitted) return ConflictProblem("申请已处理，不能重复审核。");
        d.Status = ApprovalStatus.Approved; d.ReviewedAt = DateTime.UtcNow; d.ReviewedByUserId = scope.Current.UserId; d.ReviewComment = body?.Comment?.Trim();
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "DeferredExam", ApprovalId = d.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = d.ReviewedAt.Value, Approved = true, Comment = d.ReviewComment });
        var eligibility = await db.ExamEligibilityDecisions.FirstOrDefaultAsync(x => x.TeachingTaskId == d.TeachingTaskId && x.StudentId == d.StudentId && x.Cancelled, ct);
        if (eligibility is not null) eligibility.PreviousExamStatus = GradeExamStatus.Deferred;
        // Auto-apply: set grade record to deferred
        var sheet = await db.GradeSheets.FirstOrDefaultAsync(x => x.TeachingTaskId == d.TeachingTaskId, ct);
        if (sheet is not null)
        {
            var record = await db.GradeRecords.FirstOrDefaultAsync(x => x.GradeSheetId == sheet.Id && x.StudentId == d.StudentId, ct);
            if (record is not null && record.ExamStatus != GradeExamStatus.Disqualified) record.ExamStatus = GradeExamStatus.Deferred;
        }
        await db.SaveChangesAsync(ct);
        await NotifyStudent(d.StudentId, "缓考申请已通过", $"《{d.TeachingTask!.Course!.Name}》缓考已批准。", ct);
        return NoContent();
    }

    [HttpPost("deferred/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectDeferred(Guid id, [FromBody] ReviewBody body, CancellationToken ct)
    {
        var d = await Scoped<DeferredExam>(x => x.Id == id).AsTracking().FirstOrDefaultAsync(ct);
        if (d is null) return NotFound();
        if (!CanReviewSnapshot(d.ReviewerRoleSnapshot)) return Forbid();
        if (d.Status != ApprovalStatus.Submitted) return ConflictProblem("申请已处理，不能重复审核。");
        d.Status = ApprovalStatus.Rejected; d.ReviewedAt = DateTime.UtcNow; d.ReviewComment = body.Comment?.Trim(); d.ReviewedByUserId = scope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "DeferredExam", ApprovalId = d.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = d.ReviewedAt.Value, Approved = false, Comment = d.ReviewComment });
        await db.SaveChangesAsync(ct);
        await NotifyStudent(d.StudentId, "缓考申请已驳回", d.ReviewComment ?? "审核未通过。", ct);
        return NoContent();
    }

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
            return ConflictProblem("只能修改已发布的成绩。");
        if (record.GradeSheet!.EvaluationMethod == GradeEvaluationMethod.Percentage &&
            req.RequestedScore is not (>= 0 and <= 100))
            return ValidationProblem("百分制调整后成绩必须在 0 到 100 之间。");
        if (record.GradeSheet.EvaluationMethod != GradeEvaluationMethod.Percentage &&
            (!req.RequestedResult.HasValue ||
             !GradeCalculator.IsResultValid(record.GradeSheet.EvaluationMethod, req.RequestedResult)))
            return ValidationProblem("调整等级制或通过/不通过制成绩时必须填写有效的最终评价。");
        if (await db.GradeModifications.AnyAsync(x => x.GradeRecordId == req.GradeRecordId &&
            (x.Status == GradeModificationStatus.TeacherSubmitted ||
             x.Status == GradeModificationStatus.CollegeApproved), ct))
            return ConflictProblem("该成绩已有修改申请在审批中。");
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
        await NotificationService.SendToRoleAsync(db, SystemRoles.CollegeAdmin, "成绩修改待审核",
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
        var gm = await Scoped<GradeModification>(x => x.Id == id).AsTracking()
            .Include(x => x.GradeRecord).ThenInclude(x => x!.Student)
            .Include(x => x.GradeRecord).ThenInclude(x => x!.GradeSheet).ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(ct);
        if (gm is null) return NotFound();
        if (gm.Status != GradeModificationStatus.TeacherSubmitted) return ConflictProblem("状态不正确。");
        gm.Status = GradeModificationStatus.CollegeApproved; gm.CollegeReviewedAt = DateTime.UtcNow; gm.CollegeReviewedByUserId = scope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeModification", ApprovalId = gm.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = gm.CollegeReviewedAt.Value, Approved = true, Stage = "college" });
        await db.SaveChangesAsync(ct);
        await NotificationService.SendToRoleAsync(
            db,
            SystemRoles.AcademicAdmin,
            "成绩修改待校级审核",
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
        var gm = await Scoped<GradeModification>(x => x.Id == id).AsTracking()
            .Include(x => x.GradeRecord)
            .ThenInclude(x => x!.Student)
            .Include(x => x.GradeRecord)
            .ThenInclude(x => x!.GradeSheet)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(ct);
        if (gm is null) return NotFound();
        if (gm.Status != GradeModificationStatus.CollegeApproved) return ConflictProblem("需先通过学院审核。");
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
            "成绩修改已通过",
            "您的成绩修改申请已通过三级审批并生效。",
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
                "成绩已更新",
                $"《{gm.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name}》成绩已由 {gm.CurrentScore} 调整为 {gm.RequestedScore}。",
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
        var gm = await Scoped<GradeModification>(x => x.Id == id).AsTracking().FirstOrDefaultAsync(ct);
        if (gm is null) return NotFound();
        if (gm.Status != GradeModificationStatus.TeacherSubmitted &&
            (gm.Status != GradeModificationStatus.CollegeApproved ||
             !(scope.Current.IsInRole(SystemRoles.AcademicAdmin) || scope.Current.IsInRole(SystemRoles.SuperAdmin))))
            return ConflictProblem("当前角色或阶段不能驳回该申请。");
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
            "成绩修改已驳回",
            gm.ReviewComment ?? "审核未通过。",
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
                    "成绩异议后续审批未通过", gm.ReviewComment ?? "成绩修改审批未通过。",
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
    public async Task<ActionResult> ApplySubstitution(SubstitutionRequest req, CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        if (req.OriginalCourseId == req.SubstituteCourseId)
            return ConflictProblem("被替代课程和替代课程不能相同。");
        var isAssignedCourse = await db.TeachingTasks.AsNoTracking()
            .AnyAsync(task =>
                task.CourseId == req.OriginalCourseId &&
                task.Status == TeachingTaskStatus.Published &&
                !task.AcademicTerm!.IsArchived &&
                (task.AcademicTerm.IsCurrent ||
                 db.ScheduleEntries.Any(entry =>
                     entry.TeachingTaskId == task.Id &&
                     entry.SchedulePlan!.Status ==
                         SchedulePlanStatus.Published)) &&
                (task.Classes.Any(item =>
                     item.AdministrativeClass!.Students.Any(student =>
                         student.Id == sid.Value)) ||
                 db.CourseEnrollments.Any(enrollment =>
                     enrollment.StudentId == sid.Value &&
                     enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                     enrollment.CourseSelectionOffering!.TeachingTaskId ==
                         task.Id)),
                ct);
        var hasFailedOriginal = await db.GradeRecords.AsNoTracking()
            .AnyAsync(record =>
                record.StudentId == sid.Value &&
                (record.PublishedAt != null ||
                 record.GradeSheet!.Status == GradeSheetStatus.Published) &&
                record.GradeSheet!.TeachingTask!.CourseId ==
                    req.OriginalCourseId &&
                (record.IsPassed == false || record.IsPassed == null && record.TotalScore < 60),
                ct);
        var canReplaceOriginal = isAssignedCourse || hasFailedOriginal;
        if (!canReplaceOriginal)
            return ConflictProblem("被替代课程必须是当前或已发布课表的修读课程，或已有未通过成绩的课程。");
        var hasPassedSubstitute = await db.GradeRecords.AsNoTracking()
            .AnyAsync(x =>
                x.StudentId == sid.Value &&
                (x.PublishedAt != null ||
                 x.GradeSheet!.Status == GradeSheetStatus.Published) &&
                x.GradeSheet!.TeachingTask!.CourseId == req.SubstituteCourseId &&
                (x.IsPassed == true || x.IsPassed == null && x.TotalScore >= 60),
                ct);
        if (!hasPassedSubstitute)
            return ConflictProblem("替代课程必须具有已发布且及格的成绩。");
        var applicant = await db.Students.AsNoTracking().Where(x => x.Id == sid.Value)
            .Select(x => new { MajorId = x.AdministrativeClass!.MajorId, Grade = x.AdministrativeClass.Grade })
            .FirstAsync(ct);
        var rule = await db.CourseEquivalencyRules.AsNoTracking()
            .Where(x => x.IsEnabled && x.OriginalCourseId == req.OriginalCourseId &&
                        x.SubstituteCourseId == req.SubstituteCourseId)
            .Where(x => !x.MajorId.HasValue || x.MajorId == applicant.MajorId)
            .Where(x => !x.EffectiveGrade.HasValue || x.EffectiveGrade == applicant.Grade)
            .OrderByDescending(x => x.MajorId.HasValue)
            .ThenByDescending(x => x.EffectiveGrade.HasValue)
            .FirstOrDefaultAsync(ct);
        if (rule is null)
            return ConflictProblem("该课程组合未配置适用的等价课程规则，暂不能申请替代。");
        if (await db.CourseSubstitutions.AnyAsync(x => x.StudentId == sid && x.OriginalCourseId == req.OriginalCourseId && x.Status == ApprovalStatus.Submitted, ct))
            return ConflictProblem("该课程已有替代申请在审核中。");
        var cs = new CourseSubstitution { StudentId = sid.Value, OriginalCourseId = req.OriginalCourseId, SubstituteCourseId = req.SubstituteCourseId, CourseEquivalencyRuleId = rule.Id, Reason = req.Reason.Trim(), ReviewerRoleSnapshot = await ReviewerRoleForNewRequest("CourseSubstitution", ct) };
        db.CourseSubstitutions.Add(cs);
        await db.SaveChangesAsync(ct);
        var info = await db.CourseSubstitutions.Where(x => x.Id == cs.Id)
            .Select(x => new { StudentName = x.Student!.Name, SubName = x.SubstituteCourse!.Name, OrigName = x.OriginalCourse!.Name })
            .FirstAsync(ct);
        await NotifyManagers("CourseSubstitution", cs.Id, "课程替代申请", $"{info.StudentName} 申请用《{info.SubName}》替代《{info.OrigName}》", cs.ReviewerRoleSnapshot, ct);
        return Created("", new { cs.Id });
    }

    [HttpPost("substitutions/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveSubstitution(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null)
    {
        var cs = await Scoped<CourseSubstitution>(x => x.Id == id).AsTracking().Include(x => x.Student).Include(x => x.OriginalCourse).Include(x => x.SubstituteCourse).FirstOrDefaultAsync(ct);
        if (cs is null) return NotFound();
        if (!CanReviewSnapshot(cs.ReviewerRoleSnapshot)) return Forbid();
        if (cs.Status != ApprovalStatus.Submitted) return ConflictProblem("申请已处理，不能重复审核。");
        cs.Status = ApprovalStatus.Approved; cs.ReviewedAt = DateTime.UtcNow; cs.ReviewedByUserId = scope.Current.UserId; cs.ReviewComment = body?.Comment?.Trim();
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "CourseSubstitution", ApprovalId = cs.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = cs.ReviewedAt.Value, Approved = true, Comment = cs.ReviewComment });
        // Do not fabricate or edit a grade record.  Formal curriculum and
        // graduation calculations resolve this approved rule from source data.
        await db.SaveChangesAsync(ct);
        await NotifyStudent(cs.StudentId, "课程替代申请已通过", $"《{cs.SubstituteCourse!.Name}》替代《{cs.OriginalCourse!.Name}》已生效。", ct);
        return NoContent();
    }

    [HttpPost("substitutions/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectSubstitution(Guid id, [FromBody] ReviewBody body, CancellationToken ct)
    {
        var cs = await Scoped<CourseSubstitution>(x => x.Id == id).AsTracking().FirstOrDefaultAsync(ct);
        if (cs is null) return NotFound();
        if (!CanReviewSnapshot(cs.ReviewerRoleSnapshot)) return Forbid();
        if (cs.Status != ApprovalStatus.Submitted) return ConflictProblem("申请已处理，不能重复审核。");
        cs.Status = ApprovalStatus.Rejected; cs.ReviewedAt = DateTime.UtcNow; cs.ReviewComment = body.Comment?.Trim(); cs.ReviewedByUserId = scope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "CourseSubstitution", ApprovalId = cs.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = cs.ReviewedAt.Value, Approved = false, Comment = cs.ReviewComment });
        await db.SaveChangesAsync(ct);
        await NotifyStudent(cs.StudentId, "课程替代申请已驳回", cs.ReviewComment ?? "审核未通过。", ct);
        return NoContent();
    }

    // ═══════════════ Student course options ═══════════════
    [HttpGet("my-courses")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyEnrolledCourses(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        var courses = await db.TeachingTasks.AsNoTracking()
            .Where(task =>
                task.Status == TeachingTaskStatus.Published &&
                !task.AcademicTerm!.IsArchived &&
                (task.AcademicTerm.IsCurrent ||
                 db.ScheduleEntries.Any(entry =>
                     entry.TeachingTaskId == task.Id &&
                     entry.SchedulePlan!.Status ==
                         SchedulePlanStatus.Published)) &&
                (task.Classes.Any(item =>
                     item.AdministrativeClass!.Students.Any(student =>
                         student.Id == sid.Value)) ||
                 db.CourseEnrollments.Any(enrollment =>
                     enrollment.StudentId == sid.Value &&
                     enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                     enrollment.CourseSelectionOffering!.TeachingTaskId ==
                         task.Id)))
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
    private async Task<string> ReviewerRoleForNewRequest(string type, CancellationToken ct) =>
        await db.ApprovalRouteSettings.AsNoTracking().Where(x => x.Type == type)
            .Select(x => x.ReviewerRole).FirstOrDefaultAsync(ct) ?? "AnyManager";

    private bool CanReviewSnapshot(string? role) => role is null or "AnyManager" ||
        scope.Current.IsInRole(SystemRoles.SuperAdmin) || scope.Current.IsInRole(role);

    private IQueryable<T> Scoped<T>(System.Linq.Expressions.Expression<Func<T, bool>> predicate) where T : class
    {
        var q = db.Set<T>().AsNoTracking().Where(predicate);
        if (scope.Current.Scope == DataScope.All) return q;
        var cid = scope.Current.RestrictedCollegeId;
        if (typeof(T) == typeof(CourseExemption)) return (IQueryable<T>)((IQueryable<CourseExemption>)(object)q).Where(x => x.TeachingTask!.Course!.CollegeId == cid);
        if (typeof(T) == typeof(DeferredExam)) return (IQueryable<T>)((IQueryable<DeferredExam>)(object)q).Where(x => x.TeachingTask!.Course!.CollegeId == cid);
        if (typeof(T) == typeof(GradeModification)) return (IQueryable<T>)((IQueryable<GradeModification>)(object)q).Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId == cid);
        if (typeof(T) == typeof(CourseSubstitution)) return (IQueryable<T>)((IQueryable<CourseSubstitution>)(object)q).Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == cid);
        if (typeof(T) == typeof(StudentStatusChange)) return (IQueryable<T>)((IQueryable<StudentStatusChange>)(object)q).Where(x => x.OriginalClass != null ? x.OriginalClass.Major!.CollegeId == cid : x.Student!.AdministrativeClass!.Major!.CollegeId == cid);
        if (typeof(T) == typeof(CourseAdjustment)) return (IQueryable<T>)((IQueryable<CourseAdjustment>)(object)q).Where(x => x.TeachingTask!.Course!.CollegeId == cid);
        if (typeof(T) == typeof(GradeSheet)) return (IQueryable<T>)((IQueryable<GradeSheet>)(object)q).Where(x => x.TeachingTask!.Course!.CollegeId == cid);
        if (typeof(T) == typeof(AttendanceRecord)) return (IQueryable<T>)((IQueryable<AttendanceRecord>)(object)q).Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == cid);
        if (typeof(T) == typeof(GradeSubmissionBatch)) return (IQueryable<T>)((IQueryable<GradeSubmissionBatch>)(object)q).Where(x => x.GradeSheet!.TeachingTask!.Course!.CollegeId == cid);
        if (typeof(T) == typeof(ExperimentGradeSheet)) return (IQueryable<T>)((IQueryable<ExperimentGradeSheet>)(object)q).Where(x => x.ExperimentProject!.TeachingTask!.Course!.CollegeId == cid);
        if (typeof(T) == typeof(CampusRegistrationApplication)) return (IQueryable<T>)((IQueryable<CampusRegistrationApplication>)(object)q).Where(x => x.Project!.CollegeId == null || x.Project.CollegeId == cid);
        if (typeof(T) == typeof(DormitoryApplication)) return (IQueryable<T>)((IQueryable<DormitoryApplication>)(object)q).Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == cid);
        if (typeof(T) == typeof(ComprehensiveAssessmentDeclaration)) return (IQueryable<T>)((IQueryable<ComprehensiveAssessmentDeclaration>)(object)q).Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == cid);
        if (typeof(T) == typeof(ComprehensiveAssessmentAppeal)) return (IQueryable<T>)((IQueryable<ComprehensiveAssessmentAppeal>)(object)q).Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == cid);
        if (typeof(T) == typeof(TeachingImprovementPlan)) return (IQueryable<T>)((IQueryable<TeachingImprovementPlan>)(object)q).Where(x => x.TeachingTask.Course!.CollegeId == cid);
        throw new InvalidOperationException($"No approval scope is defined for {typeof(T).Name}.");
    }

    private async Task<Guid?> GetStudentIdAsync(CancellationToken ct) => await db.Students.Where(s => s.UserId == scope.Current.UserId).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
    private async Task<bool> IsStudentCourseAvailableForApplicationAsync(
        Guid studentId,
        Guid teachingTaskId,
        CancellationToken ct) =>
        await db.TeachingTasks.AsNoTracking().AnyAsync(task =>
            task.Id == teachingTaskId &&
            task.Status == TeachingTaskStatus.Published &&
            !task.AcademicTerm!.IsArchived &&
            (task.AcademicTerm.IsCurrent ||
             db.ScheduleEntries.Any(entry =>
                 entry.TeachingTaskId == task.Id &&
                 entry.SchedulePlan!.Status == SchedulePlanStatus.Published)) &&
            (task.Classes.Any(item =>
                 item.AdministrativeClass!.Students.Any(student =>
                     student.Id == studentId)) ||
             db.CourseEnrollments.Any(enrollment =>
                 enrollment.StudentId == studentId &&
                 enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                 enrollment.CourseSelectionOffering!.TeachingTaskId ==
                     task.Id)),
            ct);
    private ActionResult StudentNotFound() => Conflict(new ProblemDetails { Title = "未关联学生档案", Detail = "当前账号未关联有效学生档案。", Status = 409 });

    private async Task NotifyManagers(string type, Guid id, string title, string content, string? reviewerRole, CancellationToken ct)
    {
        var linkUrl = $"/approvals?tab=pending&type={type}&id={id}";
        if (reviewerRole is null or "AnyManager" or SystemRoles.CollegeAdmin)
            await NotificationService.SendToRoleAsync(db, SystemRoles.CollegeAdmin, title, content, linkUrl: linkUrl, cancellationToken: ct, category: NotificationCategory.Approval);
        if (reviewerRole is null or "AnyManager" or SystemRoles.AcademicAdmin)
            await NotificationService.SendToRoleAsync(db, SystemRoles.AcademicAdmin, title, content, linkUrl: linkUrl, cancellationToken: ct, category: NotificationCategory.Approval);
    }
    private async Task NotifyStudent(Guid sid, string title, string content, CancellationToken ct) { var uid = await db.Students.Where(s => s.Id == sid).Select(s => s.UserId).FirstOrDefaultAsync(ct); if (uid.HasValue) await NotificationService.SendAsync(db, uid.Value, title, content, "/approvals", ct, NotificationCategory.Approval); }
    private async Task NotifyCollege(GradeModification gm, CancellationToken ct) { await NotificationService.SendToRoleAsync(db, SystemRoles.CollegeAdmin, "成绩修改待审核", $"{gm.GradeRecord!.Student!.Name} — 《{gm.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name}》{gm.CurrentScore}→{gm.RequestedScore}", cancellationToken: ct, category: NotificationCategory.Grade); }
    private async Task NotifyRole(string role, string title, string content, CancellationToken ct) { await NotificationService.SendToRoleAsync(db, role, title, content, cancellationToken: ct, category: NotificationCategory.Approval); }

    private static string SSCLabel(StudentStatusChangeType t) => t switch { StudentStatusChangeType.Suspension => "休学", StudentStatusChangeType.Resumption => "复学", StudentStatusChangeType.Withdrawal => "退学", StudentStatusChangeType.Enlistment => "入伍保留学籍", StudentStatusChangeType.Demotion => "降级", StudentStatusChangeType.ClassTransfer => "转班", StudentStatusChangeType.MajorTransfer => "转专业", StudentStatusChangeType.DataCorrection => "档案纠错", _ => "异动" };
    private static string CALabel(CourseAdjustmentType t) => t switch { CourseAdjustmentType.Reschedule => "调课", CourseAdjustmentType.Cancel => "停课", CourseAdjustmentType.Makeup => "补课", CourseAdjustmentType.Substitute => "代课", _ => "调停课" };
    private ActionResult ConflictProblem(string d) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "Approvals.Errors.Title"),
        Detail = LocalizeApprovalMessage(d),
        Status = 409
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: LocalizeApprovalMessage(detail));

    private string LocalizeApprovalMessage(string detail) =>
        ApprovalsErrorKeys.TryGetValue(detail, out var key) ? SharedResourceText.Get(localizer, key) : detail;
}

public sealed record ApprovalItem(Guid Id, string Type, string Label, string Title, string Desc, DateTime Time, string College, string? Stage = null, Guid? SecondaryId = null, DateTime? DeadlineUtc = null, int[]? MissingHolidayYears = null);
public sealed class ApprovalReviewedItem
{
    public Guid Id { get; init; }
    public string Type { get; init; } = "";
    public string Title { get; init; } = "";
    public DateTime Time { get; init; }
    public string? Comment { get; init; }
    public bool? Approved { get; init; }
}
public sealed record ApprovalReviewedResult(IReadOnlyList<ApprovalReviewedItem> Items, int Total);
public sealed record ApprovalPendingResult(IReadOnlyCollection<ApprovalItem> Items, int Total, int Page, int PageSize, IReadOnlyDictionary<string, int> Counts, bool TimelinessEnabled = false);
public sealed record ApprovalRouteSettingRequest([Required] string ReviewerRole);
public sealed record ApprovalProgressStep(string Kind, DateTime Time, string? Comment);
public sealed record ApprovalProgressResponse(string Type, Guid Id, IReadOnlyList<ApprovalProgressStep> Steps, bool HistoryIncomplete = false);

internal static class ApprovalOrderingExtensions
{
    public static IQueryable<T> WhereApprovalBefore<T>(this IQueryable<T> source,
        System.Linq.Expressions.Expression<Func<T, DateTime>> selector, DateTime? cutoff)
    {
        if (!cutoff.HasValue) return source;
        var effectiveCutoff = cutoff.Value;
        System.Linq.Expressions.Expression<Func<DateTime>> boundary = () => effectiveCutoff;
        var body = System.Linq.Expressions.Expression.LessThanOrEqual(selector.Body, boundary.Body);
        return source.Where(System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(body, selector.Parameters));
    }

    public static IOrderedQueryable<T> OrderByApprovalTime<T>(this IQueryable<T> source,
        System.Linq.Expressions.Expression<Func<T, DateTime>> selector, bool oldestFirst) =>
        oldestFirst ? source.OrderBy(selector) : source.OrderByDescending(selector);

    public static IOrderedQueryable<T> OrderByApprovalTime<T>(this IQueryable<T> source,
        System.Linq.Expressions.Expression<Func<T, DateTime?>> selector, bool oldestFirst) =>
        oldestFirst ? source.OrderBy(selector) : source.OrderByDescending(selector);
}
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
