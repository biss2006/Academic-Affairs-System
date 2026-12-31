using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Modules.Graduation.Domain;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

internal sealed partial class AcademicPlanningQueries
{
    internal async Task<GraduationResult> Simulate(
        AcademicPlanningRequest request,
        CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(cancellationToken);
        if (loaded.Error is not null) return loaded.Error;
        var context = loaded.Context!;

        var selections = request.Terms
            .SelectMany(term => term.CourseIds.Select(courseId => new
            {
                term.Semester,
                CourseId = courseId
            }))
            .ToList();
        var duplicate = selections
            .GroupBy(x => x.CourseId)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            return GraduationResult.Invalid(SharedResourceText.Get("AcademicPlanning.Messages.DuplicateCourseTerm"));
        if (request.Terms.Any(x =>
                x.Semester < context.NextSemester ||
                x.Semester > context.NextSemester + 12))
            return GraduationResult.Invalid(SharedResourceText.Get("AcademicPlanning.Messages.TermOutOfRange"));

        var invalidCourse = selections.FirstOrDefault(x =>
            !context.CourseById.ContainsKey(x.CourseId));
        if (invalidCourse is not null)
            return GraduationResult.Invalid(SharedResourceText.Get("AcademicPlanning.Messages.CourseOutsidePlan"));
        var alreadyHandled = selections.FirstOrDefault(x =>
            context.PassedCourseIds.Contains(x.CourseId) ||
            context.InProgressCourseIds.Contains(x.CourseId));
        if (alreadyHandled is not null)
            return GraduationResult.Invalid(SharedResourceText.Get("AcademicPlanning.Messages.AlreadyTakingOrCompleted"));

        var plannedSemesters = selections.ToDictionary(
            x => x.CourseId,
            x => x.Semester);
        var projectedCourseIds = context.PassedCourseIds
            .Concat(context.InProgressCourseIds)
            .Concat(plannedSemesters.Keys)
            .ToHashSet();
        var completion = CurriculumCompletionRules.Evaluate(
            context.Plan.Modules,
            projectedCourseIds);
        var addedCredits = context.Courses
            .Where(x =>
                !context.PassedCourseIds.Contains(x.CourseId) &&
                (context.InProgressCourseIds.Contains(x.CourseId) ||
                 plannedSemesters.ContainsKey(x.CourseId)))
            .Sum(x => x.Credits);
        var projectedEarnedCredits = context.EarnedCredits + addedCredits;
        var creditGap = Math.Max(
            context.Plan.TotalCredits - projectedEarnedCredits,
            0);
        var prerequisiteIssues = AcademicPlanningRules.FindPrerequisiteIssues(
            context.CourseSnapshots,
            context.PassedCourseIds,
            context.InProgressCourseIds,
            plannedSemesters);
        var conflicts = prerequisiteIssues.Select(issue =>
        {
            var course = context.CourseById[issue.CourseId];
            var prerequisite = context.AllCourseLabels.GetValueOrDefault(
                issue.PrerequisiteCourseId,
                new CourseLabel(
                    issue.PrerequisiteCourseId,
                    SharedResourceText.Get("AcademicPlanning.Courses.Unknown"),
                    SharedResourceText.Get("AcademicPlanning.Courses.UnknownPrerequisite")));
            return new
            {
                Type = "Prerequisite",
                issue.CourseId,
                course.CourseName,
                PrerequisiteCourseId = prerequisite.CourseId,
                PrerequisiteCourseName = prerequisite.CourseName,
                issue.PlannedSemester,
                issue.PrerequisitePlannedSemester,
                Message = issue.PrerequisitePlannedSemester.HasValue
                    ? SharedResourceText.Get("AcademicPlanning.Conflicts.PrerequisiteOrder", prerequisite.CourseName, course.CourseName)
                    : SharedResourceText.Get("AcademicPlanning.Conflicts.MissingPrerequisite", course.CourseName, prerequisite.CourseName)
            };
        }).ToList();
        var workloadWarnings = request.Terms
            .Select(term => new
            {
                term.Semester,
                Credits = term.CourseIds.Sum(courseId =>
                    context.CourseById.GetValueOrDefault(courseId)?.Credits ?? 0)
            })
            .Where(x =>
                x.Credits > AcademicPlanningRules.HeavySemesterCreditLimit)
            .Select(x => new
            {
                Type = "Workload",
                x.Semester,
                x.Credits,
                Message =
                    SharedResourceText.Get("AcademicPlanning.Conflicts.Workload", x.Semester, x.Credits, AcademicPlanningRules.HeavySemesterCreditLimit)
            })
            .ToList();
        var timingWarnings = selections
            .Select(item => new
            {
                item.Semester,
                Course = context.CourseById[item.CourseId]
            })
            .Where(x => x.Semester < x.Course.RecommendedSemester)
            .Select(x => new
            {
                Type = "EarlyCourse",
                x.Course.CourseId,
                x.Course.CourseName,
                x.Semester,
                x.Course.RecommendedSemester,
                Message =
                    SharedResourceText.Get("AcademicPlanning.Conflicts.EarlyCourse", x.Course.CourseName)
            })
            .ToList();

        var unresolvedFailedCourseCount = context.FailedCourseIds.Count(
            courseId => !projectedCourseIds.Contains(courseId));
        var conclusion = GraduationAuditRules.Evaluate(
            true,
            context.Student.Status,
            context.Plan.TotalCredits,
            projectedEarnedCredits,
            completion.RequirementCount,
            completion.PassedRequirementCount,
            unresolvedFailedCourseCount);
        var latestPlannedSemester = plannedSemesters.Count == 0
            ? context.NextSemester - 1
            : plannedSemesters.Values.Max();
        var estimatedSemester =
            AcademicPlanningRules.EstimateCompletionSemester(
                context.NextSemester,
                latestPlannedSemester,
                creditGap,
                completion.RequirementCount -
                completion.PassedRequirementCount);
        var remainingRequiredSemesterFloor = context.Courses
            .Where(course =>
                course.Type == CurriculumCourseType.Required &&
                !projectedCourseIds.Contains(course.CourseId))
            .Select(course => course.RecommendedSemester)
            .DefaultIfEmpty(estimatedSemester)
            .Max();
        estimatedSemester = Math.Max(
            estimatedSemester,
            remainingRequiredSemesterFloor);
        var planCompletedCredits = context.Courses
            .Where(x => projectedCourseIds.Contains(x.CourseId))
            .Sum(x => x.Credits);

        return GraduationResult.Found(new
        {
            Projected = new
            {
                EarnedCredits = projectedEarnedCredits,
                PlanCompletedCredits = planCompletedCredits,
                CreditGap = creditGap,
                CompletionRate = context.Plan.TotalCredits <= 0
                    ? 0
                    : Math.Min(100, Math.Round(
                        planCompletedCredits / context.Plan.TotalCredits * 100,
                        1)),
                completion.RequirementCount,
                completion.PassedRequirementCount,
                completion.MissingRequirements,
                UnresolvedFailedCourseCount = unresolvedFailedCourseCount,
                GraduationConclusion = conclusion,
                EstimatedGraduationSemester = estimatedSemester,
                EstimatedGraduationTerm = FormatSemester(
                    context.Student.AdministrativeClass!.Grade,
                    estimatedSemester),
                IsBeyondStandard =
                    estimatedSemester >
                    context.Plan.Major!.SchoolingYears * 2
            },
            Conflicts = conflicts,
            Warnings = workloadWarnings.Cast<object>()
                .Concat(timingWarnings)
                .ToList(),
            TermSummaries = request.Terms
                .OrderBy(x => x.Semester)
                .Select(term => new
                {
                    term.Semester,
                    Label = FormatSemester(
                        context.Student.AdministrativeClass!.Grade,
                        term.Semester),
                    CourseCount = term.CourseIds.Count,
                    Credits = term.CourseIds.Sum(courseId =>
                        context.CourseById.GetValueOrDefault(courseId)?.Credits ??
                        0)
                })
        });
    }
}
