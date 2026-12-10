using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/evaluations")]
public sealed class EvaluationsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string AdminRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin;

    private const string StaffRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Teacher + "," +
        SystemRoles.Leader;

    // ── Admin: Manage setups ────────────────────────────────────────

    [HttpGet("setups")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> GetSetups(CancellationToken cancellationToken)
    {
        var setups = await db.EvaluationSetups.AsNoTracking()
            .Include(x => x.Dimensions.OrderBy(d => d.SortOrder))
            .Include(x => x.AcademicTerm)
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Status,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                TermIsCurrent = x.AcademicTerm.IsCurrent,
                TermIsArchived = x.AcademicTerm.IsArchived,
                x.StartsAt,
                x.EndsAt,
                Dimensions = x.Dimensions.Select(d => new
                {
                    d.Id,
                    d.Name,
                    d.MaxScore,
                    d.SortOrder
                }),
                RecordCount = x.Records.Count,
                x.CreatedAt
            })
            .ToListAsync(cancellationToken);
        return Ok(setups);
    }

    [HttpPost("setups")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> CreateSetup(
        EvaluationSetupRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Dimensions.Count == 0)
            return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.DimensionRequired"));
        if (request.Dimensions.Sum(d => d.MaxScore) != 100)
            return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.DimensionTotal"));

        var termExists = await db.AcademicTerms.AnyAsync(
            x => x.Id == request.AcademicTermId, cancellationToken);
        if (!termExists) return ValidationProblem(SharedResourceText.Get("DormitoryHygiene.Term.NotFound"));

        var existing = await db.EvaluationSetups
            .AnyAsync(x => x.AcademicTermId == request.AcademicTermId, cancellationToken);
        if (existing) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.TermPlanExists"));

        var setup = new EvaluationSetup
        {
            AcademicTermId = request.AcademicTermId,
            Name = request.Name.Trim(),
            Status = EvaluationSetupStatus.Draft,
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            Dimensions = request.Dimensions.Select((d, i) => new EvaluationDimension
            {
                Name = d.Name.Trim(),
                MaxScore = d.MaxScore,
                SortOrder = i
            }).ToList()
        };
        db.EvaluationSetups.Add(setup);
        await db.SaveChangesAsync(cancellationToken);
        return Created(string.Empty, new { setup.Id });
    }

    [HttpPut("setups/{id:guid}")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> UpdateSetup(
        Guid id,
        EvaluationSetupRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Dimensions.Count == 0)
            return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.DimensionRequired"));
        if (request.Dimensions.Sum(d => d.MaxScore) != 100)
            return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.DimensionTotal"));

        var setup = await db.EvaluationSetups
            .Include(x => x.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (setup is null) return NotFound();
        if (setup.Status == EvaluationSetupStatus.Closed)
            return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.ClosedCannotEdit"));

        setup.Name = request.Name.Trim();
        setup.StartsAt = request.StartsAt;
        setup.EndsAt = request.EndsAt;

        db.EvaluationDimensions.RemoveRange(setup.Dimensions);
        setup.Dimensions = request.Dimensions.Select((d, i) => new EvaluationDimension
        {
            EvaluationSetupId = setup.Id,
            Name = d.Name.Trim(),
            MaxScore = d.MaxScore,
            SortOrder = i
        }).ToList();

        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("setups/{id:guid}/open")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> OpenSetup(Guid id, CancellationToken cancellationToken)
    {
        var setup = await db.EvaluationSetups.FindAsync([id], cancellationToken);
        if (setup is null) return NotFound();
        if (setup.Status == EvaluationSetupStatus.Closed)
            return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.ClosedCannotReopen"));
        setup.Status = EvaluationSetupStatus.Open;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("setups/{id:guid}/close")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> CloseSetup(Guid id, CancellationToken cancellationToken)
    {
        var setup = await db.EvaluationSetups.FindAsync([id], cancellationToken);
        if (setup is null) return NotFound();
        setup.Status = EvaluationSetupStatus.Closed;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("setups/{id:guid}")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> DeleteSetup(Guid id, CancellationToken cancellationToken)
    {
        var setup = await db.EvaluationSetups
            .Include(x => x.Records)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (setup is null) return NotFound();
        if (setup.Records.Count > 0)
            return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.RecordedPlanCannotDelete"));
        db.EvaluationSetups.Remove(setup);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ── Student: Evaluate courses ────────────────────────────────────

    [HttpGet("my-tasks")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyTasks(CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));

        // Find open evaluation setups
        var openSetups = await db.EvaluationSetups.AsNoTracking()
            .Where(x => x.Status == EvaluationSetupStatus.Open)
            .Select(x => new { x.Id, x.AcademicTermId })
            .ToListAsync(cancellationToken);

        if (openSetups.Count == 0)
            return Ok(new { Setups = Array.Empty<object>(), Tasks = Array.Empty<object>() });

        // Find enrolled teaching tasks for the student in those terms
        var termIds = openSetups.Select(x => x.AcademicTermId).ToHashSet();
        var enrollments = await db.CourseEnrollments.AsNoTracking()
            .Where(e =>
                e.Status == CourseEnrollmentStatus.Enrolled &&
                e.StudentId == studentId.Value)
            .WhereIn(
                termIds,
                e => e.CourseSelectionOffering!.TeachingTask!.AcademicTermId)
            .Select(e => new
            {
                e.CourseSelectionOffering!.TeachingTaskId,
                e.CourseSelectionOffering.TeachingTask!.AcademicTermId,
                e.CourseSelectionOffering.TeachingTask.TaskNumber,
                TaskName = e.CourseSelectionOffering.TeachingTask.Name,
                CourseCode = e.CourseSelectionOffering.TeachingTask.Course!.Code,
                CourseName = e.CourseSelectionOffering.TeachingTask.Course.Name,
                TeacherNames = e.CourseSelectionOffering.TeachingTask.Teachers
                    .OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name)
            })
            .ToListAsync(cancellationToken);

        // Check which tasks have already been evaluated
        var setupIds = openSetups.Select(s => s.Id).ToArray();
        var evaluatedIds = await db.EvaluationRecords.AsNoTracking()
            .Where(r => r.StudentId == studentId.Value)
            .WhereIn(setupIds, r => r.EvaluationSetupId)
            .Select(r => r.TeachingTaskId)
            .ToHashSetAsync(cancellationToken);

        var tasks = enrollments.Select(e => new
        {
            e.TeachingTaskId,
            e.AcademicTermId,
            e.TaskNumber,
            e.TaskName,
            e.CourseCode,
            e.CourseName,
            e.TeacherNames,
            SetupId = openSetups.First(s => s.AcademicTermId == e.AcademicTermId).Id,
            IsEvaluated = evaluatedIds.Contains(e.TeachingTaskId)
        }).ToList();

        return Ok(new { Tasks = tasks });
    }

    [HttpGet("tasks/{teachingTaskId:guid}/form")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetEvaluationForm(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));

        var task = await db.TeachingTasks.AsNoTracking()
            .Where(x => x.Id == teachingTaskId)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                x.Name,
                x.AcademicTermId,
                CourseCode = x.Course!.Code,
                CourseName = x.Course.Name,
                TeacherNames = x.Teachers
                    .OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name)
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (task is null) return NotFound();

        var setup = await db.EvaluationSetups.AsNoTracking()
            .Include(x => x.Dimensions.OrderBy(d => d.SortOrder))
            .Where(x => x.AcademicTermId == task.AcademicTermId &&
                        x.Status == EvaluationSetupStatus.Open)
            .FirstOrDefaultAsync(cancellationToken);
        if (setup is null) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.NoOpenEvaluation"));

        // Check if already evaluated
        var exists = await db.EvaluationRecords.AnyAsync(
            x => x.EvaluationSetupId == setup.Id &&
                 x.StudentId == studentId.Value &&
                 x.TeachingTaskId == teachingTaskId,
            cancellationToken);
        if (exists) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.CourseAlreadyEvaluated"));

        return Ok(new
        {
            SetupId = setup.Id,
            setup.Name,
            Dimensions = setup.Dimensions.Select(d => new
            {
                d.Id,
                d.Name,
                d.MaxScore,
                d.SortOrder
            }),
            Task = task
        });
    }

    [HttpPost("tasks/{teachingTaskId:guid}/submit")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> SubmitEvaluation(
        Guid teachingTaskId,
        SubmitEvaluationRequest request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));

        var setup = await db.EvaluationSetups
            .Include(x => x.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == request.SetupId, cancellationToken);
        if (setup is null) return NotFound(SharedResourceText.Get("Evaluations.Messages.PlanNotFound"));
        if (setup.Status != EvaluationSetupStatus.Open)
            return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.EvaluationEnded"));

        // Validate against dimensions
        var dimMap = setup.Dimensions.ToDictionary(d => d.Id);
        if (request.Scores.Count != dimMap.Count)
            return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.DimensionCountMismatch"));

        var totalScore = 0;
        foreach (var score in request.Scores)
        {
            if (!dimMap.TryGetValue(score.DimensionId, out var dim))
                return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.InvalidDimension"));
            if (score.Score < 0 || score.Score > dim.MaxScore)
                return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.DimensionScoreOutOfRange", dim.Name, dim.MaxScore));
            totalScore += score.Score;
        }

        // Check duplicate
        var exists = await db.EvaluationRecords.AnyAsync(
            x => x.EvaluationSetupId == setup.Id &&
                 x.StudentId == studentId.Value &&
                 x.TeachingTaskId == teachingTaskId,
            cancellationToken);
        if (exists) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.CourseAlreadyEvaluated"));

        var record = new EvaluationRecord
        {
            EvaluationSetupId = setup.Id,
            StudentId = studentId.Value,
            TeachingTaskId = teachingTaskId,
            SubmittedAt = DateTime.UtcNow,
            Scores = request.Scores.Select(s => new EvaluationScore
            {
                EvaluationDimensionId = s.DimensionId,
                Score = s.Score
            }).ToList()
        };
        db.EvaluationRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken);

        return Ok(new { record.Id, TotalScore = totalScore });
    }

    // ── Teacher / Staff: View results ─────────────────────────────────

    [HttpGet("my-results")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyResults(CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var teacherId = await db.Teachers
            .Where(t => t.UserId == userId)
            .Select(t => (Guid?)t.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!teacherId.HasValue)
            return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.TeacherNotLinked"));

        var taskIds = await db.TeachingTaskTeachers
            .Where(x => x.TeacherId == teacherId.Value)
            .Select(x => x.TeachingTaskId)
            .ToListAsync(cancellationToken);

        if (taskIds.Count == 0)
            return Ok(new { Tasks = Array.Empty<object>() });

        var taskSummaries = await db.EvaluationRecords.AsNoTracking()
            .WhereIn(taskIds, record => record.TeachingTaskId)
            .Where(record => record.EvaluationSetup!.Status == EvaluationSetupStatus.Closed)
            .GroupBy(record => new
            {
                record.EvaluationSetupId,
                SetupName = record.EvaluationSetup!.Name,
                SetupStartDate = record.EvaluationSetup.AcademicTerm!.StartDate,
                record.TeachingTaskId,
                TaskNumber = record.TeachingTask!.TaskNumber,
                TaskName = record.TeachingTask.Name,
                record.TeachingTask.AcademicTermId,
                CourseCode = record.TeachingTask.Course!.Code,
                CourseName = record.TeachingTask.Course.Name
            })
            .Select(group => new
            {
                group.Key,
                StudentCount = group.Count(),
                AverageTotal = group.Average(record =>
                    record.Scores.Sum(score => score.Score))
            })
            .OrderByDescending(x => x.Key.SetupStartDate)
            .ThenBy(x => x.Key.CourseCode)
            .ThenBy(x => x.Key.TaskNumber)
            .ToListAsync(cancellationToken);

        var dimensionSummaries = await (
            from score in db.EvaluationScores.AsNoTracking()
            join record in db.EvaluationRecords.AsNoTracking()
                on score.EvaluationRecordId equals record.Id
            join dimension in db.EvaluationDimensions.AsNoTracking()
                on score.EvaluationDimensionId equals dimension.Id
            where taskIds.Contains(record.TeachingTaskId) &&
                  record.EvaluationSetup!.Status == EvaluationSetupStatus.Closed
            group score by new
            {
                record.EvaluationSetupId,
                record.TeachingTaskId,
                dimension.Id,
                dimension.Name,
                dimension.MaxScore,
                dimension.SortOrder
            }
            into scoreGroup
            select new
            {
                scoreGroup.Key,
                AverageScore = scoreGroup.Average(score => score.Score),
                TotalScore = scoreGroup.Sum(score => score.Score),
                Count = scoreGroup.Count()
            })
            .ToListAsync(cancellationToken);

        var dimensionsByTask = dimensionSummaries
            .GroupBy(item => (item.Key.EvaluationSetupId, item.Key.TeachingTaskId))
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyCollection<TeacherEvaluationDimensionResult>)group
                    .OrderBy(item => item.Key.SortOrder)
                    .Select(item => new TeacherEvaluationDimensionResult(
                        item.Key.Id,
                        item.Key.Name,
                        item.Key.MaxScore,
                        Math.Round((double)item.AverageScore, 1),
                        item.TotalScore,
                        item.Count))
                    .ToArray());
        var result = taskSummaries.Select(item => new TeacherEvaluationTaskResult(
            item.Key.EvaluationSetupId,
            item.Key.SetupName,
            new TeacherEvaluationTask(
                item.Key.TeachingTaskId,
                item.Key.TaskNumber,
                item.Key.TaskName,
                item.Key.AcademicTermId,
                item.Key.CourseCode,
                item.Key.CourseName),
            item.StudentCount,
            Math.Round((double)item.AverageTotal, 1),
            dimensionsByTask.GetValueOrDefault(
                (item.Key.EvaluationSetupId, item.Key.TeachingTaskId),
                Array.Empty<TeacherEvaluationDimensionResult>())))
            .ToArray();

        return Ok(new { Tasks = result });
    }

    [HttpGet("setups/{id:guid}/results")]
    [Authorize(Roles = StaffRoles)]
    public async Task<ActionResult> GetSetupResults(
        Guid id,
        CancellationToken cancellationToken)
    {
        var setup = await db.EvaluationSetups.AsNoTracking()
            .Include(x => x.Dimensions.OrderBy(d => d.SortOrder))
            .Include(x => x.AcademicTerm)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (setup is null) return NotFound();

        var records = await db.EvaluationRecords.AsNoTracking()
            .Where(r => r.EvaluationSetupId == id)
            .Include(r => r.Scores)
            .Include(r => r.TeachingTask)
            .ThenInclude(t => t!.Course)
            .ThenInclude(c => c!.College)
            .ToListAsync(cancellationToken);

        // By teaching task
        var byTask = records
            .GroupBy(r => new
            {
                r.TeachingTaskId,
                r.TeachingTask!.TaskNumber,
                TaskName = r.TeachingTask.Name,
                CourseName = r.TeachingTask.Course!.Name,
                CollegeName = r.TeachingTask.Course.College!.Name,
                TeacherNames = string.Join("、",
                    r.TeachingTask.Teachers
                        .OrderByDescending(t => t.IsPrimary)
                        .Select(t => t.Teacher!.Name))
            })
            .Select(g =>
            {
                var dimAvgs = setup.Dimensions.Select(dim =>
                {
                    var scores = g
                        .SelectMany(r => r.Scores)
                        .Where(s => s.EvaluationDimensionId == dim.Id)
                        .Select(s => (double)s.Score)
                        .ToList();
                    return new
                    {
                        DimensionName = dim.Name,
                        AverageScore = scores.Count > 0
                            ? Math.Round(scores.Average(), 1) : 0,
                        Count = scores.Count
                    };
                }).ToList();

                var totals = g.Select(r => (double)r.Scores.Sum(s => s.Score)).ToList();
                return new
                {
                    g.Key.TeachingTaskId,
                    g.Key.TaskNumber,
                    g.Key.TaskName,
                    g.Key.CourseName,
                    g.Key.CollegeName,
                    g.Key.TeacherNames,
                    StudentCount = g.Count(),
                    AverageTotal = totals.Count > 0
                        ? Math.Round(totals.Average(), 1) : 0,
                    Dimensions = dimAvgs
                };
            })
            .OrderByDescending(x => x.AverageTotal)
            .ToList();

        return Ok(new
        {
            Setup = new
            {
                setup.Id,
                setup.Name,
                setup.Status,
                TermName = setup.AcademicTerm!.Name,
                setup.StartsAt,
                setup.EndsAt,
                Dimensions = setup.Dimensions.Select(d => new
                {
                    d.Id,
                    d.Name,
                    d.MaxScore,
                    d.SortOrder
                })
            },
            ByTask = byTask,
            TotalRecords = records.Count,
            DistinctTasks = byTask.Count,
            DistinctStudents = records.Select(r => r.StudentId).Distinct().Count()
        });
    }

    // ── Teaching quality closed loop: observation → plan → review ───

    [HttpGet("closure/tasks")]
    [Authorize(Roles = StaffRoles)]
    public async Task<ActionResult> GetClosureTasks([FromQuery] Guid? termId, CancellationToken cancellationToken)
    {
        var query = ScopedTeachingTasks().AsNoTracking();
        if (termId.HasValue) query = query.Where(x => x.AcademicTermId == termId.Value);
        else query = query.Where(x => x.AcademicTerm!.IsCurrent);

        var currentUserId = currentUserDataScope.Current.UserId;
        var tasks = await query.OrderBy(x => x.Course!.Code).ThenBy(x => x.TaskNumber)
            .Select(x => new
            {
                x.Id, x.AcademicTermId, TermName = x.AcademicTerm!.Name, x.TaskNumber,
                CourseName = x.Course!.Name, CourseCode = x.Course.Code,
                TeacherNames = x.Teachers.OrderByDescending(t => t.IsPrimary).Select(t => t.Teacher!.Name),
                IsMyTeaching = x.Teachers.Any(t => t.Teacher!.UserId == currentUserId)
            }).ToListAsync(cancellationToken);
        return Ok(tasks);
    }

    [HttpPost("closure/observations")]
    [Authorize(Roles = StaffRoles)]
    public async Task<ActionResult> SubmitObservation(
        TeachingObservationRequest request, CancellationToken cancellationToken)
    {
        if (request.Score is < 0 or > 100) return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.ScoreOutOfRange"));
        if (string.IsNullOrWhiteSpace(request.Recommendation)) return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.SuggestionRequired"));
        var roleScope = currentUserDataScope.Current;
        var canSupervise = roleScope.Roles.Any(role => role is SystemRoles.SuperAdmin or SystemRoles.AcademicAdmin or SystemRoles.CollegeAdmin or SystemRoles.Leader);
        if (request.Source == EvaluationSource.Supervision && !canSupervise) return Forbid();
        if (request.Source == EvaluationSource.Peer && !roleScope.IsInRole(SystemRoles.Teacher)) return Forbid();

        var task = await ScopedTeachingTasks().AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.TeachingTaskId, cancellationToken);
        if (task is null) return NotFound(SharedResourceText.Get("Evaluations.Messages.ClassUnavailable"));
        var isMyTeaching = await db.TeachingTaskTeachers.AnyAsync(x => x.TeachingTaskId == task.Id && x.Teacher!.UserId == roleScope.UserId, cancellationToken);
        if (isMyTeaching) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.CannotEvaluateOwnClass"));
        var duplicate = await db.TeachingObservationEvaluations.AnyAsync(x => x.TeachingTaskId == task.Id && x.EvaluatorUserId == roleScope.UserId && x.Source == request.Source, cancellationToken);
        if (duplicate) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.EvaluationTypeAlreadySubmitted"));

        db.TeachingObservationEvaluations.Add(new TeachingObservationEvaluation
        {
            AcademicTermId = task.AcademicTermId, TeachingTaskId = task.Id, EvaluatorUserId = roleScope.UserId,
            Source = request.Source, Score = request.Score, Strengths = request.Strengths.Trim(),
            Issues = request.Issues.Trim(), Recommendation = request.Recommendation.Trim(), SubmittedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("closure/my-plans")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyImprovementPlans(CancellationToken cancellationToken)
    {
        var teacherId = await CurrentTeacherId(cancellationToken);
        if (!teacherId.HasValue) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.TeacherNotLinked"));
        return Ok(await PlanSummary(db.TeachingImprovementPlans.AsNoTracking()
            .Where(x => x.TeacherId == teacherId.Value)
            .OrderByDescending(x => x.AcademicTerm!.StartDate))
            .ToListAsync(cancellationToken));
    }

    [HttpPost("closure/plans")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> CreateImprovementPlan(TeachingImprovementPlanRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ProblemSummary) || string.IsNullOrWhiteSpace(request.Actions))
            return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.ImprovementFieldsRequired"));
        var teacherId = await CurrentTeacherId(cancellationToken);
        if (!teacherId.HasValue) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.TeacherNotLinked"));
        var task = await db.TeachingTasks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.TeachingTaskId, cancellationToken);
        if (task is null || !currentUserDataScope.Current.CanAccessCollege(task.Course!.CollegeId)) return NotFound();
        var assigned = await db.TeachingTaskTeachers.AnyAsync(x => x.TeachingTaskId == task.Id && x.TeacherId == teacherId.Value, cancellationToken);
        if (!assigned) return Forbid();
        if (await db.TeachingImprovementPlans.AnyAsync(x => x.TeachingTaskId == task.Id && x.TeacherId == teacherId.Value, cancellationToken))
            return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.ImprovementPlanExists"));
        var plan = new TeachingImprovementPlan { AcademicTermId = task.AcademicTermId, TeachingTaskId = task.Id, TeacherId = teacherId.Value,
            ProblemSummary = request.ProblemSummary.Trim(), Actions = request.Actions.Trim(), DueDate = request.DueDate,
            Status = ImprovementPlanStatus.Submitted, SubmittedAt = DateTime.UtcNow };
        db.TeachingImprovementPlans.Add(plan);
        await db.SaveChangesAsync(cancellationToken);
        return Created(string.Empty, new { plan.Id });
    }

    [HttpPost("closure/plans/{id:guid}/complete")]
    [Authorize(Roles = SystemRoles.Teacher)]
    [ApprovalWindow("TeachingImprovement")]
    public async Task<ActionResult> CompleteImprovementPlan(Guid id, CancellationToken cancellationToken)
    {
        var teacherId = await CurrentTeacherId(cancellationToken);
        var plan = await db.TeachingImprovementPlans.FirstOrDefaultAsync(x => x.Id == id && x.TeacherId == teacherId, cancellationToken);
        if (plan is null) return NotFound();
        if (plan.Status is ImprovementPlanStatus.Reviewed or ImprovementPlanStatus.Completed) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.ImprovementPlanCompleted"));
        plan.Status = ImprovementPlanStatus.Completed;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("closure/tracking")]
    [Authorize(Roles = AdminRoles + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult> GetClosureTracking([FromQuery] Guid? termId, CancellationToken cancellationToken)
    {
        var plans = db.TeachingImprovementPlans.AsNoTracking().Where(x => currentUserDataScope.Current.RestrictedCollegeId == null || x.TeachingTask!.Course!.CollegeId == currentUserDataScope.Current.RestrictedCollegeId);
        if (termId.HasValue) plans = plans.Where(x => x.AcademicTermId == termId.Value);
        var planRows = await PlanSummary(plans.OrderByDescending(x => x.AcademicTerm!.StartDate))
            .ToListAsync(cancellationToken);
        var observations = db.TeachingObservationEvaluations.AsNoTracking().Where(x => currentUserDataScope.Current.RestrictedCollegeId == null || x.TeachingTask!.Course!.CollegeId == currentUserDataScope.Current.RestrictedCollegeId);
        if (termId.HasValue) observations = observations.Where(x => x.AcademicTermId == termId.Value);
        var observationStats = await observations.GroupBy(x => x.Source).Select(g => new { Source = g.Key.ToString(), Count = g.Count(), AverageScore = Math.Round(g.Average(x => (double)x.Score), 1) }).ToListAsync(cancellationToken);
        return Ok(new { Plans = planRows, ObservationStats = observationStats, TotalPlans = planRows.Count, ReviewedPlans = planRows.Count(x => x.Status == ImprovementPlanStatus.Reviewed.ToString()) });
    }

    [HttpPost("closure/plans/{id:guid}/review")]
    [Authorize(Roles = AdminRoles + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult> ReviewImprovementPlan(Guid id, TeachingImprovementReviewRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Comment)) return ValidationProblem(SharedResourceText.Get("Evaluations.Messages.FollowUpCommentRequired"));
        var plan = await db.TeachingImprovementPlans.Include(x => x.TeachingTask).ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (plan is null || !currentUserDataScope.Current.CanAccessCollege(plan.TeachingTask!.Course!.CollegeId)) return NotFound();
        if (plan.Status != ImprovementPlanStatus.Completed) return ConflictProblem(SharedResourceText.Get("Evaluations.Messages.TeacherCompletionRequired"));
        plan.Status = request.IsApproved ? ImprovementPlanStatus.Reviewed : ImprovementPlanStatus.Rework;
        db.TeachingImprovementReviews.Add(new TeachingImprovementReview { TeachingImprovementPlanId = plan.Id, ReviewerUserId = currentUserDataScope.Current.UserId, IsApproved = request.IsApproved, Comment = request.Comment.Trim(), ReviewedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private IQueryable<TeachingTask> ScopedTeachingTasks() =>
        currentUserDataScope.Current.RestrictedCollegeId is { } collegeId
            ? db.TeachingTasks.Where(x => x.Course!.CollegeId == collegeId)
            : db.TeachingTasks;

    private async Task<Guid?> CurrentTeacherId(CancellationToken cancellationToken) => await db.Teachers
        .Where(x => x.UserId == currentUserDataScope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(cancellationToken);

    private static IQueryable<ClosurePlanSummary> PlanSummary(IQueryable<TeachingImprovementPlan> query) => query.Select(x => new ClosurePlanSummary(
        x.Id, x.AcademicTermId, x.AcademicTerm!.Name, x.AcademicTerm.StartDate, x.TeachingTaskId, x.TeachingTask!.TaskNumber,
        x.TeachingTask.Course!.Name, x.Teacher.Name, x.ProblemSummary, x.Actions, x.DueDate, x.Status.ToString(),
        x.Reviews.OrderByDescending(r => r.ReviewedAt).Select(r => r.Comment).FirstOrDefault(), x.Reviews.Any()));

    // ── Helpers ──────────────────────────────────────────────────────

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("Evaluations.Messages.OperationFailed"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}

public sealed record EvaluationSetupRequest(
    Guid AcademicTermId,
    [MaxLength(120)] string Name,
    DateTime? StartsAt,
    DateTime? EndsAt,
    IReadOnlyCollection<EvaluationDimensionRequest> Dimensions);

public sealed record EvaluationDimensionRequest(
    [MaxLength(60)] string Name,
    int MaxScore);

public sealed record SubmitEvaluationRequest(
    Guid SetupId,
    IReadOnlyCollection<EvaluationScoreRequest> Scores);

public sealed record EvaluationScoreRequest(
    Guid DimensionId,
    int Score);

public sealed record TeacherEvaluationTaskResult(
    Guid SetupId,
    string SetupName,
    TeacherEvaluationTask Task,
    int StudentCount,
    double AverageTotal,
    IReadOnlyCollection<TeacherEvaluationDimensionResult> Dimensions);

public sealed record TeacherEvaluationTask(
    Guid Id,
    string TaskNumber,
    string Name,
    Guid AcademicTermId,
    string CourseCode,
    string CourseName);

public sealed record TeacherEvaluationDimensionResult(
    Guid DimensionId,
    string DimensionName,
    int MaxScore,
    double AverageScore,
    decimal TotalScore,
    int Count);

public sealed record TeachingObservationRequest(
    Guid TeachingTaskId,
    EvaluationSource Source,
    int Score,
    [MaxLength(1000)] string Strengths,
    [MaxLength(1000)] string Issues,
    [MaxLength(1000)] string Recommendation);

public sealed record TeachingImprovementPlanRequest(
    Guid TeachingTaskId,
    [MaxLength(1000)] string ProblemSummary,
    [MaxLength(2000)] string Actions,
    DateOnly? DueDate);

public sealed record TeachingImprovementReviewRequest(bool IsApproved, [MaxLength(1000)] string Comment);

public sealed record ClosurePlanSummary(
    Guid Id, Guid AcademicTermId, string TermName, DateOnly TermStartDate,
    Guid TeachingTaskId, string TaskNumber, string CourseName, string TeacherName,
    string ProblemSummary, string Actions, DateOnly? DueDate, string Status,
    string? LatestReviewComment, bool HasReview);
