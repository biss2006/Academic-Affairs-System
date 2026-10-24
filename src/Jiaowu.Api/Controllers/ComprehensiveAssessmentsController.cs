using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/comprehensive-assessments")]
public sealed class ComprehensiveAssessmentsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.StudentAffairsAdmin;
    private const string SchemeEditors = Managers + "," + SystemRoles.CollegeAdmin;
    private const string Reviewers = SchemeEditors + "," + SystemRoles.Counselor;
    private const string Readers = Reviewers + "," + SystemRoles.Leader;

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
            x.Id, x.Name, x.Version, x.CollegeId, CollegeName = x.College != null ? x.College.Name : "全校",
            x.Status, x.RankingScope, x.PublicityDays, x.Notes, x.PublishedAt,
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
        var collegeId = currentUserDataScope.Current.Scope == DataScope.College
            ? currentUserDataScope.Current.CollegeId : request.CollegeId;
        if (currentUserDataScope.Current.Scope == DataScope.College && !collegeId.HasValue)
            return Forbid();

        var scheme = new ComprehensiveAssessmentScheme
        {
            Name = request.Name.Trim(), Version = request.Version, CollegeId = collegeId,
            RankingScope = request.RankingScope, PublicityDays = request.PublicityDays,
            Notes = request.Notes?.Trim(), CreatedByUserId = currentUserDataScope.Current.UserId
        };
        foreach (var input in request.Dimensions.OrderBy(x => x.SortOrder))
            scheme.Dimensions.Add(new ComprehensiveAssessmentDimension
            {
                Code = input.Code.Trim(), Name = input.Name.Trim(), SourceType = input.SourceType,
                Weight = input.Weight, MaxScore = input.MaxScore, SortOrder = input.SortOrder,
                IsRequired = input.IsRequired, SettingsJson = input.SettingsJson
            });
        foreach (var input in request.Rules.OrderBy(x => x.SortOrder))
        {
            var dimension = scheme.Dimensions.FirstOrDefault(x => x.Code.Equals(input.DimensionCode.Trim(), StringComparison.OrdinalIgnoreCase));
            if (dimension is null || dimension.SourceType != ComprehensiveAssessmentSourceType.Declaration)
                return ValidationProblem($"加扣分规则 {input.Category}/{input.Level} 未关联材料申报维度。");
            scheme.Rules.Add(new ComprehensiveAssessmentRule
            {
                Dimension = dimension, Category = input.Category.Trim(), Level = input.Level.Trim(),
                Score = input.Score, CategoryCap = input.CategoryCap, SortOrder = input.SortOrder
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
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Draft) return ConflictProblem("只有草稿方案可以发布。");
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
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Draft) return ConflictProblem("已发布方案不能原地修改，请新建版本。");

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        db.ComprehensiveAssessmentRules.RemoveRange(scheme.Rules);
        db.ComprehensiveAssessmentDimensions.RemoveRange(scheme.Dimensions);
        await db.SaveChangesAsync(token);
        scheme.Rules.Clear();
        scheme.Dimensions.Clear();
        scheme.Name = request.Name.Trim(); scheme.Version = request.Version;
        scheme.RankingScope = request.RankingScope; scheme.PublicityDays = request.PublicityDays;
        scheme.Notes = request.Notes?.Trim();
        if (currentUserDataScope.Current.Scope != DataScope.College) scheme.CollegeId = request.CollegeId;
        var dimensionsByCode = new Dictionary<string, ComprehensiveAssessmentDimension>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in request.Dimensions.OrderBy(x => x.SortOrder))
        {
            var dimension = new ComprehensiveAssessmentDimension
            {
                ComprehensiveAssessmentSchemeId = scheme.Id,
                Scheme = scheme,
                Code = input.Code.Trim(), Name = input.Name.Trim(), SourceType = input.SourceType,
                Weight = input.Weight, MaxScore = input.MaxScore, SortOrder = input.SortOrder,
                IsRequired = input.IsRequired, SettingsJson = input.SettingsJson
            };
            db.ComprehensiveAssessmentDimensions.Add(dimension);
            dimensionsByCode.Add(dimension.Code, dimension);
        }
        foreach (var input in request.Rules.OrderBy(x => x.SortOrder))
        {
            dimensionsByCode.TryGetValue(input.DimensionCode.Trim(), out var dimension);
            if (dimension is null || dimension.SourceType != ComprehensiveAssessmentSourceType.Declaration)
                return ValidationProblem($"加扣分规则 {input.Category}/{input.Level} 未关联材料申报维度。");
            var rule = new ComprehensiveAssessmentRule
            {
                ComprehensiveAssessmentSchemeId = scheme.Id,
                Scheme = scheme,
                ComprehensiveAssessmentDimensionId = dimension.Id,
                Dimension = dimension, Category = input.Category.Trim(), Level = input.Level.Trim(),
                Score = input.Score, CategoryCap = input.CategoryCap, SortOrder = input.SortOrder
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
            return ConflictProblem("只有草稿方案可以删除，已发布方案必须保留历史版本。");
        if (await db.ComprehensiveAssessmentBatches.AnyAsync(x => x.ComprehensiveAssessmentSchemeId == id, token))
            return ConflictProblem("该方案已被测评批次引用，不能删除。");

        db.ComprehensiveAssessmentSchemes.Remove(scheme);
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpGet("batches")]
    [Authorize(Roles = Readers + "," + SystemRoles.Student)]
    public async Task<ActionResult> GetBatches(CancellationToken token)
    {
        var studentId = currentUserDataScope.Current.Scope == DataScope.Self ? await CurrentStudentIdAsync(token) : null;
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
            x.Id, x.Name, x.AcademicYear, x.AcademicTermId, TermName = x.AcademicTerm != null ? x.AcademicTerm.Name : null,
            x.CollegeId, CollegeName = x.College != null ? x.College.Name : "全校", x.Status,
            x.CalculationStatus, x.CalculationError, x.CalculatedAt, x.PublicityStartsAt,
            x.PublicityEndsAt, x.PublishedAt, x.PublicationCount, x.Notes,
            SchemeName = x.Scheme!.Name, SchemeVersion = x.Scheme.Version,
            ResultCount = x.Results.Count, DeclarationCount = x.Declarations.Count,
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
            Rules = x.Scheme.Rules.OrderBy(r => r.SortOrder).Select(r => new
            { r.Id, r.ComprehensiveAssessmentDimensionId, DimensionName = r.Dimension!.Name,
                r.Category, r.Level, r.Score, r.CategoryCap })
        }).ToListAsync(token));
    }

    [HttpPost("batches")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> CreateBatch(ComprehensiveAssessmentBatchRequest request, CancellationToken token)
    {
        var scheme = await ScopedSchemes().AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.SchemeId, token);
        if (scheme is null) return NotFound("测评方案不存在或不在权限范围内。");
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Published) return ConflictProblem("只能使用已发布的测评方案。");
        var collegeId = currentUserDataScope.Current.Scope == DataScope.College
            ? currentUserDataScope.Current.CollegeId : request.CollegeId ?? scheme.CollegeId;
        if (scheme.CollegeId.HasValue && collegeId != scheme.CollegeId) return ValidationProblem("批次学院必须与方案适用学院一致。");
        if (request.AcademicTermId.HasValue && !await db.AcademicTerms.AnyAsync(x => x.Id == request.AcademicTermId, token))
            return ValidationProblem("学期不存在。");
        var batch = new ComprehensiveAssessmentBatch
        {
            ComprehensiveAssessmentSchemeId = scheme.Id, Name = request.Name.Trim(),
            AcademicYear = request.AcademicYear.Trim(), AcademicTermId = request.AcademicTermId,
            CollegeId = collegeId, Notes = request.Notes?.Trim(), CreatedByUserId = currentUserDataScope.Current.UserId
        };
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
        if (!allowed) return ConflictProblem("批次状态不能按该路径变更。");
        batch.Status = request.Status;
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("batches/{id:guid}/calculate")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> QueueCalculation(Guid id, CancellationToken token)
    {
        var batch = await EditableBatches().FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        if (batch.Status is ComprehensiveAssessmentBatchStatus.Draft or ComprehensiveAssessmentBatchStatus.Collecting)
            return ConflictProblem("请先结束采集并进入审核阶段。");
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return ConflictProblem("该批次正在后台计算。");
        batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
        batch.CalculationError = null;
        var outbox = await db.BackgroundJobOutboxMessages.FirstOrDefaultAsync(x =>
            x.JobKind == BackgroundJobKind.ComprehensiveAssessmentCalculation && x.JobId == id, token);
        if (outbox is null)
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(BackgroundJobKind.ComprehensiveAssessmentCalculation, id));
        else
        {
            outbox.State = BackgroundJobOutboxState.Pending; outbox.CompletedAt = null;
            outbox.ProcessingToken = null; outbox.LeaseExpiresAt = null; outbox.LastError = null;
        }
        await db.SaveChangesAsync(token);
        return Accepted(new { batch.Id, batch.CalculationStatus });
    }

    [HttpPost("batches/{id:guid}/publicize")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> Publicize(Guid id, PublicationRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().Include(x => x.Scheme).Include(x => x.Publications).FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        if (batch.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
            return ConflictProblem("测评结果尚未计算完成。");
        if (batch.Status is not (ComprehensiveAssessmentBatchStatus.Reviewing or ComprehensiveAssessmentBatchStatus.Publicizing or ComprehensiveAssessmentBatchStatus.Published))
            return ConflictProblem("当前批次不能进入公示。");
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
        if (batch.Status != ComprehensiveAssessmentBatchStatus.Publicizing) return ConflictProblem("批次尚未进入公示。");
        if (batch.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
            return ConflictProblem("结果需要重新计算并再次公示后才能正式发布。");
        if (batch.PublicityEndsAt > DateTime.UtcNow && !request.Force)
            return ConflictProblem("公示期尚未结束。如确需提前发布，必须明确确认强制发布。");
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x => x.ComprehensiveAssessmentBatchId == id && x.Status == ComprehensiveAssessmentAppealStatus.Submitted, token))
            return ConflictProblem("仍有待处理申诉，不能正式发布。");
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x =>
                x.ComprehensiveAssessmentBatchId == id &&
                x.Status == ComprehensiveAssessmentAppealStatus.Approved &&
                x.ReviewedAt >= batch.PublicityStartsAt, token))
            return ConflictProblem("存在本轮公示期间支持的申诉，请修正数据、重新计算并再次公示。");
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
    public async Task<ActionResult> GetResults(Guid id, int page = 1, int pageSize = 30, string? keyword = null, CancellationToken token = default)
    {
        if (!await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking()).AnyAsync(x => x.Id == id, token)) return NotFound();
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = ApplyResultScope(db.ComprehensiveAssessmentResults.AsNoTracking()).Where(x => x.ComprehensiveAssessmentBatchId == id);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) || x.Student.Name.Contains(value) || x.Student.AdministrativeClass!.Name.Contains(value));
        }
        var total = await query.CountAsync(token);
        var items = await query.OrderBy(x => x.ClassRank).ThenBy(x => x.Student!.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(x => new
            {
                x.Id, x.StudentId, x.Student!.StudentNumber, x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name, MajorName = x.Student.AdministrativeClass.Major!.Name,
                CollegeName = x.Student.AdministrativeClass.Major.College!.Name,
                x.TotalScore, x.ClassRank, x.MajorRank, x.CollegeRank, x.MissingRequiredDimensionCount,
                Details = x.Details.OrderBy(d => d.Dimension!.SortOrder).Select(d => new
                { d.Id, d.ComprehensiveAssessmentDimensionId, d.Dimension!.Name, d.Dimension.SourceType,
                    d.SourceStatus, d.RawScore, d.WeightedScore, d.Explanation })
            }).ToListAsync(token);
        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Readers)]
    public async Task<ActionResult> ExportResults(Guid id, CancellationToken token)
    {
        var batch = await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
            .Include(x => x.Scheme).ThenInclude(x => x!.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return NotFound();
        var dimensions = batch.Scheme!.Dimensions.OrderBy(x => x.SortOrder).ToArray();
        var results = await ApplyResultScope(db.ComprehensiveAssessmentResults.AsNoTracking())
            .Where(x => x.ComprehensiveAssessmentBatchId == id)
            .Include(x => x.Details)
            .Include(x => x.Student).ThenInclude(x => x!.AdministrativeClass).ThenInclude(x => x!.Major).ThenInclude(x => x!.College)
            .OrderBy(x => x.Student!.AdministrativeClass!.Code).ThenBy(x => x.ClassRank).ThenBy(x => x.Student!.StudentNumber)
            .ToListAsync(token);
        var headers = new List<string> { "学号", "姓名", "行政班", "专业", "学院", "总分", "班级排名", "专业排名", "学院排名", "缺失必需维度数" };
        headers.AddRange(dimensions.Select(x => $"{x.Name}原始分"));
        headers.AddRange(dimensions.Select(x => $"{x.Name}折算分"));
        var rows = results.Select(result =>
        {
            var values = new List<object?>
            {
                result.Student!.StudentNumber, result.Student.Name, result.Student.AdministrativeClass!.Name,
                result.Student.AdministrativeClass.Major!.Name, result.Student.AdministrativeClass.Major.College!.Name,
                result.TotalScore, result.ClassRank, result.MajorRank, result.CollegeRank, result.MissingRequiredDimensionCount
            };
            var detailMap = result.Details.ToDictionary(x => x.ComprehensiveAssessmentDimensionId);
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.RawScore));
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.WeightedScore));
            return (IReadOnlyList<object?>)values;
        }).ToList();
        var bytes = ExcelWorkbookHelper.Create("综合测评结果", headers, rows,
            ["导出内容只包含当前账号数据权限范围内的学生。", "原始分、折算分及排名均来自本批次最后一次成功计算快照。"]);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export("综合测评结果", ".xlsx", batch.Name));
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound("当前账号未关联学生档案。");
        var results = await db.ComprehensiveAssessmentResults.AsNoTracking()
            .Where(x => x.StudentId == studentId && (x.Batch!.Status == ComprehensiveAssessmentBatchStatus.Publicizing || x.Batch!.Status == ComprehensiveAssessmentBatchStatus.Published))
            .OrderByDescending(x => x.Batch!.AcademicYear).ThenByDescending(x => x.Batch!.CreatedAt)
            .Select(x => new
            {
                x.Id, BatchId = x.ComprehensiveAssessmentBatchId, BatchName = x.Batch!.Name, x.Batch.AcademicYear,
                x.Batch.Status, x.Batch.PublicityStartsAt, x.Batch.PublicityEndsAt, x.Batch.PublishedAt,
                x.TotalScore, x.ClassRank, x.MajorRank, x.CollegeRank, x.MissingRequiredDimensionCount,
                Details = x.Details.OrderBy(d => d.Dimension!.SortOrder).Select(d => new
                { d.Id, d.Dimension!.Name, d.Dimension.SourceType, d.Dimension.Weight, d.SourceStatus, d.RawScore, d.WeightedScore, d.Explanation })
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
    public async Task<ActionResult> CreateDeclaration(ComprehensiveAssessmentDeclarationRequest request, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound();
        var requestError = ValidateDeclaration(request);
        if (requestError is not null) return ValidationProblem(requestError);
        var rule = await db.ComprehensiveAssessmentRules.AsNoTracking().Include(x => x.Dimension).Include(x => x.Scheme)
            .FirstOrDefaultAsync(x => x.Id == request.RuleId, token);
        var batch = await db.ComprehensiveAssessmentBatches.FirstOrDefaultAsync(x => x.Id == request.BatchId, token);
        if (batch is null || rule is null || rule.ComprehensiveAssessmentSchemeId != batch.ComprehensiveAssessmentSchemeId)
            return ValidationProblem("批次或加分规则无效。");
        if (batch.Status != ComprehensiveAssessmentBatchStatus.Collecting) return ConflictProblem("当前批次不在材料采集期。");
        if (!await StudentBelongsToBatch(studentId.Value, batch, token)) return Forbid();
        if (await db.ComprehensiveAssessmentDeclarations.AnyAsync(x =>
                x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId &&
                x.ComprehensiveAssessmentRuleId == rule.Id && x.Title == request.Title.Trim() &&
                x.OccurredOn == request.OccurredOn &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Rejected &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Withdrawn, token))
            return ConflictProblem("同一批次中已存在相同项目、规则和日期的申报材料。");
        var declaration = new ComprehensiveAssessmentDeclaration
        {
            ComprehensiveAssessmentBatchId = batch.Id, StudentId = studentId.Value,
            ComprehensiveAssessmentDimensionId = rule.ComprehensiveAssessmentDimensionId,
            ComprehensiveAssessmentRuleId = rule.Id, Title = request.Title.Trim(), Category = rule.Category,
            Level = rule.Level, OccurredOn = request.OccurredOn, EvidenceDescription = request.EvidenceDescription?.Trim(),
            EvidenceUrl = request.EvidenceUrl?.Trim(), ClaimedScore = rule.Score
        };
        db.ComprehensiveAssessmentDeclarations.Add(declaration);
        await db.SaveChangesAsync(token);
        return Created(string.Empty, new { declaration.Id });
    }

    [HttpPut("declarations/{id:guid}")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> UpdateDeclaration(Guid id, ComprehensiveAssessmentDeclarationRequest request, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound();
        var requestError = ValidateDeclaration(request);
        if (requestError is not null) return ValidationProblem(requestError);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return NotFound();
        if (item.Batch!.Status != ComprehensiveAssessmentBatchStatus.Collecting ||
            item.Status is not (ComprehensiveAssessmentDeclarationStatus.Draft or ComprehensiveAssessmentDeclarationStatus.Rejected))
            return ConflictProblem("只有采集期内的草稿或已驳回材料可以修改。");
        if (request.BatchId != item.ComprehensiveAssessmentBatchId)
            return ValidationProblem("不能将材料移动到其他测评批次。");
        var rule = await db.ComprehensiveAssessmentRules.AsNoTracking().FirstOrDefaultAsync(x =>
            x.Id == request.RuleId &&
            x.ComprehensiveAssessmentSchemeId == item.Batch.ComprehensiveAssessmentSchemeId, token);
        if (rule is null) return ValidationProblem("加分规则无效。");
        if (await db.ComprehensiveAssessmentDeclarations.AnyAsync(x =>
                x.Id != id && x.ComprehensiveAssessmentBatchId == item.ComprehensiveAssessmentBatchId &&
                x.StudentId == studentId && x.ComprehensiveAssessmentRuleId == rule.Id &&
                x.Title == request.Title.Trim() && x.OccurredOn == request.OccurredOn &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Rejected &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Withdrawn, token))
            return ConflictProblem("同一批次中已存在相同项目、规则和日期的申报材料。");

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
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpDelete("declarations/{id:guid}")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> DeleteDeclaration(Guid id, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return NotFound();
        if (item.Batch!.Status != ComprehensiveAssessmentBatchStatus.Collecting ||
            item.Status != ComprehensiveAssessmentDeclarationStatus.Draft)
            return ConflictProblem("只有采集期内的草稿可以删除。");
        db.ComprehensiveAssessmentDeclarations.Remove(item);
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("declarations/{id:guid}/withdraw")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> WithdrawDeclaration(Guid id, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return NotFound();
        if (item.Batch!.Status != ComprehensiveAssessmentBatchStatus.Collecting ||
            item.Status != ComprehensiveAssessmentDeclarationStatus.Submitted)
            return ConflictProblem("只有采集期内尚未审核的材料可以撤回。");
        item.Status = ComprehensiveAssessmentDeclarationStatus.Withdrawn;
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("declarations/{id:guid}/submit")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> SubmitDeclaration(Guid id, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return NotFound();
        if (item.Batch!.Status != ComprehensiveAssessmentBatchStatus.Collecting || item.Status != ComprehensiveAssessmentDeclarationStatus.Draft)
            return ConflictProblem("该材料当前不能提交。");
        item.Status = ComprehensiveAssessmentDeclarationStatus.Submitted;
        item.SubmittedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpGet("declarations/pending")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> PendingDeclarations(
        int page = 1, int pageSize = 30, Guid? batchId = null, string? keyword = null,
        CancellationToken token = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var query = ApplyDeclarationScope(db.ComprehensiveAssessmentDeclarations.AsNoTracking())
            .Where(x => x.Status == ComprehensiveAssessmentDeclarationStatus.Submitted || x.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved);
        var current = currentUserDataScope.Current;
        query = current.Scope == DataScope.Class && current.IsInRole(SystemRoles.Counselor)
            ? query.Where(x => x.Status == ComprehensiveAssessmentDeclarationStatus.Submitted)
            : query.Where(x => x.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved);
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
        var item = await ApplyDeclarationScope(db.ComprehensiveAssessmentDeclarations).Include(x => x.Dimension).FirstOrDefaultAsync(x => x.Id == id, token);
        if (item is null) return NotFound();
        var current = currentUserDataScope.Current;
        var counselorStage = current.Scope == DataScope.Class && current.IsInRole(SystemRoles.Counselor);
        if (counselorStage)
        {
            if (item.Status != ComprehensiveAssessmentDeclarationStatus.Submitted) return ConflictProblem("材料不在辅导员初审阶段。");
            if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment)) return ValidationProblem("驳回时必须填写审核意见。");
            item.CounselorReviewedByUserId = current.UserId; item.CounselorReviewedAt = DateTime.UtcNow;
            item.CounselorComment = request.Comment?.Trim();
            item.Status = request.Approved ? ComprehensiveAssessmentDeclarationStatus.CounselorApproved : ComprehensiveAssessmentDeclarationStatus.Rejected;
        }
        else
        {
            if (item.Status != ComprehensiveAssessmentDeclarationStatus.CounselorApproved)
                return ConflictProblem("材料不在学院复核阶段。");
            if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment)) return ValidationProblem("驳回时必须填写审核意见。");
            if (request.Approved && request.ApprovedScore.HasValue &&
                Math.Abs(request.ApprovedScore.Value) > item.Dimension!.MaxScore)
                return ValidationProblem("复核分值不能超过所属维度满分的绝对值。");
            item.CollegeReviewedByUserId = current.UserId; item.CollegeReviewedAt = DateTime.UtcNow;
            item.CollegeComment = request.Comment?.Trim(); item.ApprovedScore = request.Approved ? request.ApprovedScore ?? item.ClaimedScore : null;
            item.Status = request.Approved ? ComprehensiveAssessmentDeclarationStatus.Approved : ComprehensiveAssessmentDeclarationStatus.Rejected;
        }
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpPost("appeals")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> CreateAppeal(ComprehensiveAssessmentAppealRequest request, CancellationToken token)
    {
        var studentId = await RequireCurrentStudentIdAsync(token);
        if (!studentId.HasValue) return NotFound();
        var batch = await db.ComprehensiveAssessmentBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.BatchId, token);
        if (batch is null || batch.Status != ComprehensiveAssessmentBatchStatus.Publicizing || batch.PublicityEndsAt < DateTime.UtcNow)
            return ConflictProblem("当前不在结果公示申诉期。");
        if (!await db.ComprehensiveAssessmentResults.AnyAsync(x => x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId, token))
            return Forbid();
        if (request.ResultDetailId.HasValue && !await db.ComprehensiveAssessmentResultDetails.AnyAsync(x =>
                x.Id == request.ResultDetailId && x.Result!.ComprehensiveAssessmentBatchId == batch.Id &&
                x.Result.StudentId == studentId, token))
            return ValidationProblem("申诉明细不属于当前学生的本批次结果。");
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x => x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId && x.Status == ComprehensiveAssessmentAppealStatus.Submitted, token))
            return ConflictProblem("该批次已有待处理申诉。");
        var appeal = new ComprehensiveAssessmentAppeal
        {
            ComprehensiveAssessmentBatchId = batch.Id, StudentId = studentId.Value,
            ComprehensiveAssessmentResultDetailId = request.ResultDetailId, Reason = request.Reason.Trim()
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
        CancellationToken token = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var studentId = currentUserDataScope.Current.Scope == DataScope.Self ? await CurrentStudentIdAsync(token) : null;
        var query = db.ComprehensiveAssessmentAppeals.AsNoTracking();
        query = studentId.HasValue ? query.Where(x => x.StudentId == studentId) : ApplyAppealScope(query);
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
            x.Id, x.ComprehensiveAssessmentBatchId, BatchName = x.Batch!.Name, x.StudentId,
            x.Student!.StudentNumber, x.Student.Name, ClassName = x.Student.AdministrativeClass!.Name,
            x.ComprehensiveAssessmentResultDetailId, DimensionName = x.ResultDetail != null ? x.ResultDetail.Dimension!.Name : null,
            x.Reason, x.Status, x.ReviewComment, x.ReviewedAt, x.CreatedAt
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
        if (item.Status != ComprehensiveAssessmentAppealStatus.Submitted) return ConflictProblem("申诉已经处理。");
        item.Status = request.Approved ? ComprehensiveAssessmentAppealStatus.Approved : ComprehensiveAssessmentAppealStatus.Rejected;
        item.ReviewComment = request.Comment.Trim(); item.ReviewedByUserId = currentUserDataScope.Current.UserId; item.ReviewedAt = DateTime.UtcNow;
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
        var current = currentUserDataScope.Current;
        return current.Scope == DataScope.College
            ? db.ComprehensiveAssessmentSchemes.Where(x => x.CollegeId == current.CollegeId)
            : db.ComprehensiveAssessmentSchemes;
    }

    private IQueryable<ComprehensiveAssessmentBatch> EditableBatches()
    {
        var current = currentUserDataScope.Current;
        return current.Scope == DataScope.College
            ? db.ComprehensiveAssessmentBatches.Where(x => x.CollegeId == current.CollegeId)
            : db.ComprehensiveAssessmentBatches;
    }

    private IQueryable<ComprehensiveAssessmentBatch> ApplyBatchScope(IQueryable<ComprehensiveAssessmentBatch> query)
    {
        var current = currentUserDataScope.Current;
        if (current.Scope == DataScope.College) return query.Where(x => x.CollegeId == null || x.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class) return query.Where(x => x.CollegeId == null || x.CollegeId == current.CollegeId);
        return query;
    }

    private IQueryable<ComprehensiveAssessmentResult> ApplyResultScope(IQueryable<ComprehensiveAssessmentResult> query)
    {
        var current = currentUserDataScope.Current;
        if (current.Scope == DataScope.College) return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class) return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    private IQueryable<ComprehensiveAssessmentDeclaration> ApplyDeclarationScope(IQueryable<ComprehensiveAssessmentDeclaration> query)
    {
        var current = currentUserDataScope.Current;
        if (current.Scope == DataScope.College) return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class) return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    private IQueryable<ComprehensiveAssessmentAppeal> ApplyAppealScope(IQueryable<ComprehensiveAssessmentAppeal> query)
    {
        var current = currentUserDataScope.Current;
        if (current.Scope == DataScope.College) return query.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.CollegeId);
        if (current.Scope == DataScope.Class) return query.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return query;
    }

    private Guid? RestrictedCollegeId() => currentUserDataScope.Current.Scope == DataScope.College
        ? currentUserDataScope.Current.CollegeId ?? Guid.Empty : null;

    private async Task<Guid?> CurrentStudentIdAsync(CancellationToken token)
    {
        if (!currentUserDataScope.Current.IsInRole(SystemRoles.Student)) return null;
        return await db.Students.AsNoTracking().Where(x => x.UserId == currentUserDataScope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(token);
    }
    private Task<Guid?> RequireCurrentStudentIdAsync(CancellationToken token) => CurrentStudentIdAsync(token);

    private async Task<bool> StudentBelongsToBatch(Guid studentId, ComprehensiveAssessmentBatch batch, CancellationToken token) =>
        await db.Students.AsNoTracking().AnyAsync(x => x.Id == studentId &&
            (!batch.CollegeId.HasValue || x.AdministrativeClass!.Major!.CollegeId == batch.CollegeId), token);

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
            Version = batch.Publications.Count + 1, Type = type,
            PublishedByUserId = currentUserDataScope.Current.UserId, PublishedAt = now, Note = note?.Trim()
        };
        db.ComprehensiveAssessmentPublications.Add(publication);
        batch.Publications.Add(publication);
    }

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Status = StatusCodes.Status409Conflict,
        Title = "无法完成",
        Detail = detail
    });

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

    private static string? ValidateDeclaration(ComprehensiveAssessmentDeclarationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title)) return "项目名称不能为空。";
        if (request.OccurredOn == default) return "发生日期不能为空。";
        if (string.IsNullOrWhiteSpace(request.EvidenceDescription) && string.IsNullOrWhiteSpace(request.EvidenceUrl))
            return "证明说明和证明链接至少填写一项。";
        if (!string.IsNullOrWhiteSpace(request.EvidenceUrl) &&
            (!Uri.TryCreate(request.EvidenceUrl.Trim(), UriKind.Absolute, out var uri) ||
             uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return "证明链接必须是有效的 HTTP 或 HTTPS 地址。";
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
    Guid? AcademicTermId, Guid? CollegeId, [MaxLength(1000)] string? Notes);
public sealed record ChangeAssessmentBatchStatusRequest(ComprehensiveAssessmentBatchStatus Status);
public sealed record PublicationRequest([MaxLength(500)] string? Note, bool Force = false);
public sealed record ComprehensiveAssessmentDeclarationRequest(
    Guid BatchId, Guid RuleId, [Required, MaxLength(200)] string Title, DateOnly OccurredOn,
    [MaxLength(1000)] string? EvidenceDescription, [MaxLength(500)] string? EvidenceUrl);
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
