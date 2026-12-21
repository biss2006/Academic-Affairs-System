using Jiaowu.Api.Modules.Examinations.Application;
using Jiaowu.Api.Modules.Examinations.Application.Commands;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.Grades.Domain;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/makeup-exams")]
public sealed class MakeupExamsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    MakeupExamEligibilityService eligibilityService,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Managers =
        SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;
    private const string ScoreEnterers =
        SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.Teacher;

    // ═══════════════════════════════════════════
    //  Plans
    // ═══════════════════════════════════════════

    [HttpGet("plans")]
    public async Task<ActionResult> GetPlans(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Respond(await MakeupQueries.GetPlansAsync(
            academicTermId, cancellationToken));

    [HttpPost("plans")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreatePlan(
        MakeupExamPlanRequest request,
        CancellationToken cancellationToken) =>
        Respond(await MakeupCommands.CreatePlanAsync(
            request, cancellationToken));

    [HttpGet("plans/{id:guid}")]
    public async Task<ActionResult> GetPlan(Guid id, CancellationToken cancellationToken) =>
        Respond(await MakeupQueries.GetPlanAsync(
            id, cancellationToken));

    [HttpPost("plans/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken cancellationToken) =>
        JobResponse(nameof(GetPublishJob),
            await new ExamJobCommands(db, JobQueries).PublishAsync(id, currentUserDataScope.Current.UserId, cancellationToken));

    [HttpGet("publish-jobs/{jobId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetPublishJob(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await JobQueries.PublishAsync(jobId, null, cancellationToken);
        return job is null ? NotFound() : Ok(job);
    }

    [HttpGet("plans/{planId:guid}/publish-job")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetLatestPublishJob(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var job = await JobQueries.PublishAsync(null, planId, cancellationToken);
        return job is null ? NoContent() : Ok(job);
    }

    [HttpPost("plans/{id:guid}/archive")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Archive(Guid id, CancellationToken cancellationToken) =>
        Respond(await MakeupCommands.ArchiveAsync(
            id, cancellationToken));

    // ═══════════════════════════════════════════
    //  Sessions
    // ═══════════════════════════════════════════

    [HttpPost("plans/{planId:guid}/sessions")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateSession(
        Guid planId,
        CreateMakeupExamSessionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await MakeupCommands.CreateSessionAsync(
            planId, request, cancellationToken));

    [HttpPost("plans/{planId:guid}/sessions/batch")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateSessionsBatch(
        Guid planId,
        CreateMakeupExamSessionsBatchRequest request,
        CancellationToken cancellationToken) =>
        Respond(await MakeupCommands.CreateSessionsBatchAsync(
            planId, request, cancellationToken));

    [HttpPut("plans/{planId:guid}/sessions/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateSession(
        Guid planId,
        Guid id,
        CreateMakeupExamSessionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await MakeupCommands.UpdateSessionAsync(
            planId, id, request, cancellationToken));

    [HttpDelete("plans/{planId:guid}/sessions/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeleteSession(
        Guid planId,
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await MakeupCommands.DeleteSessionAsync(
            planId, id, cancellationToken));

    // ═══════════════════════════════════════════
    //  Auto-arrange
    // ═══════════════════════════════════════════

    [HttpPost("plans/{planId:guid}/auto-arrange")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> AutoArrange(
        Guid planId,
        ExamAutoArrangeRequest? request,
        CancellationToken cancellationToken) =>
        JobResponse(nameof(GetArrangementJob),
            await new ExamJobCommands(db, JobQueries).ArrangeAsync(planId, request, currentUserDataScope.Current.UserId, cancellationToken));

    [HttpGet("arrangement-jobs/{jobId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetArrangementJob(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await JobQueries.ArrangementAsync(jobId, null, cancellationToken);
        return job is null ? NotFound() : Ok(job);
    }

    [HttpGet("plans/{planId:guid}/arrangement-job")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetLatestArrangementJob(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var job = await JobQueries.ArrangementAsync(null, planId, cancellationToken);
        return job is null ? NoContent() : Ok(job);
    }

    // ═══════════════════════════════════════════
    //  Auto-create (background job)
    // ═══════════════════════════════════════════

    [HttpPost("plans/{planId:guid}/auto-create")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> AutoCreate(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var plan = await db.MakeupExamPlans
            .FirstOrDefaultAsync(x => x.Id == planId, cancellationToken);
        if (plan is null) return NotFound();
        if (plan.Status != MakeupExamPlanStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("MakeupExams.Plan.DraftOnlyForAutomaticGeneration"));
        if (await JobQueries.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
            return ConflictProblem(SharedResourceText.Get("MakeupExams.Plan.ArrangementRunningCannotGenerate"));

        // Check for existing active job
        var existing = await db.MakeupExamAutoJobs.AsNoTracking()
            .Where(x => x.MakeupExamPlanId == planId &&
                        (x.Status == MakeupExamAutoJobStatus.Queued ||
                         x.Status == MakeupExamAutoJobStatus.Running))
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
            return Ok(new
            {
                jobId = existing.Id,
                status = existing.Status.ToString(),
                message = SharedResourceText.Get("MakeupExams.Messages.PlanTaskRunning")
            });

        var job = new MakeupExamAutoJob
        {
            MakeupExamPlanId = planId
        };
        db.MakeupExamAutoJobs.Add(job);
        db.BackgroundJobOutboxMessages.Add(
            BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.MakeupExamAuto,
                job.Id));
        await db.SaveChangesAsync(cancellationToken);

        return AcceptedAtAction(nameof(GetAutoJob), new { jobId = job.Id },
            new { jobId = job.Id, status = job.Status.ToString() });
    }

    [HttpGet("auto-jobs/{jobId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetAutoJob(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await db.MakeupExamAutoJobs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        if (job is null) return NotFound();
        return Ok(new
        {
            job.Id,
            job.MakeupExamPlanId,
            Status = job.Status.ToString(),
            job.TotalCourses,
            job.ProcessedCourses,
            job.CreatedSessions,
            job.EnrolledStudents,
            Messages = !string.IsNullOrEmpty(job.MessagesJson)
                ? System.Text.Json.JsonSerializer.Deserialize<List<string>>(job.MessagesJson)
                : new List<string>(),
            job.ErrorMessage,
            job.CreatedAt,
            job.StartedAt,
            job.CompletedAt
        });
    }

    // ═══════════════════════════════════════════
    //  Enrollments
    // ═══════════════════════════════════════════

    [HttpGet("eligible-students")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetEligibleStudents(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var students = await eligibilityService.GetEligibleStudentsAsync(
            teachingTaskId, cancellationToken);
        return Ok(students);
    }

    [HttpPost("sessions/{id:guid}/enroll")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> EnrollStudents(
        Guid id,
        EnrollStudentsRequest request,
        CancellationToken cancellationToken)
    {
        var session = await db.MakeupExamSessions
            .Include(x => x.MakeupExamPlan)
            .Include(x => x.Enrollments)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return NotFound();
        if (session.MakeupExamPlan!.Status != MakeupExamPlanStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("MakeupExams.Enrollment.PublishedCannotEdit"));

        var eligible = await eligibilityService.GetEligibleStudentsAsync(
            session.TeachingTaskId, cancellationToken);
        var eligibleIds = eligible.Select(e => e.StudentId).ToHashSet();

        var alreadyEnrolled = session.Enrollments.Select(e => e.StudentId).ToHashSet();
        var validIds = request.StudentIds
            .Where(sid => !alreadyEnrolled.Contains(sid))
            .Distinct()
            .ToList();

        if (validIds.Count == 0)
            return ConflictProblem(SharedResourceText.Get("MakeupExams.Enrollment.NoValidStudents"));

        var invalidIds = validIds.Where(sid => !eligibleIds.Contains(sid)).ToList();
        if (invalidIds.Count > 0)
            return ConflictProblem(SharedResourceText.Get(localizer, "MakeupExams.Enrollment.IneligibleCount", invalidIds.Count));

        // Check for time conflicts with other makeup sessions
        var conflictIds = await db.MakeupExamEnrollments.AsNoTracking()
            .Where(x => x.MakeupExamSession!.StartsAt < session.EndsAt &&
                        session.StartsAt < x.MakeupExamSession.EndsAt)
            .WhereIn(validIds, x => x.StudentId)
            .Select(x => x.StudentId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (conflictIds.Count > 0)
        {
            var conflictNumbers = await db.Students
                .WhereIn(conflictIds, s => s.Id)
                .Select(s => s.StudentNumber)
                .ToListAsync(cancellationToken);
            return ConflictProblem(SharedResourceText.Get(
                localizer,
                "MakeupExams.Enrollment.ExistingMakeupExams",
                string.Join(", ", conflictNumbers)));
        }

        foreach (var studentId in validIds)
        {
            var info = eligible.First(e => e.StudentId == studentId);
            session.Enrollments.Add(new MakeupExamEnrollment
            {
                MakeupExamSessionId = id,
                StudentId = studentId,
                Reason = info.Reason,
                SourceGradeRecordId = info.SourceGradeRecordId,
                SourceDeferredExamId = info.SourceDeferredExamId
            });
        }

        return await SaveAsync(id, false, cancellationToken);
    }

    [HttpDelete("sessions/{id:guid}/enrollments/{studentId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RemoveEnrollment(
        Guid id,
        Guid studentId,
        CancellationToken cancellationToken)
    {
        var enrollment = await db.MakeupExamEnrollments
            .Include(x => x.MakeupExamSession)
                .ThenInclude(x => x!.MakeupExamPlan)
            .FirstOrDefaultAsync(x => x.MakeupExamSessionId == id &&
                                      x.StudentId == studentId, cancellationToken);
        if (enrollment is null) return NotFound();
        if (enrollment.MakeupExamSession!.MakeupExamPlan!.Status != MakeupExamPlanStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("MakeupExams.Enrollment.PublishedCannotEdit"));
        db.MakeupExamEnrollments.Remove(enrollment);
        return await SaveAsync(id, false, cancellationToken);
    }

    // ═══════════════════════════════════════════
    //  Scores
    // ═══════════════════════════════════════════

    [HttpPut("sessions/{id:guid}/scores")]
    [Authorize(Roles = ScoreEnterers)]
    public async Task<ActionResult> RecordScores(
        Guid id,
        List<RecordMakeupScoreRequest> scores,
        CancellationToken cancellationToken)
    {
        var session = await db.MakeupExamSessions
            .Include(x => x.MakeupExamPlan)
            .Include(x => x.Enrollments)
            .Include(x => x.TeachingTask!)
                .ThenInclude(x => x.Teachers)
                .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return NotFound();
        if (session.MakeupExamPlan!.Status != MakeupExamPlanStatus.Published)
            return ConflictProblem(SharedResourceText.Get("MakeupExams.Grades.PublishedPlanRequired"));

        // Teachers can only record scores for courses they teach
        if (!IsManager())
        {
            var userId = currentUserDataScope.Current.UserId;
            var teaches = session.TeachingTask!.Teachers
                .Any(t => t.Teacher!.UserId == userId);
            if (!teaches)
                return Forbid();
        }

        var enrollmentByStudent = session.Enrollments.ToDictionary(e => e.StudentId);
        var unresolvedStudentIds = scores
            .Where(x => enrollmentByStudent.TryGetValue(x.StudentId, out var enrollment) &&
                        !enrollment.SourceGradeRecordId.HasValue)
            .Select(x => x.StudentId)
            .Distinct()
            .ToArray();
        var fallbackGradeRecordIds = unresolvedStudentIds.Length == 0
            ? new Dictionary<Guid, Guid>()
            : (await db.GradeRecords.AsNoTracking()
                    .Where(x => x.GradeSheet!.TeachingTaskId == session.TeachingTaskId)
                    .WhereIn(unresolvedStudentIds, x => x.StudentId)
                    .OrderByDescending(x => x.UpdatedAt)
                    .Select(x => new { x.StudentId, x.Id })
                    .ToListAsync(cancellationToken))
                .GroupBy(x => x.StudentId)
                .ToDictionary(x => x.Key, x => x.First().Id);
        var missingReplacementTargets = unresolvedStudentIds
            .Where(studentId => !fallbackGradeRecordIds.ContainsKey(studentId))
            .ToArray();
        if (missingReplacementTargets.Length > 0)
            return ConflictProblem(SharedResourceText.Get("MakeupExams.Grades.SourceGradeSheetRequired"));

        foreach (var entry in scores)
        {
            if (!enrollmentByStudent.TryGetValue(entry.StudentId, out var enrollment))
                continue;

            enrollment.MakeupScore = entry.Score;

            // Backfill legacy deferred-exam enrollments created before they
            // carried SourceGradeRecordId, then use the same replacement
            // path as absent and failed candidates.
            if (!enrollment.SourceGradeRecordId.HasValue &&
                fallbackGradeRecordIds.TryGetValue(entry.StudentId, out var fallbackGradeRecordId))
                enrollment.SourceGradeRecordId = fallbackGradeRecordId;

            // Update the grade record — 补考合格按60分记
            if (enrollment.SourceGradeRecordId.HasValue)
            {
                var record = await db.GradeRecords
                    .Include(x => x.GradeSheet)
                        .ThenInclude(x => x!.Items)
                    .Include(x => x.ItemScores)
                    .FirstOrDefaultAsync(x => x.Id == enrollment.SourceGradeRecordId.Value,
                        cancellationToken);
                if (record is not null)
                {
                    if (enrollment.Reason == MakeupReason.DeferredApproved &&
                        record.GradeSheet is not null)
                    {
                        // A deferred exam is a later sitting of the normal
                        // final. Its score therefore combines with the
                        // already-entered regular and component scores.
                        record.ExamStatus = GradeExamStatus.Deferred;
                        record.FinalScore = entry.Score;
                        record.TotalScore = GradeCalculator.CalculateTotal(
                            record.RegularScore,
                            record.FinalScore,
                            record.ItemScores.ToList(),
                            record.GradeSheet.RegularWeight,
                            record.GradeSheet.FinalWeight,
                            record.GradeSheet.Items.ToList(),
                            record.ExamStatus);
                        record.GradePoint = GradeCalculator.CalculateGradePoint(record.TotalScore);
                        record.Notes = $"缓考成绩（期末{entry.Score}分，已按正常权重计入平时分）";
                    }
                    else
                    {
                        record.ExamStatus = GradeExamStatus.Makeup;
                        // Cap passing score at 60
                        var cappedScore = entry.Score >= 60 ? 60m : entry.Score;
                        record.TotalScore = cappedScore;
                        record.GradePoint = GradeCalculator.CalculateGradePoint(cappedScore);
                        record.Notes = entry.Score >= 60
                            ? $"补考合格（原始{entry.Score}分，按60分记）"
                            : $"补考不合格（{entry.Score}分）";
                    }
                    ApplyEvaluationResult(record);
                }
            }
        }

        return await SaveAsync(id, false, cancellationToken);
    }

    // ═══════════════════════════════════════════
    //  Roster
    // ═══════════════════════════════════════════

    [HttpGet("sessions/{id:guid}/roster")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetRoster(Guid id, CancellationToken cancellationToken)
    {
        var session = await db.MakeupExamSessions.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                CourseName = x.TeachingTask.Course!.Name,
                ClassroomName = x.Classroom != null ? x.Classroom.Name : "待分配",
                x.StartsAt
            }).FirstOrDefaultAsync(cancellationToken);
        if (session is null) return NotFound();

        var students = await db.MakeupExamEnrollments.AsNoTracking()
            .Where(e => e.MakeupExamSessionId == id)
            .OrderBy(e => e.Student!.StudentNumber)
            .Select(e => new
            {
                e.StudentId,
                e.Student!.StudentNumber,
                e.Student.Name,
                ClassName = e.Student.AdministrativeClass!.Name,
                e.Reason,
                e.MakeupScore
            })
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            session.Id,
            session.TeachingTaskId,
            session.TaskNumber,
            session.CourseName,
            session.ClassroomName,
            session.StartsAt,
            Students = students.Select((student, index) => new
            {
                student.StudentId,
                student.StudentNumber,
                student.Name,
                student.ClassName,
                student.Reason,
                student.MakeupScore,
                SeatNumber = (index + 1).ToString("D3")
            })
        });
    }

    // ═══════════════════════════════════════════
    //  Query helpers
    // ═══════════════════════════════════════════

    [HttpGet("available-classrooms")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetAvailableClassrooms(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        Guid? requiredBuildingId,
        Guid? planId,
        Guid? excludeSessionId,
        CancellationToken cancellationToken) =>
        Respond(await MakeupQueries.GetAvailableClassroomsAsync(
            academicTermId, examDate, startPeriod, periodCount,
            requiredBuildingId, planId, excludeSessionId, cancellationToken));

    [HttpGet("available-teachers")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetAvailableTeachers(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        Guid? planId,
        Guid? excludeSessionId,
        CancellationToken cancellationToken) =>
        Respond(await MakeupQueries.GetAvailableTeachersAsync(
            academicTermId, examDate, startPeriod, periodCount,
            planId, excludeSessionId, cancellationToken));

    [HttpGet("time-slots-for-term")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetTimeSlotsForTerm(
        Guid academicTermId,
        CancellationToken cancellationToken) =>
        Respond(await TimeSlots.GetTimeSlotsForTermAsync(academicTermId, cancellationToken));

    // ═══════════════════════════════════════════
    //  My schedule
    // ═══════════════════════════════════════════

    [HttpGet("my-schedule")]
    public async Task<ActionResult> GetMySchedule(CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        if (scope.IsInRole(SystemRoles.Student))
        {
            var studentId = await db.Students.Where(x => x.UserId == scope.UserId)
                .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(cancellationToken);
            if (!studentId.HasValue)
                return ConflictProblem(SharedResourceText.Get("MakeupExams.StudentProfile.NotLinked"));
            var schedule = await db.MakeupExamEnrollments.AsNoTracking()
                .Where(x => x.StudentId == studentId &&
                    x.MakeupExamSession!.MakeupExamPlan!.Status == MakeupExamPlanStatus.Published)
                .OrderBy(x => x.MakeupExamSession!.ExamDate)
                .ThenBy(x => x.MakeupExamSession!.StartPeriod)
                .Select(x => new
                {
                    x.MakeupExamSession!.Id,
                    PlanName = x.MakeupExamSession.MakeupExamPlan!.Name,
                    x.MakeupExamSession.ExamDate,
                    x.MakeupExamSession.StartPeriod,
                    x.MakeupExamSession.PeriodCount,
                    x.MakeupExamSession.StartsAt,
                    x.MakeupExamSession.EndsAt,
                    x.MakeupExamSession.TeachingTask!.TaskNumber,
                    CourseCode = x.MakeupExamSession.TeachingTask.Course!.Code,
                    CourseName = x.MakeupExamSession.TeachingTask.Course.Name,
                    ClassroomName = x.MakeupExamSession.Classroom != null
                        ? x.MakeupExamSession.Classroom.Name : null,
                    BuildingName = x.MakeupExamSession.Classroom != null
                        ? x.MakeupExamSession.Classroom.Building!.Name : null,
                    x.Reason,
                    x.MakeupScore,
                    IsMakeup = true
                })
                .ToListAsync(cancellationToken);
            if (schedule.Count == 0) return Ok(schedule);

            var sessionIds = schedule.Select(x => x.Id).Distinct().ToArray();
            var seatRows = await db.MakeupExamEnrollments.AsNoTracking()
                .WhereIn(sessionIds, x => x.MakeupExamSessionId)
                .OrderBy(x => x.Student!.StudentNumber)
                .Select(x => new
                {
                    x.MakeupExamSessionId,
                    x.StudentId,
                    x.Student!.StudentNumber
                })
                .ToListAsync(cancellationToken);
            var seatNumbers = seatRows
                .GroupBy(x => x.MakeupExamSessionId)
                .SelectMany(group => group.Select((row, index) => new
                {
                    row.MakeupExamSessionId,
                    row.StudentId,
                    SeatNumber = (index + 1).ToString("D3")
                }))
                .ToDictionary(x => (x.MakeupExamSessionId, x.StudentId), x => x.SeatNumber);

            return Ok(schedule.Select(x => new
            {
                x.Id,
                x.PlanName,
                x.ExamDate,
                x.StartPeriod,
                x.PeriodCount,
                x.StartsAt,
                x.EndsAt,
                x.TaskNumber,
                x.CourseCode,
                x.CourseName,
                x.ClassroomName,
                x.BuildingName,
                x.Reason,
                x.MakeupScore,
                SeatNumber = seatNumbers.GetValueOrDefault((x.Id, studentId.Value)),
                x.IsMakeup
            }));
        }
        if (scope.IsInRole(SystemRoles.Teacher))
        {
            return Ok(await db.MakeupExamSessions.AsNoTracking()
                .Where(x => x.MakeupExamPlan!.Status == MakeupExamPlanStatus.Published &&
                    x.Invigilators.Any(i => i.Teacher!.UserId == scope.UserId))
                .OrderBy(x => x.ExamDate).ThenBy(x => x.StartPeriod)
                .Select(x => new
                {
                    x.Id,
                    PlanName = x.MakeupExamPlan!.Name,
                    x.ExamDate,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartsAt,
                    x.EndsAt,
                    x.TeachingTask!.TaskNumber,
                    CourseCode = x.TeachingTask.Course!.Code,
                    CourseName = x.TeachingTask.Course.Name,
                    ClassroomName = x.Classroom != null ? x.Classroom.Name : null,
                    BuildingName = x.Classroom != null ? x.Classroom.Building!.Name : null,
                    InvigilatorNames = x.Invigilators.Select(i => i.Teacher!.Name),
                    EnrolledCount = x.Enrollments.Count,
                    IsMakeup = true
                })
                .ToListAsync(cancellationToken));
        }
        return Ok(Array.Empty<object>());
    }

    // ═══════════════════════════════════════════
    //  My teaching sessions (for score entry)
    // ═══════════════════════════════════════════

    [HttpGet("my-teaching-sessions")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyTeachingSessions(CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        return Ok(await db.MakeupExamSessions.AsNoTracking()
            .Where(x => x.MakeupExamPlan!.Status == MakeupExamPlanStatus.Published &&
                x.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == userId))
            .OrderBy(x => x.ExamDate).ThenBy(x => x.StartPeriod)
            .Select(x => new
            {
                x.Id,
                PlanName = x.MakeupExamPlan!.Name,
                x.ExamDate,
                x.StartPeriod,
                x.PeriodCount,
                x.StartsAt,
                x.EndsAt,
                x.TeachingTask!.TaskNumber,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                ClassroomName = x.Classroom != null ? x.Classroom.Name : null,
                BuildingName = x.Classroom != null ? x.Classroom.Building!.Name : null,
                EnrolledCount = x.Enrollments.Count,
                GradedCount = x.Enrollments.Count(e => e.MakeupScore != null),
                Enrollments = x.Enrollments.OrderBy(e => e.Student!.StudentNumber)
                    .Select(e => new
                    {
                        e.StudentId,
                        e.Student!.StudentNumber,
                        e.Student.Name,
                        ClassName = e.Student.AdministrativeClass!.Name,
                        e.Reason,
                        e.MakeupScore
                    }).ToList(),
                IsMakeup = true
            })
            .ToListAsync(cancellationToken));
    }

    // ═══════════════════════════════════════════
    //  Private helpers
    // ═══════════════════════════════════════════

    private bool IsManager() =>
        currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin);

    private ExamSessionQueries TimeSlots => new(db, localizer);
    private MakeupExamQueries MakeupQueries => new(db, currentUserDataScope, TimeSlots);
    private MakeupExamCommands MakeupCommands => new(db, TimeSlots, localizer);

    private ActionResult Respond(ExamResult result) => result.Status switch
    {
        ExamStatus.Found => Ok(result.Value),
        ExamStatus.Created => Created(string.Empty, result.Value),
        ExamStatus.Updated => result.Value is null ? NoContent() : Ok(result.Value),
        ExamStatus.Missing => NotFound(),
        ExamStatus.Invalid => ValidationProblem(result.Detail),
        ExamStatus.Conflict => ConflictProblem(result.Detail),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ExamJobQueries JobQueries => new(db, true);

    private ActionResult JobResponse(string action, ExamResult result) => result.Value is ExamJobReceipt receipt
        ? AcceptedAtAction(action, new { jobId = receipt.Id },
            new { jobId = receipt.Id, status = receipt.Status, message = receipt.Message })
        : result.Status switch
        {
            ExamStatus.Invalid => ValidationProblem(result.Detail),
            ExamStatus.Conflict => ConflictProblem(result.Detail),
            ExamStatus.Missing => NotFound(),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };

    private async Task<ActionResult> SaveAsync(Guid id, bool created,
        CancellationToken token)
    {
        try
        {
            await db.SaveChangesAsync(token);
            return created ? Created(string.Empty, new { id }) : NoContent();
        }
        catch (DbUpdateException)
        {
            return ConflictProblem(SharedResourceText.Get("MakeupExams.Session.DuplicateOrChanged"));
        }
    }

    private static void ApplyEvaluationResult(GradeRecord record)
    {
        var method = record.GradeSheet?.EvaluationMethod ??
            GradeEvaluationMethod.Percentage;
        record.Result = method switch
        {
            GradeEvaluationMethod.PassFail => record.TotalScore >= 60
                ? GradeResult.Pass : GradeResult.Fail,
            GradeEvaluationMethod.LetterGrade => record.TotalScore switch
            {
                >= 90 => GradeResult.A,
                >= 80 => GradeResult.B,
                >= 70 => GradeResult.C,
                >= 60 => GradeResult.D,
                _ => GradeResult.E
            },
            _ => null
        };
        record.IsPassed = GradeCalculator.CalculatePassed(
            method, record.TotalScore, record.Result);
        record.GradePoint = GradeCalculator.CalculateGradePoint(
            method, record.TotalScore, record.Result);
    }

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "MakeupExams.Errors.Title"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);

}

// ═══════════════════════════════════════════
//  Request/Response models
// ═══════════════════════════════════════════

public sealed record EnrollStudentsRequest(
    [Required] IReadOnlyCollection<Guid> StudentIds);

public sealed record RecordMakeupScoreRequest(
    Guid StudentId,
    [Range(0, 100)] decimal Score);
