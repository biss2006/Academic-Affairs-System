using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

internal sealed class StudentCurriculumQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal async Task<GraduationResult> GetMine(CancellationToken cancellationToken)
    {
        var scope = new StudentCurriculumScope(db, currentUserDataScope);
        var student = await scope.FindStudentAsync(cancellationToken);
        if (student is null)
            return GraduationResult.Conflict("StudentCurriculum.Messages.StudentNotLinked");

        var studentProfile = new
        {
            student.Id,
            student.StudentNumber,
            student.Name,
            student.EnrollmentYear,
            student.Status,
            ClassName = student.AdministrativeClass!.Name,
            MajorName = student.AdministrativeClass.Major!.Name,
            CollegeName = student.AdministrativeClass.Major.College!.Name
        };

        var plan = await scope.PublishedPlans(student.AdministrativeClass!)
            .Include(x => x.Major)
            .ThenInclude(x => x!.College)
            .Include(x => x.Modules)
            .ThenInclude(x => x.Courses)
            .ThenInclude(x => x.Course)
            .ThenInclude(x => x!.CourseCategory)
            .FirstOrDefaultAsync(cancellationToken);

        if (plan is null)
        {
            return GraduationResult.Found(new
            {
                Student = studentProfile,
                Plan = (object?)null,
                Message =
                    SharedResourceText.Get("Curriculum.Plan.NotPublishedForCohort", student.AdministrativeClass.Grade, student.AdministrativeClass.Major.Name)
            });
        }

        var planCourseIds = plan.Modules
            .SelectMany(x => x.Courses)
            .Select(x => x.CourseId)
            .Distinct()
            .ToArray();
        var gradeAttempts = await scope.PublishedGrades(student.Id)
            .WhereIn(planCourseIds, x => x.GradeSheet!.TeachingTask!.CourseId)
            .Select(x => new StudentGradeAttempt(
                x.GradeSheet!.TeachingTask!.CourseId,
                x.TotalScore,
                x.GradePoint,
                x.IsPassed,
                x.GradeSheet.EvaluationMethod,
                x.Result,
                x.ExamStatus,
                x.GradeSheet.TeachingTask.AcademicTerm!.Name,
                x.GradeSheet.TeachingTask.TaskNumber,
                x.PublishedAt ?? x.GradeSheet.PublishedAt ?? x.GradeSheet.UpdatedAt))
            .ToListAsync(cancellationToken);
        await AddSubstitutionsAsync(scope, student.Id, planCourseIds, gradeAttempts, cancellationToken);

        var rosterTaskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, student.Id);
        var currentCourseIds = await db.TeachingTasks.AsNoTracking()
            .Where(task =>
                task.Status == TeachingTaskStatus.Published &&
                task.AcademicTerm!.IsCurrent &&
                rosterTaskIds.Contains(task.Id))
            .WhereIn(planCourseIds, task => task.CourseId)
            .Select(x => x.CourseId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var currentCourseIdSet = currentCourseIds.ToHashSet();
        var blockedTaskIds = TeachingTaskRosterQuery.BlockedTaskIdsForStudent(db, student.Id);
        var interruptedCourseIds = (await db.TeachingTasks.AsNoTracking()
            .Where(task => blockedTaskIds.Contains(task.Id) && planCourseIds.Contains(task.CourseId) &&
                (db.StudentStatusChangeCourseEffects.Any(effect => effect.StudentId == student.Id && effect.TeachingTaskId == task.Id) ||
                 task.Classes.Any(assignment => assignment.AdministrativeClassId == student.AdministrativeClassId) ||
                 db.CourseEnrollments.Any(enrollment => enrollment.StudentId == student.Id && enrollment.CourseSelectionOffering!.TeachingTaskId == task.Id)))
            .Select(task => task.CourseId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var attemptsByCourse = gradeAttempts
            .GroupBy(x => x.CourseId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(
                attempt => attempt.PublishedAt).ToList());

        var progressByCourse = new Dictionary<Guid, CourseProgress>();
        foreach (var courseId in planCourseIds)
        {
            var attempts = attemptsByCourse.GetValueOrDefault(courseId) ?? [];
            var evaluation = StudentCourseProgressRules.Evaluate(
                attempts.Select(x => new StudentCourseAttemptSnapshot(
                    x.TotalScore,
                    x.ExamStatus,
                    x.Passed)),
                currentCourseIdSet.Contains(courseId));
            var displayedAttempt = evaluation.HasPassedAttempt
                ? attempts.FirstOrDefault(x => StudentCourseProgressRules.IsPassed(
                    new StudentCourseAttemptSnapshot(x.TotalScore, x.ExamStatus, x.Passed)))
                : attempts.FirstOrDefault();
            progressByCourse[courseId] = new CourseProgress(
                evaluation,
                displayedAttempt);
        }

        var distinctCourses = plan.Modules
            .SelectMany(x => x.Courses)
            .GroupBy(x => x.CourseId)
            .Select(x => x.First())
            .ToList();
        var completedCredits = distinctCourses
            .Where(x =>
                progressByCourse[x.CourseId].Evaluation.Status ==
                StudentCourseProgressStatus.Completed)
            .Sum(x => x.Course?.Credits ?? 0);
        var completedCourseCount = distinctCourses.Count(x =>
            progressByCourse[x.CourseId].Evaluation.Status ==
            StudentCourseProgressStatus.Completed);
        var inProgressCourseCount = distinctCourses.Count(x =>
            progressByCourse[x.CourseId].Evaluation.Status is
                StudentCourseProgressStatus.InProgress or
                StudentCourseProgressStatus.Retaking);
        var failedCourseCount = distinctCourses.Count(x =>
            progressByCourse[x.CourseId].Evaluation.HasFailedAttempt &&
            !progressByCourse[x.CourseId].Evaluation.HasPassedAttempt);

        return GraduationResult.Found(new
        {
            Student = studentProfile,
            Plan = new
            {
                plan.Id,
                plan.Name,
                plan.Version,
                plan.EffectiveGrade,
                plan.TotalCredits,
                plan.Description,
                plan.PublishedAt,
                MajorName = plan.Major!.Name,
                CollegeName = plan.Major.College!.Name,
                SchoolingYears = plan.Major.SchoolingYears,
                Summary = new
                {
                    CourseCount = distinctCourses.Count,
                    CompletedCourseCount = completedCourseCount,
                    InProgressCourseCount = inProgressCourseCount,
                    FailedCourseCount = failedCourseCount,
                    CompletedCredits = completedCredits,
                    CompletionRate = plan.TotalCredits <= 0
                        ? 0
                        : Math.Min(100, Math.Round(
                            completedCredits / plan.TotalCredits * 100,
                            1))
                },
                Modules = plan.Modules
                    .OrderBy(x => x.SortOrder)
                    .ThenBy(x => x.Code)
                    .Select(module => new
                    {
                        module.Id,
                        module.Code,
                        module.Name,
                        module.RequiredCredits,
                        module.SortOrder,
                        Courses = module.Courses
                            .OrderBy(x => x.RecommendedSemester)
                            .ThenBy(x => x.Course!.Code)
                            .Select(item =>
                            {
                                var progress = progressByCourse[item.CourseId];
                                return new
                                {
                                    item.Id,
                                    item.CourseId,
                                    CourseCode = item.Course!.Code,
                                    CourseName = item.Course.Name,
                                    item.Course.Credits,
                                    item.Course.TotalHours,
                                    item.Course.Nature,
                                    CategoryName = item.Course.CourseCategory?.Name,
                                    item.RecommendedSemester,
                                    item.Type,
                                    item.Notes,
                                    progress.Evaluation.Status,
                                    progress.Evaluation.HasFailedAttempt,
                                    progress.Evaluation.HasPassedAttempt,
                                    IsCatchUp = interruptedCourseIds.Contains(item.CourseId) &&
                                        !attemptsByCourse.ContainsKey(item.CourseId),
                                    LatestResult = progress.DisplayedAttempt is null
                                        ? null
                                        : new
                                        {
                                            progress.DisplayedAttempt.TotalScore,
                                            progress.DisplayedAttempt.GradePoint,
                                            progress.DisplayedAttempt.EvaluationMethod,
                                            progress.DisplayedAttempt.Result,
                                            progress.DisplayedAttempt.ExamStatus,
                                            progress.DisplayedAttempt.TermName,
                                            progress.DisplayedAttempt.TaskNumber,
                                            progress.DisplayedAttempt.PublishedAt
                                        }
                                };
                            })
                    })
            }
        });
    }

    private async Task AddSubstitutionsAsync(
        StudentCurriculumScope scope,
        Guid studentId,
        Guid[] planCourseIds,
        List<StudentGradeAttempt> attempts,
        CancellationToken cancellationToken)
    {
        var substitutions = await db.CourseSubstitutions.AsNoTracking()
            .Where(x => x.StudentId == studentId &&
                x.Status == ApprovalStatus.Approved && x.CourseEquivalencyRuleId.HasValue)
            .WhereIn(planCourseIds, x => x.OriginalCourseId)
            .Select(x => new { x.OriginalCourseId, x.SubstituteCourseId })
            .ToListAsync(cancellationToken);
        if (substitutions.Count == 0) return;

        var substituteIds = substitutions.Select(x => x.SubstituteCourseId).Distinct().ToArray();
        var grades = await scope.PublishedGrades(studentId)
            .WhereIn(substituteIds, x => x.GradeSheet!.TeachingTask!.CourseId)
            .Select(x => new { x.GradeSheet!.TeachingTask!.CourseId, x.TotalScore, x.ExamStatus, x.IsPassed })
            .ToListAsync(cancellationToken);
        var passed = grades.Where(x => StudentCourseProgressRules.IsPassed(
                new StudentCourseAttemptSnapshot(x.TotalScore, x.ExamStatus, x.IsPassed)))
            .Select(x => x.CourseId)
            .ToHashSet();
        foreach (var substitution in substitutions.Where(x => passed.Contains(x.SubstituteCourseId)))
        {
            attempts.Add(new StudentGradeAttempt(substitution.OriginalCourseId, null, null, true,
                GradeEvaluationMethod.Percentage, null, GradeExamStatus.Exempt,
                SharedResourceText.Get("Approvals.Course.Substitution"),
                SharedResourceText.Get("StudentCurriculum.EquivalencyRule"), DateTime.UtcNow));
        }
    }

    private sealed record StudentGradeAttempt(
        Guid CourseId,
        decimal? TotalScore,
        decimal? GradePoint,
        bool? Passed,
        GradeEvaluationMethod EvaluationMethod,
        GradeResult? Result,
        GradeExamStatus ExamStatus,
        string TermName,
        string TaskNumber,
        DateTime PublishedAt);

    private sealed record CourseProgress(
        StudentCourseProgressEvaluation Evaluation,
        StudentGradeAttempt? DisplayedAttempt);
}
