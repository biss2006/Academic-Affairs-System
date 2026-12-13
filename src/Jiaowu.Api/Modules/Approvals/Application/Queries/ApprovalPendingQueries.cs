using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using Jiaowu.Api.Infrastructure.Approvals;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal sealed class ApprovalPendingQueries(AppDbContext db, ApprovalQueryScope scope)
{
    private static readonly Expression<Func<CourseExemption, ApprovalItem>> ExemptionItem =
        x => new ApprovalItem(x.Id, "CourseExemption", SharedResourceText.Get("Approvals.Course.Exemption"),
            SharedResourceText.Get("Approvals.Course.TaskTitle", x.Student!.Name, x.TeachingTask!.Course!.Name),
            x.Reason, x.SubmittedAt, x.TeachingTask.Course!.College!.Name);

    private static readonly Expression<Func<DeferredExam, ApprovalItem>> DeferredItem =
        x => new ApprovalItem(x.Id, "DeferredExam", SharedResourceText.Get("Approvals.Course.Deferred"),
            SharedResourceText.Get("Approvals.Course.TaskTitle", x.Student!.Name, x.TeachingTask!.Course!.Name),
            x.Reason, x.SubmittedAt, x.TeachingTask.Course!.College!.Name);

    private static readonly Expression<Func<CourseSubstitution, ApprovalItem>> SubstitutionItem =
        x => new ApprovalItem(x.Id, "CourseSubstitution", SharedResourceText.Get("Approvals.Course.Substitution"),
            SharedResourceText.Get("Approvals.Course.SubstitutionTitle", x.Student!.Name, x.SubstituteCourse!.Name, x.OriginalCourse!.Name),
            x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name);

    public Task<ApprovalPendingResult> ListAsync(
        int page, int pageSize, bool oldestFirst, string? type, int? overdueHours, CancellationToken ct) =>
        LoadAsync(page, pageSize, oldestFirst, type, overdueHours, null, null, ct);

    public async Task<ApprovalItem?> FindAsync(string type, Guid id, Guid? secondaryId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(type) || (type == "AttendanceAppeal" && secondaryId is null))
            return null;
        var result = await LoadAsync(1, 1, false, type, null, id, secondaryId, ct);
        return result.Items.SingleOrDefault();
    }

    private async Task<ApprovalPendingResult> LoadAsync(
        int page, int pageSize, bool oldestFirst, string? type, int? overdueHours,
        Guid? targetId, Guid? targetSecondaryId, CancellationToken ct)
    {
        var timelinessEnabled = await db.SystemFeatureSettings.AsNoTracking().AnyAsync(x => x.Key == "ApprovalTimeliness" && x.IsEnabled, ct);
        if (timelinessEnabled) oldestFirst = true;
        var cutoff = overdueHours.HasValue ? DateTime.UtcNow.AddHours(-overdueHours.Value) : (DateTime?)null;
        var take = checked(page * pageSize);
        var selectedType = string.IsNullOrWhiteSpace(type) ? null : type;
        var counts = new Dictionary<string, int>();
        var items = new List<ApprovalItem>();

        IOrderedEnumerable<ApprovalItem> Ordered()
        {
            var ordered = oldestFirst ? items.OrderBy(x => x.Time) : items.OrderByDescending(x => x.Time);
            return ordered.ThenBy(x => x.Type, StringComparer.Ordinal).ThenBy(x => x.Id).ThenBy(x => x.SecondaryId);
        }

        async Task AddPending<T>(
            string approvalType,
            IQueryable<T> source,
            Expression<Func<T, DateTime>> submittedAt,
            Expression<Func<T, Guid>> id,
            Expression<Func<T, ApprovalItem>> project,
            Expression<Func<T, Guid>>? secondaryId = null)
        {
            // A notification target uses exactly the same role, stage and college predicates as the list.
            if (targetId.HasValue)
            {
                if (approvalType != selectedType || items.Count != 0) return;
                var target = source.WhereApprovalId(id, targetId.Value);
                if (secondaryId is not null && targetSecondaryId.HasValue)
                    target = target.WhereApprovalId(secondaryId, targetSecondaryId.Value);
                var match = await target.Select(project).FirstOrDefaultAsync(ct);
                if (match is not null) items.Add(match);
                return;
            }

            var query = source.WhereApprovalBefore(submittedAt, cutoff);
            var count = await query.CountAsync(ct);
            if (count == 0) return;

            counts[approvalType] = counts.GetValueOrDefault(approvalType) + count;
            if (selectedType != null && selectedType != approvalType) return;

            var ordered = query.OrderByApprovalTime(submittedAt, oldestFirst).ThenBy(id);
            if (secondaryId != null) ordered = ordered.ThenBy(secondaryId);
            var candidates = await ordered.Take(take).Select(project).ToListAsync(ct);
            if (candidates.Count == 0) return;
            items.AddRange(candidates);
            if (items.Count > take) items = Ordered().Take(take).ToList();
        }

        var current = scope.Current;
        var isManager = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        if (isManager)
        {
            var leaves = db.StudentLeaves.AsNoTracking().Where(x => x.Status == StudentLeaveStatus.Submitted);
            if (current.Scope != DataScope.All)
            {
                var collegeId = current.RestrictedCollegeId;
                leaves = collegeId.HasValue ? leaves.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) : leaves.Where(x => false);
            }
            await AddPending("StudentLeave", leaves, x => x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "StudentLeave", SharedResourceText.Get("Approvals.Pending.StudentLeave"), x.Student!.Name, x.Reason, x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name));
        }

        {
            var school = current.IsInRole(SystemRoles.StudentAffairsAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.SuperAdmin);
            var college = current.IsInRole(SystemRoles.CollegeAdmin) || current.IsInRole(SystemRoles.SuperAdmin);
            var disciplines = db.StudentDisciplines.AsNoTracking().Where(x => (college && x.State == StudentDisciplineState.Submitted) || (school && x.State == StudentDisciplineState.CollegeApproved));
            if (!current.IsInRole(SystemRoles.StudentAffairsAdmin))
            {
                if (current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin))
                {
                    if (current.Scope != DataScope.All) disciplines = disciplines.Where(x => false);
                }
                else if (current.Scope == DataScope.College && current.IsInRole(SystemRoles.CollegeAdmin))
                {
                    var collegeId = current.RestrictedCollegeId;
                    disciplines = disciplines.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
                }
                else disciplines = disciplines.Where(x => false);
            }
            await AddPending("StudentDiscipline", disciplines, x => x.SubmittedAt ?? x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "StudentDiscipline", SharedResourceText.Get("Approvals.Pending.StudentDiscipline"), x.Student!.Name, x.DisciplineType, x.SubmittedAt ?? x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, x.State == StudentDisciplineState.Submitted ? "college" : "final"));
        }
        if (isManager)
        {
            var exemptions = scope.Courses.Pending(scope.Courses.Exemptions);
            var deferred = scope.Courses.Pending(scope.Courses.Deferred);
            var substitutions = scope.Courses.Pending(scope.Courses.Substitutions);

            await AddPending("CourseExemption", exemptions, x => x.SubmittedAt, x => x.Id,
                ExemptionItem);

            await AddPending("DeferredExam", deferred, x => x.SubmittedAt, x => x.Id,
                DeferredItem);

            var canFinalReview = scope.Current.IsInRole(SystemRoles.SuperAdmin) || scope.Current.IsInRole(SystemRoles.AcademicAdmin);
            await AddPending("GradeModification",
                scope.GradeModifications.Where(x => x.Status == GradeModificationStatus.TeacherSubmitted || (canFinalReview && x.Status == GradeModificationStatus.CollegeApproved)),
                x => x.SubmittedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "GradeModification", SharedResourceText.Get("Approvals.Pending.GradeModification"), SharedResourceText.Get("Approvals.Course.TaskTitle", x.GradeRecord!.Student!.Name, x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name), SharedResourceText.Get("Approvals.Pending.ScoreChange", x.CurrentScore, x.RequestedScore, x.Reason), x.SubmittedAt, x.GradeRecord.GradeSheet.TeachingTask.Course!.College!.Name, x.Status == GradeModificationStatus.TeacherSubmitted ? "college" : "final"));

            await AddPending("CourseSubstitution", substitutions, x => x.SubmittedAt, x => x.Id,
                SubstitutionItem);

            var canCollegeReview = scope.Current.IsInRole(SystemRoles.CollegeAdmin);
            var statusChanges = scope.StudentStatusChanges.Where(x => (canCollegeReview && x.State == StudentStatusChangeState.CounselorApproved) || (canFinalReview && x.State == StudentStatusChangeState.CollegeApproved && (x.Type != StudentStatusChangeType.MajorTransfer || x.OriginalClass == null || x.TargetClass == null || x.OriginalClass.Major!.CollegeId == x.TargetClass.Major!.CollegeId || (x.ReceivingCollegeReviewedAt != null && x.ReceivingCollegeId == x.TargetClass.Major!.CollegeId))));
            await AddPending("StudentStatusChange", statusChanges, x => x.SubmittedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "StudentStatusChange", SharedResourceText.Get("Approvals.Pending.StatusChange"), $"{x.Student!.Name} — {ApprovalLabels.StatusChange(x.Type)}", x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name, x.State == StudentStatusChangeState.CounselorApproved ? "college" : "final"));

            if (canCollegeReview)
            {
                var receiving = db.StudentStatusChanges.AsNoTracking().Where(x => x.Type == StudentStatusChangeType.MajorTransfer && x.State == StudentStatusChangeState.CollegeApproved && x.ReceivingCollegeReviewedAt == null && x.OriginalClass != null && x.TargetClass != null && x.OriginalClass.Major!.CollegeId != x.TargetClass.Major!.CollegeId);
                if (current.Scope != DataScope.All)
                {
                    var receivingCollegeId = current.RestrictedCollegeId;
                    receiving = current.Scope == DataScope.College && receivingCollegeId.HasValue ? receiving.Where(x => x.TargetClass!.Major!.CollegeId == receivingCollegeId) : receiving.Where(x => false);
                }
                await AddPending("StudentStatusChange", receiving, x => x.SubmittedAt, x => x.Id,
                    x => new ApprovalItem(x.Id, "StudentStatusChange", SharedResourceText.Get("Approvals.Pending.StatusChange"), SharedResourceText.Get("Approvals.Pending.TransferTitle", x.Student!.Name, x.TargetClass!.Major!.Name, x.TargetClass.Name), x.Reason, x.SubmittedAt, x.TargetClass.Major.College!.Name, "receivingCollege"));
            }

            await AddPending("CourseAdjustment",
                scope.CourseAdjustments.Where(x => x.Status == CourseAdjustmentStatus.Submitted),
                x => x.SubmittedAt ?? x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "CourseAdjustment", ApprovalLabels.Adjustment(x.Type), SharedResourceText.Get("Approvals.Pending.CourseTitle", x.TeachingTask!.Course!.Name), x.Reason, x.SubmittedAt ?? x.CreatedAt, x.TeachingTask.Course.College!.Name));

            await AddPending("GradeSheet", scope.GradeSheets.Where(x => x.Status == GradeSheetStatus.Submitted), x => x.SubmittedAt ?? x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "GradeSheet", SharedResourceText.Get("Approvals.Pending.GradeSheet"), SharedResourceText.Get("Approvals.Pending.GradeTitle", x.TeachingTask!.Course!.Name, x.Records.Count), SharedResourceText.Get("Approvals.Pending.GradeSubmitted"), x.SubmittedAt ?? x.CreatedAt, x.TeachingTask.Course.College!.Name));

            var attendance = db.AttendanceRecords.AsNoTracking().Where(x => x.AppealStatus == AttendanceAppealStatus.Pending && x.AttendanceSheet!.TeachingTask!.Status == TeachingTaskStatus.Published);
            if (!canFinalReview)
                attendance = attendance.Where(x => x.AttendanceSheet!.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
            await AddPending("AttendanceAppeal", attendance, x => x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt, x => x.StudentId,
                x => new ApprovalItem(x.StudentId, "AttendanceAppeal", SharedResourceText.Get("Approvals.Pending.AttendanceAppeal"), SharedResourceText.Get("Approvals.Course.TaskTitle", x.Student!.Name, x.AttendanceSheet!.TeachingTask!.Course!.Name), x.AppealReason ?? "", x.AppealSubmittedAt ?? x.AttendanceSheet.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, null, x.AttendanceSheetId),
                x => x.AttendanceSheetId);

            var applications = db.TeacherCourseApplications.AsNoTracking()
                .Where(x => x.Status == TeacherCourseApplicationStatus.Pending);
            if (scope.Current.RestrictedCollegeId is { } teacherCollegeId)
                applications = applications.Where(x => x.Teacher!.CollegeId == teacherCollegeId);
            await AddPending("TeacherCourseApplication", applications, x => x.SubmittedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "TeacherCourseApplication", SharedResourceText.Get("Approvals.Pending.TeacherCourse"),
                    SharedResourceText.Get("Approvals.Course.TaskTitle", x.Teacher!.Name, x.Course!.Name), x.Statement ?? "",
                    x.SubmittedAt, x.Teacher.College!.Name));

            // This workflow is restricted to the applicant's college even for users
            // who also hold a system-wide role.
            if (scope.Current.IsInRole(SystemRoles.CollegeAdmin) && scope.Current.CollegeId is { } collegeId)
            {
                var reservations = db.ClassroomReservations.AsNoTracking().Where(x =>
                    x.Status == ClassroomReservationStatus.Submitted && x.ApplicantCollegeId == collegeId);
                await AddPending("ClassroomReservation", reservations, x => x.CreatedAt, x => x.Id,
                    x => new ApprovalItem(x.Id, "ClassroomReservation", SharedResourceText.Get("Approvals.Pending.Classroom"),
                        $"{x.ApplicantName} — {x.Classroom!.Name}", x.Purpose,
                        x.CreatedAt, x.ApplicantCollege!.Name));
            }

            var gradeBatches = scope.GradeSubmissionBatches.Where(x => x.Status == GradeSheetStatus.Submitted);
            await AddPending("GradeSubmissionBatch", gradeBatches, x => x.SubmittedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "GradeSubmissionBatch", SharedResourceText.Get("Approvals.Pending.GradeBatch"),
                    SharedResourceText.Get("Approvals.Pending.CourseTitle", x.GradeSheet!.TeachingTask!.Course!.Name), SharedResourceText.Get("Notifications.Templates.Grades.BatchPending"),
                    x.SubmittedAt, x.GradeSheet.TeachingTask.Course.College!.Name, null, x.GradeSheetId), x => x.GradeSheetId);

            var experimentGrades = scope.ExperimentGradeSheets.Where(x => x.Status == ExperimentGradeSheetStatus.Submitted && x.ExperimentProject!.TeachingTask!.Status == TeachingTaskStatus.Published);
            await AddPending("ExperimentGradeSheet", experimentGrades, x => x.SubmittedAt ?? x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "ExperimentGradeSheet", SharedResourceText.Get("Approvals.Pending.ExperimentGrades"),
                    x.ExperimentProject!.Name, SharedResourceText.Get("Notifications.Templates.ExperimentGrades.Pending"), x.SubmittedAt ?? x.CreatedAt,
                    x.ExperimentProject.TeachingTask!.Course!.College!.Name));

            var campusApplications = scope.CampusRegistrationApplications.Where(x => x.Status == CampusRegistrationApplicationStatus.PendingReview);
            await AddPending("CampusRegistration", campusApplications, x => x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "CampusRegistration", SharedResourceText.Get("Approvals.Pending.CampusRegistration"),
                    $"{x.Student!.Name} — {x.Project!.Name}", x.ApplicantNote ?? "", x.CreatedAt,
                    x.Project.College != null ? x.Project.College.Name : SharedResourceText.Get("Dashboard.Audience.AllSchool")));

            {
                var canDormFinal = canFinalReview;
                var dormApplications = scope.DormitoryApplications.Where(x => x.Status == DormitoryApplicationStatus.Submitted || (canDormFinal && x.Status == DormitoryApplicationStatus.CounselorApproved));
                await AddPending("DormitoryApplication", dormApplications, x => x.SubmittedAt, x => x.Id,
                    x => new ApprovalItem(x.Id, "DormitoryApplication", SharedResourceText.Get("Approvals.Pending.Dormitory"),
                        x.Student!.Name, x.Reason, x.SubmittedAt,
                        x.Student.AdministrativeClass!.Major!.College!.Name, x.Status == DormitoryApplicationStatus.Submitted ? "counselor" : "dormitory"));
            }

            if (!current.IsInRole(SystemRoles.StudentAffairsAdmin) || canFinalReview)
            {
                var declarations = scope.ComprehensiveAssessmentDeclarations.Where(x => x.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved);
                await AddPending("AssessmentDeclaration", declarations, x => x.SubmittedAt ?? x.CreatedAt, x => x.Id,
                    x => new ApprovalItem(x.Id, "AssessmentDeclaration", SharedResourceText.Get("Approvals.Pending.AssessmentReview"),
                        $"{x.Student!.Name} — {x.Title}", x.Category, x.SubmittedAt ?? x.CreatedAt,
                        x.Student.AdministrativeClass!.Major!.College!.Name, "college"));

                var assessmentAppeals = scope.ComprehensiveAssessmentAppeals.Where(x => x.Status == ComprehensiveAssessmentAppealStatus.Submitted);
                await AddPending("AssessmentAppeal", assessmentAppeals, x => x.CreatedAt, x => x.Id,
                    x => new ApprovalItem(x.Id, "AssessmentAppeal", SharedResourceText.Get("Approvals.Pending.AssessmentAppeal"),
                        x.Student!.Name, x.Reason, x.CreatedAt,
                        x.Student.AdministrativeClass!.Major!.College!.Name));
            }
        }

        if (current.IsInRole(SystemRoles.Counselor))
        {
            var userId = current.UserId;
            var changes = db.StudentStatusChanges.AsNoTracking().Where(x => x.State == StudentStatusChangeState.Submitted && x.Student!.AdministrativeClass!.CounselorUserId == userId);
            await AddPending("StudentStatusChange", changes, x => x.SubmittedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "StudentStatusChange", SharedResourceText.Get("Approvals.Pending.StatusChange"), $"{x.Student!.Name} — {ApprovalLabels.StatusChange(x.Type)}", x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "counselor"));
            var declarations = db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Status == ComprehensiveAssessmentDeclarationStatus.Submitted && x.Student!.AdministrativeClass!.CounselorUserId == userId);
            await AddPending("AssessmentDeclaration", declarations, x => x.SubmittedAt ?? x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "AssessmentDeclaration", SharedResourceText.Get("Approvals.Pending.AssessmentInitial"), $"{x.Student!.Name} — {x.Title}", x.Category, x.SubmittedAt ?? x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "counselor"));
            if (!isManager)
            {
                var dorm = db.DormitoryApplications.AsNoTracking().Where(x => x.Status == DormitoryApplicationStatus.Submitted && x.Student!.AdministrativeClass!.CounselorUserId == userId);
                await AddPending("DormitoryApplication", dorm, x => x.SubmittedAt, x => x.Id,
                    x => new ApprovalItem(x.Id, "DormitoryApplication", SharedResourceText.Get("Approvals.Pending.Dormitory"), x.Student!.Name, x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "counselor"));
            }
        }

        if ((current.IsInRole(SystemRoles.Teacher) || current.IsInRole(SystemRoles.Counselor)) && !isManager)
        {
            var userId = current.UserId;
            var teacherAttendance = db.AttendanceRecords.AsNoTracking().Where(x => x.AppealStatus == AttendanceAppealStatus.Pending && x.AttendanceSheet!.TeachingTask!.Status == TeachingTaskStatus.Published && x.AttendanceSheet.TeachingTask.Teachers.Any(t => t.Teacher!.UserId == userId));
            await AddPending("AttendanceAppeal", teacherAttendance, x => x.AppealSubmittedAt ?? x.AttendanceSheet!.CreatedAt, x => x.StudentId,
                x => new ApprovalItem(x.StudentId, "AttendanceAppeal", SharedResourceText.Get("Approvals.Pending.AttendanceAppeal"), SharedResourceText.Get("Approvals.Course.TaskTitle", x.Student!.Name, x.AttendanceSheet!.TeachingTask!.Course!.Name), x.AppealReason ?? "", x.AppealSubmittedAt ?? x.AttendanceSheet.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, null, x.AttendanceSheetId),
                x => x.AttendanceSheetId);
        }

        if (current.IsInRole(SystemRoles.Teacher) || isManager)
        {
            var gradeAppeals = db.GradeAppeals.AsNoTracking().Where(x => x.Status == GradeAppealStatus.Submitted && x.GradeRecord!.GradeSheet!.TeachingTask!.Status != TeachingTaskStatus.Closed);
            if (!isManager)
                gradeAppeals = gradeAppeals.Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == current.UserId));
            else if (current.Scope == DataScope.College && current.RestrictedCollegeId is { } gradeCollegeId)
                gradeAppeals = gradeAppeals.Where(x => x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId == gradeCollegeId);
            else if (current.Scope != DataScope.All)
                gradeAppeals = gradeAppeals.Where(x => false);
            await AddPending("GradeAppeal", gradeAppeals, x => x.SubmittedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "GradeAppeal", SharedResourceText.Get("Approvals.Pending.GradeAppeal"), SharedResourceText.Get("Approvals.Course.TaskTitle", x.Student!.Name, x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.Name), x.Reason, x.SubmittedAt, x.GradeRecord.GradeSheet.TeachingTask.Course.College!.Name));
        }

        if (current.IsInRole(SystemRoles.DormitoryAdmin) &&
            !current.IsInRole(SystemRoles.SuperAdmin) && !current.IsInRole(SystemRoles.AcademicAdmin))
        {
            var dorm = db.DormitoryApplications.AsNoTracking().Where(x => x.Status == DormitoryApplicationStatus.CounselorApproved);
            await AddPending("DormitoryApplication", dorm, x => x.SubmittedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "DormitoryApplication", SharedResourceText.Get("Approvals.Pending.Dormitory"), x.Student!.Name, x.Reason, x.SubmittedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "dormitory"));
        }
        if (current.IsInRole(SystemRoles.StudentAffairsAdmin) &&
            !current.IsInRole(SystemRoles.SuperAdmin) && !current.IsInRole(SystemRoles.AcademicAdmin))
        {
            var declarations = db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved);
            await AddPending("AssessmentDeclaration", declarations, x => x.SubmittedAt ?? x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "AssessmentDeclaration", SharedResourceText.Get("Approvals.Pending.AssessmentReview"), $"{x.Student!.Name} — {x.Title}", x.Category, x.SubmittedAt ?? x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name, "college"));
            var appeals = db.ComprehensiveAssessmentAppeals.AsNoTracking().Where(x => x.Status == ComprehensiveAssessmentAppealStatus.Submitted);
            await AddPending("AssessmentAppeal", appeals, x => x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "AssessmentAppeal", SharedResourceText.Get("Approvals.Pending.AssessmentAppeal"), x.Student!.Name, x.Reason, x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name));
        }

        if (isManager || current.IsInRole(SystemRoles.Leader))
        {
            var plans = scope.TeachingImprovementPlans.Where(x => x.Status == ImprovementPlanStatus.Completed);
            await AddPending("TeachingImprovement", plans, x => x.UpdatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "TeachingImprovement", SharedResourceText.Get("Approvals.Pending.Improvement"), SharedResourceText.Get("Approvals.Course.TaskTitle", x.Teacher.Name, x.TeachingTask.Course!.Name), x.ProblemSummary, x.UpdatedAt, x.TeachingTask.Course.College!.Name));
        }

        if (isManager || current.IsInRole(SystemRoles.Counselor))
        {
            var isSuper = current.IsInRole(SystemRoles.SuperAdmin);
            var isAcademic = current.IsInRole(SystemRoles.AcademicAdmin);
            var isCollege = current.IsInRole(SystemRoles.CollegeAdmin);
            var isCounselor = current.IsInRole(SystemRoles.Counselor);
            var collegeId = current.CollegeId;
            var userId = current.UserId;
            var clearances = db.GraduationClearanceRecords.AsNoTracking().Where(x =>
                x.Status == GraduationClearanceRecordStatus.Pending &&
                x.GraduationClearanceItem!.GraduationClearanceBatch!.Status == GraduationClearanceBatchStatus.Open &&
                (isSuper ||
                 (isAcademic && x.GraduationClearanceItem.ResponsibleRole == SystemRoles.AcademicAdmin) ||
                 (isCollege && x.GraduationClearanceItem.ResponsibleRole == SystemRoles.CollegeAdmin && x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) ||
                 (isCounselor && x.GraduationClearanceItem.ResponsibleRole == SystemRoles.Counselor && x.Student!.AdministrativeClass!.CounselorUserId == userId)));
            await AddPending("GraduationClearance", clearances, x => x.CreatedAt, x => x.Id,
                x => new ApprovalItem(x.Id, "GraduationClearance", SharedResourceText.Get("Approvals.Pending.Clearance"), $"{x.Student!.Name} — {x.GraduationClearanceItem!.Name}", x.GraduationClearanceItem.ResponsibleUnit, x.CreatedAt, x.Student.AdministrativeClass!.Major!.College!.Name));
        }

        var total = targetId.HasValue ? items.Count
            : selectedType == null ? counts.Values.Sum() : counts.GetValueOrDefault(selectedType);
        var pageItems = Ordered()
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToArray();
        if (timelinessEnabled && pageItems.Length > 0)
        {
            var holidays = await db.AcademicCalendarEvents.AsNoTracking()
                .Where(x => x.IsEnabled && x.Source == AcademicCalendarEventSource.HolidayCn && x.IsOffDay != null)
                .ToListAsync(ct);
            pageItems = pageItems.Select(x =>
            {
                var deadline = ApprovalTimeliness.DeadlineUtc(x.Time, holidays);
                return x with { DeadlineUtc = deadline, MissingHolidayYears = ApprovalTimeliness.MissingHolidayYears(x.Time, deadline, holidays) };
            }).ToArray();
        }
        return new ApprovalPendingResult(pageItems, total, page, pageSize, counts, timelinessEnabled);
    }
}
