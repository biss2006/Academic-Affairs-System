using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal sealed partial class CurriculumPlanCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly CurriculumPlanAccess access = new(db, currentUserDataScope);

    internal async Task<GraduationResult> Create(
        CurriculumPlanRequest request,
        CancellationToken cancellationToken)
    {
        var major = await access.FindAccessibleMajorAsync(request.MajorId, cancellationToken);
        if (major is null) return GraduationResult.Invalid(SharedResourceText.Get("CurriculumPlans.Messages.MajorUnavailable"));

        var plan = new CurriculumPlan
        {
            MajorId = request.MajorId,
            Name = request.Name.Trim(),
            Version = request.Version.Trim(),
            EffectiveGrade = request.EffectiveGrade,
            TotalCredits = request.TotalCredits,
            Description = Normalize(request.Description)
        };
        db.CurriculumPlans.Add(plan);
        return await SaveCreatedAsync(plan.Id, cancellationToken);
    }

    internal async Task<GraduationResult> Update(
        Guid id,
        CurriculumPlanRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await access.EditablePlanAsync(id, cancellationToken);
        if (plan is null) return GraduationResult.Missing();
        if (!CurriculumPlanEditingPolicy.CanModifyContent(plan.Status))
            return GraduationResult.Conflict("CurriculumPlans.Messages.ArchivedCannotEdit");
        if (!CurriculumPlanEditingPolicy.CanChangeApplicability(plan.Status) &&
            (plan.MajorId != request.MajorId ||
             plan.EffectiveGrade != request.EffectiveGrade ||
             !string.Equals(plan.Version, request.Version.Trim(), StringComparison.Ordinal)))
        {
            return GraduationResult.Conflict("CurriculumPlans.Messages.PublishedEditLimits");
        }
        var major = await access.FindAccessibleMajorAsync(request.MajorId, cancellationToken);
        if (major is null) return GraduationResult.Invalid(SharedResourceText.Get("CurriculumPlans.Messages.MajorUnavailable"));

        plan.MajorId = request.MajorId;
        plan.Name = request.Name.Trim();
        plan.Version = request.Version.Trim();
        plan.EffectiveGrade = request.EffectiveGrade;
        plan.TotalCredits = request.TotalCredits;
        plan.Description = Normalize(request.Description);
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<GraduationResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var plan = await access.EditablePlanAsync(id, cancellationToken);
        if (plan is null) return GraduationResult.Missing();
        if (plan.Status != CurriculumPlanStatus.Draft)
            return GraduationResult.Conflict("CurriculumPlans.Messages.OnlyDraftCanDelete");
        db.CurriculumPlans.Remove(plan);
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<GraduationResult> Clone(
        Guid id,
        CloneCurriculumPlanRequest request,
        CancellationToken cancellationToken)
    {
        var source = await access.ScopedPlans()
            .AsNoTracking()
            .Include(x => x.Modules)
            .ThenInclude(x => x.Courses)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (source is null) return GraduationResult.Missing();

        var copy = new CurriculumPlan
        {
            MajorId = source.MajorId,
            Name = request.Name.Trim(),
            Version = request.Version.Trim(),
            EffectiveGrade = request.EffectiveGrade,
            TotalCredits = source.TotalCredits,
            Description = source.Description,
            Modules = source.Modules.Select(module => new CurriculumModule
            {
                Code = module.Code,
                Name = module.Name,
                RequiredCredits = module.RequiredCredits,
                SortOrder = module.SortOrder,
                Courses = module.Courses.Select(course => new CurriculumCourse
                {
                    CourseId = course.CourseId,
                    RecommendedSemester = course.RecommendedSemester,
                    Type = course.Type,
                    Notes = course.Notes
                }).ToList()
            }).ToList()
        };
        db.CurriculumPlans.Add(copy);
        return await SaveCreatedAsync(copy.Id, cancellationToken);
    }

    internal async Task<GraduationResult> Publish(Guid id, CancellationToken cancellationToken)
    {
        return await db.ExecuteInRetriableTransactionAsync<GraduationResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var plan = await access.ScopedPlans()
                    .Include(x => x.Major)
                    .Include(x => x.Modules)
                    .ThenInclude(x => x.Courses)
                    .ThenInclude(x => x.Course)
                    .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
                if (plan is null) return GraduationResult.Missing();
                if (plan.Status != CurriculumPlanStatus.Draft)
                    return GraduationResult.Conflict("Assessments.Scheme.DraftCanPublish");
                if (plan.Modules.Count == 0 ||
                    plan.Modules.Any(x => x.Courses.Count == 0))
                    return GraduationResult.Conflict("CurriculumPlans.Messages.ModuleCoursesRequired");
                if (plan.Modules.Sum(x => x.RequiredCredits) != plan.TotalCredits)
                    return GraduationResult.Conflict("CurriculumPlans.Messages.MinimumCreditsMustMatchTotal");
                if (plan.Modules.Any(module =>
                        module.Courses.Sum(x => x.Course!.Credits) <
                        module.RequiredCredits))
                    return GraduationResult.Conflict("CurriculumPlans.Messages.ModuleCreditsBelowMinimum");
                if (plan.Modules.SelectMany(x => x.Courses)
                    .GroupBy(x => x.CourseId)
                    .Any(x => x.Count() > 1))
                    return GraduationResult.Conflict("CurriculumPlans.Messages.CourseRepeatedAcrossModules");
                if (plan.Modules.SelectMany(x => x.Courses).Any(x =>
                        x.RecommendedSemester >
                        plan.Major!.SchoolingYears * 2))
                    return GraduationResult.Conflict("CurriculumPlans.Messages.SuggestedTermOutOfRange");

                var previousPlans = await access.ScopedPlans()
                    .Where(x =>
                        x.Id != plan.Id &&
                        x.MajorId == plan.MajorId &&
                        x.EffectiveGrade == plan.EffectiveGrade &&
                        x.Status == CurriculumPlanStatus.Published)
                    .ToListAsync(cancellationToken);
                foreach (var previous in previousPlans)
                {
                    previous.Status = CurriculumPlanStatus.Archived;
                }

                plan.Status = CurriculumPlanStatus.Published;
                plan.PublishedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new GraduationResult(GraduationStatus.Saved);
            },
            cancellationToken);
    }

    private async Task<GraduationResult> SaveCreatedAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new GraduationResult(GraduationStatus.Created, new { id });
        }
        catch (DbUpdateException)
        {
            return GraduationResult.Conflict("CurriculumPlans.Messages.DuplicatePlanConfiguration");
        }
    }

    private async Task<GraduationResult> SaveNoContentAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new GraduationResult(GraduationStatus.Saved);
        }
        catch (DbUpdateException)
        {
            return GraduationResult.Conflict("CurriculumPlans.Messages.DuplicateOrReferenced");
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
