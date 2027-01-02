using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Approvals;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal sealed class ApprovalReviewedQueries(AppDbContext db, ApprovalQueryScope scope)
{
    public async Task<CourseReviewEfficiency?> EfficiencyAsync(CancellationToken ct)
    {
        if (!await db.SystemFeatureSettings.AnyAsync(x => x.Key == "ApprovalTimeliness" && x.IsEnabled, ct))
            return null;
        const int sampleSize = 100;
        var reviews = scope.Courses.Exemptions
            .Select(x => new { x.Id, x.SubmittedAt, x.ReviewedAt, x.Status, Kind = 1 })
            .Concat(scope.Courses.Deferred.Select(x => new { x.Id, x.SubmittedAt, x.ReviewedAt, x.Status, Kind = 2 }))
            .Concat(scope.Courses.Substitutions.Select(x => new { x.Id, x.SubmittedAt, x.ReviewedAt, x.Status, Kind = 3 }));
        var sample = await reviews.Where(x => x.ReviewedAt >= x.SubmittedAt &&
                (x.Status == ApprovalStatus.Approved || x.Status == ApprovalStatus.Rejected))
            .OrderByDescending(x => x.ReviewedAt).ThenBy(x => x.Kind).ThenBy(x => x.Id)
            .Take(sampleSize).ToListAsync(ct);
        if (sample.Count == 0) return new(0, 0, 0);
        var holidays = await ApprovalTimeliness.HolidaysAsync(db, ct);
        return new(sample.Count, sample.Count(x => x.ReviewedAt <=
            ApprovalTimeliness.DeadlineUtc(x.SubmittedAt, holidays)),
            Math.Round(sample.Average(x => (x.ReviewedAt!.Value - x.SubmittedAt).TotalHours), 1));
    }

    public async Task<ApprovalReviewedResult> GetAsync(int page, int pageSize, CancellationToken ct)
    {
        var userId = scope.Current.UserId;
        var take = page * pageSize;
        var total = 0;
        var items = new List<ApprovalReviewedItem>();
        async Task Add(IQueryable<ApprovalReviewedItem> query)
        {
            total += await query.CountAsync(ct);
            // Once we have enough candidates, older rows cannot enter this page.
            // Include equal timestamps so the final Type/Id tie-break remains correct.
            if (items.Count == take)
            {
                var cutoff = items[^1].Time;
                query = query.Where(x => x.Time >= cutoff);
            }
            var candidates = await query.OrderByDescending(x => x.Time).ThenBy(x => x.Id).ThenBy(x => x.SourceId).Take(take).ToListAsync(ct);
            if (candidates.Count == 0) return;
            items.AddRange(candidates);
            items = items.OrderByDescending(x => x.Time).ThenBy(x => x.Type, StringComparer.Ordinal).ThenBy(x => x.Id).ThenBy(x => x.SourceId)
                .Take(take).ToList();
        }

        await Add(scope.Courses.Exemptions.Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "CourseExemption", Title = x.Student!.Name + " — " + x.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(scope.Courses.Deferred.Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "DeferredExam", Title = x.Student!.Name + " — " + x.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(scope.Courses.Substitutions.Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "CourseSubstitution", Title = x.Student!.Name + " — " + x.SubstituteCourse!.Name + " → " + x.OriginalCourse!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(scope.GradeModifications.Where(x => x.CollegeReviewedByUserId == userId && x.CollegeReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "GradeModification" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.CollegeReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "GradeModification", Title = x.GradeRecord!.Student!.Name + " — " + x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, Time = x.CollegeReviewedAt!.Value, Comment = null }));
        await Add(scope.GradeModifications.Where(x => x.FinalReviewedByUserId == userId && x.FinalReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "GradeModification" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.FinalReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "GradeModification", Title = x.GradeRecord!.Student!.Name + " — " + x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, Time = x.FinalReviewedAt!.Value, Comment = null }));
        await Add(scope.CourseAdjustments.Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "CourseAdjustment", Title = x.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(scope.GradeSheets.Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "GradeSheet" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "GradeSheet", Title = x.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(scope.GradeSubmissionBatches.Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "GradeSubmissionBatch" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "GradeSubmissionBatch", Title = x.GradeSheet!.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(scope.ExperimentGradeSheets.Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "ExperimentGradeSheet" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "ExperimentGradeSheet", Title = x.ExperimentProject!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.AttendanceRecords.AsNoTracking().Where(x => x.AppealReviewedByUserId == userId && x.AppealReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "AttendanceAppeal" && e.ApprovalId == x.StudentId && e.SecondaryId == x.AttendanceSheetId && e.ReviewerUserId == userId && e.ReviewedAt == x.AppealReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.AttendanceSheetId, Id = x.StudentId, Type = "AttendanceAppeal", Title = x.Student!.Name + " — " + x.AttendanceSheet!.TeachingTask!.Course!.Name, Time = x.AppealReviewedAt!.Value, Comment = x.AppealReviewComment }));
        var events = db.ApprovalReviewEvents.AsNoTracking().Where(x => x.ReviewerUserId == userId);
        await Add(from e in events.Where(x => x.Type == "GradeModification")
                  join g in scope.GradeModifications on e.ApprovalId equals g.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = g.Id, Type = e.Type, Title = g.GradeRecord!.Student!.Name + " — " + g.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "GradeSheet")
                  join s in scope.GradeSheets on e.ApprovalId equals s.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = s.Id, Type = e.Type, Title = s.TeachingTask!.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "GradeSubmissionBatch")
                  join b in scope.GradeSubmissionBatches on e.ApprovalId equals b.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = b.Id, Type = e.Type, Title = b.GradeSheet!.TeachingTask!.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "ExperimentGradeSheet")
                  join s in scope.ExperimentGradeSheets on e.ApprovalId equals s.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = s.Id, Type = e.Type, Title = s.ExperimentProject!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "AttendanceAppeal")
                  join a in db.AttendanceRecords.AsNoTracking() on new { StudentId = e.ApprovalId, SheetId = e.SecondaryId } equals new { a.StudentId, SheetId = (Guid?)a.AttendanceSheetId }
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = a.StudentId, Type = e.Type, Title = a.Student!.Name + " — " + a.AttendanceSheet!.TeachingTask!.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "TeacherCourseApplication")
                  join a in db.TeacherCourseApplications.AsNoTracking().Where(x => scope.Current.Scope == DataScope.All || x.Teacher!.CollegeId == scope.Current.RestrictedCollegeId) on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = a.Id, Type = e.Type, Title = a.Teacher!.Name + " — " + a.Course!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "AssessmentDeclaration")
                  join a in db.ComprehensiveAssessmentDeclarations.AsNoTracking() on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = a.Id, Type = e.Type, Title = a.Student!.Name + " — " + a.Title, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "DormitoryApplication")
                  join a in db.DormitoryApplications.AsNoTracking() on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = a.Id, Type = e.Type, Title = a.Student!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "AssessmentAppeal")
                  join a in db.ComprehensiveAssessmentAppeals.AsNoTracking() on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = a.Id, Type = e.Type, Title = a.Student!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(from e in events.Where(x => x.Type == "CampusRegistration")
                  join a in scope.CampusRegistrationApplications on e.ApprovalId equals a.Id
                  select new ApprovalReviewedItem { SourceId = e.Id, Id = a.Id, Type = e.Type, Title = a.Student!.Name + " — " + a.Project!.Name, Time = e.ReviewedAt, Comment = e.Comment, Approved = e.Approved });
        await Add(db.TeacherCourseApplications.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && (scope.Current.Scope == DataScope.All || x.Teacher!.CollegeId == scope.Current.RestrictedCollegeId) && !db.ApprovalReviewEvents.Any(e => e.Type == "TeacherCourseApplication" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "TeacherCourseApplication", Title = x.Teacher!.Name + " — " + x.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.ClassroomReservations.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && (scope.Current.Scope == DataScope.All || x.ApplicantCollegeId == scope.Current.RestrictedCollegeId))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "ClassroomReservation", Title = x.ApplicantName + " — " + x.Classroom!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(scope.CampusRegistrationApplications.Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "CampusRegistration" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "CampusRegistration", Title = x.Student!.Name + " — " + x.Project!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.StudentLeaves.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "StudentLeave", Title = x.Student!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.DormitoryApplications.AsNoTracking().Where(x => x.CounselorReviewedByUserId == userId && x.CounselorReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "DormitoryApplication" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.CounselorReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "DormitoryApplication", Title = x.Student!.Name, Time = x.CounselorReviewedAt!.Value, Comment = x.CounselorComment }));
        await Add(db.DormitoryApplications.AsNoTracking().Where(x => x.FinalReviewedByUserId == userId && x.FinalReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "DormitoryApplication" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.FinalReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "DormitoryApplication", Title = x.Student!.Name, Time = x.FinalReviewedAt!.Value, Comment = x.FinalComment }));
        await Add(db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.CounselorReviewedByUserId == userId && x.CounselorReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "AssessmentDeclaration" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.CounselorReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "AssessmentDeclaration", Title = x.Student!.Name + " — " + x.Title, Time = x.CounselorReviewedAt!.Value, Comment = x.CounselorComment }));
        await Add(db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.CollegeReviewedByUserId == userId && x.CollegeReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "AssessmentDeclaration" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.CollegeReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "AssessmentDeclaration", Title = x.Student!.Name + " — " + x.Title, Time = x.CollegeReviewedAt!.Value, Comment = x.CollegeComment }));
        await Add(db.ComprehensiveAssessmentAppeals.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null && !db.ApprovalReviewEvents.Any(e => e.Type == "AssessmentAppeal" && e.ApprovalId == x.Id && e.ReviewerUserId == userId && e.ReviewedAt == x.ReviewedAt))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "AssessmentAppeal", Title = x.Student!.Name, Time = x.ReviewedAt!.Value, Comment = x.ReviewComment }));
        await Add(db.GradeAppeals.AsNoTracking().Where(x => x.ReviewedByUserId == userId && x.ReviewedAt != null)
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "GradeAppeal", Title = x.Student!.Name + " — " + x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.Name, Time = x.ReviewedAt!.Value, Comment = x.TeacherResponse }));
        await Add(db.TeachingImprovementReviews.AsNoTracking().Where(x => x.ReviewerUserId == userId)
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.TeachingImprovementPlanId, Type = "TeachingImprovement", Title = x.TeachingImprovementPlan.Teacher.Name + " — " + x.TeachingImprovementPlan.TeachingTask.Course!.Name, Time = x.ReviewedAt, Comment = x.Comment }));
        await Add(db.GraduationClearanceRecords.AsNoTracking().Where(x => x.CompletedByUserId == userId && x.CompletedAt != null)
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "GraduationClearance", Title = x.Student!.Name + " — " + x.GraduationClearanceItem!.Name, Time = x.CompletedAt!.Value, Comment = x.Notes }));
        await Add(db.StudentStatusChangeEvents.AsNoTracking().Where(x => x.ActorUserId == userId && (x.ToState == StudentStatusChangeState.CounselorApproved || x.ToState == StudentStatusChangeState.CollegeApproved || x.ToState == StudentStatusChangeState.Approved || x.ToState == StudentStatusChangeState.Rejected))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.StudentStatusChangeId, Type = "StudentStatusChange", Title = x.StudentStatusChange!.Student!.Name, Time = x.OccurredAt, Comment = x.Comment }));
        // An approval by the receiving college does not change the status and
        // is stored on the request. Rejections already have an event above.
        await Add(db.StudentStatusChanges.AsNoTracking().Where(x => x.ReceivingCollegeReviewerId == userId && x.ReceivingCollegeReviewedAt != null &&
                !db.StudentStatusChangeEvents.Any(e => e.StudentStatusChangeId == x.Id && e.ActorUserId == userId && e.OccurredAt == x.ReceivingCollegeReviewedAt && e.ToState == StudentStatusChangeState.Rejected))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.Id, Type = "StudentStatusChange", Title = x.Student!.Name, Time = x.ReceivingCollegeReviewedAt!.Value, Comment = x.ReceivingCollegeReviewComment, Approved = true }));
        await Add(db.StudentDisciplineEvents.AsNoTracking().Where(x => x.ActorUserId == userId &&
                ((x.FromState == StudentDisciplineState.Submitted && (x.ToState == StudentDisciplineState.CollegeApproved || x.ToState == StudentDisciplineState.Rejected)) ||
                 (x.FromState == StudentDisciplineState.CollegeApproved && (x.ToState == StudentDisciplineState.Effective || x.ToState == StudentDisciplineState.Rejected))))
            .Select(x => new ApprovalReviewedItem { SourceId = x.Id, Id = x.StudentDisciplineId, Type = "StudentDiscipline", Title = x.StudentDiscipline!.Student!.Name + " — " + x.StudentDiscipline.DisciplineType, Time = x.OccurredAt, Comment = x.Comment, Approved = x.ToState != StudentDisciplineState.Rejected }));

        return new ApprovalReviewedResult(items.Skip((page - 1) * pageSize).Take(pageSize).ToList(), total);
    }
}
