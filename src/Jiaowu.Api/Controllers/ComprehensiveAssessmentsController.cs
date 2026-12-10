using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/comprehensive-assessments")]
public sealed class ComprehensiveAssessmentsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private static readonly IReadOnlyDictionary<string, string> AssessmentErrorKeys = new Dictionary<string, string>
    {
        ["只有草稿方案可以发布。"] = "Assessments.Scheme.DraftCanPublish",
        ["已发布方案不能原地修改，请新建版本。"] = "Assessments.Scheme.PublishedCreateVersion",
        ["只有草稿方案可以删除，已发布方案必须保留历史版本。"] = "Assessments.Scheme.DraftCanDelete",
        ["该方案已被测评批次引用，不能删除。"] = "Assessments.Scheme.InUseCannotDelete",
        ["只能使用已发布的测评方案。"] = "Assessments.Scheme.MustBePublished",
        ["批次学院必须与方案适用学院一致。"] = "Assessments.Batch.CollegeMustMatchScheme",
        ["学期不存在。"] = "Assessments.Term.NotFound",
        ["维度锁定计划包含重复或不属于当前方案的维度。"] = "Assessments.LockPlan.InvalidDimensions",
        ["批次状态不能按该路径变更。"] = "Assessments.Batch.InvalidTransition",
        ["同一维度只能配置一个锁定时间。"] = "Assessments.LockPlan.OneTimePerDimension",
        ["计划发布后只能调整尚未到达的未来时间节点。"] = "Assessments.Schedule.FutureNodesOnly",
        ["锁定计划中包含不属于当前批次的维度。"] = "Assessments.LockPlan.DimensionOutsideBatch",
        ["计划发布后只能调整未来的维度锁定时间。"] = "Assessments.LockPlan.FutureLocksOnly",
        ["请先发布学期测评计划并启用实时测算。"] = "Assessments.LiveCalculation.PublishPlanFirst",
        ["正式结果正在计算，不能同时刷新实时测算。"] = "Assessments.LiveCalculation.OfficialCalculationInProgress",
        ["实时测算任务正在执行。"] = "Assessments.LiveCalculation.AlreadyRunning",
        ["请先结束采集并进入审核阶段。"] = "Assessments.Review.EndCollectionFirst",
        ["该批次正在后台计算。"] = "Assessments.Batch.CalculationInProgress",
        ["实时测算正在执行，请稍后再生成正式结果。"] = "Assessments.OfficialResults.WaitForLiveCalculation",
        ["所有测评维度锁定后才能生成正式结果。"] = "Assessments.OfficialResults.LockAllDimensions",
        ["请先发布学期测评计划。"] = "Assessments.LockDimension.PublishPlanFirst",
        ["正式结果正在计算，不能锁定维度。"] = "Assessments.LockDimension.OfficialCalculationInProgress",
        ["请先完成一次实时测算，再锁定维度。"] = "Assessments.LockDimension.CalculateFirst",
        ["该维度不属于当前批次方案。"] = "Assessments.Dimension.NotInBatchScheme",
        ["该维度已经锁定或正在锁定。"] = "Assessments.Dimension.AlreadyLocked",
        ["当前实时测算没有可锁定的数据。"] = "Assessments.Dimension.NoLiveDataToLock",
        ["正式结果正在计算，不能解锁维度。"] = "Assessments.Unlock.OfficialCalculationInProgress",
        ["该维度当前没有锁定。"] = "Assessments.Dimension.NotLocked",
        ["测评结果尚未计算完成。"] = "Assessments.Results.CalculationIncomplete",
        ["当前批次不能进入公示。"] = "Assessments.PublicReview.BatchCannotEnter",
        ["批次尚未进入公示。"] = "Assessments.PublicReview.NotStarted",
        ["结果需要重新计算并再次公示后才能正式发布。"] = "Assessments.Publish.RecalculateAndRepublish",
        ["公示期尚未结束。如确需提前发布，必须明确确认强制发布。"] = "Assessments.Publish.ConfirmEarlyPublication",
        ["仍有待处理申诉，不能正式发布。"] = "Assessments.Publish.AppealsPending",
        ["存在本轮公示期间支持的申诉，请修正数据、重新计算并再次公示。"] = "Assessments.Publish.AcceptedAppealsRequireRepublish",
        ["批次或加分规则无效。"] = "Assessments.Declaration.InvalidBatchOrRule",
        ["当前批次不在材料申报时间内。"] = "Assessments.Declaration.WindowClosed",
        ["同一批次中已存在相同项目、规则和日期的申报材料。"] = "Assessments.Declaration.Duplicate",
        ["只有采集期内的草稿或已驳回材料可以修改。"] = "Assessments.Declaration.EditableOnlyDuringCollection",
        ["不能将材料移动到其他测评批次。"] = "Assessments.Declaration.CannotMoveBetweenBatches",
        ["加分规则无效。"] = "Assessments.Declaration.InvalidRule",
        ["只有采集期内的草稿可以删除。"] = "Assessments.Declaration.DeleteDraftDuringCollection",
        ["只有采集期内尚未审核的材料可以撤回。"] = "Assessments.Declaration.WithdrawUnreviewedDuringCollection",
        ["该材料当前不能提交。"] = "Assessments.Declaration.CannotSubmit",
        ["材料不在辅导员初审阶段。"] = "Assessments.Declaration.NotInCounselorReview",
        ["驳回时必须填写审核意见。"] = "Assessments.Review.CommentRequired",
        ["材料不在学院复核阶段。"] = "Assessments.Declaration.NotInCollegeReview",
        ["复核分值不能超过所属维度满分的绝对值。"] = "Assessments.Review.ScoreExceedsDimensionMaximum",
        ["当前不在结果公示申诉期。"] = "Assessments.Appeal.WindowClosed",
        ["申诉明细不属于当前学生的本批次结果。"] = "Assessments.Appeal.DetailNotOwned",
        ["该批次已有待处理申诉。"] = "Assessments.Appeal.AlreadyPending",
        ["申诉已经处理。"] = "Assessments.Appeal.AlreadyReviewed",
        ["方案名称不能为空。"] = "Assessments.Scheme.NameRequired",
        ["方案版本必须大于 0。"] = "Assessments.Scheme.VersionPositive",
        ["公示天数必须为 1 至 30 天。"] = "Assessments.Scheme.PublicityDaysRange",
        ["至少需要一个测评维度。"] = "Assessments.Scheme.DimensionRequired",
        ["维度权重之和必须为 100%。"] = "Assessments.Scheme.WeightsTotal100",
        ["维度编码、名称、权重或满分设置无效。"] = "Assessments.Scheme.InvalidDimension",
        ["维度编码不能重复。"] = "Assessments.Scheme.DuplicateDimensionCode",
        ["每条加扣分规则都必须关联有效的材料申报维度，并填写类别和级别。"] = "Assessments.Scheme.InvalidRule",
        ["项目名称不能为空。"] = "Assessments.Declaration.TitleRequired",
        ["发生日期不能为空。"] = "Assessments.Declaration.DateRequired",
        ["证明说明和证明链接至少填写一项。"] = "Assessments.Declaration.EvidenceRequired",
        ["证明链接必须是有效的 HTTP 或 HTTPS 地址。"] = "Assessments.Declaration.EvidenceUrlInvalid",
        ["同一类时间节点只能配置一次。"] = "Assessments.Schedule.DuplicateNodeType",
        ["时间节点必须按测评流程的先后顺序配置。"] = "Assessments.Schedule.InvalidOrder",
    };

    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.StudentAffairsAdmin;
    private const string SchemeEditors = Managers + "," + SystemRoles.CollegeAdmin;
    private const string Reviewers = SchemeEditors + "," + SystemRoles.Counselor;
    private const string Readers = Reviewers + "," + SystemRoles.Leader;

    private CurrentUserScope AssessmentScope
    {
        get
        {
            var current = currentUserDataScope.Current;
            return current.IsInRole(SystemRoles.StudentAffairsAdmin) ? current with { Scope = DataScope.All } : current;
        }
    }

    [HttpGet("schemes")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> GetSchemes(CancellationToken token)
    {
        var query = db.ComprehensiveAssessmentSchemes.AsNoTracking();
        var collegeId = RestrictedCollegeId();
        if (collegeId.HasValue) query = query.Where(x => x.CollegeId == collegeId ||
            x.CollegeId == null && x.Status == ComprehensiveAssessmentSchemeStatus.Published);
        return Ok(await query.OrderByDescending(x => x.CreatedAt).Select(x => new
        {
            x.Id,
            x.Name,
            x.Version,
            x.CollegeId,
            CollegeName = x.College != null ? x.College.Name : "全校",
            x.Status,
            x.RankingScope,
            x.PublicityDays,
            x.Notes,
            x.PublishedAt,
            Dimensions = x.Dimensions.OrderBy(d => d.SortOrder).Select(d => new
            { d.Id, d.Code, d.Name, d.SourceType, d.Weight, d.MaxScore, d.IsRequired, d.SortOrder }),
            Rules = x.Rules.OrderBy(r => r.SortOrder).Select(r => new
            { r.Id, r.ComprehensiveAssessmentDimensionId, r.Category, r.Level, r.Score, r.CategoryCap, r.SortOrder })
        }).ToListAsync(token));
    }

    [HttpPost("schemes")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> CreateScheme(ComprehensiveAssessmentSchemeRequest request, CancellationToken token)
    {
        var error = ValidateScheme(request);
        if (error is not null) return ValidationProblem(error);
        var collegeId = AssessmentScope.Scope == DataScope.College
            ? AssessmentScope.CollegeId : request.CollegeId;
        if (AssessmentScope.Scope == DataScope.College && !collegeId.HasValue)
            return Forbid();

        var scheme = new ComprehensiveAssessmentScheme
        {
            Name = request.Name.Trim(),
            Version = request.Version,
            CollegeId = collegeId,
            RankingScope = request.RankingScope,
            PublicityDays = request.PublicityDays,
            Notes = request.Notes?.Trim(),
            CreatedByUserId = AssessmentScope.UserId
        };
        foreach (var input in request.Dimensions.OrderBy(x => x.SortOrder))
            scheme.Dimensions.Add(new ComprehensiveAssessmentDimension
            {
                Code = input.Code.Trim(),
                Name = input.Name.Trim(),
                SourceType = input.SourceType,
                Weight = input.Weight,
                MaxScore = input.MaxScore,
                SortOrder = input.SortOrder,
                IsRequired = input.IsRequired,
                SettingsJson = input.SettingsJson
            });
        foreach (var input in request.Rules.OrderBy(x => x.SortOrder))
        {
            var dimension = scheme.Dimensions.FirstOrDefault(x => x.Code.Equals(input.DimensionCode.Trim(), StringComparison.OrdinalIgnoreCase));
            if (dimension is null || dimension.SourceType != ComprehensiveAssessmentSourceType.Declaration)
                return ValidationProblem(SharedResourceText.Get(localizer, "Assessments.Rule.MissingDeclarationDimension", input.Category, input.Level));
            scheme.Rules.Add(new ComprehensiveAssessmentRule
            {
                Dimension = dimension,
                Category = input.Category.Trim(),
                Level = input.Level.Trim(),
                Score = input.Score,
                CategoryCap = input.CategoryCap,
                SortOrder = input.SortOrder
            });
        }
        db.ComprehensiveAssessmentSchemes.Add(scheme);
        await db.SaveChangesAsync(token);
        return Created(string.Empty, new { scheme.Id });
    }

    [HttpPost("schemes/{id:guid}/publish")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> PublishScheme(Guid id, CancellationToken token)
    {
        var scheme = await EditableSchemes().FirstOrDefaultAsync(x => x.Id == id, token);
        if (scheme is null) return NotFound();
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Draft) return ConflictProblem(SharedResourceText.Get("Assessments.Scheme.DraftCanPublish"));
        scheme.Status = ComprehensiveAssessmentSchemeStatus.Published;
        scheme.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPut("schemes/{id:guid}")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> UpdateScheme(Guid id, ComprehensiveAssessmentSchemeRequest request, CancellationToken token)
    {
        var error = ValidateScheme(request);
        if (error is not null) return ValidationProblem(error);
        var scheme = await EditableSchemes().Include(x => x.Dimensions).Include(x => x.Rules)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (scheme is null) return NotFound();
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Draft) return ConflictProblem(SharedResourceText.Get("Assessments.Scheme.PublishedCreateVersion"));

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        db.ComprehensiveAssessmentRules.RemoveRange(scheme.Rules);
        db.ComprehensiveAssessmentDimensions.RemoveRange(scheme.Dimensions);
        await db.SaveChangesAsync(token);
        scheme.Rules.Clear();
        scheme.Dimensions.Clear();
        scheme.Name = request.Name.Trim(); scheme.Version = request.Version;
        scheme.RankingScope = request.RankingScope; scheme.PublicityDays = request.PublicityDays;
        scheme.Notes = request.Notes?.Trim();
        if (AssessmentScope.Scope != DataScope.College) scheme.CollegeId = request.CollegeId;
        var dimensionsByCode = new Dictionary<string, ComprehensiveAssessmentDimension>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in request.Dimensions.OrderBy(x => x.SortOrder))
        {
            var dimension = new ComprehensiveAssessmentDimension
            {
                ComprehensiveAssessmentSchemeId = scheme.Id,
                Scheme = scheme,
                Code = input.Code.Trim(),
                Name = input.Name.Trim(),
                SourceType = input.SourceType,
                Weight = input.Weight,
                MaxScore = input.MaxScore,
                SortOrder = input.SortOrder,
                IsRequired = input.IsRequired,
                SettingsJson = input.SettingsJson
            };
            db.ComprehensiveAssessmentDimensions.Add(dimension);
            dimensionsByCode.Add(dimension.Code, dimension);
        }
        foreach (var input in request.Rules.OrderBy(x => x.SortOrder))
        {
            dimensionsByCode.TryGetValue(input.DimensionCode.Trim(), out var dimension);
            if (dimension is null || dimension.SourceType != ComprehensiveAssessmentSourceType.Declaration)
                return ValidationProblem(SharedResourceText.Get(localizer, "Assessments.Rule.MissingDeclarationDimension", input.Category, input.Level));
            var rule = new ComprehensiveAssessmentRule
            {
                ComprehensiveAssessmentSchemeId = scheme.Id,
                Scheme = scheme,
                ComprehensiveAssessmentDimensionId = dimension.Id,
                Dimension = dimension,
                Category = input.Category.Trim(),
                Level = input.Level.Trim(),
                Score = input.Score,
                CategoryCap = input.CategoryCap,
                SortOrder = input.SortOrder
            };
            db.ComprehensiveAssessmentRules.Add(rule);
        }
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return NoContent();
    }

    [HttpDelete("schemes/{id:guid}")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> DeleteScheme(Guid id, CancellationToken token)
    {
        var scheme = await EditableSchemes().FirstOrDefaultAsync(x => x.Id == id, token);
        if (scheme is null) return NotFound();
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("Assessments.Scheme.DraftCanDelete"));
        if (await db.ComprehensiveAssessmentBatches.AnyAsync(x => x.ComprehensiveAssessmentSchemeId == id, token))
            return ConflictProblem(SharedResourceText.Get("Assessments.Scheme.InUseCannotDelete"));

        db.ComprehensiveAssessmentSchemes.Remove(scheme);
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpGet("batches")]
    [Authorize(Roles = Readers + "," + SystemRoles.Student)]
    public async Task<ActionResult> GetBatches(CancellationToken token)
    {
        var studentId = AssessmentScope.Scope == DataScope.Self ? await CurrentStudentIdAsync(token) : null;
        var query = db.ComprehensiveAssessmentBatches.AsNoTracking();
        if (studentId.HasValue)
        {
            var collegeId = await db.Students.Where(x => x.Id == studentId).Select(x => x.AdministrativeClass!.Major!.CollegeId).FirstAsync(token);
            query = query.Where(x => (x.CollegeId == null || x.CollegeId == collegeId) &&
                (x.Status == ComprehensiveAssessmentBatchStatus.Collecting ||
                 x.Status == ComprehensiveAssessmentBatchStatus.Publicizing ||
                 x.Status == ComprehensiveAssessmentBatchStatus.Published));
        }
        else query = ApplyBatchScope(query);
        return Ok(await query.OrderByDescending(x => x.CreatedAt).Select(x => new
        {
            x.Id,
            x.Name,
            x.AcademicYear,
            x.AcademicTermId,
            TermName = x.AcademicTerm != null ? x.AcademicTerm.Name : null,
            x.CollegeId,
            CollegeName = x.College != null ? x.College.Name : "全校",
            x.Status,
            x.CalculationStatus,
            x.CalculationError,
            x.CalculatedAt,
            x.PublicityStartsAt,
            x.PublicityEndsAt,
            x.PublishedAt,
            x.PublicationCount,
            x.Notes,
            x.PlanPublishedAt,
            x.LiveEstimationEnabled,
            x.LiveCalculationStatus,
            x.LiveCalculationError,
            x.LiveCalculatedAt,
            SchemeName = x.Scheme!.Name,
            SchemeVersion = x.Scheme.Version,
            ResultCount = x.Results.Count,
            DeclarationCount = x.Declarations.Count,
            PendingDeclarationCount = x.Declarations.Count(d =>
                d.Status == ComprehensiveAssessmentDeclarationStatus.Submitted ||
                d.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved),
            PendingAppealCount = db.ComprehensiveAssessmentAppeals.Count(a =>
                a.ComprehensiveAssessmentBatchId == x.Id &&
                a.Status == ComprehensiveAssessmentAppealStatus.Submitted),
            AcceptedAppealCount = db.ComprehensiveAssessmentAppeals.Count(a =>
                a.ComprehensiveAssessmentBatchId == x.Id &&
                a.Status == ComprehensiveAssessmentAppealStatus.Approved),
            Dimensions = x.Scheme.Dimensions.OrderBy(d => d.SortOrder).Select(d => new
            { d.Id, d.Name, d.SourceType, d.Weight, d.MaxScore, d.IsRequired }),
            ScheduleNodes = x.ScheduleNodes.OrderBy(n => n.ScheduledAt).Select(n => new
            { n.Id, n.NodeType, n.ScheduledAt, n.ExecutionMode, n.Status, n.CompletedAt, n.Note }),
            DimensionLocks = x.DimensionLocks.OrderBy(l => l.Dimension!.SortOrder).Select(l => new
            {
                l.Id,
                l.ComprehensiveAssessmentDimensionId,
                DimensionName = l.Dimension!.Name,
                l.Dimension.SourceType,
                l.Dimension.IsRequired,
                l.Status,
                l.PlannedLockAt,
                l.DataCutoffAt,
                l.LockedAt,
                l.Version,
                l.StudentCount,
                l.MissingCount,
                l.ExemptCount,
                l.LastError,
                l.UnlockReason
            }),
            Rules = x.Scheme.Rules.OrderBy(r => r.SortOrder).Select(r => new
            {
                r.Id,
                r.ComprehensiveAssessmentDimensionId,
                DimensionName = r.Dimension!.Name,
                r.Category,
                r.Level,
                r.Score,
                r.CategoryCap
            })
        }).ToListAsync(token));
    }

    [HttpPost("batches")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> CreateBatch(ComprehensiveAssessmentBatchRequest request, CancellationToken token)
    {
        var scheme = await ScopedSchemes().AsNoTracking().Include(x => x.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == request.SchemeId, token);
        if (scheme is null) return NotFound(SharedResourceText.Get("ComprehensiveAssessments.Messages.PlanUnavailable"));
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Published) return ConflictProblem(SharedResourceText.Get("Assessments.Scheme.MustBePublished"));
        var collegeId = AssessmentScope.Scope == DataScope.College
            ? AssessmentScope.CollegeId : request.CollegeId ?? scheme.CollegeId;
        if (scheme.CollegeId.HasValue && collegeId != scheme.CollegeId) return ValidationProblem(SharedResourceText.Get("Assessments.Batch.CollegeMustMatchScheme"));
        if (request.AcademicTermId.HasValue && !await db.AcademicTerms.AnyAsync(x => x.Id == request.AcademicTermId, token))
            return ValidationProblem(SharedResourceText.Get("Assessments.Term.NotFound"));
        var scheduleError = ValidateSchedule(request.ScheduleNodes ?? []);
        if (scheduleError is not null) return ValidationProblem(scheduleError);
        if (request.DimensionLocks?.GroupBy(x => x.DimensionId).Any(x => x.Count() > 1) == true ||
            request.DimensionLocks?.Any(x => scheme.Dimensions.All(d => d.Id != x.DimensionId)) == true)
            return ValidationProblem(SharedResourceText.Get("Assessments.LockPlan.InvalidDimensions"));
        var batch = new ComprehensiveAssessmentBatch
        {
            ComprehensiveAssessmentSchemeId = scheme.Id,
            Name = request.Name.Trim(),
            AcademicYear = request.AcademicYear.Trim(),
            AcademicTermId = request.AcademicTermId,
            CollegeId = collegeId,
            Notes = request.Notes?.Trim(),
            CreatedByUserId = AssessmentScope.UserId,
            LiveEstimationEnabled = request.LiveEstimationEnabled
        };
        foreach (var node in request.ScheduleNodes ?? [])
        {
            if (batch.ScheduleNodes.Any(x => x.NodeType == node.NodeType))
                return ValidationProblem(SharedResourceText.Get(localizer, "Assessments.Schedule.DuplicateNodeType", node.NodeType));
            batch.ScheduleNodes.Add(new ComprehensiveAssessmentScheduleNode
            {
                NodeType = node.NodeType,
                ScheduledAt = node.ScheduledAt.UtcDateTime,
                ExecutionMode = node.ExecutionMode,
                Note = node.Note?.Trim()
            });
        }
        foreach (var dimension in scheme.Dimensions.OrderBy(x => x.SortOrder))
        {
            var plan = request.DimensionLocks?.FirstOrDefault(x => x.DimensionId == dimension.Id);
            batch.DimensionLocks.Add(new ComprehensiveAssessmentDimensionLock
            {
                ComprehensiveAssessmentDimensionId = dimension.Id,
                PlannedLockAt = plan?.PlannedLockAt?.UtcDateTime
            });
        }
        db.ComprehensiveAssessmentBatches.Add(batch);
        await db.SaveChangesAsync(token);
        return Created(string.Empty, new { batch.Id });
    }

    [HttpPost("batches/{id:guid}/status")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> ChangeBatchStatus(Guid id, ChangeAssessmentBatchStatusRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        var allowed = batch.Status switch
        {
            ComprehensiveAssessmentBatchStatus.Draft => request.Status == ComprehensiveAssessmentBatchStatus.Collecting,
            ComprehensiveAssessmentBatchStatus.Collecting => request.Status == ComprehensiveAssessmentBatchStatus.Reviewing,
            _ => false
        };
        if (!allowed) return ConflictProblem(SharedResourceText.Get("Assessments.Batch.InvalidTransition"));
        batch.Status = request.Status;
        if (request.Status == ComprehensiveAssessmentBatchStatus.Collecting)
        {
            batch.PlanPublishedAt ??= DateTime.UtcNow;
            var planNode = await db.ComprehensiveAssessmentScheduleNodes.FirstOrDefaultAsync(x =>
                x.ComprehensiveAssessmentBatchId == id &&
                x.NodeType == ComprehensiveAssessmentScheduleNodeType.PlanPublish, token);
            if (planNode is not null)
            {
                planNode.Status = ComprehensiveAssessmentScheduleNodeStatus.Completed;
                planNode.CompletedAt = DateTime.UtcNow;
                planNode.CompletedByUserId = AssessmentScope.UserId;
            }
            if (batch.LiveEstimationEnabled)
            {
                batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Live;
                batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
                await QueueAssessmentJobAsync(batch.Id, token);
            }
        }
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPut("batches/{id:guid}/schedule")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> UpdateSchedule(Guid id, ComprehensiveAssessmentScheduleRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().Include(x => x.ScheduleNodes).Include(x => x.DimensionLocks)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        var scheduleError = ValidateSchedule(request.Nodes);
        if (scheduleError is not null) return ValidationProblem(scheduleError);
        if (request.DimensionLocks.GroupBy(x => x.DimensionId).Any(x => x.Count() > 1))
            return ValidationProblem(SharedResourceText.Get("Assessments.LockPlan.OneTimePerDimension"));
        var now = DateTime.UtcNow;
        foreach (var input in request.Nodes)
        {
            var node = batch.ScheduleNodes.FirstOrDefault(x => x.NodeType == input.NodeType);
            if (node is not null && node.Status == ComprehensiveAssessmentScheduleNodeStatus.Completed)
                continue;
            if (batch.PlanPublishedAt.HasValue && input.ScheduledAt.UtcDateTime <= now &&
                (node is null || node.ScheduledAt != input.ScheduledAt.UtcDateTime))
                return ConflictProblem(SharedResourceText.Get("Assessments.Schedule.FutureNodesOnly"));
            if (node is null)
            {
                node = new ComprehensiveAssessmentScheduleNode
                {
                    ComprehensiveAssessmentBatchId = batch.Id,
                    NodeType = input.NodeType,
                    ScheduledAt = input.ScheduledAt.UtcDateTime
                };
                db.ComprehensiveAssessmentScheduleNodes.Add(node);
            }
            node.ScheduledAt = input.ScheduledAt.UtcDateTime;
            node.ExecutionMode = input.ExecutionMode;
            node.Note = input.Note?.Trim();
        }
        foreach (var input in request.DimensionLocks)
        {
            var item = batch.DimensionLocks.FirstOrDefault(x => x.ComprehensiveAssessmentDimensionId == input.DimensionId);
            if (item is null) return ValidationProblem(SharedResourceText.Get("Assessments.LockPlan.DimensionOutsideBatch"));
            if (item.Status == ComprehensiveAssessmentDimensionLockStatus.Locked) continue;
            if (batch.PlanPublishedAt.HasValue && input.PlannedLockAt?.UtcDateTime <= now &&
                item.PlannedLockAt != input.PlannedLockAt?.UtcDateTime)
                return ConflictProblem(SharedResourceText.Get("Assessments.LockPlan.FutureLocksOnly"));
            item.PlannedLockAt = input.PlannedLockAt?.UtcDateTime;
        }
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("batches/{id:guid}/calculate-live")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> QueueLiveCalculation(Guid id, CancellationToken token)
    {
        var batch = await EditableBatches().FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        if (!batch.PlanPublishedAt.HasValue || !batch.LiveEstimationEnabled)
            return ConflictProblem(SharedResourceText.Get("Assessments.LiveCalculation.PublishPlanFirst"));
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return ConflictProblem(SharedResourceText.Get("Assessments.LiveCalculation.OfficialCalculationInProgress"));
        if (batch.LiveCalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return ConflictProblem(SharedResourceText.Get("Assessments.LiveCalculation.AlreadyRunning"));
        batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Live;
        batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
        batch.LiveCalculationError = null;
        await QueueAssessmentJobAsync(batch.Id, token);
        await db.SaveChangesAsync(token);
        return Accepted(new { batch.Id, batch.LiveCalculationStatus });
    }

    [HttpPost("batches/{id:guid}/calculate")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> QueueCalculation(Guid id, CancellationToken token)
    {
        var batch = await EditableBatches().FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        if (batch.Status is ComprehensiveAssessmentBatchStatus.Draft or ComprehensiveAssessmentBatchStatus.Collecting)
            return ConflictProblem(SharedResourceText.Get("Assessments.Review.EndCollectionFirst"));
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return ConflictProblem(SharedResourceText.Get("Assessments.Batch.CalculationInProgress"));
        if (batch.LiveCalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return ConflictProblem(SharedResourceText.Get("Assessments.OfficialResults.WaitForLiveCalculation"));
        if (batch.PlanPublishedAt.HasValue)
        {
            var allDimensionIds = await db.ComprehensiveAssessmentDimensions.AsNoTracking()
                .Where(x => x.ComprehensiveAssessmentSchemeId == batch.ComprehensiveAssessmentSchemeId)
                .Select(x => x.Id).ToListAsync(token);
            var lockedDimensionIds = await db.ComprehensiveAssessmentDimensionLocks.AsNoTracking()
                .Where(x => x.ComprehensiveAssessmentBatchId == id && x.Status == ComprehensiveAssessmentDimensionLockStatus.Locked)
                .Select(x => x.ComprehensiveAssessmentDimensionId).ToListAsync(token);
            if (allDimensionIds.Except(lockedDimensionIds).Any())
                return ConflictProblem(SharedResourceText.Get("Assessments.OfficialResults.LockAllDimensions"));
        }
        batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Final;
        batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
        batch.CalculationError = null;
        await QueueAssessmentJobAsync(id, token);
        await db.SaveChangesAsync(token);
        return Accepted(new { batch.Id, batch.CalculationStatus });
    }

    [HttpPost("batches/{id:guid}/dimensions/{dimensionId:guid}/lock")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> LockDimension(
        Guid id, Guid dimensionId, LockAssessmentDimensionRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().Include(x => x.Scheme).ThenInclude(x => x!.Dimensions)
            .Include(x => x.DimensionLocks)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        if (!batch.PlanPublishedAt.HasValue)
            return ConflictProblem(SharedResourceText.Get("Assessments.LockDimension.PublishPlanFirst"));
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return ConflictProblem(SharedResourceText.Get("Assessments.LockDimension.OfficialCalculationInProgress"));
        if (batch.LiveCalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
            return ConflictProblem(SharedResourceText.Get("Assessments.LockDimension.CalculateFirst"));
        if (!batch.Scheme!.Dimensions.Any(x => x.Id == dimensionId))
            return ValidationProblem(SharedResourceText.Get("Assessments.Dimension.NotInBatchScheme"));

        var dimensionLock = batch.DimensionLocks.FirstOrDefault(x =>
            x.ComprehensiveAssessmentDimensionId == dimensionId);
        if (dimensionLock is null)
        {
            dimensionLock = new ComprehensiveAssessmentDimensionLock
            {
                ComprehensiveAssessmentBatchId = batch.Id,
                ComprehensiveAssessmentDimensionId = dimensionId
            };
            db.ComprehensiveAssessmentDimensionLocks.Add(dimensionLock);
        }
        if (dimensionLock.Status is ComprehensiveAssessmentDimensionLockStatus.Locked or
            ComprehensiveAssessmentDimensionLockStatus.Locking)
            return ConflictProblem(SharedResourceText.Get("Assessments.Dimension.AlreadyLocked"));

        var rows = await db.ComprehensiveAssessmentLiveResultDetails.AsNoTracking()
            .Where(x => x.Result!.ComprehensiveAssessmentBatchId == id &&
                        x.ComprehensiveAssessmentDimensionId == dimensionId)
            .Select(x => new
            {
                x.Result!.StudentId,
                x.SourceStatus,
                x.RawScore,
                x.Explanation,
                x.SourceSnapshotJson
            }).ToListAsync(token);
        if (rows.Count == 0) return ConflictProblem(SharedResourceText.Get("Assessments.Dimension.NoLiveDataToLock"));

        var nextVersion = dimensionLock.Version + 1;
        dimensionLock.Status = ComprehensiveAssessmentDimensionLockStatus.Locking;
        dimensionLock.LastError = null;
        foreach (var chunk in rows.Chunk(500))
        {
            db.ComprehensiveAssessmentDimensionSnapshots.AddRange(chunk.Select(row =>
                new ComprehensiveAssessmentDimensionSnapshot
                {
                    DimensionLock = dimensionLock,
                    StudentId = row.StudentId,
                    Version = nextVersion,
                    SourceStatus = row.SourceStatus,
                    RawScore = row.RawScore,
                    Explanation = row.Explanation,
                    SourceSnapshotJson = row.SourceSnapshotJson
                }));
        }
        var now = DateTime.UtcNow;
        dimensionLock.Status = ComprehensiveAssessmentDimensionLockStatus.Locked;
        dimensionLock.Version = nextVersion;
        dimensionLock.DataCutoffAt = request.DataCutoffAt?.UtcDateTime ?? batch.LiveCalculatedAt ?? now;
        dimensionLock.LockedAt = now;
        dimensionLock.LockedByUserId = AssessmentScope.UserId;
        dimensionLock.StudentCount = rows.Count;
        dimensionLock.MissingCount = rows.Count(x => x.SourceStatus == ComprehensiveAssessmentSourceStatus.Missing);
        dimensionLock.ExemptCount = rows.Count(x => x.SourceStatus == ComprehensiveAssessmentSourceStatus.Exempt);
        dimensionLock.UnlockReason = null;
        batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.NotStarted;
        batch.CalculationError = null;
        await db.SaveChangesAsync(token);
        return Ok(new
        {
            dimensionLock.Id,
            dimensionLock.Status,
            dimensionLock.Version,
            dimensionLock.LockedAt,
            dimensionLock.DataCutoffAt,
            dimensionLock.StudentCount,
            dimensionLock.MissingCount,
            dimensionLock.ExemptCount
        });
    }

    [HttpPost("batches/{id:guid}/dimensions/{dimensionId:guid}/unlock")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UnlockDimension(
        Guid id, Guid dimensionId, UnlockAssessmentDimensionRequest request, CancellationToken token)
    {
        var batch = await db.ComprehensiveAssessmentBatches.Include(x => x.DimensionLocks)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return ConflictProblem(SharedResourceText.Get("Assessments.Unlock.OfficialCalculationInProgress"));
        var dimensionLock = batch.DimensionLocks.FirstOrDefault(x =>
            x.ComprehensiveAssessmentDimensionId == dimensionId);
        if (dimensionLock?.Status != ComprehensiveAssessmentDimensionLockStatus.Locked)
            return ConflictProblem(SharedResourceText.Get("Assessments.Dimension.NotLocked"));
        dimensionLock.Status = ComprehensiveAssessmentDimensionLockStatus.Live;
        dimensionLock.UnlockReason = request.Reason.Trim();
        dimensionLock.LockedAt = null;
        dimensionLock.LockedByUserId = null;
        dimensionLock.DataCutoffAt = null;
        batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.NotStarted;
        batch.CalculationError = null;
        if (batch.LiveEstimationEnabled)
        {
            batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Live;
            batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
            batch.LiveCalculationError = null;
            await QueueAssessmentJobAsync(batch.Id, token);
        }
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("batches/{id:guid}/publicize")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> Publicize(Guid id, PublicationRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().Include(x => x.Scheme).Include(x => x.Publications).FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        if (batch.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
            return ConflictProblem(SharedResourceText.Get("Assessments.Results.CalculationIncomplete"));
        if (batch.Status is not (ComprehensiveAssessmentBatchStatus.Reviewing or ComprehensiveAssessmentBatchStatus.Publicizing or ComprehensiveAssessmentBatchStatus.Published))
            return ConflictProblem(SharedResourceText.Get("Assessments.PublicReview.BatchCannotEnter"));
        var now = DateTime.UtcNow;
        batch.Status = ComprehensiveAssessmentBatchStatus.Publicizing;
        batch.PublicityStartsAt = now;
        batch.PublicityEndsAt = now.AddDays(batch.Scheme!.PublicityDays);
        AddPublication(batch, ComprehensiveAssessmentPublicationType.Publicity, request.Note, now);
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, PublicationRequest request, CancellationToken token)
    {
        var batch = await db.ComprehensiveAssessmentBatches.Include(x => x.Publications).FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        if (batch.Status != ComprehensiveAssessmentBatchStatus.Publicizing) return ConflictProblem(SharedResourceText.Get("Assessments.PublicReview.NotStarted"));
        if (batch.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
            return ConflictProblem(SharedResourceText.Get("Assessments.Publish.RecalculateAndRepublish"));
        if (batch.PublicityEndsAt > DateTime.UtcNow && !request.Force)
            return ConflictProblem(SharedResourceText.Get("Assessments.Publish.ConfirmEarlyPublication"));
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x => x.ComprehensiveAssessmentBatchId == id && x.Status == ComprehensiveAssessmentAppealStatus.Submitted, token))
            return ConflictProblem(SharedResourceText.Get("Assessments.Publish.AppealsPending"));
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x =>
                x.ComprehensiveAssessmentBatchId == id &&
                x.Status == ComprehensiveAssessmentAppealStatus.Approved &&
                x.ReviewedAt >= batch.PublicityStartsAt, token))
            return ConflictProblem(SharedResourceText.Get("Assessments.Publish.AcceptedAppealsRequireRepublish"));
        var now = DateTime.UtcNow;
        var isRevision = batch.PublicationCount > 0;
        batch.Status = ComprehensiveAssessmentBatchStatus.Published;
        batch.PublishedAt = now;
        batch.PublicationCount++;
        AddPublication(batch, isRevision ? ComprehensiveAssessmentPublicationType.Revision : ComprehensiveAssessmentPublicationType.Final, request.Note, now);
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpGet("batches/{id:guid}/results")]
    [Authorize(Roles = Readers)]
    public async Task<ActionResult> GetResults(
        Guid id, int page = 1, int pageSize = 30, string? keyword = null,
        int? grade = null, Guid? collegeId = null, Guid? majorId = null, Guid? classId = null,
        CancellationToken token = default)
    {
        if (!await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking()).AnyAsync(x => x.Id == id, token)) return NotFound();
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = ApplyResultScope(db.ComprehensiveAssessmentResults.AsNoTracking()).Where(x => x.ComprehensiveAssessmentBatchId == id);
        if (grade.HasValue) query = query.Where(x => x.Student!.EnrollmentYear == grade);
        if (collegeId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (classId.HasValue) query = query.Where(x => x.Student!.AdministrativeClassId == classId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) || x.Student.Name.Contains(value) || x.Student.AdministrativeClass!.Name.Contains(value));
        }
        var total = await query.CountAsync(token);
        var items = await query.OrderBy(x => x.ClassRank).ThenBy(x => x.Student!.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                CollegeName = x.Student.AdministrativeClass.Major.College!.Name,
                x.TotalScore,
                x.ClassRank,
                x.MajorRank,
                x.CollegeRank,
                x.MissingRequiredDimensionCount,
                Details = x.Details.OrderBy(d => d.Dimension!.SortOrder).Select(d => new
                {
                    d.Id,
                    d.ComprehensiveAssessmentDimensionId,
                    d.Dimension!.Name,
                    d.Dimension.SourceType,
                    d.SourceStatus,
                    d.RawScore,
                    d.WeightedScore,
                    d.Explanation
                })
            }).ToListAsync(token);
        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet("batches/{id:guid}/live-results")]
    [Authorize(Roles = Readers)]
    public async Task<ActionResult> GetLiveResults(
        Guid id, int page = 1, int pageSize = 30, string? keyword = null,
        int? grade = null, Guid? collegeId = null, Guid? majorId = null, Guid? classId = null,
        CancellationToken token = default)
    {
        if (!await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
                .AnyAsync(x => x.Id == id && x.PlanPublishedAt.HasValue, token))
            return NotFound();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var query = ApplyLiveResultScope(db.ComprehensiveAssessmentLiveResults.AsNoTracking())
            .Where(x => x.ComprehensiveAssessmentBatchId == id);
        if (grade.HasValue) query = query.Where(x => x.Student!.EnrollmentYear == grade);
        if (collegeId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (classId.HasValue) query = query.Where(x => x.Student!.AdministrativeClassId == classId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) ||
                                     x.Student.Name.Contains(value) ||
                                     x.Student.AdministrativeClass!.Name.Contains(value));
        }
        var total = await query.CountAsync(token);
        var items = await query
            .OrderBy(x => x.Student!.AdministrativeClass!.Code)
            .ThenBy(x => x.Student!.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new ComprehensiveAssessmentLiveResultView(
                x.Id, x.StudentId, x.Student!.StudentNumber, x.Student.Name,
                x.Student.AdministrativeClass!.Name,
                x.Student.AdministrativeClass.Major!.Name,
                x.Student.AdministrativeClass.Major.College!.Name,
                x.EstimatedTotalScore, x.MissingRequiredDimensionCount, x.CalculatedAt,
                x.Details.OrderBy(d => d.Dimension!.SortOrder)
                    .Select(d => new ComprehensiveAssessmentLiveResultDetailView(
                        d.Id, d.ComprehensiveAssessmentDimensionId, d.Dimension!.Name,
                        d.Dimension.SourceType, d.Dimension.Weight, d.SourceStatus,
                        d.RawScore, d.WeightedScore, d.IsLocked, d.LockVersion,
                        d.Explanation)).ToList()))
            .ToListAsync(token);
        return Ok(new PagedResult<ComprehensiveAssessmentLiveResultView>(items, total, page, pageSize));
    }

    [HttpGet("batches/{id:guid}/result-filter-options")]
    [Authorize(Roles = Readers)]
    public async Task<ActionResult> GetResultFilterOptions(Guid id, CancellationToken token)
    {
        var batch = await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        var students = ApplyStudentScope(db.Students.AsNoTracking())
            .Where(x => !x.IsArchived &&
                        (x.Status == StudentStatus.Active || x.Status == StudentStatus.Suspended) &&
                        (!batch.CollegeId.HasValue ||
                         x.AdministrativeClass!.Major!.CollegeId == batch.CollegeId));
        return Ok(new
        {
            Grades = await students.Select(x => x.EnrollmentYear).Distinct()
                .OrderByDescending(x => x).ToListAsync(token),
            Colleges = await students.Select(x => new
            { x.AdministrativeClass!.Major!.CollegeId, x.AdministrativeClass.Major.College!.Name })
                .Distinct().OrderBy(x => x.Name).ToListAsync(token),
            Majors = await students.Select(x => new
            {
                Id = x.AdministrativeClass!.MajorId,
                x.AdministrativeClass.Major!.Name,
                x.AdministrativeClass.Major.CollegeId
            })
                .Distinct().OrderBy(x => x.Name).ToListAsync(token),
            Classes = await students.Select(x => new
            {
                Id = x.AdministrativeClassId,
                x.AdministrativeClass!.Name,
                x.AdministrativeClass.Grade,
                x.AdministrativeClass.MajorId
            })
                .Distinct().OrderBy(x => x.Grade).ThenBy(x => x.Name).ToListAsync(token)
        });
    }

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Readers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportResults(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? classId = null, CancellationToken token = default, bool columnsOnly = false, string? columns = null, string? format = null)
    {
        var batch = await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
            .Include(x => x.Scheme).ThenInclude(x => x!.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        var dimensions = batch.Scheme!.Dimensions.OrderBy(x => x.SortOrder).ToArray();
        var results = ApplyResultScope(db.ComprehensiveAssessmentResults.AsNoTracking())
            .Where(x => x.ComprehensiveAssessmentBatchId == id)
            .Include(x => x.Details)
            .Include(x => x.Student).ThenInclude(x => x!.AdministrativeClass).ThenInclude(x => x!.Major).ThenInclude(x => x!.College)
            .AsQueryable();
        if (grade.HasValue) results = results.Where(x => x.Student!.EnrollmentYear == grade);
        if (collegeId.HasValue) results = results.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) results = results.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (classId.HasValue) results = results.Where(x => x.Student!.AdministrativeClassId == classId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            results = results.Where(x => x.Student!.StudentNumber.Contains(value) ||
                                         x.Student.Name.Contains(value) ||
                                         x.Student.AdministrativeClass!.Name.Contains(value));
        }
        var resultRows = await results.OrderBy(x => x.Student!.AdministrativeClass!.Code)
            .ThenBy(x => x.ClassRank).ThenBy(x => x.Student!.StudentNumber).ToListAsync(token);
        var headers = new List<string> { "学号", "姓名", "年级", "行政班", "专业", "学院", "总分", "班级排名", "专业排名", "学院排名", "缺失必需维度数" };
        headers.AddRange(dimensions.Select(x => $"{x.Name}原始分"));
        headers.AddRange(dimensions.Select(x => $"{x.Name}折算分"));
        if (columnsOnly) return Ok(headers);
        var rows = resultRows.Select(result =>
        {
            var values = new List<object?>
            {
                result.Student!.StudentNumber, result.Student.Name, result.Student.EnrollmentYear,
                result.Student.AdministrativeClass!.Name,
                result.Student.AdministrativeClass.Major!.Name, result.Student.AdministrativeClass.Major.College!.Name,
                result.TotalScore, result.ClassRank, result.MajorRank, result.CollegeRank, result.MissingRequiredDimensionCount
            };
            var detailMap = result.Details.ToDictionary(x => x.ComprehensiveAssessmentDimensionId);
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.RawScore));
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.WeightedScore));
            return (IReadOnlyList<object?>)values;
        }).ToList();
        if (columns is not null || format is not null)
            return TabularExport.Create(this, "综合测评结果", headers.ToArray(), rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create("综合测评结果", headers, rows,
            ["导出内容只包含当前账号数据权限范围内的学生。", "原始分、折算分及排名均来自本批次最后一次成功计算快照。"]);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.AssessmentResults"), ".xlsx", batch.Name));
    }

    [HttpGet("batches/{id:guid}/live-results/export.xlsx")]
    [Authorize(Roles = Readers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportLiveResults(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? classId = null, CancellationToken token = default, bool columnsOnly = false, string? columns = null, string? format = null)
    {
        var batch = await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
            .Include(x => x.Scheme).ThenInclude(x => x!.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == id && x.PlanPublishedAt.HasValue, token);
        if (batch is null) return NotFound();
        var dimensions = batch.Scheme!.Dimensions.OrderBy(x => x.SortOrder).ToArray();
        var query = ApplyLiveResultScope(db.ComprehensiveAssessmentLiveResults.AsNoTracking())
            .Where(x => x.ComprehensiveAssessmentBatchId == id)
            .Include(x => x.Details)
            .Include(x => x.Student).ThenInclude(x => x!.AdministrativeClass)
                .ThenInclude(x => x!.Major).ThenInclude(x => x!.College)
            .AsQueryable();
        if (grade.HasValue) query = query.Where(x => x.Student!.EnrollmentYear == grade);
        if (collegeId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) query = query.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (classId.HasValue) query = query.Where(x => x.Student!.AdministrativeClassId == classId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) ||
                                     x.Student.Name.Contains(value) ||
                                     x.Student.AdministrativeClass!.Name.Contains(value));
        }
        var results = await query.OrderBy(x => x.Student!.AdministrativeClass!.Code)
            .ThenBy(x => x.Student!.StudentNumber).ToListAsync(token);
        var headers = new List<string>
            { "学号", "姓名", "年级", "行政班", "专业", "学院", "当前预估分", "缺失必需维度数", "测算时间" };
        headers.AddRange(dimensions.Select(x => $"{x.Name}原始分"));
        headers.AddRange(dimensions.Select(x => $"{x.Name}折算分"));
        headers.AddRange(dimensions.Select(x => $"{x.Name}状态"));
        if (columnsOnly) return Ok(headers);
        var rows = results.Select(result =>
        {
            var values = new List<object?>
            {
                result.Student!.StudentNumber, result.Student.Name, result.Student.EnrollmentYear,
                result.Student.AdministrativeClass!.Name, result.Student.AdministrativeClass.Major!.Name,
                result.Student.AdministrativeClass.Major.College!.Name, result.EstimatedTotalScore,
                result.MissingRequiredDimensionCount, result.CalculatedAt
            };
            var detailMap = result.Details.ToDictionary(x => x.ComprehensiveAssessmentDimensionId);
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.RawScore));
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.WeightedScore));
            values.AddRange(dimensions.Select(x =>
            {
                var detail = detailMap.GetValueOrDefault(x.Id);
                return detail?.IsLocked == true ? $"已锁定 v{detail.LockVersion}" : "实时";
            }));
            return (IReadOnlyList<object?>)values;
        }).ToList();
        if (columns is not null || format is not null)
            return TabularExport.Create(this, "综合测评实时预估", headers.ToArray(), rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create("综合测评实时预估", headers, rows,
            ["导出内容与当前筛选和账号数据权限一致。", "实时预估不包含正式排名，不能替代维度锁定和正式评定。"]);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.AssessmentForecast"), ".xlsx", batch.Name));
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));
        var results = await db.ComprehensiveAssessmentResults.AsNoTracking()
            .Where(x => x.StudentId == studentId && (x.Batch!.Status == ComprehensiveAssessmentBatchStatus.Publicizing || x.Batch!.Status == ComprehensiveAssessmentBatchStatus.Published))
            .OrderByDescending(x => x.Batch!.AcademicYear).ThenByDescending(x => x.Batch!.CreatedAt)
            .Select(x => new
            {
                x.Id,
                BatchId = x.ComprehensiveAssessmentBatchId,
                BatchName = x.Batch!.Name,
                x.Batch.AcademicYear,
                x.Batch.Status,
                x.Batch.PublicityStartsAt,
                x.Batch.PublicityEndsAt,
                x.Batch.PublishedAt,
                x.TotalScore,
                x.ClassRank,
                x.MajorRank,
                x.CollegeRank,
                x.MissingRequiredDimensionCount,
                Details = x.Details.OrderBy(d => d.Dimension!.SortOrder).Select(d => new
                { d.Id, d.Dimension!.Name, d.Dimension.SourceType, d.Dimension.Weight, d.SourceStatus, d.RawScore, d.WeightedScore, d.Explanation })
            }).ToListAsync(token);
        return Ok(results);
    }

    [HttpGet("mine/live")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> MyLive(CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));
        var results = await db.ComprehensiveAssessmentLiveResults.AsNoTracking()
            .Where(x => x.StudentId == studentId && x.Batch!.PlanPublishedAt.HasValue &&
                        x.Batch.LiveEstimationEnabled && x.Batch.Status != ComprehensiveAssessmentBatchStatus.Published)
            .OrderByDescending(x => x.Batch!.AcademicYear).ThenByDescending(x => x.Batch!.CreatedAt)
            .Select(x => new
            {
                x.Id,
                BatchId = x.ComprehensiveAssessmentBatchId,
                BatchName = x.Batch!.Name,
                x.Batch.AcademicYear,
                x.Batch.Status,
                x.EstimatedTotalScore,
                x.MissingRequiredDimensionCount,
                x.CalculatedAt,
                ScheduleNodes = x.Batch.ScheduleNodes.OrderBy(n => n.ScheduledAt).Select(n => new
                { n.NodeType, n.ScheduledAt, n.Status }),
                Details = x.Details.OrderBy(d => d.Dimension!.SortOrder).Select(d => new
                {
                    d.Id,
                    d.ComprehensiveAssessmentDimensionId,
                    d.Dimension!.Name,
                    d.Dimension.SourceType,
                    d.Dimension.Weight,
                    d.SourceStatus,
                    d.RawScore,
                    d.WeightedScore,
                    d.IsLocked,
                    d.LockVersion,
                    d.Explanation
                })
            }).ToListAsync(token);
        return Ok(results);
    }

    [HttpGet("declarations/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> MyDeclarations(CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound();
        var query = db.ComprehensiveAssessmentDeclarations.AsNoTracking()
            .Where(x => x.StudentId == studentId).OrderByDescending(x => x.CreatedAt);
        return Ok(await DeclarationProjection(query).ToListAsync(token));
    }

    [HttpPost("declarations")]
    [Authorize(Roles = SystemRoles.Student)]
    public Task<ActionResult> CreateDeclaration(ComprehensiveAssessmentDeclarationRequest request, CancellationToken token) => CreateDeclarationCore(request, null, null, token);

    [HttpPost("declarations-with-attachments")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public Task<ActionResult> CreateDeclarationWithAttachments([FromForm] AssessmentDeclarationWithAttachments request,
        [FromServices] IConfiguration configuration, [FromServices] IWebHostEnvironment environment,
        [FromServices] ILogger<ComprehensiveAssessmentsController> logger, CancellationToken token) =>
        CreateDeclarationCore(new ComprehensiveAssessmentDeclarationRequest(request.BatchId, request.RuleId, request.Title,
            request.OccurredOn, request.EvidenceDescription, request.EvidenceUrl), request.Files,
            new PreparedApprovalAttachments(configuration, environment, logger), token);

    private async Task<ActionResult> CreateDeclarationCore(ComprehensiveAssessmentDeclarationRequest request,
        IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken token)
    {
        await using var prepared = upload;
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound();
        var requestError = ValidateDeclaration(request, files?.Count > 0);
        if (requestError is not null) return ValidationProblem(requestError);
        var rule = await db.ComprehensiveAssessmentRules.AsNoTracking().Include(x => x.Dimension).Include(x => x.Scheme)
            .FirstOrDefaultAsync(x => x.Id == request.RuleId, token);
        var batch = await db.ComprehensiveAssessmentBatches.Include(x => x.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == request.BatchId, token);
        if (batch is null || rule is null || rule.ComprehensiveAssessmentSchemeId != batch.ComprehensiveAssessmentSchemeId)
            return ValidationProblem(SharedResourceText.Get("Assessments.Declaration.InvalidBatchOrRule"));
        if (!IsDeclarationWindowOpen(batch, DateTime.UtcNow)) return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.WindowClosed"));
        if (!await StudentBelongsToBatch(studentId.Value, batch, token)) return Forbid();
        if (await db.ComprehensiveAssessmentDeclarations.AnyAsync(x =>
                x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId &&
                x.ComprehensiveAssessmentRuleId == rule.Id && x.Title == request.Title.Trim() &&
                x.OccurredOn == request.OccurredOn &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Rejected &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Withdrawn, token))
            return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.Duplicate"));
        var declaration = new ComprehensiveAssessmentDeclaration
        {
            ComprehensiveAssessmentBatchId = batch.Id,
            StudentId = studentId.Value,
            ComprehensiveAssessmentDimensionId = rule.ComprehensiveAssessmentDimensionId,
            ComprehensiveAssessmentRuleId = rule.Id,
            Title = request.Title.Trim(),
            Category = rule.Category,
            Level = rule.Level,
            OccurredOn = request.OccurredOn,
            EvidenceDescription = request.EvidenceDescription?.Trim(),
            EvidenceUrl = request.EvidenceUrl?.Trim(),
            ClaimedScore = rule.Score
        };
        if (prepared is not null && files is not null)
        {
            var error = await prepared.PrepareAsync(db, "AssessmentDeclaration", declaration.Id, AssessmentScope.UserId, files, token);
            if (error is not null) return BadRequest(new { message = error });
        }
        db.ComprehensiveAssessmentDeclarations.Add(declaration);
        prepared?.MarkSaveStarted();
        await db.SaveChangesAsync(token);
        prepared?.MarkSaved();
        return Created(string.Empty, new { declaration.Id });
    }

    [HttpPut("declarations/{id:guid}")]
    [Authorize(Roles = SystemRoles.Student)]
    public Task<ActionResult> UpdateDeclaration(Guid id, ComprehensiveAssessmentDeclarationRequest request, CancellationToken token) => UpdateDeclarationCore(id, request, null, null, token);

    [HttpPut("declarations/{id:guid}/with-attachments")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public Task<ActionResult> UpdateDeclarationWithAttachments(Guid id, [FromForm] AssessmentDeclarationWithAttachments request,
        [FromServices] IConfiguration configuration, [FromServices] IWebHostEnvironment environment,
        [FromServices] ILogger<ComprehensiveAssessmentsController> logger, CancellationToken token) =>
        UpdateDeclarationCore(id, new ComprehensiveAssessmentDeclarationRequest(request.BatchId, request.RuleId, request.Title,
            request.OccurredOn, request.EvidenceDescription, request.EvidenceUrl), request.Files,
            new PreparedApprovalAttachments(configuration, environment, logger), token);

    private async Task<ActionResult> UpdateDeclarationCore(Guid id, ComprehensiveAssessmentDeclarationRequest request,
        IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken token)
    {
        await using var prepared = upload;
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound();
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch).ThenInclude(x => x!.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return NotFound();
        var existingCount = await db.ApprovalAttachments.AsNoTracking().CountAsync(x => x.ApprovalType == "AssessmentDeclaration" && x.ApprovalId == id, token);
        var requestError = ValidateDeclaration(request, existingCount > 0 || files?.Count > 0);
        if (requestError is not null) return ValidationProblem(requestError);
        var itemBatch = item.Batch!;
        if (!IsDeclarationWindowOpen(itemBatch, DateTime.UtcNow) ||
            item.Status is not (ComprehensiveAssessmentDeclarationStatus.Draft or ComprehensiveAssessmentDeclarationStatus.Rejected))
            return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.EditableOnlyDuringCollection"));
        if (request.BatchId != item.ComprehensiveAssessmentBatchId)
            return ValidationProblem(SharedResourceText.Get("Assessments.Declaration.CannotMoveBetweenBatches"));
        var rule = await db.ComprehensiveAssessmentRules.AsNoTracking().FirstOrDefaultAsync(x =>
            x.Id == request.RuleId &&
            x.ComprehensiveAssessmentSchemeId == itemBatch.ComprehensiveAssessmentSchemeId, token);
        if (rule is null) return ValidationProblem(SharedResourceText.Get("Assessments.Declaration.InvalidRule"));
        if (await db.ComprehensiveAssessmentDeclarations.AnyAsync(x =>
                x.Id != id && x.ComprehensiveAssessmentBatchId == item.ComprehensiveAssessmentBatchId &&
                x.StudentId == studentId && x.ComprehensiveAssessmentRuleId == rule.Id &&
                x.Title == request.Title.Trim() && x.OccurredOn == request.OccurredOn &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Rejected &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Withdrawn, token))
            return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.Duplicate"));

        if (prepared is not null && files is not null)
        {
            var error = await prepared.PrepareAsync(db, "AssessmentDeclaration", item.Id, AssessmentScope.UserId, files, token, existingCount);
            if (error is not null) return BadRequest(new { message = error });
        }

        item.ComprehensiveAssessmentDimensionId = rule.ComprehensiveAssessmentDimensionId;
        item.ComprehensiveAssessmentRuleId = rule.Id;
        item.Title = request.Title.Trim();
        item.Category = rule.Category;
        item.Level = rule.Level;
        item.OccurredOn = request.OccurredOn;
        item.EvidenceDescription = request.EvidenceDescription?.Trim();
        item.EvidenceUrl = request.EvidenceUrl?.Trim();
        item.ClaimedScore = rule.Score;
        item.ApprovedScore = null;
        item.Status = ComprehensiveAssessmentDeclarationStatus.Draft;
        item.SubmittedAt = null;
        item.CounselorReviewedByUserId = null;
        item.CounselorReviewedAt = null;
        item.CounselorComment = null;
        item.CollegeReviewedByUserId = null;
        item.CollegeReviewedAt = null;
        item.CollegeComment = null;
        item.UpdatedAt = DateTime.UtcNow;
        prepared?.MarkSaveStarted();
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = SharedResourceText.Get("ComprehensiveAssessments.Messages.DeclarationChanged") }); }
        prepared?.MarkSaved();
        return NoContent();
    }

    [HttpDelete("declarations/{id:guid}")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> DeleteDeclaration(Guid id, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch).ThenInclude(x => x!.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return NotFound();
        if (!IsDeclarationWindowOpen(item.Batch!, DateTime.UtcNow) ||
            item.Status != ComprehensiveAssessmentDeclarationStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.DeleteDraftDuringCollection"));
        if (await db.ApprovalReviewEvents.AnyAsync(x => x.Type == "AssessmentDeclaration" && x.ApprovalId == id, token))
            return ConflictProblem(SharedResourceText.Get("ComprehensiveAssessments.Messages.ReviewedDeclarationCannotDelete"));
        var attachments = await db.ApprovalAttachments.Where(x => x.ApprovalType == "AssessmentDeclaration" && x.ApprovalId == id).ToListAsync(token);
        db.ApprovalAttachments.RemoveRange(attachments);
        db.ComprehensiveAssessmentDeclarations.Remove(item);
        await db.SaveChangesAsync(token);
        if (attachments.Count > 0 && HttpContext?.RequestServices is { } services &&
            services.GetService<IConfiguration>() is { } configuration && services.GetService<IWebHostEnvironment>() is { } environment)
        {
            var storage = new ApprovalAttachmentStorage(configuration, environment);
            var logger = services.GetService<ILogger<ComprehensiveAssessmentsController>>();
            foreach (var attachment in attachments)
                try { await storage.DeleteAsync(attachment.StorageProvider, attachment.StorageKey, CancellationToken.None); }
                catch (Exception ex) { logger?.LogError(ex, "Failed to remove deleted declaration attachment {StorageKey}.", attachment.StorageKey); }
        }
        return NoContent();
    }

    [HttpPost("declarations/{id:guid}/withdraw")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> WithdrawDeclaration(Guid id, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch).ThenInclude(x => x!.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return NotFound();
        if (!IsDeclarationWindowOpen(item.Batch!, DateTime.UtcNow) ||
            item.Status != ComprehensiveAssessmentDeclarationStatus.Submitted)
            return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.WithdrawUnreviewedDuringCollection"));
        item.Status = ComprehensiveAssessmentDeclarationStatus.Withdrawn;
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("declarations/{id:guid}/submit")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("AssessmentDeclaration")]
    public async Task<ActionResult> SubmitDeclaration(Guid id, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch).ThenInclude(x => x!.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return NotFound();
        if (!IsDeclarationWindowOpen(item.Batch!, DateTime.UtcNow) || item.Status != ComprehensiveAssessmentDeclarationStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.CannotSubmit"));
        item.Status = ComprehensiveAssessmentDeclarationStatus.Submitted;
        item.SubmittedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpGet("declarations/pending")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> PendingDeclarations(
        int page = 1, int pageSize = 30, Guid? batchId = null, string? keyword = null,
        CancellationToken token = default, Guid? id = null)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var query = PendingDeclarationScope(db.ComprehensiveAssessmentDeclarations.AsNoTracking());
        if (id.HasValue) query = query.Where(x => x.Id == id.Value);
        if (batchId.HasValue) query = query.Where(x => x.ComprehensiveAssessmentBatchId == batchId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) ||
                                     x.Student.Name.Contains(value) ||
                                     x.Student.AdministrativeClass!.Name.Contains(value) ||
                                     x.Title.Contains(value));
        }
        var total = await query.CountAsync(token);
        var items = await DeclarationProjection(query.OrderBy(x => x.SubmittedAt).ThenBy(x => x.Id))
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return Ok(new PagedResult<AssessmentDeclarationView>(items, total, page, pageSize));
    }

    [HttpPost("declarations/{id:guid}/review")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> ReviewDeclaration(Guid id, ReviewAssessmentDeclarationRequest request, CancellationToken token)
    {
        var item = await PendingDeclarationScope(db.ComprehensiveAssessmentDeclarations).Include(x => x.Dimension).FirstOrDefaultAsync(x => x.Id == id, token);
        if (item is null) return NotFound();
        var current = AssessmentScope;
        var counselorStage = item.Status == ComprehensiveAssessmentDeclarationStatus.Submitted;
        if (counselorStage)
        {
            if (item.Status != ComprehensiveAssessmentDeclarationStatus.Submitted) return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.NotInCounselorReview"));
            if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment)) return ValidationProblem(SharedResourceText.Get("Assessments.Review.CommentRequired"));
            item.CounselorReviewedByUserId = current.UserId; item.CounselorReviewedAt = DateTime.UtcNow;
            item.CounselorComment = request.Comment?.Trim();
            item.Status = request.Approved ? ComprehensiveAssessmentDeclarationStatus.CounselorApproved : ComprehensiveAssessmentDeclarationStatus.Rejected;
        }
        else
        {
            if (item.Status != ComprehensiveAssessmentDeclarationStatus.CounselorApproved)
                return ConflictProblem(SharedResourceText.Get("Assessments.Declaration.NotInCollegeReview"));
            if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment)) return ValidationProblem(SharedResourceText.Get("Assessments.Review.CommentRequired"));
            if (request.Approved && request.ApprovedScore.HasValue &&
                Math.Abs(request.ApprovedScore.Value) > item.Dimension!.MaxScore)
                return ValidationProblem(SharedResourceText.Get("Assessments.Review.ScoreExceedsDimensionMaximum"));
            item.CollegeReviewedByUserId = current.UserId; item.CollegeReviewedAt = DateTime.UtcNow;
            item.CollegeComment = request.Comment?.Trim(); item.ApprovedScore = request.Approved ? request.ApprovedScore ?? item.ClaimedScore : null;
            item.Status = request.Approved ? ComprehensiveAssessmentDeclarationStatus.Approved : ComprehensiveAssessmentDeclarationStatus.Rejected;
        }
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent
        {
            Type = "AssessmentDeclaration", ApprovalId = item.Id,
            ReviewerUserId = current.UserId,
            ReviewedAt = (counselorStage ? item.CounselorReviewedAt : item.CollegeReviewedAt)!.Value,
            Approved = request.Approved, Comment = request.Comment?.Trim(), Stage = counselorStage ? "counselor" : "college"
        });
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("appeals")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("AssessmentAppeal")]
    public async Task<ActionResult> CreateAppeal(ComprehensiveAssessmentAppealRequest request, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound();
        var batch = await db.ComprehensiveAssessmentBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.BatchId, token);
        if (batch is null || batch.Status != ComprehensiveAssessmentBatchStatus.Publicizing || batch.PublicityEndsAt < DateTime.UtcNow)
            return ConflictProblem(SharedResourceText.Get("Assessments.Appeal.WindowClosed"));
        if (!await db.ComprehensiveAssessmentResults.AnyAsync(x => x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId, token))
            return Forbid();
        if (request.ResultDetailId.HasValue && !await db.ComprehensiveAssessmentResultDetails.AnyAsync(x =>
                x.Id == request.ResultDetailId && x.Result!.ComprehensiveAssessmentBatchId == batch.Id &&
                x.Result.StudentId == studentId, token))
            return ValidationProblem(SharedResourceText.Get("Assessments.Appeal.DetailNotOwned"));
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x => x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId && x.Status == ComprehensiveAssessmentAppealStatus.Submitted, token))
            return ConflictProblem(SharedResourceText.Get("Assessments.Appeal.AlreadyPending"));
        var appeal = new ComprehensiveAssessmentAppeal
        {
            ComprehensiveAssessmentBatchId = batch.Id,
            StudentId = studentId.Value,
            ComprehensiveAssessmentResultDetailId = request.ResultDetailId,
            Reason = request.Reason.Trim()
        };
        db.ComprehensiveAssessmentAppeals.Add(appeal);
        await db.SaveChangesAsync(token);
        return Created(string.Empty, new { appeal.Id });
    }

    [HttpGet("appeals")]
    [Authorize(Roles = Reviewers + "," + SystemRoles.Student)]
    public async Task<ActionResult> GetAppeals(
        int page = 1, int pageSize = 30, Guid? batchId = null,
        ComprehensiveAssessmentAppealStatus? status = null, string? keyword = null,
        CancellationToken token = default, Guid? id = null)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var studentId = AssessmentScope.Scope == DataScope.Self ? await CurrentStudentIdAsync(token) : null;
        var query = db.ComprehensiveAssessmentAppeals.AsNoTracking();
        query = studentId.HasValue ? query.Where(x => x.StudentId == studentId) : ApplyAppealScope(query);
        if (id.HasValue) query = query.Where(x => x.Id == id.Value);
        if (batchId.HasValue) query = query.Where(x => x.ComprehensiveAssessmentBatchId == batchId);
        if (status.HasValue) query = query.Where(x => x.Status == status);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) ||
                                     x.Student.Name.Contains(value) ||
                                     x.Student.AdministrativeClass!.Name.Contains(value) ||
                                     x.Reason.Contains(value));
        }
        var total = await query.CountAsync(token);
        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(x => new
        {
            x.Id,
            x.ComprehensiveAssessmentBatchId,
            BatchName = x.Batch!.Name,
            x.StudentId,
            x.Student!.StudentNumber,
            x.Student.Name,
            ClassName = x.Student.AdministrativeClass!.Name,
            x.ComprehensiveAssessmentResultDetailId,
            DimensionName = x.ResultDetail != null ? x.ResultDetail.Dimension!.Name : null,
            x.Reason,
            x.Status,
            x.ReviewComment,
            x.ReviewedAt,
            x.CreatedAt
        }).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpPost("appeals/{id:guid}/review")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> ReviewAppeal(Guid id, ReviewAssessmentAppealRequest request, CancellationToken token)
    {
        var item = await ApplyAppealScope(db.ComprehensiveAssessmentAppeals).Include(x => x.Batch)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (item is null) return NotFound();
        if (item.Status != ComprehensiveAssessmentAppealStatus.Submitted) return ConflictProblem(SharedResourceText.Get("Assessments.Appeal.AlreadyReviewed"));
        item.Status = request.Approved ? ComprehensiveAssessmentAppealStatus.Approved : ComprehensiveAssessmentAppealStatus.Rejected;
        item.ReviewComment = request.Comment.Trim(); item.ReviewedByUserId = AssessmentScope.UserId; item.ReviewedAt = DateTime.UtcNow;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "AssessmentAppeal", ApprovalId = item.Id, ReviewerUserId = AssessmentScope.UserId, ReviewedAt = item.ReviewedAt.Value, Approved = request.Approved, Comment = item.ReviewComment });
        if (request.Approved)
        {
            item.Batch!.CalculationStatus = ComprehensiveAssessmentCalculationStatus.NotStarted;
            item.Batch.CalculationError = null;
        }
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    private IQueryable<ComprehensiveAssessmentScheme> ScopedSchemes()
    {
        var query = db.ComprehensiveAssessmentSchemes.AsQueryable();
        var collegeId = RestrictedCollegeId();
        return collegeId.HasValue ? query.Where(x => x.CollegeId == null || x.CollegeId == collegeId) : query;
    }

    private IQueryable<ComprehensiveAssessmentBatch> ScopedBatches() => ApplyBatchScope(db.ComprehensiveAssessmentBatches);
    private IQueryable<ComprehensiveAssessmentScheme> EditableSchemes()
    {
        var current = AssessmentScope;
        return current.Scope == DataScope.College
            ? db.ComprehensiveAssessmentSchemes.Where(x => x.CollegeId == current.CollegeId)
            : db.ComprehensiveAssessmentSchemes;
    }

    private IQueryable<ComprehensiveAssessmentBatch> EditableBatches()
    {
        var current = AssessmentScope;
        return current.Scope == DataScope.College
            ? db.ComprehensiveAssessmentBatches.Where(x => x.CollegeId == current.CollegeId)
            : db.ComprehensiveAssessmentBatches;
    }

    private IQueryable<ComprehensiveAssessmentBatch> ApplyBatchScope(IQueryable<ComprehensiveAssessmentBatch> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College) return query.Where(x => x.CollegeId == null || x.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class)
            return query.Where(x => x.CollegeId == null || db.AdministrativeClasses.Any(@class =>
                @class.CounselorUserId == current.UserId &&
                @class.Major!.CollegeId == x.CollegeId));
        return query;
    }

    private IQueryable<ComprehensiveAssessmentResult> ApplyResultScope(IQueryable<ComprehensiveAssessmentResult> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College) return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class) return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    private IQueryable<ComprehensiveAssessmentLiveResult> ApplyLiveResultScope(
        IQueryable<ComprehensiveAssessmentLiveResult> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College)
            return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class)
            return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    private IQueryable<Student> ApplyStudentScope(IQueryable<Student> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College)
            return query.Where(x => x.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class)
            return query.Where(x => x.AdministrativeClass!.CounselorUserId == current.UserId);
        if (current.Scope == DataScope.Self)
            return query.Where(x => x.UserId == current.UserId);
        return query;
    }

    private IQueryable<ComprehensiveAssessmentDeclaration> ApplyDeclarationScope(IQueryable<ComprehensiveAssessmentDeclaration> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College) return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class) return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    private IQueryable<ComprehensiveAssessmentDeclaration> PendingDeclarationScope(IQueryable<ComprehensiveAssessmentDeclaration> query)
    {
        var current = AssessmentScope;
        var counselor = current.IsInRole(SystemRoles.Counselor);
        var schoolReviewer = current.IsInRole(SystemRoles.SuperAdmin) ||
            current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.StudentAffairsAdmin);
        var collegeReviewer = current.IsInRole(SystemRoles.CollegeAdmin) && current.CollegeId.HasValue;
        return query.Where(x =>
            (counselor && x.Status == ComprehensiveAssessmentDeclarationStatus.Submitted &&
             x.Student!.AdministrativeClass!.CounselorUserId == current.UserId) ||
            ((schoolReviewer || (collegeReviewer && x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId)) &&
             x.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved));
    }

    private IQueryable<ComprehensiveAssessmentAppeal> ApplyAppealScope(IQueryable<ComprehensiveAssessmentAppeal> query)
    {
        var current = AssessmentScope;
        if (current.Scope == DataScope.College) return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class) return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    private Guid? RestrictedCollegeId() => AssessmentScope.Scope == DataScope.College
        ? AssessmentScope.CollegeId ?? Guid.Empty : null;

    private async Task<Guid?> CurrentStudentIdAsync(CancellationToken token)
    {
        if (!AssessmentScope.IsInRole(SystemRoles.Student)) return null;
        return await db.Students.AsNoTracking().Where(x => x.UserId == AssessmentScope.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(token);
    }
    private Task<Guid?> RequireCurrentStudentIdAsync(CancellationToken token) => CurrentStudentIdAsync(token);

    private async Task<bool> StudentBelongsToBatch(Guid studentId, ComprehensiveAssessmentBatch batch, CancellationToken token) =>
        await db.Students.AsNoTracking().AnyAsync(x => x.Id == studentId &&
            (!batch.CollegeId.HasValue || x.AdministrativeClass!.Major!.CollegeId == batch.CollegeId), token);

    private async Task QueueAssessmentJobAsync(Guid batchId, CancellationToken token)
    {
        var outbox = await db.BackgroundJobOutboxMessages.FirstOrDefaultAsync(x =>
            x.JobKind == BackgroundJobKind.ComprehensiveAssessmentCalculation && x.JobId == batchId, token);
        if (outbox is null)
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.ComprehensiveAssessmentCalculation, batchId));
        else
        {
            outbox.State = BackgroundJobOutboxState.Pending;
            outbox.CompletedAt = null;
            outbox.ProcessingToken = null;
            outbox.LeaseExpiresAt = null;
            outbox.LastError = null;
            outbox.ProcessingAttempts = 0;
        }
    }

    private static bool IsDeclarationWindowOpen(ComprehensiveAssessmentBatch batch, DateTime now)
    {
        var open = batch.ScheduleNodes.FirstOrDefault(x =>
            x.NodeType == ComprehensiveAssessmentScheduleNodeType.DeclarationOpen)?.ScheduledAt;
        var close = batch.ScheduleNodes.FirstOrDefault(x =>
            x.NodeType == ComprehensiveAssessmentScheduleNodeType.DeclarationClose)?.ScheduledAt;
        if (open.HasValue || close.HasValue)
            return (!open.HasValue || now >= open.Value) && (!close.HasValue || now <= close.Value);
        return batch.Status == ComprehensiveAssessmentBatchStatus.Collecting;
    }

    private static IQueryable<AssessmentDeclarationView> DeclarationProjection(IQueryable<ComprehensiveAssessmentDeclaration> query) =>
        query.Select(x => new AssessmentDeclarationView(
            x.Id, x.ComprehensiveAssessmentBatchId, x.Batch!.Name, x.StudentId,
            x.Student!.StudentNumber, x.Student.Name, x.Student.AdministrativeClass!.Name,
            x.ComprehensiveAssessmentDimensionId, x.Dimension!.Name, x.Dimension.MaxScore, x.ComprehensiveAssessmentRuleId,
            x.Title, x.Category, x.Level, x.OccurredOn, x.EvidenceDescription, x.EvidenceUrl,
            x.ClaimedScore, x.ApprovedScore, x.Status, x.SubmittedAt, x.CounselorComment, x.CollegeComment, x.CreatedAt));

    private void AddPublication(ComprehensiveAssessmentBatch batch, ComprehensiveAssessmentPublicationType type, string? note, DateTime now)
    {
        var publication = new ComprehensiveAssessmentPublication
        {
            ComprehensiveAssessmentBatchId = batch.Id,
            Version = batch.Publications.Count + 1,
            Type = type,
            PublishedByUserId = AssessmentScope.UserId,
            PublishedAt = now,
            Note = note?.Trim()
        };
        db.ComprehensiveAssessmentPublications.Add(publication);
        batch.Publications.Add(publication);
    }

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Status = StatusCodes.Status409Conflict,
        Title = SharedResourceText.Get(localizer, "Assessments.Errors.Title"),
        Detail = LocalizeAssessmentMessage(detail)
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: LocalizeAssessmentMessage(detail));

    private string LocalizeAssessmentMessage(string detail) =>
        AssessmentErrorKeys.TryGetValue(detail, out var key) ? SharedResourceText.Get(localizer, key) : detail;

    private static string? ValidateScheme(ComprehensiveAssessmentSchemeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return "方案名称不能为空。";
        if (request.Version < 1) return "方案版本必须大于 0。";
        if (request.PublicityDays is < 1 or > 30) return "公示天数必须为 1 至 30 天。";
        if (request.Dimensions.Count == 0) return "至少需要一个测评维度。";
        if (request.Dimensions.Sum(x => x.Weight) != 100) return "维度权重之和必须为 100%。";
        if (request.Dimensions.Any(x => string.IsNullOrWhiteSpace(x.Code) || string.IsNullOrWhiteSpace(x.Name) || x.Weight < 0 || x.MaxScore <= 0))
            return "维度编码、名称、权重或满分设置无效。";
        if (request.Dimensions.Select(x => x.Code.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Dimensions.Count)
            return "维度编码不能重复。";
        var declarationCodes = request.Dimensions
            .Where(x => x.SourceType == ComprehensiveAssessmentSourceType.Declaration)
            .Select(x => x.Code.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (request.Rules.Any(x => string.IsNullOrWhiteSpace(x.Category) || string.IsNullOrWhiteSpace(x.Level) ||
                                   !declarationCodes.Contains(x.DimensionCode.Trim())))
            return "每条加扣分规则都必须关联有效的材料申报维度，并填写类别和级别。";
        return null;
    }

    private static string? ValidateDeclaration(ComprehensiveAssessmentDeclarationRequest request, bool hasAttachments = false)
    {
        if (string.IsNullOrWhiteSpace(request.Title)) return "项目名称不能为空。";
        if (request.OccurredOn == default) return "发生日期不能为空。";
        if (!hasAttachments && string.IsNullOrWhiteSpace(request.EvidenceDescription) && string.IsNullOrWhiteSpace(request.EvidenceUrl))
            return "证明说明和证明链接至少填写一项。";
        if (!string.IsNullOrWhiteSpace(request.EvidenceUrl) &&
            (!Uri.TryCreate(request.EvidenceUrl.Trim(), UriKind.Absolute, out var uri) ||
             uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return "证明链接必须是有效的 HTTP 或 HTTPS 地址。";
        return null;
    }

    private static string? ValidateSchedule(
        IReadOnlyList<ComprehensiveAssessmentScheduleNodeRequest> nodes)
    {
        if (nodes.GroupBy(x => x.NodeType).Any(x => x.Count() > 1))
            return "同一类时间节点只能配置一次。";
        var ordered = nodes.OrderBy(x => x.NodeType).ToArray();
        for (var index = 1; index < ordered.Length; index++)
        {
            if (ordered[index].ScheduledAt < ordered[index - 1].ScheduledAt)
                return "时间节点必须按测评流程的先后顺序配置。";
        }
        return null;
    }
}

public sealed record ComprehensiveAssessmentSchemeRequest(
    [Required, MaxLength(150)] string Name, int Version, Guid? CollegeId,
    ComprehensiveAssessmentRankingScope RankingScope, int PublicityDays,
    [MaxLength(1000)] string? Notes,
    [Required] IReadOnlyList<ComprehensiveAssessmentDimensionRequest> Dimensions,
    [Required] IReadOnlyList<ComprehensiveAssessmentRuleRequest> Rules);
public sealed record ComprehensiveAssessmentDimensionRequest(
    [Required, MaxLength(50)] string Code, [Required, MaxLength(100)] string Name,
    ComprehensiveAssessmentSourceType SourceType, decimal Weight, decimal MaxScore,
    int SortOrder, bool IsRequired, string? SettingsJson);
public sealed record ComprehensiveAssessmentRuleRequest(
    [Required] string DimensionCode, [Required, MaxLength(100)] string Category,
    [Required, MaxLength(100)] string Level, decimal Score, decimal? CategoryCap, int SortOrder);
public sealed record ComprehensiveAssessmentBatchRequest(
    Guid SchemeId, [Required, MaxLength(150)] string Name, [Required, MaxLength(20)] string AcademicYear,
    Guid? AcademicTermId, Guid? CollegeId, [MaxLength(1000)] string? Notes,
    bool LiveEstimationEnabled = true,
    IReadOnlyList<ComprehensiveAssessmentScheduleNodeRequest>? ScheduleNodes = null,
    IReadOnlyList<ComprehensiveAssessmentDimensionLockPlanRequest>? DimensionLocks = null);
public sealed record ComprehensiveAssessmentScheduleNodeRequest(
    ComprehensiveAssessmentScheduleNodeType NodeType, DateTimeOffset ScheduledAt,
    ComprehensiveAssessmentScheduleExecutionMode ExecutionMode = ComprehensiveAssessmentScheduleExecutionMode.Manual,
    [MaxLength(500)] string? Note = null);
public sealed record ComprehensiveAssessmentDimensionLockPlanRequest(Guid DimensionId, DateTimeOffset? PlannedLockAt);
public sealed record ComprehensiveAssessmentScheduleRequest(
    [Required] IReadOnlyList<ComprehensiveAssessmentScheduleNodeRequest> Nodes,
    [Required] IReadOnlyList<ComprehensiveAssessmentDimensionLockPlanRequest> DimensionLocks);
public sealed record LockAssessmentDimensionRequest(DateTimeOffset? DataCutoffAt = null);
public sealed record UnlockAssessmentDimensionRequest([Required, MaxLength(500)] string Reason);
public sealed record ChangeAssessmentBatchStatusRequest(ComprehensiveAssessmentBatchStatus Status);
public sealed record PublicationRequest([MaxLength(500)] string? Note, bool Force = false);
public sealed record ComprehensiveAssessmentDeclarationRequest(
    Guid BatchId, Guid RuleId, [Required, MaxLength(200)] string Title, DateOnly OccurredOn,
    [MaxLength(1000)] string? EvidenceDescription, [MaxLength(500)] string? EvidenceUrl);
public sealed class AssessmentDeclarationWithAttachments
{
    public Guid BatchId { get; init; }
    public Guid RuleId { get; init; }
    [Required, MaxLength(200)] public string Title { get; init; } = "";
    public DateOnly OccurredOn { get; init; }
    [MaxLength(1000)] public string? EvidenceDescription { get; init; }
    [MaxLength(500)] public string? EvidenceUrl { get; init; }
    public List<IFormFile> Files { get; init; } = [];
}
public sealed record ReviewAssessmentDeclarationRequest(bool Approved, decimal? ApprovedScore, [MaxLength(500)] string? Comment);
public sealed record ComprehensiveAssessmentAppealRequest(Guid BatchId, Guid? ResultDetailId, [Required, MaxLength(1000)] string Reason);
public sealed record ReviewAssessmentAppealRequest(bool Approved, [Required, MaxLength(500)] string Comment);
public sealed record AssessmentDeclarationView(
    Guid Id, Guid ComprehensiveAssessmentBatchId, string BatchName, Guid StudentId,
    string StudentNumber, string Name, string ClassName, Guid ComprehensiveAssessmentDimensionId,
    string DimensionName, decimal DimensionMaxScore, Guid? ComprehensiveAssessmentRuleId, string Title, string Category,
    string Level, DateOnly OccurredOn, string? EvidenceDescription, string? EvidenceUrl,
    decimal ClaimedScore, decimal? ApprovedScore, ComprehensiveAssessmentDeclarationStatus Status,
    DateTime? SubmittedAt, string? CounselorComment, string? CollegeComment, DateTime CreatedAt);
public sealed record ComprehensiveAssessmentLiveResultView(
    Guid Id, Guid StudentId, string StudentNumber, string Name, string ClassName,
    string MajorName, string CollegeName, decimal EstimatedTotalScore,
    int MissingRequiredDimensionCount, DateTime CalculatedAt,
    IReadOnlyList<ComprehensiveAssessmentLiveResultDetailView> Details);
public sealed record ComprehensiveAssessmentLiveResultDetailView(
    Guid Id, Guid ComprehensiveAssessmentDimensionId, string Name,
    ComprehensiveAssessmentSourceType SourceType, decimal Weight,
    ComprehensiveAssessmentSourceStatus SourceStatus, decimal? RawScore,
    decimal WeightedScore, bool IsLocked, int? LockVersion, string? Explanation);
