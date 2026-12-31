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
                GraduationResult.Conflict("AcademicPlanning.Messages.StudentNotLinked"));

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
                ConflictResult(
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
        var planCourseIds = courses.Select(x => x.CourseId).ToHashSet();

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
        var passedAttempts = gradeAttempts
            .Where(x => StudentCourseProgressRules.IsPassed(
                new StudentCourseAttemptSnapshot(x.TotalScore, x.ExamStatus, x.Passed)))
            .ToList();
        // Substitutions satisfy requirements without awarding the original course's credits.
        var earnedCredits = passedAttempts
            .GroupBy(x => x.CourseId)
            .Sum(group => group.Max(x => x.Credits));
        var passedCourseIds = passedAttempts.Select(x => x.CourseId).ToHashSet();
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
            x => passedCourseIds.Contains(x.CourseId)
                ? StudentCourseProgressStatus.Completed
                : StudentCourseProgressRules.Evaluate(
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

    private static GraduationResult ConflictResult(string detail) =>
        new(GraduationStatus.Conflict, Detail: detail);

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
        GraduationResult? Error);
}
