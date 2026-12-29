using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Domain;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Commands;

internal sealed class SchemeCommands(AppDbContext context, AssessmentReviewAccess review,
    IStringLocalizer<SharedResource>? resources) : AssessmentCommand(context, review, resources)
{
    public async Task<AssessmentResult> CreateScheme(ComprehensiveAssessmentSchemeRequest request, CancellationToken token)
    {
        var error = ValidateScheme(request);
        if (error is not null) return new Invalid(error);
        var collegeId = AssessmentScope.Scope == DataScope.College
            ? AssessmentScope.CollegeId : request.CollegeId;
        if (AssessmentScope.Scope == DataScope.College && !collegeId.HasValue)
            return new Denied();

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
                return new Invalid(SharedResourceText.Get(localizer, "Assessments.Rule.MissingDeclarationDimension", input.Category, input.Level));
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
        return new Added(new { scheme.Id });
    }

    public async Task<AssessmentResult> PublishScheme(Guid id, CancellationToken token)
    {
        var scheme = await EditableSchemes().FirstOrDefaultAsync(x => x.Id == id, token);
        if (scheme is null) return new Missing();
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Draft) return new Blocked(SharedResourceText.Get("Assessments.Scheme.DraftCanPublish"));
        scheme.Status = ComprehensiveAssessmentSchemeStatus.Published;
        scheme.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(token);
        return new Saved();
    }

    public async Task<AssessmentResult> UpdateScheme(Guid id, ComprehensiveAssessmentSchemeRequest request, CancellationToken token)
    {
        var error = ValidateScheme(request);
        if (error is not null) return new Invalid(error);
        var scheme = await EditableSchemes().Include(x => x.Dimensions).Include(x => x.Rules)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (scheme is null) return new Missing();
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Draft) return new Blocked(SharedResourceText.Get("Assessments.Scheme.PublishedCreateVersion"));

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
                return new Invalid(SharedResourceText.Get(localizer, "Assessments.Rule.MissingDeclarationDimension", input.Category, input.Level));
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
        return new Saved();
    }

    public async Task<AssessmentResult> DeleteScheme(Guid id, CancellationToken token)
    {
        var scheme = await EditableSchemes().FirstOrDefaultAsync(x => x.Id == id, token);
        if (scheme is null) return new Missing();
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Draft)
            return new Blocked(SharedResourceText.Get("Assessments.Scheme.DraftCanDelete"));
        if (await db.ComprehensiveAssessmentBatches.AnyAsync(x => x.ComprehensiveAssessmentSchemeId == id, token))
            return new Blocked(SharedResourceText.Get("Assessments.Scheme.InUseCannotDelete"));

        db.ComprehensiveAssessmentSchemes.Remove(scheme);
        await db.SaveChangesAsync(token);
        return new Saved();
    }

    private string? ValidateScheme(ComprehensiveAssessmentSchemeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return SharedResourceText.Get(localizer, "Assessments.Scheme.NameRequired");
        if (request.Version < 1) return SharedResourceText.Get(localizer, "Assessments.Scheme.VersionPositive");
        if (request.PublicityDays is < 1 or > 30) return SharedResourceText.Get(localizer, "Assessments.Scheme.PublicityDaysRange");
        if (request.Dimensions.Count == 0) return SharedResourceText.Get(localizer, "Assessments.Scheme.DimensionRequired");
        if (request.Dimensions.Sum(x => x.Weight) != 100) return SharedResourceText.Get(localizer, "Assessments.Scheme.WeightsTotal100");
        if (request.Dimensions.Any(x => string.IsNullOrWhiteSpace(x.Code) || string.IsNullOrWhiteSpace(x.Name) || x.Weight < 0 || x.MaxScore <= 0))
            return SharedResourceText.Get(localizer, "Assessments.Scheme.InvalidDimension");
        if (request.Dimensions.Select(x => x.Code.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Dimensions.Count)
            return SharedResourceText.Get(localizer, "Assessments.Scheme.DuplicateDimensionCode");
        var declarationCodes = request.Dimensions
            .Where(x => x.SourceType == ComprehensiveAssessmentSourceType.Declaration)
            .Select(x => x.Code.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (request.Rules.Any(x => string.IsNullOrWhiteSpace(x.Category) || string.IsNullOrWhiteSpace(x.Level) ||
                                   !declarationCodes.Contains(x.DimensionCode.Trim())))
            return SharedResourceText.Get(localizer, "Assessments.Scheme.InvalidRule");
        return null;
    }
}
