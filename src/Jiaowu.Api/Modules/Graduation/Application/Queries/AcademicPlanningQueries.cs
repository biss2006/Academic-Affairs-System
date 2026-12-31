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

internal sealed partial class AcademicPlanningQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal async Task<GraduationResult> Get(CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(cancellationToken);
        if (loaded.Error is not null) return loaded.Error;
        var context = loaded.Context!;

        var completion = CurriculumCompletionRules.Evaluate(
            context.Plan.Modules,
            context.PassedCourseIds);
        var planCompletedCredits = context.Courses
            .Where(x => context.PassedCourseIds.Contains(x.CourseId))
            .Sum(x => x.Credits);
        var suggestionIds = AcademicPlanningRules.SuggestNextSemester(
            context.CourseSnapshots,
            context.PassedCourseIds,
            context.InProgressCourseIds,
            context.NextSemester);
        var suggestionIdSet = suggestionIds.ToHashSet();
        var latestAudit = await db.GraduationAuditResults.AsNoTracking()
            .Where(x =>
                x.StudentId == context.Student.Id &&
                x.GraduationAuditBatch!.Status ==
                    GraduationAuditBatchStatus.Published)
            .OrderByDescending(x => x.GraduationAuditBatch!.GraduationYear)
            .ThenByDescending(x => x.GraduationAuditBatch!.PublishedAt)
            .Select(x => new
            {
                BatchName = x.GraduationAuditBatch!.Name,
                x.GraduationAuditBatch.GraduationYear,
                x.RequiredCredits,
                x.EarnedCredits,
                x.RequiredCourseCount,
                x.PassedRequiredCourseCount,
                x.FailedCourseCount,
                MissingCourseNames = GraduationText.English ? x.MissingCourseNamesEn ?? x.MissingCourseNames : x.MissingCourseNames,
                x.Conclusion,
                x.IsOverridden,
                x.ReviewComment,
                x.GraduationAuditBatch.PublishedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        var endSemester = Math.Max(
            context.Plan.Major!.SchoolingYears * 2,
            context.NextSemester + 3);
        return GraduationResult.Found(new
        {
            Student = new
            {
                context.Student.Id,
                context.Student.StudentNumber,
                context.Student.Name,
                context.Student.EnrollmentYear,
                context.Student.Status,
                ClassName = context.Student.AdministrativeClass!.Name,
                MajorName = context.Student.AdministrativeClass.Major!.Name,
                CollegeName =
                    context.Student.AdministrativeClass.Major.College!.Name
            },
            Plan = new
            {
                context.Plan.Id,
                context.Plan.Name,
                context.Plan.Version,
                context.Plan.TotalCredits,
                SchoolingYears = context.Plan.Major.SchoolingYears,
                CurrentSemester = context.CurrentSemester,
                NextSemester = context.NextSemester,
                StandardGraduationSemester =
                    context.Plan.Major.SchoolingYears * 2
            },
            Baseline = new
            {
                EarnedCredits = context.EarnedCredits,
                PlanCompletedCredits = planCompletedCredits,
                CreditGap = Math.Max(
                    context.Plan.TotalCredits - context.EarnedCredits,
                    0),
                CompletionRate = context.Plan.TotalCredits <= 0
                    ? 0
                    : Math.Min(100, Math.Round(
                        planCompletedCredits / context.Plan.TotalCredits * 100,
                        1)),
                completion.RequirementCount,
                completion.PassedRequirementCount,
                completion.MissingRequirements,
                InProgressCredits = context.Courses
                    .Where(x => context.InProgressCourseIds.Contains(x.CourseId))
                    .Sum(x => x.Credits)
            },
            Terms = Enumerable.Range(
                    context.NextSemester,
                    endSemester - context.NextSemester + 1)
                .Select(semester => new
                {
                    Semester = semester,
                    Label = FormatSemester(
                        context.Student.AdministrativeClass!.Grade,
                        semester),
                    IsBeyondStandard =
                        semester > context.Plan.Major.SchoolingYears * 2
                }),
            Courses = context.Courses
                .OrderBy(x => x.RecommendedSemester)
                .ThenBy(x => x.CourseCode)
                .Select(course => new
                {
                    course.CourseId,
                    course.CourseCode,
                    course.CourseName,
                    course.Credits,
                    course.RecommendedSemester,
                    course.Type,
                    course.ModuleCode,
                    course.ModuleName,
                    Status = context.StatusByCourse[course.CourseId],
                    IsSuggested = suggestionIdSet.Contains(course.CourseId),
                    Prerequisites = course.Prerequisites.Select(item => new
                    {
                        item.CourseId,
                        item.CourseCode,
                        item.CourseName,
                        IsCompleted =
                            context.PassedCourseIds.Contains(item.CourseId),
                        IsInProgress =
                            context.InProgressCourseIds.Contains(item.CourseId)
                    })
                }),
            NextSemesterSuggestion = suggestionIds.Select(courseId =>
            {
                var course = context.CourseById[courseId];
                return new
                {
                    course.CourseId,
                    course.CourseCode,
                    course.CourseName,
                    course.Credits,
                    course.Type,
                    Reason = course.Type == CurriculumCourseType.Required &&
                             course.RecommendedSemester <= context.NextSemester
                        ? SharedResourceText.Get("AcademicPlanning.Suggestions.Due")
                        : course.Type == CurriculumCourseType.Required
                            ? SharedResourceText.Get("AcademicPlanning.Suggestions.Required")
                            : SharedResourceText.Get("AcademicPlanning.Suggestions.Elective")
                };
            }),
            LatestGraduationAudit = latestAudit,
            Assumptions = new[]
            {
                SharedResourceText.Get("AcademicPlanning.Assumptions.Pass"),
                SharedResourceText.Get("AcademicPlanning.Assumptions.CreditLimit", AcademicPlanningRules.RecommendedSemesterCreditLimit),
                SharedResourceText.Get("AcademicPlanning.Assumptions.Current")
            }
        });
    }
}
