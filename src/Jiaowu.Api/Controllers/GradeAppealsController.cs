using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Approvals;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/grade-appeals")]
public sealed class GradeAppealsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IOptions<GradeAppealOptions> options,
    BrandingOptions? branding = null) : ControllerBase
{
    private const string Reviewers =
        SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," + SystemRoles.Teacher;

    [HttpGet("{id:guid}/form.docx")]
    public async Task<IActionResult> DownloadForm(Guid id, CancellationToken cancellationToken)
    {
        var current = currentUserDataScope.Current;
        var reviewer = current.IsInRole(SystemRoles.Teacher) || current.IsInRole(SystemRoles.SuperAdmin) ||
            current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        var reviewableIds = reviewer ? ScopedReviewQuery().Where(x => x.Id == id).Select(x => x.Id) : db.GradeAppeals.Where(x => false).Select(x => x.Id);
        var item = await db.GradeAppeals.AsNoTracking().Where(x => x.Id == id && (x.Student!.UserId == current.UserId || reviewableIds.Contains(x.Id)))
            .Select(x => new { x.Student!.Name, x.Student.StudentNumber, ClassName = x.Student.AdministrativeClass!.Name,
                Course = x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.Name, CourseCode = x.GradeRecord.GradeSheet.TeachingTask.Course.Code,
                x.GradeRecord.GradeSheet.TeachingTask.TaskNumber, x.Reason, x.Status, x.TeacherResponse, x.SubmittedAt, x.ReviewedAt, x.ReviewedByUserId, x.WithdrawnAt, x.GradeModificationId }).FirstOrDefaultAsync(cancellationToken);
        if (item is null) return NotFound();
        var reviewerName = item.ReviewedByUserId is null ? null : await db.Users.AsNoTracking().Where(x => x.Id == item.ReviewedByUserId).Select(x => x.DisplayName).FirstOrDefaultAsync(cancellationToken);
        var fields = new List<(string, string)> {
            ("申请编号", id.ToString()), ("姓名", item.Name), ("学号", item.StudentNumber), ("行政班", item.ClassName),
            ("课程", item.Course), ("课程编号", item.CourseCode), ("教学班编号", item.TaskNumber), ("申请理由", item.Reason),
            ("申请时间", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("当前状态", item.Status switch { GradeAppealStatus.Submitted => "待处理", GradeAppealStatus.Withdrawn => "已撤回", GradeAppealStatus.Rejected => "已驳回", GradeAppealStatus.ModificationPending => "成绩修改审核中", GradeAppealStatus.Resolved => "已完成", _ => "成绩修改已驳回" }),
            ("教师答复", item.TeacherResponse ?? ""), ("处理人", reviewerName ?? ""), ("处理时间", item.ReviewedAt is { } reviewed ? reviewed.ToString("yyyy-MM-dd HH:mm") + " UTC" : "")
        };
        if (item.WithdrawnAt is { } withdrawn) fields.Add(("撤回时间", withdrawn.ToString("yyyy-MM-dd HH:mm") + " UTC"));
        if (item.GradeModificationId is { } modificationId) fields.Add(("成绩修改编号", modificationId.ToString()));
        return File(ApprovalFormWordGenerator.Generate(branding?.InstitutionName ?? "", "成绩异议申请表", fields, DateTimeOffset.UtcNow,
                await ApprovalArchiveSettingsController.ReadAsync(db, "GradeAppeal", cancellationToken)),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "成绩异议申请表.docx");
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMine(CancellationToken cancellationToken)
    {
        var studentId = await CurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue) return ConflictProblem("当前账号未关联有效学生档案。");
        return Ok(await Project(db.GradeAppeals.AsNoTracking()
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.SubmittedAt))
            .ToListAsync(cancellationToken));
    }

    [HttpGet("review")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult<PagedResult<GradeAppealListItem>>> GetForReview(
        GradeAppealStatus? status = null,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        Guid? id = null)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem("page 必须大于 0，pageSize 必须在 1 到 100 之间。");
        var query = ScopedReviewQuery().AsNoTracking();
        if (id.HasValue) query = query.Where(x => x.Id == id.Value);
        if (status.HasValue) query = query.Where(x => x.Status == status);
        keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
        if (keyword is not null)
            query = query.Where(x => x.Student!.StudentNumber.Contains(keyword) ||
                x.Student.Name.Contains(keyword) ||
                x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.Code.Contains(keyword) ||
                x.GradeRecord.GradeSheet.TeachingTask.Course.Name.Contains(keyword));
        var total = await query.CountAsync(cancellationToken);
        var items = await Project(query
            .OrderByDescending(x => x.SubmittedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize))
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<GradeAppealListItem>(items, total, page, pageSize));
    }

    [HttpPost]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("GradeAppeal")]
    public async Task<ActionResult> Create(
        CreateGradeAppealRequest request,
        CancellationToken cancellationToken)
    {
        var studentId = await CurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue) return ConflictProblem("当前账号未关联有效学生档案。");
        var record = await db.GradeRecords
            .Include(x => x.GradeSheet).ThenInclude(x => x!.TeachingTask)
            .FirstOrDefaultAsync(x => x.Id == request.GradeRecordId && x.StudentId == studentId,
                cancellationToken);
        if (record is null) return NotFound();
        var sheet = record.GradeSheet!;
        var publishedAt = record.PublishedAt ?? sheet.PublishedAt;
        if (!publishedAt.HasValue) return ConflictProblem("只能对已正式发布的成绩提出异议。");
        if (sheet.TeachingTask!.Status == TeachingTaskStatus.Closed)
            return ConflictProblem("教学班已经归档结课，不能直接发起异议，请联系教务部门处理历史成绩。");
        var windowDays = await db.BusinessSettings.AsNoTracking().Where(x => x.Id == Jiaowu.Api.Infrastructure.Configuration.BusinessSettingsReader.SettingId)
            .Select(x => (int?)x.GradeAppealWindowDays).SingleOrDefaultAsync(cancellationToken) ?? options.Value.WindowDays;
        if (DateTime.UtcNow > publishedAt.Value.AddDays(windowDays))
            return ConflictProblem($"成绩异议期限为发布后 {windowDays} 天，当前已超过期限。");
        if (await db.GradeAppeals.AnyAsync(x => x.GradeRecordId == record.Id &&
            (x.Status == GradeAppealStatus.Submitted ||
             x.Status == GradeAppealStatus.ModificationPending), cancellationToken))
            return ConflictProblem("该成绩已有未完成的异议或修改流程。");

        var appeal = new GradeAppeal
        {
            GradeRecordId = record.Id,
            StudentId = studentId.Value,
            Reason = request.Reason.Trim()
        };
        db.GradeAppeals.Add(appeal);
        await db.SaveChangesAsync(cancellationToken);

        var teacherUserIds = await db.TeachingTaskTeachers.AsNoTracking()
            .Where(x => x.TeachingTaskId == sheet.TeachingTaskId && x.Teacher!.UserId != null)
            .Select(x => x.Teacher!.UserId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        await NotificationService.SendToUserIdsAsync(db, teacherUserIds,
            "学生提交成绩异议", "有学生对已发布成绩提出异议，请在成绩管理中处理。",
            $"/grades?appealId={appeal.Id}", cancellationToken, NotificationCategory.Grade);
        return Created(string.Empty, new { appeal.Id });
    }

    [HttpPost("{id:guid}/withdraw")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Withdraw(Guid id, CancellationToken cancellationToken)
    {
        var studentId = await CurrentStudentIdAsync(cancellationToken);
        var appeal = await db.GradeAppeals.FirstOrDefaultAsync(
            x => x.Id == id && x.StudentId == studentId, cancellationToken);
        if (appeal is null) return NotFound();
        if (appeal.Status != GradeAppealStatus.Submitted)
            return ConflictProblem("只有尚未处理的异议可以撤回。");
        appeal.Status = GradeAppealStatus.Withdrawn;
        appeal.WithdrawnAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/review")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Review(
        Guid id,
        ReviewGradeAppealRequest request,
        CancellationToken cancellationToken)
    {
        var appeal = await ScopedReviewQuery()
            .Include(x => x.Student)
            .Include(x => x.GradeRecord).ThenInclude(x => x!.GradeSheet)
            .ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (appeal is null) return NotFound();
        if (appeal.Status != GradeAppealStatus.Submitted)
            return ConflictProblem("该成绩异议已经处理。");
        if (appeal.GradeRecord!.GradeSheet!.TeachingTask!.Status == TeachingTaskStatus.Closed)
            return ConflictProblem("教学班已经归档结课，不能写入历史成绩。");

        appeal.TeacherResponse = request.Response.Trim();
        appeal.ReviewedAt = DateTime.UtcNow;
        appeal.ReviewedByUserId = currentUserDataScope.Current.UserId;
        if (!request.Accepted)
        {
            appeal.Status = GradeAppealStatus.Rejected;
        }
        else
        {
            var sheet = appeal.GradeRecord.GradeSheet;
            if (sheet.EvaluationMethod == GradeEvaluationMethod.Percentage)
            {
                if (request.RequestedScore is < 0 or > 100)
                    return ValidationProblem("认可百分制成绩异议时，调整后成绩必须在 0 到 100 之间。");
            }
            else if (!request.RequestedResult.HasValue ||
                     !GradeCalculator.IsResultValid(sheet.EvaluationMethod, request.RequestedResult))
            {
                return ValidationProblem("认可等级制或通过/不通过制异议时，必须填写有效的调整后评价。");
            }

            var modification = new GradeModification
            {
                GradeRecordId = appeal.GradeRecordId,
                CurrentScore = appeal.GradeRecord.TotalScore ?? 0,
                RequestedScore = request.RequestedScore ?? appeal.GradeRecord.TotalScore ?? 0,
                CurrentResult = appeal.GradeRecord.Result,
                RequestedResult = request.RequestedResult,
                Reason = $"学生成绩异议：{appeal.Reason}\n教师处理意见：{appeal.TeacherResponse}",
                ApplicantUserId = currentUserDataScope.Current.UserId
            };
            db.GradeModifications.Add(modification);
            appeal.GradeModification = modification;
            appeal.Status = GradeAppealStatus.ModificationPending;
        }

        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeAppeal", ApprovalId = appeal.Id, ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = appeal.ReviewedAt.Value, Approved = request.Accepted, Comment = appeal.TeacherResponse });
        await db.SaveChangesAsync(cancellationToken);
        if (appeal.Status == GradeAppealStatus.ModificationPending)
        {
            await NotificationService.SendToRoleAsync(db, SystemRoles.CollegeAdmin,
                "成绩异议转修改待审核", $"{appeal.Student!.Name}的成绩异议已由教师认可，请审核成绩修改。",
                linkUrl: $"/approvals?tab=pending&type=GradeModification&id={appeal.GradeModificationId}",
                cancellationToken: cancellationToken,
                category: NotificationCategory.Grade);
        }
        await NotifyStudentAsync(appeal, cancellationToken);
        return NoContent();
    }

    private IQueryable<GradeAppeal> ScopedReviewQuery()
    {
        var query = db.GradeAppeals.AsQueryable();
        var current = currentUserDataScope.Current;
        if (current.Roles.Contains(SystemRoles.Teacher) &&
            !current.Roles.Any(x => x is SystemRoles.SuperAdmin or SystemRoles.AcademicAdmin or SystemRoles.CollegeAdmin))
            return query.Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Teachers
                .Any(t => t.Teacher!.UserId == current.UserId));
        if (current.Scope == DataScope.College && current.RestrictedCollegeId.HasValue)
            return query.Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId ==
                current.RestrictedCollegeId.Value);
        return current.Scope == DataScope.All ? query : query.Where(_ => false);
    }

    private async Task<Guid?> CurrentStudentIdAsync(CancellationToken cancellationToken) =>
        await db.Students.AsNoTracking()
            .Where(x => x.UserId == currentUserDataScope.Current.UserId)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task NotifyStudentAsync(GradeAppeal appeal, CancellationToken cancellationToken)
    {
        var userId = await db.Students.AsNoTracking().Where(x => x.Id == appeal.StudentId)
            .Select(x => x.UserId).FirstOrDefaultAsync(cancellationToken);
        if (!userId.HasValue) return;
        var title = appeal.Status == GradeAppealStatus.Rejected ? "成绩异议处理完成" : "成绩异议已转入修改审批";
        await NotificationService.SendAsync(db, userId.Value, title, appeal.TeacherResponse ?? string.Empty,
            "/grades", cancellationToken, NotificationCategory.Grade);
    }

    private static IQueryable<GradeAppealListItem> Project(IQueryable<GradeAppeal> query) =>
        query.Select(x => new GradeAppealListItem(
            x.Id, x.GradeRecordId, x.StudentId, x.Student!.StudentNumber, x.Student.Name,
            x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.Code,
            x.GradeRecord.GradeSheet.TeachingTask.Course.Name,
            x.GradeRecord.GradeSheet.EvaluationMethod, x.GradeRecord.TotalScore,
            x.GradeRecord.Result, x.Reason, x.Status, x.TeacherResponse,
            x.SubmittedAt, x.ReviewedAt, x.GradeModificationId,
            x.GradeModification != null ? x.GradeModification.Status : null));

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = "无法完成成绩异议操作",
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });
}

public sealed class GradeAppealOptions
{
    public const string SectionName = "GradeAppeals";
    public int WindowDays { get; set; } = 14;
}

public sealed record CreateGradeAppealRequest(
    Guid GradeRecordId,
    [Required, MinLength(10), MaxLength(1000)] string Reason);

public sealed record ReviewGradeAppealRequest(
    bool Accepted,
    [Required, MaxLength(1000)] string Response,
    decimal? RequestedScore,
    GradeResult? RequestedResult);

public sealed record GradeAppealListItem(
    Guid Id,
    Guid GradeRecordId,
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string CourseCode,
    string CourseName,
    GradeEvaluationMethod EvaluationMethod,
    decimal? CurrentScore,
    GradeResult? CurrentResult,
    string Reason,
    GradeAppealStatus Status,
    string? TeacherResponse,
    DateTime SubmittedAt,
    DateTime? ReviewedAt,
    Guid? GradeModificationId,
    GradeModificationStatus? ModificationStatus);
