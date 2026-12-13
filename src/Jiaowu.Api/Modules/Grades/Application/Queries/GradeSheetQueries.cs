using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Grades.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed class GradeSheetQueries(
    AppDbContext db, GradeSheetAccess access, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<PagedResult<object>> ListAsync(
        Guid? academicTermId,
        GradeSheetStatus? status,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        Guid? collegeId = null,
        string? teacherKeyword = null,
        string? classKeyword = null,
        Guid? sheetId = null,
        bool? isArchived = null,
        Guid? taskId = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 50);
        var currentScope = currentUserDataScope.Current;
        var counselorOnly = IsClassCounselor(currentScope);
        var batches = VisibleBatches(currentScope);
        var source = access.AccessibleTasks().AsNoTracking()
            .Where(x =>
                x.Status == TeachingTaskStatus.Published ||
                x.Status == TeachingTaskStatus.Closed);
        if (isArchived.HasValue)
            source = isArchived.Value
                ? source.Where(x => db.GradeSheets.Any(s => s.TeachingTaskId == x.Id && s.IsArchived))
                : source.Where(x => !db.GradeSheets.Any(s => s.TeachingTaskId == x.Id && s.IsArchived));
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        if (collegeId.HasValue)
            source = source.Where(x => x.Course!.CollegeId == collegeId.Value);
        if (status.HasValue)
            source = source.Where(x => db.GradeSheets.Any(sheet =>
                sheet.TeachingTaskId == x.Id &&
                (sheet.Status == status.Value ||
                 batches.Any(batch => batch.GradeSheetId == sheet.Id && batch.Status == status.Value))));
        if (sheetId.HasValue)
            source = source.Where(x => db.GradeSheets.Any(sheet =>
                sheet.TeachingTaskId == x.Id && sheet.Id == sheetId.Value));
        if (taskId.HasValue)
            source = source.Where(x => x.Id == taskId.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                x.TaskNumber.Contains(keyword) ||
                x.Name.Contains(keyword) ||
                x.Course!.Code.Contains(keyword) ||
                x.Course.Name.Contains(keyword));
        }
        if (!string.IsNullOrWhiteSpace(teacherKeyword))
        {
            teacherKeyword = teacherKeyword.Trim();
            source = source.Where(x => x.Teachers.Any(item =>
                item.Teacher!.Name.Contains(teacherKeyword) ||
                item.Teacher.TeacherNumber.Contains(teacherKeyword)));
        }
        if (!string.IsNullOrWhiteSpace(classKeyword))
        {
            classKeyword = classKeyword.Trim();
            source = source.Where(x => x.Classes.Any(item =>
                item.AdministrativeClass!.Code.Contains(classKeyword) ||
                item.AdministrativeClass.Name.Contains(classKeyword) ||
                item.AdministrativeClass.Major!.Name.Contains(classKeyword)));
        }

        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.TaskNumber)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                TaskName = x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                CourseCode = x.Course!.Code,
                CourseName = x.Course.Name,
                x.Course.GradeEvaluationMethod,
                CollegeName = x.Course.College!.Name,
                x.Course.Credits,
                TeacherNames = x.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                ClassNames = x.Classes.Select(item => item.AdministrativeClass!.Name),
                Sheet = db.GradeSheets
                    .Where(sheet => sheet.TeachingTaskId == x.Id)
                    .Select(sheet => new
                    {
                        sheet.Id,
                        sheet.IsArchived,
                        sheet.ArchivedAt,
                        sheet.ArchiveReason,
                        sheet.Status,
                        sheet.EvaluationMethod,
                        sheet.RegularWeight,
                        sheet.FinalWeight,
                        Items = sheet.Items.OrderBy(item => item.SortOrder).Select(item => new
                        {
                            item.Id,
                            item.Name,
                            item.Weight,
                            item.SourceType,
                            item.SourceSnapshotAt
                        }),
                        StudentCount = sheet.Records.Count(record =>
                            !counselorOnly ||
                            record.Student!.AdministrativeClass!.CounselorUserId == currentScope.UserId),
                        CompletedCount = sheet.Records.Count(record =>
                            (!counselorOnly ||
                             record.Student!.AdministrativeClass!.CounselorUserId == currentScope.UserId) &&
                            (record.IsPassed != null ||
                             record.TotalScore != null ||
                             record.ExamStatus != GradeExamStatus.Normal)),
                        PassedCount = sheet.Records.Count(record =>
                            (!counselorOnly ||
                             record.Student!.AdministrativeClass!.CounselorUserId == currentScope.UserId) &&
                            (record.IsPassed == true ||
                             record.IsPassed == null && record.TotalScore >= 60)),
                        PendingBatchCount = batches.Count(batch => batch.GradeSheetId == sheet.Id &&
                            batch.Status == GradeSheetStatus.Submitted),
                        ApprovedBatchCount = batches.Count(batch => batch.GradeSheetId == sheet.Id &&
                            batch.Status == GradeSheetStatus.Approved),
                        PartialPublishedStudentCount = sheet.Records.Count(record =>
                            record.PublishedAt != null && (!counselorOnly ||
                            record.Student!.AdministrativeClass!.CounselorUserId == currentScope.UserId)),
                        sheet.SubmittedAt,
                        sheet.ReviewedAt,
                        sheet.PublishedAt,
                        sheet.UpdatedAt
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
        return new PagedResult<object>(items, total, page, pageSize);
    }

    public async Task<GradeSheetResponse?> DetailAsync(
        Guid id,
        int recordPage = 1,
        int recordPageSize = 50,
        string? studentKeyword = null,
        CancellationToken cancellationToken = default,
        bool missingRequiredOnly = false)
    {
        recordPage = Math.Max(1, recordPage);
        recordPageSize = Math.Clamp(recordPageSize, 10, 100);
        studentKeyword = string.IsNullOrWhiteSpace(studentKeyword)
            ? null
            : studentKeyword.Trim();
        var sheet = await access.AccessibleSheets().AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                x.TeachingTask.AcademicTermId,
                TermName = x.TeachingTask.AcademicTerm!.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                CourseCollegeId = x.TeachingTask.Course.CollegeId,
                CourseCollegeName = x.TeachingTask.Course.College!.Name,
                x.TeachingTask.Course.Credits,
                TeacherNames = x.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                ClassNames = x.TeachingTask.Classes
                    .Select(item => item.AdministrativeClass!.Name),
                x.RegularWeight,
                x.FinalWeight,
                x.EvaluationMethod,
                Items = x.Items.OrderBy(item => item.SortOrder).ThenBy(item => item.Id)
                    .Select(item => new GradeComponent(
                        item.Id, item.Name, item.Weight, item.SourceType, item.SourceSnapshotAt)),
                x.Status,
                x.ReviewComment,
                x.SubmittedAt,
                x.ReviewedAt,
                x.PublishedAt,
                x.CreatedAt,
                x.UpdatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheet is null) return null;

        var recordsSource = db.GradeRecords.AsNoTracking()
            .Where(record => record.GradeSheetId == id);
        var currentScope = currentUserDataScope.Current;
        var counselorOnly = IsClassCounselor(currentScope);
        if (counselorOnly)
        {
            recordsSource = recordsSource.Where(record =>
                record.Student!.AdministrativeClass!.CounselorUserId == currentScope.UserId);
        }
        var rosterSource = recordsSource;
        if (studentKeyword is not null)
            recordsSource = recordsSource.Where(record =>
                record.Student!.StudentNumber.Contains(studentKeyword) ||
                record.Student.Name.Contains(studentKeyword) ||
                record.Student.AdministrativeClass!.Name.Contains(studentKeyword));
        if (missingRequiredOnly)
        {
            recordsSource = recordsSource.Where(record => record.ExamStatus == GradeExamStatus.Normal);
            // Match the whole-sheet submission checks without relying on a saved total.
            var requiresRegularScore = sheet.RegularWeight > 0;
            var requiresFinalScore = sheet.FinalWeight > 0;
            recordsSource = sheet.EvaluationMethod switch
            {
                GradeEvaluationMethod.Percentage => recordsSource.Where(record =>
                    (requiresRegularScore && record.RegularScore == null) ||
                    (requiresFinalScore && record.FinalScore == null) ||
                    record.ItemScores.Any(score => score.Score == null && score.GradeItem!.Weight > 0)),
                GradeEvaluationMethod.PassFail => recordsSource.Where(record =>
                    record.Result == null || (record.Result != GradeResult.Pass && record.Result != GradeResult.Fail)),
                GradeEvaluationMethod.LetterGrade => recordsSource.Where(record =>
                    record.Result == null || record.Result < GradeResult.A || record.Result > GradeResult.E),
                _ => recordsSource
            };
        }
        var recordTotal = await recordsSource.CountAsync(cancellationToken);
        var rosterTotal = studentKeyword is null && !missingRequiredOnly
            ? recordTotal
            : await rosterSource.CountAsync(cancellationToken);
        recordPage = Math.Min(recordPage, Math.Max(1, (recordTotal - 1) / recordPageSize + 1));
        var records = await recordsSource
            .OrderBy(record => record.Student!.StudentNumber)
            .ThenBy(record => record.Id)
            .Skip((recordPage - 1) * recordPageSize)
            .Take(recordPageSize)
            .Select(record => new GradeStudentRow(
                record.Id, record.StudentId, record.Student!.StudentNumber, record.Student.Name,
                record.Student.AdministrativeClass!.Name, record.RegularScore, record.FinalScore,
                record.ItemScores.OrderBy(score => score.GradeItem!.SortOrder).ThenBy(score => score.GradeItemId)
                    .Select(score => new GradeComponentScore(score.GradeItemId, score.GradeItem!.Name, score.Score)),
                record.ScoreSubmissions.OrderBy(submission => submission.SubmittedAt).ThenBy(submission => submission.Id)
                    .Select(submission => new SubmittedScore(submission.ComponentType, submission.GradeItemId,
                        submission.GradeSubmissionBatchId, submission.SubmittedAt)),
                record.TotalScore, record.GradePoint, record.Result, record.IsPassed, record.ExamStatus,
                record.Notes, record.PublishedAt, record.UpdatedAt))
            .ToListAsync(cancellationToken);

        var submissionBatches = await VisibleBatches(currentScope)
            .Where(batch => batch.GradeSheetId == id)
            .OrderByDescending(batch => batch.SubmittedAt).ThenBy(batch => batch.Id)
            .Select(batch => new GradeBatchSummary(
                batch.Id, batch.Status, batch.ReviewComment, batch.SubmittedAt, batch.ReviewedAt, batch.PublishedAt,
                batch.Records.Count(item => !counselorOnly ||
                    item.GradeRecord!.Student!.AdministrativeClass!.CounselorUserId == currentScope.UserId),
                batch.Records.Where(item => !counselorOnly ||
                        item.GradeRecord!.Student!.AdministrativeClass!.CounselorUserId == currentScope.UserId)
                    .OrderBy(item => item.GradeRecord!.Student!.StudentNumber)
                    .ThenBy(item => item.GradeRecordId)
                    .Take(8)
                    .Select(item => new GradeBatchStudent(item.GradeRecordId,
                        item.GradeRecord!.Student!.StudentNumber, item.GradeRecord.Student.Name))))
            .ToListAsync(cancellationToken);

        var task = await db.TeachingTasks.AsNoTracking()
            .Include(x => x.Teachers)
            .ThenInclude(x => x.Teacher)
            .SingleAsync(x => x.Id == sheet.TeachingTaskId, cancellationToken);

        var isCourseCollegeReviewer = access.IsReviewer() &&
            (currentScope.Scope == DataScope.All ||
             currentScope.RestrictedCollegeId == sheet.CourseCollegeId);

        var detail = new GradeSheetDetail(
            sheet.Id, sheet.TeachingTaskId, sheet.TaskNumber, sheet.TaskName, sheet.AcademicTermId,
            sheet.TermName, sheet.CourseCode, sheet.CourseName, sheet.CourseCollegeId, sheet.CourseCollegeName,
            sheet.Credits, sheet.TeacherNames, sheet.ClassNames, sheet.RegularWeight, sheet.FinalWeight,
            sheet.EvaluationMethod, sheet.Items, sheet.Status, sheet.ReviewComment, sheet.SubmittedAt,
            sheet.ReviewedAt, sheet.PublishedAt, rosterTotal, recordTotal, recordPage, recordPageSize,
            records, submissionBatches, sheet.CreatedAt, sheet.UpdatedAt);
        return new GradeSheetResponse(detail,
            CanEdit: access.CanEditScores(task) && sheet.Status is GradeSheetStatus.Draft or GradeSheetStatus.Returned,
            CanReview: isCourseCollegeReviewer && sheet.Status == GradeSheetStatus.Submitted,
            CanPublish: access.IsPublisher() && sheet.Status == GradeSheetStatus.Approved,
            CanReviewBatches: isCourseCollegeReviewer,
            CanPublishBatches: access.IsPublisher(),
            NeedsCollegeReview: sheet.CourseCollegeName);
    }

    private static bool IsClassCounselor(CurrentUserScope scope) =>
        scope.Scope == DataScope.Class && scope.IsInRole(SystemRoles.Counselor);

    private IQueryable<GradeSubmissionBatch> VisibleBatches(CurrentUserScope scope)
    {
        var batches = db.GradeSubmissionBatches.AsNoTracking();
        return IsClassCounselor(scope)
            ? batches.Where(batch => batch.Records.Any(item =>
                item.GradeRecord!.Student!.AdministrativeClass!.CounselorUserId == scope.UserId))
            : batches;
    }
}
