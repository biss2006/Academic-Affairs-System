using Jiaowu.Api.Modules.Graduation.Domain;
using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.Student)]
[Route("api/student/academic-planning")]
public sealed class AcademicPlanningController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Get(CancellationToken cancellationToken)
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
        return Ok(new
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

    [HttpPost("simulate")]
    public async Task<ActionResult> Simulate(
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
            return ValidationProblem(SharedResourceText.Get("AcademicPlanning.Messages.DuplicateCourseTerm"));
        if (request.Terms.Any(x =>
                x.Semester < context.NextSemester ||
                x.Semester > context.NextSemester + 12))
            return ValidationProblem(SharedResourceText.Get("AcademicPlanning.Messages.TermOutOfRange"));

        var invalidCourse = selections.FirstOrDefault(x =>
            !context.CourseById.ContainsKey(x.CourseId));
        if (invalidCourse is not null)
            return ValidationProblem(SharedResourceText.Get("AcademicPlanning.Messages.CourseOutsidePlan"));
        var alreadyHandled = selections.FirstOrDefault(x =>
            context.PassedCourseIds.Contains(x.CourseId) ||
            context.InProgressCourseIds.Contains(x.CourseId));
        if (alreadyHandled is not null)
            return ValidationProblem(SharedResourceText.Get("AcademicPlanning.Messages.AlreadyTakingOrCompleted"));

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

        return Ok(new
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

    private async Task<LoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking()
            .Include(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Major)
            .ThenInclude(x => x!.College)
            .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        if (student is null)
            return new LoadResult(
                null,
                ConflictProblem(SharedResourceText.Get("AcademicPlanning.Messages.StudentNotLinked")));

        var plan = await db.CurriculumPlans.AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.Major)
            .Include(x => x.Modules)
            .ThenInclude(x => x.Courses)
            .ThenInclude(x => x.Course)
            .ThenInclude(x => x!.Prerequisites)
            .ThenInclude(x => x.PrerequisiteCourse)
            .Where(x =>
                x.MajorId == student.AdministrativeClass!.MajorId &&
                x.EffectiveGrade == student.AdministrativeClass.Grade &&
                x.Status == CurriculumPlanStatus.Published)
            .OrderByDescending(x => x.PublishedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (plan is null)
            return new LoadResult(
                null,
                ConflictProblem(
                    SharedResourceText.Get("Curriculum.Plan.NotPublishedForCohort", student.AdministrativeClass!.Grade, student.AdministrativeClass.Major!.Name)));

        var courses = plan.Modules
            .SelectMany(module => module.Courses.Select(item =>
                new PlanningCourse(
                    item.CourseId,
                    item.Course!.Code,
                    item.Course.Name,
                    item.Course.Credits,
                    item.RecommendedSemester,
                    item.Type,
                    module.Code,
                    module.Name,
                    item.Course.Prerequisites
                        .Select(prerequisite => new CourseLabel(
                            prerequisite.PrerequisiteCourseId,
                            prerequisite.PrerequisiteCourse!.Code,
                            prerequisite.PrerequisiteCourse.Name))
                        .OrderBy(x => x.CourseCode)
                        .ToList())))
            .GroupBy(x => x.CourseId)
            .Select(group => group.First())
            .ToList();
        var planCourseIds = courses.Select(x => x.CourseId).ToArray();

        var gradeAttempts = await db.GradeRecords.AsNoTracking()
            .Where(x =>
                x.StudentId == student.Id &&
                (x.PublishedAt != null ||
                 x.GradeSheet!.Status == GradeSheetStatus.Published))
            .Select(x => new GradeAttempt(
                x.GradeSheet!.TeachingTask!.CourseId,
                x.GradeSheet.TeachingTask.Course!.Credits,
                x.TotalScore,
                x.ExamStatus,
                x.IsPassed))
            .ToListAsync(cancellationToken);
        var passedCourseIds = gradeAttempts
            .Where(x => StudentCourseProgressRules.IsPassed(
                new StudentCourseAttemptSnapshot(x.TotalScore, x.ExamStatus, x.Passed)))
            .Select(x => x.CourseId)
            .Distinct()
            .ToHashSet();
        var approvedSubstitutions = await db.CourseSubstitutions.AsNoTracking()
            .Where(x => x.StudentId == student.Id && x.Status == ApprovalStatus.Approved)
            .Select(x => new { x.OriginalCourseId, x.SubstituteCourseId })
            .ToListAsync(cancellationToken);
        foreach (var substitution in approvedSubstitutions)
        {
            if (passedCourseIds.Contains(substitution.SubstituteCourseId))
                passedCourseIds.Add(substitution.OriginalCourseId);
        }
        var failedCourseIds = gradeAttempts
            .GroupBy(x => x.CourseId)
            .Where(group => !group.Any(x =>
                StudentCourseProgressRules.IsPassed(
                    new StudentCourseAttemptSnapshot(
                        x.TotalScore,
                        x.ExamStatus,
                        x.Passed))))
            .Select(group => group.Key)
            .ToHashSet();
        var earnedCredits = gradeAttempts
            .Where(x => passedCourseIds.Contains(x.CourseId))
            .GroupBy(x => x.CourseId)
            .Sum(group => group.Max(x => x.Credits));

        var rosterTaskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, student.Id);
        var inProgressCourseIds = await db.TeachingTasks.AsNoTracking()
            .Where(task =>
                task.Status == TeachingTaskStatus.Published &&
                task.AcademicTerm!.IsCurrent &&
                rosterTaskIds.Contains(task.Id))
            .Select(x => x.CourseId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var inProgressSet = inProgressCourseIds
            .Where(planCourseIds.Contains)
            .Where(courseId => !passedCourseIds.Contains(courseId))
            .ToHashSet();

        var attemptsByCourse = gradeAttempts
            .Where(x => planCourseIds.Contains(x.CourseId))
            .GroupBy(x => x.CourseId)
            .ToDictionary(x => x.Key, x => x.ToList());
        var statuses = courses.ToDictionary(
            x => x.CourseId,
            x => StudentCourseProgressRules.Evaluate(
                attemptsByCourse.GetValueOrDefault(x.CourseId, [])
                    .Select(attempt => new StudentCourseAttemptSnapshot(
                        attempt.TotalScore,
                        attempt.ExamStatus,
                        attempt.Passed)),
                inProgressSet.Contains(x.CourseId)).Status);
        var currentTerm = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.IsCurrent)
            .OrderByDescending(x => x.StartDate)
            .FirstOrDefaultAsync(cancellationToken);
        var currentSemester = CalculateCurrentSemester(
            student.AdministrativeClass!.Grade,
            currentTerm);
        var snapshots = courses.Select(x =>
            new AcademicPlanningCourseSnapshot(
                x.CourseId,
                x.CourseName,
                x.Credits,
                x.RecommendedSemester,
                x.Type,
                x.Prerequisites.Select(p => p.CourseId).ToArray()))
            .ToList();
        var allLabels = courses
            .Select(x => new CourseLabel(
                x.CourseId,
                x.CourseCode,
                x.CourseName))
            .Concat(courses.SelectMany(x => x.Prerequisites))
            .GroupBy(x => x.CourseId)
            .ToDictionary(x => x.Key, x => x.First());

        return new LoadResult(
            new PlanningContext(
                student,
                plan,
                courses,
                courses.ToDictionary(x => x.CourseId),
                snapshots,
                allLabels,
                passedCourseIds,
                inProgressSet,
                failedCourseIds,
                statuses,
                earnedCredits,
                currentSemester,
                currentSemester + 1),
            null);
    }

    private static int CalculateCurrentSemester(
        int enrollmentYear,
        AcademicTerm? currentTerm)
    {
        if (currentTerm is not null)
        {
            return Math.Max(
                1,
                currentTerm.Season == TermSeason.Autumn
                    ? (currentTerm.StartDate.Year - enrollmentYear) * 2 + 1
                    : (currentTerm.StartDate.Year - enrollmentYear - 1) * 2 + 2);
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        return Math.Max(
            1,
            today.Month >= 8
                ? (today.Year - enrollmentYear) * 2 + 1
                : (today.Year - enrollmentYear - 1) * 2 + 2);
    }

    private static string FormatSemester(int enrollmentYear, int semester)
    {
        var startYear = enrollmentYear + (semester - 1) / 2;
        var season = SharedResourceText.Get(semester % 2 == 1 ? "AcademicPlanning.Terms.Autumn" : "AcademicPlanning.Terms.Spring");
        return SharedResourceText.Get("AcademicPlanning.Terms.Label", startYear, startYear + 1, season);
    }

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("AcademicPlanning.Messages.PlanningUnavailable"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

    private sealed record GradeAttempt(
        Guid CourseId,
        decimal Credits,
        decimal? TotalScore,
        GradeExamStatus ExamStatus,
        bool? Passed);

    private sealed record CourseLabel(
        Guid CourseId,
        string CourseCode,
        string CourseName);

    private sealed record PlanningCourse(
        Guid CourseId,
        string CourseCode,
        string CourseName,
        decimal Credits,
        int RecommendedSemester,
        CurriculumCourseType Type,
        string ModuleCode,
        string ModuleName,
        IReadOnlyList<CourseLabel> Prerequisites);

    private sealed record PlanningContext(
        Student Student,
        CurriculumPlan Plan,
        IReadOnlyList<PlanningCourse> Courses,
        IReadOnlyDictionary<Guid, PlanningCourse> CourseById,
        IReadOnlyList<AcademicPlanningCourseSnapshot> CourseSnapshots,
        IReadOnlyDictionary<Guid, CourseLabel> AllCourseLabels,
        IReadOnlySet<Guid> PassedCourseIds,
        IReadOnlySet<Guid> InProgressCourseIds,
        IReadOnlySet<Guid> FailedCourseIds,
        IReadOnlyDictionary<Guid, StudentCourseProgressStatus> StatusByCourse,
        decimal EarnedCredits,
        int CurrentSemester,
        int NextSemester);

    private sealed record LoadResult(
        PlanningContext? Context,
        ActionResult? Error);
}

public sealed record AcademicPlanningRequest(
    IReadOnlyCollection<AcademicPlanningTermRequest> Terms);

public sealed record AcademicPlanningTermRequest(
    [Range(1, 30)] int Semester,
    IReadOnlyCollection<Guid> CourseIds);
