using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal sealed partial class CurriculumPlanCommands
{
    internal async Task<GraduationResult> CreateModule(
        Guid planId,
        CurriculumModuleRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await access.ModifiablePlanAsync(planId, cancellationToken);
        if (plan is null) return GraduationResult.Missing();
        var module = new CurriculumModule
        {
            CurriculumPlanId = plan.Id,
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            RequiredCredits = request.RequiredCredits,
            SortOrder = request.SortOrder
        };
        db.CurriculumModules.Add(module);
        return await SaveCreatedAsync(module.Id, cancellationToken);
    }

    internal async Task<GraduationResult> UpdateModule(
        Guid planId,
        Guid moduleId,
        CurriculumModuleRequest request,
        CancellationToken cancellationToken)
    {
        if (await access.ModifiablePlanAsync(planId, cancellationToken) is null) return GraduationResult.Missing();
        var module = await db.CurriculumModules
            .FirstOrDefaultAsync(x => x.Id == moduleId && x.CurriculumPlanId == planId, cancellationToken);
        if (module is null) return GraduationResult.Missing();
        module.Code = request.Code.Trim();
        module.Name = request.Name.Trim();
        module.RequiredCredits = request.RequiredCredits;
        module.SortOrder = request.SortOrder;
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<GraduationResult> DeleteModule(
        Guid planId,
        Guid moduleId,
        CancellationToken cancellationToken)
    {
        if (await access.ModifiablePlanAsync(planId, cancellationToken) is null) return GraduationResult.Missing();
        var module = await db.CurriculumModules
            .FirstOrDefaultAsync(x => x.Id == moduleId && x.CurriculumPlanId == planId, cancellationToken);
        if (module is null) return GraduationResult.Missing();
        db.CurriculumModules.Remove(module);
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<GraduationResult> AddCourse(
        Guid planId,
        Guid moduleId,
        CurriculumCourseRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await access.ModifiablePlanAsync(planId, cancellationToken);
        if (plan is null) return GraduationResult.Missing();
        if (!await db.CurriculumModules.AnyAsync(
                x => x.Id == moduleId && x.CurriculumPlanId == planId,
                cancellationToken))
            return GraduationResult.Missing();
        if (!await db.Courses.AnyAsync(
                x => x.Id == request.CourseId && x.IsEnabled,
                cancellationToken))
            return GraduationResult.Invalid(SharedResourceText.Get("CurriculumPlans.Messages.CourseUnavailable"));
        if (request.RecommendedSemester > plan.Major!.SchoolingYears * 2)
            return GraduationResult.Invalid(SharedResourceText.Get("CurriculumPlans.Messages.SuggestedTermOutOfRange"));
        if (await db.CurriculumCourses.AnyAsync(
                x => x.CurriculumModule!.CurriculumPlanId == planId &&
                     x.CourseId == request.CourseId,
                cancellationToken))
            return GraduationResult.Conflict("CurriculumPlans.Messages.CourseAlreadyInPlan");

        var item = new CurriculumCourse
        {
            CurriculumModuleId = moduleId,
            CourseId = request.CourseId,
            RecommendedSemester = request.RecommendedSemester,
            Type = request.Type,
            Notes = Normalize(request.Notes)
        };
        db.CurriculumCourses.Add(item);
        return await SaveCreatedAsync(item.Id, cancellationToken);
    }

    internal async Task<GraduationResult> AddCourseGroup(
        Guid planId,
        Guid moduleId,
        Guid groupId,
        CurriculumCourseGroupImportRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await access.ModifiablePlanAsync(planId, cancellationToken);
        if (plan is null) return GraduationResult.Missing();
        if (!await db.CurriculumModules.AnyAsync(
                x => x.Id == moduleId && x.CurriculumPlanId == planId,
                cancellationToken))
            return GraduationResult.Missing();

        var groupCourses = await db.CourseGroupCourses.AsNoTracking()
            .Where(x => x.CourseGroupId == groupId && x.Course!.IsEnabled)
            .Select(x => new { x.CourseId, x.RecommendedSemester })
            .ToListAsync(cancellationToken);
        if (groupCourses.Count == 0)
            return GraduationResult.Invalid(SharedResourceText.Get("CurriculumPlans.Messages.CourseGroupUnavailable"));
        if (groupCourses.Any(x => x.RecommendedSemester > plan.Major!.SchoolingYears * 2))
            return GraduationResult.Invalid(SharedResourceText.Get("CurriculumPlans.Messages.GroupSuggestedTermOutOfRange"));
        var courseIds = groupCourses.Select(x => x.CourseId).ToList();
        var existingCourseIds = await db.CurriculumCourses.AsNoTracking()
            .Where(x => x.CurriculumModule!.CurriculumPlanId == planId &&
                        courseIds.Contains(x.CourseId))
            .Select(x => x.CourseId)
            .ToListAsync(cancellationToken);
        if (existingCourseIds.Count > 0)
            return GraduationResult.Conflict("CurriculumPlans.Messages.GroupCourseAlreadyInPlan");

        db.CurriculumCourses.AddRange(groupCourses.Select(groupCourse => new CurriculumCourse
        {
            CurriculumModuleId = moduleId,
            CourseId = groupCourse.CourseId,
            RecommendedSemester = groupCourse.RecommendedSemester,
            Type = request.Type,
            Notes = Normalize(request.Notes)
        }));
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<GraduationResult> UpdateCourse(
        Guid planId,
        Guid moduleId,
        Guid itemId,
        CurriculumCourseRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await access.ModifiablePlanAsync(planId, cancellationToken);
        if (plan is null) return GraduationResult.Missing();
        var item = await db.CurriculumCourses
            .FirstOrDefaultAsync(x =>
                x.Id == itemId &&
                x.CurriculumModuleId == moduleId &&
                x.CurriculumModule!.CurriculumPlanId == planId,
                cancellationToken);
        if (item is null) return GraduationResult.Missing();
        if (!await db.Courses.AnyAsync(
                x => x.Id == request.CourseId && x.IsEnabled,
                cancellationToken))
            return GraduationResult.Invalid(SharedResourceText.Get("CurriculumPlans.Messages.CourseUnavailable"));
        if (request.RecommendedSemester > plan.Major!.SchoolingYears * 2)
            return GraduationResult.Invalid(SharedResourceText.Get("CurriculumPlans.Messages.SuggestedTermOutOfRange"));
        if (await db.CurriculumCourses.AnyAsync(
                x => x.Id != itemId &&
                     x.CurriculumModule!.CurriculumPlanId == planId &&
                     x.CourseId == request.CourseId,
                cancellationToken))
            return GraduationResult.Conflict("CurriculumPlans.Messages.CourseAlreadyInPlan");

        item.CourseId = request.CourseId;
        item.RecommendedSemester = request.RecommendedSemester;
        item.Type = request.Type;
        item.Notes = Normalize(request.Notes);
        return await SaveNoContentAsync(cancellationToken);
    }

    internal async Task<GraduationResult> DeleteCourse(
        Guid planId,
        Guid moduleId,
        Guid itemId,
        CancellationToken cancellationToken)
    {
        if (await access.ModifiablePlanAsync(planId, cancellationToken) is null) return GraduationResult.Missing();
        var item = await db.CurriculumCourses
            .FirstOrDefaultAsync(x =>
                x.Id == itemId &&
                x.CurriculumModuleId == moduleId &&
                x.CurriculumModule!.CurriculumPlanId == planId,
                cancellationToken);
        if (item is null) return GraduationResult.Missing();
        db.CurriculumCourses.Remove(item);
        return await SaveNoContentAsync(cancellationToken);
    }
}
