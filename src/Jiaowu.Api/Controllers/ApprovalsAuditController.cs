using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

public sealed partial class ApprovalsController
{
    // Audit access is independent of the role assigned to the current review stage.
    // Only school-wide or explicitly college-scoped managers may use this endpoint.
    [HttpGet("audit")]
    [Authorize(Roles = Managers + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin)]
    public async Task<ActionResult<ApprovalAuditPage>> Audit(string type, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)page * pageSize > 100000) return BadRequest();
        if (!CanAuditType(type)) return Forbid();
        var query = AuditQuery(type);
        if (query is null) return BadRequest(new { message = SharedResourceText.Get("ApprovalsAudit.Messages.UnsupportedApprovalType") });
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Time).ThenBy(x => x.Id).ThenBy(x => x.SecondaryId)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Ok(new ApprovalAuditPage(items, total));
    }

    [HttpGet("audit/{type}/{id:guid}")]
    [Authorize(Roles = Managers + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin)]
    public async Task<ActionResult<ApprovalAuditDetail>> AuditDetail(string type, Guid id, Guid? secondaryId, CancellationToken ct)
    {
        if (!CanAuditType(type)) return Forbid();
        var source = AuditQuery(type);
        if (source is null || !await source.AnyAsync(x => x.Id == id && x.SecondaryId == secondaryId, ct)) return NotFound();

        var events = await db.ApprovalReviewEvents.AsNoTracking()
            .Where(x => x.Type == type && x.ApprovalId == id && x.SecondaryId == (type == "AttendanceAppeal" ? secondaryId : null))
            .Select(x => new ApprovalAuditEvent(x.ReviewedAt, x.ReviewerUserId,
                db.Users.Where(u => u.Id == x.ReviewerUserId).Select(u => u.DisplayName).FirstOrDefault(),
                x.Approved ? "approved" : "rejected", x.Comment, x.Stage)).ToListAsync(ct);
        if (type == "StudentStatusChange")
        {
            events.AddRange(await db.StudentStatusChangeEvents.AsNoTracking().Where(x => x.StudentStatusChangeId == id)
                .Select(x => new ApprovalAuditEvent(x.OccurredAt, x.ActorUserId,
                    db.Users.Where(u => u.Id == x.ActorUserId).Select(u => u.DisplayName).FirstOrDefault(),
                    x.ToState.ToString(), x.Comment)).ToListAsync(ct));
            var receiving = await db.StudentStatusChanges.AsNoTracking().Where(x => x.Id == id && x.ReceivingCollegeReviewedAt != null && x.ReceivingCollegeReviewerId != null)
                .Select(x => new ApprovalAuditEvent(x.ReceivingCollegeReviewedAt!.Value, x.ReceivingCollegeReviewerId!.Value,
                    db.Users.Where(u => u.Id == x.ReceivingCollegeReviewerId).Select(u => u.DisplayName).FirstOrDefault(),
                    "receivingCollegeReview", x.ReceivingCollegeReviewComment)).FirstOrDefaultAsync(ct);
            if (receiving is not null && !events.Any(x => x.ActorId == receiving.ActorId && x.Time == receiving.Time)) events.Add(receiving);
        }
        if (type == "StudentDiscipline")
            events.AddRange(await db.StudentDisciplineEvents.AsNoTracking().Where(x => x.StudentDisciplineId == id)
                .Select(x => new ApprovalAuditEvent(x.OccurredAt, x.ActorUserId,
                    db.Users.Where(u => u.Id == x.ActorUserId).Select(u => u.DisplayName).FirstOrDefault(),
                    x.ToState.ToString(), x.Comment)).ToListAsync(ct));
        if (type == "TeachingImprovement")
            events.AddRange(await db.TeachingImprovementReviews.AsNoTracking().Where(x => x.TeachingImprovementPlanId == id)
                .Select(x => new ApprovalAuditEvent(x.ReviewedAt, x.ReviewerUserId,
                    db.Users.Where(u => u.Id == x.ReviewerUserId).Select(u => u.DisplayName).FirstOrDefault(),
                    x.IsApproved ? "approved" : "rejected", x.Comment)).ToListAsync(ct));

        // Earlier versions stored only the latest review on the business row.
        // Include that evidence when no matching event exists; never invent a reviewer.
        var legacy = new List<(Guid? Actor, DateTime? Time, string? Comment)>();
        switch (type)
        {
            case "CourseExemption": { var x = await db.CourseExemptions.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "DeferredExam": { var x = await db.DeferredExams.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "CourseSubstitution": { var x = await db.CourseSubstitutions.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "StudentLeave": { var x = await db.StudentLeaves.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "GradeModification": { var x = await db.GradeModifications.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.CollegeReviewedByUserId, x.CollegeReviewedAt, x.FinalReviewedAt == null ? x.ReviewComment : null)); legacy.Add((x.FinalReviewedByUserId, x.FinalReviewedAt, x.ReviewComment)); break; }
            case "CourseAdjustment": { var x = await db.CourseAdjustments.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "GradeSheet": { var x = await db.GradeSheets.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "GradeSubmissionBatch": { var x = await db.GradeSubmissionBatches.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "ExperimentGradeSheet": { var x = await db.ExperimentGradeSheets.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "AttendanceAppeal": { var x = await db.AttendanceRecords.AsNoTracking().SingleAsync(x => x.StudentId == id && x.AttendanceSheetId == secondaryId, ct); legacy.Add((x.AppealReviewedByUserId, x.AppealReviewedAt, x.AppealReviewComment)); break; }
            case "TeacherCourseApplication": { var x = await db.TeacherCourseApplications.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "ClassroomReservation": { var x = await db.ClassroomReservations.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "CampusRegistration": { var x = await db.CampusRegistrationApplications.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "DormitoryApplication": { var x = await db.DormitoryApplications.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.CounselorReviewedByUserId, x.CounselorReviewedAt, x.CounselorComment)); legacy.Add((x.FinalReviewedByUserId, x.FinalReviewedAt, x.FinalComment)); break; }
            case "AssessmentDeclaration": { var x = await db.ComprehensiveAssessmentDeclarations.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.CounselorReviewedByUserId, x.CounselorReviewedAt, x.CounselorComment)); legacy.Add((x.CollegeReviewedByUserId, x.CollegeReviewedAt, x.CollegeComment)); break; }
            case "AssessmentAppeal": { var x = await db.ComprehensiveAssessmentAppeals.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.ReviewComment)); break; }
            case "GradeAppeal": { var x = await db.GradeAppeals.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.ReviewedByUserId, x.ReviewedAt, x.TeacherResponse)); break; }
            case "GraduationClearance": { var x = await db.GraduationClearanceRecords.AsNoTracking().SingleAsync(x => x.Id == id, ct); legacy.Add((x.CompletedByUserId, x.CompletedAt, x.Notes)); break; }
        }
        var actorIds = legacy.Where(x => x.Actor.HasValue).Select(x => x.Actor!.Value).Distinct().ToArray();
        var names = await db.Users.AsNoTracking().Where(x => actorIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var row in legacy.Where(x => x.Actor.HasValue && x.Time.HasValue))
            if (!events.Any(x => x.ActorId == row.Actor && x.Time == row.Time))
                events.Add(new ApprovalAuditEvent(row.Time!.Value, row.Actor!.Value, names.GetValueOrDefault(row.Actor.Value), "legacyReviewed", row.Comment));

        var progressResult = await GetProgress(type, id, ct);
        var progress = (progressResult.Result as OkObjectResult)?.Value as ApprovalProgressResponse;
        var description = type switch
        {
            "CourseExemption" => await db.CourseExemptions.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "DeferredExam" => await db.DeferredExams.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "CourseSubstitution" => await db.CourseSubstitutions.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "StudentLeave" => await db.StudentLeaves.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "StudentStatusChange" => await db.StudentStatusChanges.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "StudentDiscipline" => await db.StudentDisciplines.AsNoTracking().Where(x => x.Id == id).Select(x => x.Facts).SingleAsync(ct),
            "DormitoryApplication" => await db.DormitoryApplications.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "AssessmentDeclaration" => await db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Id == id).Select(x => x.EvidenceDescription).SingleAsync(ct),
            "AssessmentAppeal" => await db.ComprehensiveAssessmentAppeals.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "GradeModification" => await db.GradeModifications.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "CourseAdjustment" => await db.CourseAdjustments.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "TeacherCourseApplication" => await db.TeacherCourseApplications.AsNoTracking().Where(x => x.Id == id).Select(x => x.Statement).SingleAsync(ct),
            "GradeAppeal" => await db.GradeAppeals.AsNoTracking().Where(x => x.Id == id).Select(x => x.Reason).SingleAsync(ct),
            "AttendanceAppeal" => await db.AttendanceRecords.AsNoTracking().Where(x => x.StudentId == id && x.AttendanceSheetId == secondaryId).Select(x => x.AppealReason).SingleAsync(ct),
            "ClassroomReservation" => await db.ClassroomReservations.AsNoTracking().Where(x => x.Id == id).Select(x => x.Purpose).SingleAsync(ct),
            "CampusRegistration" => await db.CampusRegistrationApplications.AsNoTracking().Where(x => x.Id == id).Select(x => x.ApplicantNote).SingleAsync(ct),
            "TeachingImprovement" => await db.TeachingImprovementPlans.AsNoTracking().Where(x => x.Id == id).Select(x => x.ProblemSummary).SingleAsync(ct),
            "GraduationClearance" => await db.GraduationClearanceRecords.AsNoTracking().Where(x => x.Id == id).Select(x => x.Notes).SingleAsync(ct),
            _ => null
        };
        return Ok(new ApprovalAuditDetail(events.OrderBy(x => x.Time).ToArray(), progress, description));
    }

    private bool HasSpecialistAudit(string type) =>
        scope.Current.IsInRole(SystemRoles.DormitoryAdmin) && type == "DormitoryApplication" ||
        scope.Current.IsInRole(SystemRoles.StudentAffairsAdmin) && type is "StudentDiscipline" or "AssessmentDeclaration" or "AssessmentAppeal";

    private bool CanAuditType(string type)
    {
        var current = scope.Current;
        var manager = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        return HasSpecialistAudit(type) || manager && (current.Scope == DataScope.All || current.Scope == DataScope.College && current.CollegeId.HasValue);
    }

    private IQueryable<ApprovalAuditItem>? AuditQuery(string type)
    {
        var current = scope.Current;
        var all = current.Scope == DataScope.All || HasSpecialistAudit(type);
        var cid = current.CollegeId;
        return type switch
        {
            "CourseExemption" => Scoped<CourseExemption>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name + " — " + x.TeachingTask!.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt }),
            "DeferredExam" => Scoped<DeferredExam>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name + " — " + x.TeachingTask!.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt }),
            "CourseSubstitution" => Scoped<CourseSubstitution>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name + " — " + x.OriginalCourse!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt }),
            "GradeModification" => Scoped<GradeModification>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.GradeRecord!.Student!.Name + " — " + x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt }),
            "StudentLeave" => db.StudentLeaves.AsNoTracking().Where(x => all || x.Student!.AdministrativeClass!.Major!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name, Status = x.Status.ToString(), Time = x.CreatedAt }),
            "StudentStatusChange" => db.StudentStatusChanges.AsNoTracking().Where(x => all || (x.OriginalClass != null ? x.OriginalClass.Major!.CollegeId == cid : x.Student!.AdministrativeClass!.Major!.CollegeId == cid) || (x.Type == StudentStatusChangeType.MajorTransfer && x.TargetClass != null && x.TargetClass.Major!.CollegeId == cid && (x.State == StudentStatusChangeState.CollegeApproved || x.State == StudentStatusChangeState.Approved || x.State == StudentStatusChangeState.Rejected))).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name, Status = x.State.ToString(), Time = x.SubmittedAt }),
            "CourseAdjustment" => Scoped<CourseAdjustment>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.TeachingTask!.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt ?? x.CreatedAt }),
            "GradeSheet" => Scoped<GradeSheet>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.TeachingTask!.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt ?? x.CreatedAt }),
            "GradeSubmissionBatch" => Scoped<GradeSubmissionBatch>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = x.GradeSheetId, Type = type, Title = x.GradeSheet!.TeachingTask!.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt }),
            "ExperimentGradeSheet" => Scoped<ExperimentGradeSheet>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.ExperimentProject!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt ?? x.CreatedAt }),
            "AttendanceAppeal" => db.AttendanceRecords.AsNoTracking().Where(x => x.AppealStatus != AttendanceAppealStatus.None && (all || x.Student!.AdministrativeClass!.Major!.CollegeId == cid)).Select(x => new ApprovalAuditItem { Id = x.StudentId, SecondaryId = x.AttendanceSheetId, Type = type, Title = x.Student!.Name + " — " + x.AttendanceSheet!.TeachingTask!.Course!.Name, Status = x.AppealStatus.ToString(), Time = x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt }),
            "TeacherCourseApplication" => db.TeacherCourseApplications.AsNoTracking().Where(x => all || x.Teacher!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Teacher!.Name + " — " + x.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt }),
            "ClassroomReservation" => db.ClassroomReservations.AsNoTracking().Where(x => all || x.ApplicantCollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.ApplicantName + " — " + x.Classroom!.Name, Status = x.Status.ToString(), Time = x.CreatedAt }),
            "CampusRegistration" => db.CampusRegistrationApplications.AsNoTracking().Where(x => all || x.Student!.AdministrativeClass!.Major!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name + " — " + x.Project!.Name, Status = x.Status.ToString(), Time = x.CreatedAt }),
            "DormitoryApplication" => db.DormitoryApplications.AsNoTracking().Where(x => all || x.Student!.AdministrativeClass!.Major!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt }),
            "AssessmentDeclaration" => db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => all || x.Student!.AdministrativeClass!.Major!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name + " — " + x.Title, Status = x.Status.ToString(), Time = x.SubmittedAt ?? x.CreatedAt }),
            "AssessmentAppeal" => db.ComprehensiveAssessmentAppeals.AsNoTracking().Where(x => all || x.Student!.AdministrativeClass!.Major!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name, Status = x.Status.ToString(), Time = x.CreatedAt }),
            "GradeAppeal" => db.GradeAppeals.AsNoTracking().Where(x => all || x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name + " — " + x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt }),
            "StudentDiscipline" => db.StudentDisciplines.AsNoTracking().Where(x => all || x.Student!.AdministrativeClass!.Major!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name + " — " + x.DisciplineType, Status = x.State.ToString(), Time = x.SubmittedAt ?? x.CreatedAt }),
            "TeachingImprovement" => Scoped<TeachingImprovementPlan>(x => true).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Teacher.Name + " — " + x.TeachingTask.Course!.Name, Status = x.Status.ToString(), Time = x.SubmittedAt ?? x.CreatedAt }),
            "GraduationClearance" => db.GraduationClearanceRecords.AsNoTracking().Where(x => all || x.Student!.AdministrativeClass!.Major!.CollegeId == cid).Select(x => new ApprovalAuditItem { Id = x.Id, SecondaryId = null, Type = type, Title = x.Student!.Name + " — " + x.GraduationClearanceItem!.Name, Status = x.Status.ToString(), Time = x.CreatedAt }),
            _ => null
        };
    }
}

public sealed class ApprovalAuditItem
{
    public Guid Id { get; init; }
    public Guid? SecondaryId { get; init; }
    public string Type { get; init; } = "";
    public string Title { get; init; } = "";
    public string Status { get; init; } = "";
    public DateTime Time { get; init; }
}
public sealed record ApprovalAuditPage(IReadOnlyList<ApprovalAuditItem> Items, int Total);
public sealed record ApprovalAuditEvent(DateTime Time, Guid ActorId, string? ActorName, string Action, string? Comment, string? Stage = null);
public sealed record ApprovalAuditDetail(IReadOnlyList<ApprovalAuditEvent> Events, ApprovalProgressResponse? Progress, string? Description);
