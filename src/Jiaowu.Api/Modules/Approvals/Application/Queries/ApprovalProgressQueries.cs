using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal sealed class ApprovalProgressQueries(AppDbContext db, ApprovalQueryScope scope)
{
    public async Task<ApprovalProgressResponse?> GetAsync(string type, Guid id, CancellationToken ct)
    {
        var current = scope.Current;
        var manager = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        var userId = current.UserId;
        var steps = new List<ApprovalProgressStep>();
        var historyIncomplete = false;

        switch (type)
        {
            case "CourseExemption":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.CourseExemptions.AsNoTracking().Where(x => x.Id == id &&
                        (x.Student!.UserId == userId || (manager && (allColleges || x.TeachingTask!.Course!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    AddSingleApprovalSteps(steps, item.SubmittedAt, item.ReviewedAt, item.Status, item.ReviewComment);
                    break;
                }
            case "DeferredExam":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.DeferredExams.AsNoTracking().Where(x => x.Id == id &&
                        (x.Student!.UserId == userId || (manager && (allColleges || x.TeachingTask!.Course!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    AddSingleApprovalSteps(steps, item.SubmittedAt, item.ReviewedAt, item.Status, item.ReviewComment);
                    break;
                }
            case "CourseSubstitution":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.CourseSubstitutions.AsNoTracking().Where(x => x.Id == id &&
                        (x.Student!.UserId == userId || (manager && (allColleges || x.Student.AdministrativeClass!.Major!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    AddSingleApprovalSteps(steps, item.SubmittedAt, item.ReviewedAt, item.Status, item.ReviewComment);
                    break;
                }
            case "GradeModification":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.GradeModifications.AsNoTracking().Where(x => x.Id == id &&
                        (x.ApplicantUserId == userId || (manager && (allColleges || x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    steps.Add(new("submitted", item.SubmittedAt, item.Reason));
                    if (item.CollegeReviewedAt is { } collegeTime)
                    {
                        var rejected = item.Status == GradeModificationStatus.Rejected && item.FinalReviewedAt is null;
                        steps.Add(new(rejected ? "collegeRejected" : "collegeApproved", collegeTime, rejected ? item.ReviewComment : null));
                    }
                    if (item.FinalReviewedAt is { } finalTime)
                        steps.Add(new(item.Status == GradeModificationStatus.Rejected ? "finalRejected" : "finalApproved", finalTime, item.ReviewComment));
                    break;
                }
            case "TeacherCourseApplication":
                {
                    var query = db.TeacherCourseApplications.AsNoTracking().Where(x => x.Id == id);
                    if (manager)
                    {
                        if (current.RestrictedCollegeId is { } collegeId)
                            query = query.Where(x => x.Teacher!.CollegeId == collegeId || x.Teacher.UserId == userId);
                    }
                    else query = query.Where(x => x.Teacher!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    steps.Add(new("started", item.SubmittedAt, null));
                    if (item.ReviewedAt is { } time && item.Status is TeacherCourseApplicationStatus.Approved or TeacherCourseApplicationStatus.Rejected)
                        steps.Add(new(item.Status == TeacherCourseApplicationStatus.Approved ? "approved" : "rejected", time, item.ReviewComment));
                    if ((item.Status is TeacherCourseApplicationStatus.Approved or TeacherCourseApplicationStatus.Rejected) && item.ReviewedAt is null ||
                        item.Status == TeacherCourseApplicationStatus.Withdrawn)
                        historyIncomplete = true;
                    break;
                }
            case "ClassroomReservation":
                {
                    var collegeId = current.CollegeId;
                    var canReview = current.IsInRole(SystemRoles.CollegeAdmin) && collegeId.HasValue;
                    var item = await db.ClassroomReservations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id &&
                        (x.ApplicantUserId == userId || (canReview && x.ApplicantCollegeId == collegeId)), ct);
                    if (item is null) return null;
                    steps.Add(new("submitted", item.CreatedAt, null));
                    if (item.ReviewedAt is { } time && item.Status is ClassroomReservationStatus.Approved or ClassroomReservationStatus.Rejected or ClassroomReservationStatus.Cancelled)
                        steps.Add(new(item.Status == ClassroomReservationStatus.Rejected ? "rejected" : "approved", time, item.ReviewComment));
                    if (item.CancelledAt is { } cancelledAt && item.Status == ClassroomReservationStatus.Cancelled)
                        steps.Add(new("cancelled", cancelledAt, null));
                    if ((item.Status is ClassroomReservationStatus.Approved or ClassroomReservationStatus.Rejected) && item.ReviewedAt is null ||
                        item.Status == ClassroomReservationStatus.Cancelled && item.CancelledAt is null)
                        historyIncomplete = true;
                    break;
                }
            case "CourseAdjustment":
                {
                    var restrictedCollegeId = current.RestrictedCollegeId;
                    var allColleges = manager && current.Scope == DataScope.All;
                    var query = db.CourseAdjustments.AsNoTracking().Where(x => x.Id == id &&
                        (x.ApplicantUserId == userId || (manager && (allColleges || x.TeachingTask!.Course!.CollegeId == restrictedCollegeId))));
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    if (item.SubmittedAt is { } submittedAt) steps.Add(new("submitted", submittedAt, null));
                    else if (item.Status == CourseAdjustmentStatus.Draft) steps.Add(new("created", item.CreatedAt, null));
                    else historyIncomplete = true;
                    if (item.ReviewedAt is { } reviewedAt && item.Status is CourseAdjustmentStatus.Approved or CourseAdjustmentStatus.Rejected)
                        steps.Add(new(item.Status == CourseAdjustmentStatus.Approved ? "approved" : "rejected", reviewedAt, item.ReviewComment));
                    else if (item.Status is CourseAdjustmentStatus.Approved or CourseAdjustmentStatus.Rejected) historyIncomplete = true;
                    break;
                }
            case "DormitoryApplication":
                {
                    var viewer = manager || current.IsInRole(SystemRoles.DormitoryAdmin) || current.IsInRole(SystemRoles.Counselor);
                    var query = db.DormitoryApplications.AsNoTracking().Where(x => x.Id == id);
                    if (!viewer) query = query.Where(x => x.Student!.UserId == userId);
                    else if (!current.IsInRole(SystemRoles.DormitoryAdmin) && current.Scope == DataScope.College)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
                    else if (!current.IsInRole(SystemRoles.DormitoryAdmin) && current.Scope == DataScope.Class)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.CounselorUserId == userId);
                    else if (!current.IsInRole(SystemRoles.DormitoryAdmin) && current.Scope != DataScope.All)
                        query = query.Where(x => x.Student!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    steps.Add(new("submitted", item.SubmittedAt, null));
                    if (item.CounselorReviewedAt is { } counselorAt)
                    {
                        var rejected = item.Status == DormitoryApplicationStatus.Rejected && item.FinalReviewedAt is null;
                        steps.Add(new(rejected ? "counselorRejected" : "counselorApproved", counselorAt, item.CounselorComment));
                    }
                    if (item.FinalReviewedAt is { } finalAt && item.Status is DormitoryApplicationStatus.Approved or DormitoryApplicationStatus.Rejected)
                        steps.Add(new(item.Status == DormitoryApplicationStatus.Approved ? "dormitoryApproved" : "dormitoryRejected", finalAt, item.FinalComment));
                    if (item.Status == DormitoryApplicationStatus.Cancelled ||
                        item.Status == DormitoryApplicationStatus.CounselorApproved && item.CounselorReviewedAt is null ||
                        item.Status == DormitoryApplicationStatus.Approved && (item.CounselorReviewedAt is null || item.FinalReviewedAt is null) ||
                        item.Status == DormitoryApplicationStatus.Rejected && item.CounselorReviewedAt is null)
                        historyIncomplete = true;
                    break;
                }
            case "GradeSheet":
                {
                    var tasks = AccessibleGradeProgressTasks();
                    var item = await db.GradeSheets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id &&
                        tasks.Any(task => task.Id == x.TeachingTaskId), ct);
                    if (item is null) return null;
                    historyIncomplete = AddGradeProgressSteps(steps, item.Status.ToString(), item.CreatedAt,
                        item.SubmittedAt, item.ReviewedAt, item.PublishedAt, item.ReviewComment);
                    break;
                }
            case "GradeSubmissionBatch":
                {
                    var tasks = AccessibleGradeProgressTasks();
                    var item = await db.GradeSubmissionBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id &&
                        tasks.Any(task => task.Id == x.GradeSheet!.TeachingTaskId), ct);
                    if (item is null) return null;
                    historyIncomplete = AddGradeProgressSteps(steps, item.Status.ToString(), item.CreatedAt,
                        item.SubmittedAt, item.ReviewedAt, item.PublishedAt, item.ReviewComment);
                    break;
                }
            case "ExperimentGradeSheet":
                {
                    var projects = AccessibleExperimentProgressProjects();
                    var item = await db.ExperimentGradeSheets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id &&
                        projects.Any(project => project.Id == x.ExperimentProjectId), ct);
                    if (item is null) return null;
                    historyIncomplete = AddGradeProgressSteps(steps, item.Status.ToString(), item.CreatedAt,
                        item.SubmittedAt, item.ReviewedAt, item.PublishedAt, item.ReviewComment);
                    break;
                }
            case "AssessmentDeclaration":
                {
                    var viewer = manager || current.IsInRole(SystemRoles.StudentAffairsAdmin) || current.IsInRole(SystemRoles.Counselor);
                    var query = db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Id == id);
                    if (!viewer) query = query.Where(x => x.Student!.UserId == userId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope == DataScope.College)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope == DataScope.Class)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.CounselorUserId == userId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope != DataScope.All)
                        query = query.Where(x => x.Student!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    if (item.SubmittedAt is { } submittedAt) steps.Add(new("submitted", submittedAt, null));
                    else if (item.Status == ComprehensiveAssessmentDeclarationStatus.Draft) steps.Add(new("created", item.CreatedAt, null));
                    else historyIncomplete = true;
                    if (item.CounselorReviewedAt is { } counselorAt && item.Status is ComprehensiveAssessmentDeclarationStatus.CounselorApproved or ComprehensiveAssessmentDeclarationStatus.Approved or ComprehensiveAssessmentDeclarationStatus.Rejected)
                    {
                        var rejected = item.Status == ComprehensiveAssessmentDeclarationStatus.Rejected && item.CollegeReviewedAt is null;
                        steps.Add(new(rejected ? "counselorRejected" : "counselorApproved", counselorAt, item.CounselorComment));
                    }
                    if (item.CollegeReviewedAt is { } collegeAt && item.Status is ComprehensiveAssessmentDeclarationStatus.Approved or ComprehensiveAssessmentDeclarationStatus.Rejected)
                        steps.Add(new(item.Status == ComprehensiveAssessmentDeclarationStatus.Approved ? "collegeApproved" : "collegeRejected", collegeAt, item.CollegeComment));
                    if (item.Status == ComprehensiveAssessmentDeclarationStatus.Withdrawn ||
                        item.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved && item.CounselorReviewedAt is null ||
                        item.Status == ComprehensiveAssessmentDeclarationStatus.Approved && (item.CounselorReviewedAt is null || item.CollegeReviewedAt is null) ||
                        item.Status == ComprehensiveAssessmentDeclarationStatus.Rejected && item.CounselorReviewedAt is null)
                        historyIncomplete = true;
                    break;
                }
            case "AssessmentAppeal":
                {
                    var viewer = manager || current.IsInRole(SystemRoles.StudentAffairsAdmin) || current.IsInRole(SystemRoles.Counselor);
                    var query = db.ComprehensiveAssessmentAppeals.AsNoTracking().Where(x => x.Id == id);
                    if (!viewer) query = query.Where(x => x.Student!.UserId == userId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope == DataScope.College)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope == DataScope.Class)
                        query = query.Where(x => x.Student!.UserId == userId || x.Student.AdministrativeClass!.CounselorUserId == userId);
                    else if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) && current.Scope != DataScope.All)
                        query = query.Where(x => x.Student!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    steps.Add(new("submitted", item.CreatedAt, null));
                    if (item.ReviewedAt is { } reviewedAt && item.Status is ComprehensiveAssessmentAppealStatus.Approved or ComprehensiveAssessmentAppealStatus.Rejected)
                        steps.Add(new(item.Status == ComprehensiveAssessmentAppealStatus.Approved ? "approved" : "rejected", reviewedAt, item.ReviewComment));
                    else if (item.Status is ComprehensiveAssessmentAppealStatus.Approved or ComprehensiveAssessmentAppealStatus.Rejected) historyIncomplete = true;
                    break;
                }
            case "StudentStatusChange":
                {
                    var query = db.StudentStatusChanges.AsNoTracking().Where(x => x.Id == id);
                    if (manager || current.IsInRole(SystemRoles.Counselor))
                    {
                        if (current.Scope == DataScope.College)
                            query = query.Where(x => x.Student!.UserId == userId || (x.OriginalClass != null
                                ? x.OriginalClass.Major!.CollegeId == current.RestrictedCollegeId
                                : x.Student.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId) ||
                                current.IsInRole(SystemRoles.CollegeAdmin) && x.Type == StudentStatusChangeType.MajorTransfer && x.TargetClass!.Major!.CollegeId == current.RestrictedCollegeId &&
                                (x.State == StudentStatusChangeState.CollegeApproved || x.State == StudentStatusChangeState.Approved || x.State == StudentStatusChangeState.Rejected));
                        else if (current.Scope == DataScope.Class)
                            query = query.Where(x => x.Student!.UserId == userId ||
                                (x.OriginalClass != null ? x.OriginalClass.CounselorUserId : x.Student.AdministrativeClass!.CounselorUserId) == userId ||
                                x.State == StudentStatusChangeState.Approved && x.TargetClass != null && x.TargetClass.CounselorUserId == userId);
                        else if (current.Scope != DataScope.All)
                            query = query.Where(x => x.Student!.UserId == userId);
                    }
                    else query = query.Where(x => x.Student!.UserId == userId);
                    var item = await query.FirstOrDefaultAsync(ct);
                    if (item is null) return null;
                    steps.Add(new("submitted", item.SubmittedAt, null));
                    var events = await db.StudentStatusChangeEvents.AsNoTracking()
                        .Where(x => x.StudentStatusChangeId == id)
                        .OrderBy(x => x.FromState).ThenBy(x => x.OccurredAt).ThenBy(x => x.Id).ToListAsync(ct);
                    var expected = StudentStatusChangeState.Submitted;
                    foreach (var entry in events)
                    {
                        if (entry.FromState != expected) historyIncomplete = true;
                        if (entry.FromState == StudentStatusChangeState.CollegeApproved && item.ReceivingCollegeReviewedAt is { } receivingAt && entry.ToState == StudentStatusChangeState.Approved)
                            steps.Add(new("receivingCollegeApproved", receivingAt, item.ReceivingCollegeReviewComment));
                        var kind = entry.ToState switch
                        {
                            StudentStatusChangeState.CounselorApproved => "counselorApproved",
                            StudentStatusChangeState.CollegeApproved => "collegeApproved",
                            StudentStatusChangeState.Approved => "finalApproved",
                            StudentStatusChangeState.Cancelled => "cancelled",
                            StudentStatusChangeState.Rejected when entry.FromState == StudentStatusChangeState.Submitted => "counselorRejected",
                            StudentStatusChangeState.Rejected when entry.FromState == StudentStatusChangeState.CounselorApproved => "collegeRejected",
                            StudentStatusChangeState.Rejected when entry.FromState == StudentStatusChangeState.CollegeApproved && item.ReceivingCollegeReviewerId == entry.ActorUserId && item.ReceivingCollegeReviewedAt == entry.OccurredAt => "receivingCollegeRejected",
                            StudentStatusChangeState.Rejected when entry.FromState == StudentStatusChangeState.CollegeApproved => "finalRejected",
                            _ => "legacyReviewed"
                        };
                        steps.Add(new(kind, entry.OccurredAt, entry.Comment));
                        expected = entry.ToState;
                    }
                    if (item.State == StudentStatusChangeState.CollegeApproved && item.ReceivingCollegeReviewedAt is { } receivingReviewAt)
                        steps.Add(new("receivingCollegeApproved", receivingReviewAt, item.ReceivingCollegeReviewComment));
                    if (expected != item.State) historyIncomplete = true;
                    if (events.Count == 0 && item.ReviewedAt is { } lastReview && item.State != StudentStatusChangeState.Submitted)
                        steps.Add(new(item.State == StudentStatusChangeState.Cancelled ? "cancelled" : "legacyReviewed", lastReview, item.ReviewComment));
                    break;
                }
            default:
                return null;
        }
        return new ApprovalProgressResponse(type, id, steps, historyIncomplete);
    }

    private static void AddSingleApprovalSteps(List<ApprovalProgressStep> steps, DateTime submittedAt, DateTime? reviewedAt, ApprovalStatus status, string? comment)
    {
        steps.Add(new("submitted", submittedAt, null));
        if (reviewedAt is { } time && status is ApprovalStatus.Approved or ApprovalStatus.Rejected)
            steps.Add(new(status == ApprovalStatus.Approved ? "approved" : "rejected", time, comment));
    }

    private static bool AddGradeProgressSteps(List<ApprovalProgressStep> steps, string status, DateTime createdAt,
        DateTime? submittedAt, DateTime? reviewedAt, DateTime? publishedAt, string? comment)
    {
        var incomplete = false;
        if (submittedAt is { } submission) steps.Add(new("submitted", submission, null));
        else if (status == "Draft") steps.Add(new("created", createdAt, null));
        else incomplete = true;
        if (status is "Returned" or "Approved" or "Published")
        {
            if (reviewedAt is { } review && (!submittedAt.HasValue || review >= submittedAt.Value))
                steps.Add(new(status == "Returned" ? "returned" : "approved", review, comment));
            else incomplete = true;
        }
        if (status == "Submitted" && reviewedAt.HasValue) incomplete = true;
        if (status == "Published")
        {
            if (publishedAt is { } published && (!submittedAt.HasValue || published >= submittedAt.Value) &&
                (!reviewedAt.HasValue || published >= reviewedAt.Value))
                steps.Add(new("published", published, null));
            else incomplete = true;
        }
        return incomplete;
    }

    private IQueryable<TeachingTask> AccessibleGradeProgressTasks()
    {
        var current = scope.Current;
        var tasks = db.TeachingTasks.AsNoTracking();
        if (!current.IsInRole(SystemRoles.SuperAdmin) && !current.IsInRole(SystemRoles.AcademicAdmin) &&
            !current.IsInRole(SystemRoles.CollegeAdmin) && !current.IsInRole(SystemRoles.Counselor) && !current.IsInRole(SystemRoles.Teacher))
            return tasks.Where(_ => false);
        if (current.Scope == DataScope.All) return tasks;
        if (current.Scope == DataScope.College)
            return tasks.Where(x => x.Course!.CollegeId == current.RestrictedCollegeId);
        if (current.IsInRole(SystemRoles.Counselor))
            return tasks.Where(x => x.Classes.Any(c => c.AdministrativeClass!.CounselorUserId == current.UserId) ||
                db.CourseEnrollments.Any(e => e.CourseSelectionOffering!.TeachingTaskId == x.Id &&
                    e.Status == CourseEnrollmentStatus.Enrolled && e.Student!.AdministrativeClass!.CounselorUserId == current.UserId));
        if (current.IsInRole(SystemRoles.Teacher))
            return tasks.Where(x => x.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
        return tasks.Where(_ => false);
    }

    private IQueryable<ExperimentProject> AccessibleExperimentProgressProjects()
    {
        var current = scope.Current;
        var projects = db.ExperimentProjects.AsNoTracking();
        if (!current.IsInRole(SystemRoles.SuperAdmin) && !current.IsInRole(SystemRoles.AcademicAdmin) &&
            !current.IsInRole(SystemRoles.CollegeAdmin) && !current.IsInRole(SystemRoles.Teacher))
            return projects.Where(_ => false);
        if (current.Scope == DataScope.Self && current.IsInRole(SystemRoles.Teacher))
            return projects.Where(x => (x.ArrangementMode == ExperimentArrangementMode.Centralized &&
                                         x.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId)) ||
                                        (x.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
                                         x.Sessions.Any(s => s.Instructors.Any(t => t.Teacher!.UserId == current.UserId))));
        if (current.Scope == DataScope.All) return projects;
        if (current.Scope == DataScope.College)
            return projects.Where(x => x.TeachingTask!.Course!.CollegeId == current.RestrictedCollegeId ||
                                       x.TeachingTask.Teachers.Any(t => t.Teacher!.CollegeId == current.RestrictedCollegeId));
        if (current.IsInRole(SystemRoles.Teacher))
            return projects.Where(x => x.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
        return projects.Where(_ => false);
    }
}
