using Jiaowu.Api.Modules.Examinations.Application;
using Jiaowu.Api.Modules.Examinations.Application.Commands;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.Grades.Application;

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
        CancellationToken cancellationToken) =>
        Respond(await EnrollmentCommands.EnrollStudentsAsync(
            id, request, cancellationToken));

    [HttpDelete("sessions/{id:guid}/enrollments/{studentId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RemoveEnrollment(
        Guid id,
        Guid studentId,
        CancellationToken cancellationToken) =>
        Respond(await EnrollmentCommands.RemoveEnrollmentAsync(
            id, studentId, cancellationToken));

    // ═══════════════════════════════════════════
    //  Scores
    // ═══════════════════════════════════════════

    [HttpPut("sessions/{id:guid}/scores")]
    [Authorize(Roles = ScoreEnterers)]
    public async Task<ActionResult> RecordScores(
        Guid id,
        List<RecordMakeupScoreRequest> scores,
        CancellationToken cancellationToken) =>
        Respond(await ScoreCommands.RecordScoresAsync(
            id, scores, cancellationToken));

    // ═══════════════════════════════════════════
    //  Roster
    // ═══════════════════════════════════════════

    [HttpGet("sessions/{id:guid}/roster")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetRoster(Guid id, CancellationToken cancellationToken) =>
        Respond(await StudentQueries.GetRosterAsync(
            id, cancellationToken));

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
    public async Task<ActionResult> GetMySchedule(CancellationToken cancellationToken) =>
        Respond(await StudentQueries.GetMyScheduleAsync(
            cancellationToken));

    // ═══════════════════════════════════════════
    //  My teaching sessions (for score entry)
    // ═══════════════════════════════════════════

    [HttpGet("my-teaching-sessions")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyTeachingSessions(CancellationToken cancellationToken) =>
        Respond(await StudentQueries.GetMyTeachingSessionsAsync(
            cancellationToken));

    // ═══════════════════════════════════════════
    //  Private helpers
    // ═══════════════════════════════════════════

    private MakeupStudentQueries StudentQueries => new(db, currentUserDataScope);
    private MakeupEnrollmentCommands EnrollmentCommands => new(db, eligibilityService, localizer);
    private MakeupScoreCommands ScoreCommands => new(db, currentUserDataScope, new MakeupGradePolicy());
    private ExamSessionQueries TimeSlots => new(db, localizer);
    private MakeupExamQueries MakeupQueries => new(db, currentUserDataScope, TimeSlots);
    private MakeupExamCommands MakeupCommands => new(db, TimeSlots, localizer);

    private ActionResult Respond(ExamResult result) => result.Status switch
    {
        ExamStatus.Found => Ok(result.Value),
        ExamStatus.Created => Created(string.Empty, result.Value),
        ExamStatus.Updated => result.Value is null ? NoContent() : Ok(result.Value),
        ExamStatus.Forbidden => Forbid(),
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

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "MakeupExams.Errors.Title"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);
}
