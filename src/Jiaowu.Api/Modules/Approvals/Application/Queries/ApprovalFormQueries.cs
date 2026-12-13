using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Approvals;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal sealed record ApprovalDocument(byte[] Content, string FileName);

internal sealed class ApprovalFormQueries(AppDbContext db, ApprovalProgressQueries progressQueries, string institutionName)
{
    private async Task<ApprovalDocument> GenerateDocumentAsync(string type, string title,
        List<(string Label, string Value)> fields, CancellationToken ct)
    {
        var departments = await ApprovalArchiveQueries.ReadAsync(db, type, ct);
        var content = ApprovalFormWordGenerator.Generate(institutionName, title, fields, DateTimeOffset.UtcNow, departments);
        return new(content, SharedResourceText.Get(title) + ".docx");
    }

    public async Task<ApprovalDocument?> GenerateAsync(string type, Guid id, CancellationToken ct)
    {
        if (type is not ("CourseExemption" or "DeferredExam" or "CourseSubstitution" or "StudentStatusChange" or "DormitoryApplication" or "AssessmentDeclaration" or "GradeModification" or "CourseAdjustment" or "TeacherCourseApplication" or "GradeSheet" or "GradeSubmissionBatch" or "ExperimentGradeSheet")) return null;
        // Use exactly the same access rules as the approval progress endpoint.
        var progressData = await progressQueries.GetAsync(type, id, ct);
        if (progressData is null) return null;
        if (type == "StudentStatusChange") return await DownloadStatusChangeForm(id, progressData, ct);
        if (type == "DormitoryApplication") return await DownloadDormitoryForm(id, progressData, ct);
        if (type == "AssessmentDeclaration") return await DownloadAssessmentDeclarationForm(id, progressData, ct);
        if (type == "GradeModification") return await DownloadGradeModificationForm(id, progressData, ct);
        if (type == "CourseAdjustment") return await DownloadCourseAdjustmentForm(id, progressData, ct);
        if (type == "TeacherCourseApplication") return await DownloadTeacherCourseForm(id, progressData, ct);
        if (type is "GradeSheet" or "GradeSubmissionBatch" or "ExperimentGradeSheet") return await DownloadGradeApprovalForm(type, id, progressData, ct);

        var item = type switch
        {
            "CourseExemption" => await db.CourseExemptions.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new ApprovalFormData(x.Student!.Name, x.Student.StudentNumber,
                    x.Student.AdministrativeClass!.Name, x.TeachingTask!.Course!.Name, null,
                    x.Reason, x.SubmittedAt, x.ReviewedAt, x.Status, x.ReviewComment, x.ReviewedByUserId, x.TeachingTaskId)).FirstOrDefaultAsync(ct),
            "DeferredExam" => await db.DeferredExams.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new ApprovalFormData(x.Student!.Name, x.Student.StudentNumber,
                    x.Student.AdministrativeClass!.Name, x.TeachingTask!.Course!.Name, null,
                    x.Reason, x.SubmittedAt, x.ReviewedAt, x.Status, x.ReviewComment, x.ReviewedByUserId, x.TeachingTaskId)).FirstOrDefaultAsync(ct),
            _ => await db.CourseSubstitutions.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new ApprovalFormData(x.Student!.Name, x.Student.StudentNumber,
                    x.Student.AdministrativeClass!.Name, x.OriginalCourse!.Name, x.SubstituteCourse!.Name,
                    x.Reason, x.SubmittedAt, x.ReviewedAt, x.Status, x.ReviewComment, x.ReviewedByUserId, null)).FirstOrDefaultAsync(ct)
        };
        if (item is null) return null;
        var title = type switch { "CourseExemption" => "ApprovalForms.Titles.CourseExemption", "DeferredExam" => "ApprovalForms.Titles.DeferredExam", _ => "ApprovalForms.Titles.CourseSubstitution" };
        var fields = new List<(string Label, string Value)>
        {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.Number),
            ("ApprovalForms.Fields.AdministrativeClass", item.ClassName), (type == "CourseSubstitution" ? "ApprovalForms.Fields.OriginalCourse" : "ApprovalForms.Fields.Course", item.Course),
        };
        if (item.TeachingTaskId is { } taskId)
        {
            var task = await db.TeachingTasks.AsNoTracking().Where(x => x.Id == taskId)
                .Select(x => new { x.TaskNumber, TaskName = x.Name, Term = x.AcademicTerm!.Name,
                    CourseCode = x.Course!.Code, x.Course.Credits, x.Course.TotalHours,
                    x.Course.LectureHours, x.Course.PracticeHours,
                    Teachers = x.Teachers.OrderByDescending(t => t.IsPrimary).ThenBy(t => t.Teacher!.Name)
                        .Select(t => t.Teacher!.Name).ToList() }).FirstOrDefaultAsync(ct);
            if (task is not null)
            {
                fields.Add(("ApprovalForms.Fields.CourseCode", task.CourseCode));
                fields.Add(("ApprovalForms.Fields.Credits", task.Credits.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                fields.Add(("ApprovalForms.Fields.Hours", SharedResourceText.Get("ApprovalForms.Formatting.Hours", task.TotalHours, task.LectureHours, task.PracticeHours)));
                fields.Add(("ApprovalForms.Fields.Teachers", string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), task.Teachers)));
                fields.Add(("ApprovalForms.Fields.ClassCode", task.TaskNumber));
                fields.Add(("ApprovalForms.Fields.ClassName", task.TaskName));
                fields.Add(("ApprovalForms.Fields.TeachingTerm", task.Term));
            }
        }
        if (item.SubstituteCourse is not null) fields.Add(("ApprovalForms.Fields.SubstituteCourse", item.SubstituteCourse));
        fields.Add(("ApprovalForms.Fields.Reason", item.Reason));
        fields.Add(("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"));
        fields.Add(("ApprovalForms.Fields.ReviewResult", item.Status switch { ApprovalStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approval"), ApprovalStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejection"), _ => SharedResourceText.Get("ApprovalForms.Values.PendingReview") }));
        fields.Add(("ApprovalForms.Fields.ReviewComment", item.Comment ?? ""));
        var reviewer = item.ReviewerId is null ? null : await db.Users.AsNoTracking()
            .Where(x => x.Id == item.ReviewerId).Select(x => x.DisplayName).FirstOrDefaultAsync(ct);
        fields.Add(("ApprovalForms.Fields.Reviewer", reviewer ?? ""));
        fields.Add(("ApprovalForms.Fields.ReviewedAt", item.ReviewedAt is { } reviewedAt ? reviewedAt.ToString("yyyy-MM-dd HH:mm") + " UTC" : ""));
        return await GenerateDocumentAsync(type, title, fields, ct);
    }

    private sealed record ApprovalFormData(string Name, string Number, string ClassName, string Course,
        string? SubstituteCourse, string Reason, DateTime SubmittedAt, DateTime? ReviewedAt,
        ApprovalStatus Status, string? Comment, Guid? ReviewerId, Guid? TeachingTaskId);

    private sealed record GradeApprovalFormData(string Course, string CourseCode, string TaskNumber, string Term,
        string Status, int RecordCount, string? ProjectName, string? ProjectCode);

    private async Task<ApprovalDocument?> DownloadGradeApprovalForm(string type, Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = type switch
        {
            "GradeSheet" => await db.GradeSheets.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new GradeApprovalFormData(x.TeachingTask!.Course!.Name, x.TeachingTask.Course.Code, x.TeachingTask.TaskNumber,
                    x.TeachingTask.AcademicTerm!.Name, x.Status.ToString(), x.Records.Count, null, null)).FirstOrDefaultAsync(ct),
            "GradeSubmissionBatch" => await db.GradeSubmissionBatches.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new GradeApprovalFormData(x.GradeSheet!.TeachingTask!.Course!.Name, x.GradeSheet.TeachingTask.Course.Code, x.GradeSheet.TeachingTask.TaskNumber,
                    x.GradeSheet.TeachingTask.AcademicTerm!.Name, x.Status.ToString(), x.Records.Count, null, null)).FirstOrDefaultAsync(ct),
            _ => await db.ExperimentGradeSheets.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new GradeApprovalFormData(x.ExperimentProject!.TeachingTask!.Course!.Name, x.ExperimentProject.TeachingTask.Course.Code,
                    x.ExperimentProject.TeachingTask.TaskNumber, x.ExperimentProject.TeachingTask.AcademicTerm!.Name,
                    x.Status.ToString(), x.Records.Count, x.ExperimentProject.Name, x.ExperimentProject.Code)).FirstOrDefaultAsync(ct)
        };
        if (item is null) return null;
        var title = type switch { "GradeSheet" => "ApprovalForms.Titles.GradeSheet", "GradeSubmissionBatch" => "ApprovalForms.Titles.GradeSubmissionBatch", _ => "ApprovalForms.Titles.ExperimentGrade" };
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Course", item.Course), ("ApprovalForms.Fields.CourseCode", item.CourseCode), ("ApprovalForms.Fields.ClassCode", item.TaskNumber),
            ("ApprovalForms.Fields.TeachingTerm", item.Term)
        };
        if (item.ProjectName is not null) { fields.Add(("ApprovalForms.Fields.LabProject", item.ProjectName)); fields.Add(("ApprovalForms.Fields.ProjectCode", item.ProjectCode ?? "")); }
        fields.Add(("ApprovalForms.Fields.RecordCount", item.RecordCount.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        fields.Add(("ApprovalForms.Fields.CurrentStatus", item.Status switch { "Draft" => SharedResourceText.Get("ApprovalForms.Values.EnteringGrades"), "Submitted" => SharedResourceText.Get("ApprovalForms.Values.PendingReview"), "Returned" => SharedResourceText.Get("ApprovalForms.Values.Returned"), "Approved" => SharedResourceText.Get("ApprovalForms.Values.Approved"), "Published" => SharedResourceText.Get("ApprovalForms.Values.Published"), _ => item.Status }));
        foreach (var step in progress.Steps)
        {
            var label = step.Kind switch { "created" => "ApprovalForms.Fields.CreatedAt", "submitted" => "ApprovalForms.Fields.ReviewSubmittedAt", "approved" => "ApprovalForms.Fields.ReviewApprovedAt", "returned" => "ApprovalForms.Fields.ReviewReturnedAt", "published" => "ApprovalForms.Fields.PublishedAt", _ => "ApprovalForms.Fields.WorkflowRecord" };
            fields.Add((label, $"{step.Comment ?? ""}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.CurrentGradeCycle")));
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.History", SharedResourceText.Get("ApprovalForms.Values.ReviewHistoryIncomplete")));
        return await GenerateDocumentAsync(type, title, fields, ct);
    }

    private async Task<ApprovalDocument?> DownloadTeacherCourseForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.TeacherCourseApplications.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { TeacherName = x.Teacher!.Name, x.Teacher.TeacherNumber, College = x.Teacher.College!.Name, TeacherTitle = x.Teacher.Title,
                Course = x.Course!.Name, CourseCode = x.Course.Code, x.Course.Credits, x.Course.TotalHours, x.Course.LectureHours, x.Course.PracticeHours,
                Term = x.AcademicTerm!.Name, x.Statement, x.Status, x.SubmittedAt, x.ReviewedAt, x.ReviewedByUserId, x.ReviewComment }).FirstOrDefaultAsync(ct);
        if (item is null) return null;
        var reviewer = item.ReviewedByUserId is null ? null : await db.Users.AsNoTracking().Where(x => x.Id == item.ReviewedByUserId).Select(x => x.DisplayName).FirstOrDefaultAsync(ct);
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.TeacherName", item.TeacherName), ("ApprovalForms.Fields.EmployeeNumber", item.TeacherNumber),
            ("ApprovalForms.Fields.College", item.College), ("ApprovalForms.Fields.TeacherTitle", item.TeacherTitle ?? ""), ("ApprovalForms.Fields.Course", item.Course),
            ("ApprovalForms.Fields.CourseCode", item.CourseCode), ("ApprovalForms.Fields.Credits", item.Credits.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("ApprovalForms.Fields.Hours", SharedResourceText.Get("ApprovalForms.Formatting.Hours", item.TotalHours, item.LectureHours, item.PracticeHours)), ("ApprovalForms.Fields.TeachingTerm", item.Term),
            ("ApprovalForms.Fields.Statement", item.Statement ?? ""), ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("ApprovalForms.Fields.CurrentStatus", item.Status switch { TeacherCourseApplicationStatus.Pending => SharedResourceText.Get("ApprovalForms.Values.PendingReview"), TeacherCourseApplicationStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), TeacherCourseApplicationStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejected"), _ => SharedResourceText.Get("ApprovalForms.Values.Withdrawn") })
        };
        if (item.ReviewedAt is { } reviewed && item.Status is TeacherCourseApplicationStatus.Approved or TeacherCourseApplicationStatus.Rejected)
            fields.Add(("ApprovalForms.Fields.ReviewComment", $"{item.ReviewComment ?? ""}  {reviewer ?? ""}  {reviewed:yyyy-MM-dd HH:mm} UTC".Trim()));
        fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.CurrentRequestCycle")));
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return await GenerateDocumentAsync("TeacherCourseApplication", "ApprovalForms.Titles.TeacherCourseApplication", fields, ct);
    }

    private async Task<ApprovalDocument?> DownloadCourseAdjustmentForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.CourseAdjustments.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Type, x.Status, x.Reason, x.ApplicantUserId, x.SubmittedAt, x.ReviewedAt, x.ReviewedByUserId, x.ReviewComment,
                Course = x.TeachingTask!.Course!.Name, CourseCode = x.TeachingTask.Course.Code,
                x.TeachingTask.TaskNumber, Term = x.TeachingTask.AcademicTerm!.Name,
                x.SourceDate, x.SourceWeek, x.SourceStartPeriod, x.SourcePeriodCount, x.SourceClassroomId,
                x.TargetDate, x.StartPeriod, x.PeriodCount, TargetClassroom = x.Classroom != null ? x.Classroom.Name : null,
                SubstituteTeacher = x.SubstituteTeacher != null ? x.SubstituteTeacher.Name : null, x.CancelDate, x.CancelWeek }).FirstOrDefaultAsync(ct);
        if (item is null) return null;
        var sourceClassroom = item.SourceClassroomId is { } classroomId
            ? await db.Classrooms.AsNoTracking().Where(x => x.Id == classroomId).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var ids = new[] { (Guid?)item.ApplicantUserId, item.ReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        string Name(Guid? userId) => userId is { } value && names.TryGetValue(value, out var name) ? name : "";
        string Period(int? start, int? count) => start.HasValue && count.HasValue ? SharedResourceText.Get("ApprovalForms.Formatting.PeriodRange", start.Value, count.Value) : "";
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.AdjustmentType", ApprovalLabels.Adjustment(item.Type)), ("ApprovalForms.Fields.Course", item.Course),
            ("ApprovalForms.Fields.CourseCode", item.CourseCode), ("ApprovalForms.Fields.ClassCode", item.TaskNumber), ("ApprovalForms.Fields.TeachingTerm", item.Term),
            ("ApprovalForms.Fields.OriginalDate", item.SourceDate?.ToString("yyyy-MM-dd") ?? ""),
            ("ApprovalForms.Fields.OriginalWeek", item.SourceWeek?.ToString() ?? ""), ("ApprovalForms.Fields.OriginalPeriod", Period(item.SourceStartPeriod, item.SourcePeriodCount)),
            ("ApprovalForms.Fields.OriginalRoom", sourceClassroom ?? "")
        };
        if (item.Type is CourseAdjustmentType.Reschedule or CourseAdjustmentType.Makeup)
        {
            fields.Add(("ApprovalForms.Fields.NewDate", item.TargetDate?.ToString("yyyy-MM-dd") ?? ""));
            fields.Add(("ApprovalForms.Fields.NewPeriod", Period(item.StartPeriod, item.PeriodCount)));
            fields.Add(("ApprovalForms.Fields.NewRoom", item.TargetClassroom ?? sourceClassroom ?? ""));
        }
        if (item.Type == CourseAdjustmentType.Substitute) fields.Add(("ApprovalForms.Fields.SubstituteTeacher", item.SubstituteTeacher ?? ""));
        if (item.Type == CourseAdjustmentType.Cancel)
        {
            fields.Add(("ApprovalForms.Fields.CancelledDate", item.CancelDate?.ToString("yyyy-MM-dd") ?? ""));
            fields.Add(("ApprovalForms.Fields.CancelledWeek", item.CancelWeek?.ToString() ?? ""));
        }
        fields.Add(("ApprovalForms.Fields.Applicant", Name(item.ApplicantUserId)));
        fields.Add(("ApprovalForms.Fields.Reason", item.Reason));
        fields.Add(("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt is { } submitted ? submitted.ToString("yyyy-MM-dd HH:mm") + " UTC" : SharedResourceText.Get("ApprovalForms.Values.NotSubmitted")));
        fields.Add(("ApprovalForms.Fields.CurrentStatus", item.Status switch { CourseAdjustmentStatus.Draft => SharedResourceText.Get("ApprovalForms.Values.Draft"), CourseAdjustmentStatus.Submitted => SharedResourceText.Get("ApprovalForms.Values.PendingReview"), CourseAdjustmentStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), _ => SharedResourceText.Get("ApprovalForms.Values.Rejected") }));
        if (item.ReviewedAt is { } reviewedAt && item.Status is CourseAdjustmentStatus.Approved or CourseAdjustmentStatus.Rejected)
            fields.Add(("ApprovalForms.Fields.ReviewComment", $"{item.ReviewComment ?? ""}  {Name(item.ReviewedByUserId)}  {reviewedAt:yyyy-MM-dd HH:mm} UTC".Trim()));
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return await GenerateDocumentAsync("CourseAdjustment", "ApprovalForms.Titles.CourseAdjustment", fields, ct);
    }

    private async Task<ApprovalDocument?> DownloadGradeModificationForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.GradeModifications.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.GradeRecord!.Student!.Name, x.GradeRecord.Student.StudentNumber,
                ClassName = x.GradeRecord.Student.AdministrativeClass!.Name,
                Course = x.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name,
                CourseCode = x.GradeRecord.GradeSheet.TeachingTask.Course.Code,
                TaskNumber = x.GradeRecord.GradeSheet.TeachingTask.TaskNumber,
                Term = x.GradeRecord.GradeSheet.TeachingTask.AcademicTerm!.Name,
                x.GradeRecord.GradeSheet.EvaluationMethod, x.CurrentScore, x.RequestedScore, x.CurrentResult, x.RequestedResult,
                x.Status, x.Reason, x.SubmittedAt, x.ApplicantUserId, x.CollegeReviewedByUserId, x.FinalReviewedByUserId }).FirstOrDefaultAsync(ct);
        if (item is null) return null;
        string Result(GradeResult? result) => result switch { GradeResult.Pass => SharedResourceText.Get("ApprovalForms.Values.Approval"), GradeResult.Fail => SharedResourceText.Get("ApprovalForms.Values.Fail"), null => SharedResourceText.Get("ApprovalForms.Values.NotRecorded"), _ => result.ToString()! };
        string Score(decimal score, GradeResult? result) => item.EvaluationMethod == GradeEvaluationMethod.Percentage
            ? score.ToString(System.Globalization.CultureInfo.InvariantCulture) : Result(result);
        var ids = new[] { (Guid?)item.ApplicantUserId, item.CollegeReviewedByUserId, item.FinalReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        string Name(Guid? userId) => userId is { } value && names.TryGetValue(value, out var name) ? name : "";
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber), ("ApprovalForms.Fields.AdministrativeClass", item.ClassName),
            ("ApprovalForms.Fields.Course", item.Course), ("ApprovalForms.Fields.CourseCode", item.CourseCode), ("ApprovalForms.Fields.ClassCode", item.TaskNumber), ("ApprovalForms.Fields.TeachingTerm", item.Term),
            ("ApprovalForms.Fields.OriginalGrade", Score(item.CurrentScore, item.CurrentResult)), ("ApprovalForms.Fields.RequestedGrade", Score(item.RequestedScore, item.RequestedResult)),
            ("ApprovalForms.Fields.Applicant", Name(item.ApplicantUserId)), ("ApprovalForms.Fields.Reason", item.Reason), ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("ApprovalForms.Fields.CurrentStatus", item.Status switch { GradeModificationStatus.TeacherSubmitted => SharedResourceText.Get("ApprovalForms.Values.PendingCollege"), GradeModificationStatus.CollegeApproved => SharedResourceText.Get("ApprovalForms.Values.PendingFinal"), GradeModificationStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), _ => SharedResourceText.Get("ApprovalForms.Values.Rejected") })
        };
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var college = step.Kind.StartsWith("college", StringComparison.Ordinal);
            var label = step.Kind switch { "collegeApproved" => "ApprovalForms.Fields.CollegeApproved", "collegeRejected" => "ApprovalForms.Fields.CollegeRejected", "finalApproved" => "ApprovalForms.Fields.FinalApproved", "finalRejected" => "ApprovalForms.Fields.FinalRejected", _ => "ApprovalForms.Fields.ReviewRecord" };
            fields.Add((label, $"{step.Comment ?? ""}  {Name(college ? item.CollegeReviewedByUserId : item.FinalReviewedByUserId)}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return await GenerateDocumentAsync("GradeModification", "ApprovalForms.Titles.GradeModification", fields, ct);
    }

    private async Task<ApprovalDocument?> DownloadAssessmentDeclarationForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.ComprehensiveAssessmentDeclarations.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Student!.Name, x.Student.StudentNumber, ClassName = x.Student.AdministrativeClass!.Name,
                Batch = x.Batch!.Name, Dimension = x.Dimension!.Name, x.Title, x.Category, x.Level, x.OccurredOn,
                x.EvidenceDescription, x.ClaimedScore, x.ApprovedScore, x.Status, x.SubmittedAt, x.CreatedAt,
                x.CounselorReviewedByUserId, x.CollegeReviewedByUserId }).FirstOrDefaultAsync(ct);
        if (item is null) return null;
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber), ("ApprovalForms.Fields.AdministrativeClass", item.ClassName),
            ("ApprovalForms.Fields.AssessmentBatch", item.Batch), ("ApprovalForms.Fields.AssessmentDimension", item.Dimension), ("ApprovalForms.Fields.ItemName", item.Title),
            ("ApprovalForms.Fields.ItemCategory", item.Category), ("ApprovalForms.Fields.ItemLevel", item.Level), ("ApprovalForms.Fields.OccurredOn", item.OccurredOn.ToString("yyyy-MM-dd")),
            ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt is { } submitted ? submitted.ToString("yyyy-MM-dd HH:mm") + " UTC" : SharedResourceText.Get("ApprovalForms.Values.NotSubmitted")),
            ("ApprovalForms.Fields.ClaimedScore", item.ClaimedScore.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("ApprovalForms.Fields.ApprovedScore", item.ApprovedScore?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""),
            ("ApprovalForms.Fields.Evidence", item.EvidenceDescription ?? ""),
            ("ApprovalForms.Fields.CurrentStatus", item.Status switch { ComprehensiveAssessmentDeclarationStatus.Draft => SharedResourceText.Get("ApprovalForms.Values.Draft"), ComprehensiveAssessmentDeclarationStatus.Submitted => SharedResourceText.Get("ApprovalForms.Values.PendingCounselor"), ComprehensiveAssessmentDeclarationStatus.CounselorApproved => SharedResourceText.Get("ApprovalForms.Values.PendingCollege"), ComprehensiveAssessmentDeclarationStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), ComprehensiveAssessmentDeclarationStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejected"), _ => SharedResourceText.Get("ApprovalForms.Values.Withdrawn") })
        };
        var ids = new[] { item.CounselorReviewedByUserId, item.CollegeReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind is not ("submitted" or "created")))
        {
            var counselor = step.Kind.StartsWith("counselor", StringComparison.Ordinal);
            var actorId = counselor ? item.CounselorReviewedByUserId : item.CollegeReviewedByUserId;
            var actor = actorId is { } userId && names.TryGetValue(userId, out var name) ? name : "";
            var label = step.Kind switch { "counselorApproved" => "ApprovalForms.Fields.CounselorApproved", "counselorRejected" => "ApprovalForms.Fields.CounselorRejected", "collegeApproved" => "ApprovalForms.Fields.CollegeApproved", "collegeRejected" => "ApprovalForms.Fields.CollegeRejected", _ => "ApprovalForms.Fields.ReviewRecord" };
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return await GenerateDocumentAsync("AssessmentDeclaration", "ApprovalForms.Titles.AssessmentDeclaration", fields, ct);
    }

    private async Task<ApprovalDocument?> DownloadDormitoryForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.DormitoryApplications.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Student!.Name, x.Student.StudentNumber, ClassName = x.Student.AdministrativeClass!.Name,
                x.Type, x.Status, x.Reason, x.SubmittedAt, x.CurrentBedId, x.TargetBedId,
                Building = x.PreferredBuilding != null ? x.PreferredBuilding.Name : null,
                Room = x.PreferredRoom != null ? x.PreferredRoom.RoomNumber : null,
                x.CounselorReviewedByUserId, x.FinalReviewedByUserId }).FirstOrDefaultAsync(ct);
        if (item is null) return null;
        var beds = await db.DormitoryBeds.AsNoTracking().Where(x => x.Id == item.CurrentBedId || x.Id == item.TargetBedId)
            .Select(x => new { x.Id, x.BedNumber, Room = x.DormitoryRoom!.RoomNumber, Building = x.DormitoryRoom.DormitoryBuilding!.Name }).ToListAsync(ct);
        string Bed(Guid? bedId)
        {
            var bed = beds.FirstOrDefault(x => x.Id == bedId);
            return bed is null ? "" : $"{bed.Building} {bed.Room} {bed.BedNumber}";
        }
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber), ("ApprovalForms.Fields.AdministrativeClass", item.ClassName),
            ("ApprovalForms.Fields.RequestType", item.Type == DormitoryApplicationType.Transfer ? SharedResourceText.Get("ApprovalForms.Values.TransferBed") : SharedResourceText.Get("ApprovalForms.Values.CheckOut")),
            ("ApprovalForms.Fields.OriginalBed", Bed(item.CurrentBedId)), ("ApprovalForms.Fields.PreferredBuilding", item.Building ?? ""), ("ApprovalForms.Fields.PreferredRoom", item.Room ?? ""),
            ("ApprovalForms.Fields.Reason", item.Reason), ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC"),
            ("ApprovalForms.Fields.CurrentStatus", item.Status switch { DormitoryApplicationStatus.Submitted => SharedResourceText.Get("ApprovalForms.Values.PendingCounselor"), DormitoryApplicationStatus.CounselorApproved => SharedResourceText.Get("ApprovalForms.Values.PendingHousing"), DormitoryApplicationStatus.Approved => SharedResourceText.Get("ApprovalForms.Values.Approved"), DormitoryApplicationStatus.Rejected => SharedResourceText.Get("ApprovalForms.Values.Rejected"), _ => SharedResourceText.Get("ApprovalForms.Values.Withdrawn") })
        };
        if (item.TargetBedId is not null) fields.Add(("ApprovalForms.Fields.AssignedBed", Bed(item.TargetBedId)));
        var ids = new[] { item.CounselorReviewedByUserId, item.FinalReviewedByUserId }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var counselor = step.Kind.StartsWith("counselor", StringComparison.Ordinal);
            var actorId = counselor ? item.CounselorReviewedByUserId : item.FinalReviewedByUserId;
            var actor = actorId is { } userId && names.TryGetValue(userId, out var name) ? name : "";
            var label = step.Kind switch { "counselorApproved" => "ApprovalForms.Fields.CounselorApproved", "counselorRejected" => "ApprovalForms.Fields.CounselorRejected", "dormitoryApproved" => "ApprovalForms.Fields.DormitoryApproved", "dormitoryRejected" => "ApprovalForms.Fields.DormitoryRejected", _ => "ApprovalForms.Fields.ReviewRecord" };
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return await GenerateDocumentAsync("DormitoryApplication", "ApprovalForms.Titles.DormitoryApplication", fields, ct);
    }

    private async Task<ApprovalDocument?> DownloadStatusChangeForm(Guid id, ApprovalProgressResponse progress, CancellationToken ct)
    {
        var item = await db.StudentStatusChanges.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Student!.Name, x.Student.StudentNumber,
                OriginalClass = x.OriginalClass != null ? x.OriginalClass.Name : null,
                TargetClass = x.TargetClass != null ? x.TargetClass.Name : null,
                Term = x.AffectedTerm != null ? x.AffectedTerm.Name : null,
                x.Type, x.State, x.Reason, x.SubmittedAt, x.ServiceStartDate, x.DischargeDate,
                x.ReceivingCollegeReviewerId, x.ReceivingCollegeReviewedAt }).FirstOrDefaultAsync(ct);
        if (item is null) return null;
        var fields = new List<(string Label, string Value)> {
            ("ApprovalForms.Fields.RequestId", id.ToString()), ("ApprovalForms.Fields.Name", item.Name), ("ApprovalForms.Fields.StudentNumber", item.StudentNumber),
            ("ApprovalForms.Fields.OriginalClass", item.OriginalClass ?? SharedResourceText.Get("ApprovalForms.Values.NotRecorded")), ("ApprovalForms.Fields.StatusChangeType", ApprovalLabels.StatusChange(item.Type)),
            ("ApprovalForms.Fields.TargetClass", item.TargetClass ?? ""), ("ApprovalForms.Fields.AffectedTerm", item.Term ?? ""),
            ("ApprovalForms.Fields.Reason", item.Reason), ("ApprovalForms.Fields.SubmittedAt", item.SubmittedAt.ToString("yyyy-MM-dd HH:mm") + " UTC")
        };
        if (item.ServiceStartDate is { } start) fields.Add(("ApprovalForms.Fields.ServiceStart", start.ToString("yyyy-MM-dd")));
        if (item.DischargeDate is { } discharge) fields.Add(("ApprovalForms.Fields.DischargeDate", discharge.ToString("yyyy-MM-dd")));
        var events = await db.StudentStatusChangeEvents.AsNoTracking().Where(x => x.StudentStatusChangeId == id)
            .Select(x => new { x.OccurredAt, x.ActorUserId }).ToListAsync(ct);
        var actorIds = events.Select(x => x.ActorUserId).ToList();
        if (item.ReceivingCollegeReviewerId is { } receivingId) actorIds.Add(receivingId);
        var actors = await db.Users.AsNoTracking().Where(x => actorIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        foreach (var step in progress.Steps.Where(x => x.Kind != "submitted"))
        {
            var label = step.Kind switch {
                "counselorApproved" => "ApprovalForms.Fields.CounselorApproved", "counselorRejected" => "ApprovalForms.Fields.CounselorRejected",
                "collegeApproved" => "ApprovalForms.Fields.CollegeApproved", "collegeRejected" => "ApprovalForms.Fields.CollegeRejected",
                "receivingCollegeApproved" => "ApprovalForms.Fields.ReceivingCollegeApproved", "receivingCollegeRejected" => "ApprovalForms.Fields.ReceivingCollegeRejected",
                "finalApproved" => "ApprovalForms.Fields.FinalApproved", "finalRejected" => "ApprovalForms.Fields.FinalRejected",
                "cancelled" => "ApprovalForms.Fields.ApplicationWithdrawn", _ => "ApprovalForms.Fields.HistoricalReview"
            };
            var actorId = step.Kind.StartsWith("receivingCollege", StringComparison.Ordinal) && item.ReceivingCollegeReviewedAt == step.Time
                ? item.ReceivingCollegeReviewerId : events.FirstOrDefault(x => x.OccurredAt == step.Time)?.ActorUserId;
            var actor = actorId is { } aid && actors.TryGetValue(aid, out var name) ? name : "";
            fields.Add((label, $"{step.Comment ?? ""}  {actor}  {step.Time:yyyy-MM-dd HH:mm} UTC".Trim()));
        }
        if (progress.HistoryIncomplete) fields.Add(("ApprovalForms.Fields.RecordNote", SharedResourceText.Get("ApprovalForms.Values.HistoricalReviewIncomplete")));
        return await GenerateDocumentAsync("StudentStatusChange", "ApprovalForms.Titles.StudentStatusChange", fields, ct);
    }
}
