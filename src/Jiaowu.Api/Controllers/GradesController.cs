using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/grades")]
public sealed class GradesController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache? cache = null,
    StudentAcademicStatisticsService? studentAcademicStatistics = null,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string SheetUsers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Counselor + "," +
        SystemRoles.Teacher;

    private const string Reviewers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private const string ExportUsers = Reviewers + "," + SystemRoles.Teacher;

    private const string Publishers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin;

    private const string StatisticsUsers =
        SheetUsers + "," + SystemRoles.Leader + "," + SystemRoles.Student;

    [HttpGet("sheets")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> GetSheets(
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
        var counselorOnly = currentScope.Scope == DataScope.Class &&
                            currentScope.IsInRole(SystemRoles.Counselor);
        var source = AccessibleTasks().AsNoTracking()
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
                 sheet.SubmissionBatches.Any(batch => batch.Status == status.Value))));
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
                        PendingBatchCount = sheet.SubmissionBatches.Count(batch =>
                            batch.Status == GradeSheetStatus.Submitted),
                        ApprovedBatchCount = sheet.SubmissionBatches.Count(batch =>
                            batch.Status == GradeSheetStatus.Approved),
                        PartialPublishedStudentCount = sheet.Records.Count(record =>
                            record.PublishedAt != null),
                        sheet.SubmittedAt,
                        sheet.ReviewedAt,
                        sheet.PublishedAt,
                        sheet.UpdatedAt
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<object>(items, total, page, pageSize));
    }

    [HttpPost("sheets")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> CreateSheet(
        GradeSheetRequest request,
        CancellationToken cancellationToken)
    {
        var items = request.Items?
            .Select((item, index) => new GradeItem
            {
                Name = item.Name.Trim(),
                Weight = item.Weight,
                SortOrder = index
            })
            .ToList() ?? [];

        if (!GradeCalculator.AreWeightsValid(
                request.RegularWeight,
                request.FinalWeight,
                items))
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.CourseworkFinalExamAndComponentWeightsMustTotal100"));

        var task = await AccessibleTasks()
            .Include(x => x.Teachers)
            .ThenInclude(x => x.Teacher)
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == request.TeachingTaskId, cancellationToken);
        if (task is null) return NotFound();
        if (task.Status is not (TeachingTaskStatus.Published or TeachingTaskStatus.Closed))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyPublishedOrCompletedTeachingClassesCanHaveAGradeSheet"));
        if (!CanInitialize(task)) return Forbid();
        if (await db.GradeSheets.AnyAsync(
                x => x.TeachingTaskId == task.Id,
                cancellationToken))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.AGradeSheetAlreadyExistsForThisTeachingClass"));

        var studentIds = await TeachingTaskRosterQuery
            .ForTask(db, task.Id)
            .AsNoTracking()
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        if (studentIds.Count == 0)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheTeachingClassHasNoEligibleStudentsForAGradeSheet"));

        // Applications can be approved before the grade sheet exists. Apply the
        // most recent approval when the student's initial record is created.
        var exemptions = await db.CourseExemptions.AsNoTracking()
            .Where(x => x.TeachingTaskId == task.Id && x.Status == ApprovalStatus.Approved)
            .Select(x => new { x.StudentId, x.ReviewedAt })
            .ToListAsync(cancellationToken);
        var deferred = await db.DeferredExams.AsNoTracking()
            .Where(x => x.TeachingTaskId == task.Id && x.Status == ApprovalStatus.Approved)
            .Select(x => new { x.StudentId, x.ReviewedAt })
            .ToListAsync(cancellationToken);
        var approvedStatuses = exemptions
            .Select(x => (x.StudentId, x.ReviewedAt, Status: GradeExamStatus.Exempt))
            .Concat(deferred.Select(x => (x.StudentId, x.ReviewedAt, Status: GradeExamStatus.Deferred)))
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(a => a.ReviewedAt).First().Status);
        var disqualifiedIds = await db.ExamEligibilityDecisions.AsNoTracking()
            .Where(x => x.TeachingTaskId == task.Id && x.Cancelled).Select(x => x.StudentId).ToListAsync(cancellationToken);
        foreach (var studentId in disqualifiedIds) approvedStatuses[studentId] = GradeExamStatus.Disqualified;

        var sheet = new GradeSheet
        {
            TeachingTaskId = task.Id,
            EvaluationMethod = task.Course!.GradeEvaluationMethod,
            RegularWeight = request.RegularWeight,
            FinalWeight = request.FinalWeight,
            Items = items,
            Records = studentIds.Select(studentId => new GradeRecord
            {
                StudentId = studentId,
                ExamStatus = approvedStatuses.GetValueOrDefault(studentId, GradeExamStatus.Normal),
                ItemScores = items.Select(item => new GradeItemScore
                {
                    GradeItemId = item.Id
                }).ToList()
            }).ToList()
        };
        db.GradeSheets.Add(sheet);
        return await SaveAsync(sheet.Id, true, cancellationToken);
    }

    [HttpGet("sheets/{id:guid}")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> GetSheet(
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
        var sheet = await AccessibleSheets().AsNoTracking()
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
                Items = x.Items.OrderBy(item => item.SortOrder).Select(item => new
                {
                    item.Id,
                    item.Name,
                    item.Weight,
                    item.SourceType,
                    item.SourceSnapshotAt
                }),
                x.Status,
                x.ReviewComment,
                x.SubmittedAt,
                x.ReviewedAt,
                x.PublishedAt,
                x.CreatedAt,
                x.UpdatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheet is null) return NotFound();

        var recordsSource = db.GradeRecords.AsNoTracking()
            .Where(record => record.GradeSheetId == id);
        var currentScope = currentUserDataScope.Current;
        if (currentScope.Scope == DataScope.Class &&
            currentScope.IsInRole(SystemRoles.Counselor))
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
            .Skip((recordPage - 1) * recordPageSize)
            .Take(recordPageSize)
            .Select(record => new
            {
                record.Id,
                record.StudentId,
                record.Student!.StudentNumber,
                record.Student.Name,
                ClassName = record.Student.AdministrativeClass!.Name,
                record.RegularScore,
                record.FinalScore,
                ItemScores = record.ItemScores
                    .OrderBy(itemScore => itemScore.GradeItem!.SortOrder)
                    .Select(itemScore => new
                    {
                        itemScore.GradeItemId,
                        itemScore.GradeItem!.Name,
                        itemScore.Score
                    }),
                ScoreSubmissions = record.ScoreSubmissions
                    .OrderBy(submission => submission.SubmittedAt)
                    .Select(submission => new
                    {
                        submission.ComponentType,
                        submission.GradeItemId,
                        submission.GradeSubmissionBatchId,
                        submission.SubmittedAt
                    }),
                record.TotalScore,
                record.GradePoint,
                record.Result,
                record.IsPassed,
                record.ExamStatus,
                record.Notes,
                record.PublishedAt,
                record.UpdatedAt
            })
            .ToListAsync(cancellationToken);

        var submissionBatches = await db.GradeSubmissionBatches.AsNoTracking()
            .Where(batch => batch.GradeSheetId == id)
            .OrderByDescending(batch => batch.SubmittedAt)
            .Select(batch => new
            {
                batch.Id,
                batch.Status,
                batch.ReviewComment,
                batch.SubmittedAt,
                batch.ReviewedAt,
                batch.PublishedAt,
                StudentCount = batch.Records.Count,
                Students = batch.Records
                    .OrderBy(item => item.GradeRecord!.Student!.StudentNumber)
                    .Select(item => new
                    {
                        item.GradeRecordId,
                        item.GradeRecord!.Student!.StudentNumber,
                        item.GradeRecord.Student.Name
                    })
                    .Take(8)
            })
            .ToListAsync(cancellationToken);

        var task = await db.TeachingTasks.AsNoTracking()
            .Include(x => x.Teachers)
            .ThenInclude(x => x.Teacher)
            .SingleAsync(x => x.Id == sheet.TeachingTaskId, cancellationToken);

        // Determine if current user is from the course's college
        var scope = currentScope;
        var isCourseCollegeReviewer = IsReviewer() &&
            (scope.Scope == DataScope.All ||
             scope.RestrictedCollegeId == sheet.CourseCollegeId);

        return Ok(new
        {
            Sheet = new
            {
                sheet.Id,
                sheet.TeachingTaskId,
                sheet.TaskNumber,
                sheet.TaskName,
                sheet.AcademicTermId,
                sheet.TermName,
                sheet.CourseCode,
                sheet.CourseName,
                sheet.CourseCollegeId,
                sheet.CourseCollegeName,
                sheet.Credits,
                sheet.TeacherNames,
                sheet.ClassNames,
                sheet.RegularWeight,
                sheet.FinalWeight,
                sheet.EvaluationMethod,
                sheet.Items,
                sheet.Status,
                sheet.ReviewComment,
                sheet.SubmittedAt,
                sheet.ReviewedAt,
                sheet.PublishedAt,
                RosterTotal = rosterTotal,
                RecordTotal = recordTotal,
                RecordPage = recordPage,
                RecordPageSize = recordPageSize,
                Records = records,
                SubmissionBatches = submissionBatches,
                sheet.CreatedAt,
                sheet.UpdatedAt
            },
            CanEdit = CanEditScores(task) &&
                sheet.Status is GradeSheetStatus.Draft or GradeSheetStatus.Returned,
            CanReview = isCourseCollegeReviewer && sheet.Status == GradeSheetStatus.Submitted,
            CanPublish = IsPublisher() && sheet.Status == GradeSheetStatus.Approved,
            CanReviewBatches = isCourseCollegeReviewer,
            CanPublishBatches = IsPublisher(),
            NeedsCollegeReview = sheet.CourseCollegeName
        });
    }

    [HttpPut("sheets/{id:guid}/weights")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> UpdateWeights(
        Guid id,
        GradeWeightsRequest request,
        CancellationToken cancellationToken)
    {
        var items = request.Items?
            .Select((item, index) => new GradeItem
            {
                Name = item.Name.Trim(),
                Weight = item.Weight,
                SortOrder = index
            })
            .ToList() ?? [];

        if (!GradeCalculator.AreWeightsValid(
                request.RegularWeight,
                request.FinalWeight,
                items))
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.CourseworkFinalExamAndComponentWeightsMustTotal100"));

        var sheet = await AccessibleSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheGradeStructureCannotBeChangedInTheCurrentState"));
        if (sheet.Records.Any(record => record.ScoreSubmissions.Count != 0))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheGradeStructureCannotBeChangedAfterComponentsHaveBeenSubmitted"));

        sheet.RegularWeight = request.RegularWeight;
        sheet.FinalWeight = request.FinalWeight;

        db.GradeItems.RemoveRange(sheet.Items);
        var itemIdsToRemove = sheet.Items.Select(item => item.Id).ToHashSet();
        foreach (var record in sheet.Records)
        {
            var toRemove = record.ItemScores
                .Where(itemScore => itemIdsToRemove.Contains(itemScore.GradeItemId))
                .ToList();
            foreach (var removed in toRemove)
                record.ItemScores.Remove(removed);
        }

        sheet.Items = items;
        foreach (var record in sheet.Records)
        {
            foreach (var item in items)
            {
                record.ItemScores.Add(new GradeItemScore { GradeItemId = item.Id });
            }
            Recalculate(sheet, record);
        }

        return await SaveAsync(id, false, cancellationToken);
    }

    [HttpPut("sheets/{id:guid}/records")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> UpdateRecords(
        Guid id,
        GradeRecordsRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheGradeSheetCannotBeChangedAfterSubmission"));

        var records = sheet.Records.ToDictionary(x => x.Id);
        if (request.Records.Select(x => x.Id).Distinct().Count() != request.Records.Count ||
            request.Records.Any(x => !records.ContainsKey(x.Id)))
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.TheRequestContainsInvalidOrDuplicateGradeRecords"));

        var itemsById = sheet.Items.ToDictionary(item => item.Id);
        foreach (var item in request.Records)
        {
            if (!ValidScore(item.RegularScore) ||
                !ValidScore(item.FinalScore))
                return ValidationProblem(SharedResourceText.Get("Grades.Errors.GradesMustBeBetween0And100"));
            if (item.Result.HasValue &&
                item.ExamStatus is GradeExamStatus.Normal or GradeExamStatus.Deferred or GradeExamStatus.Makeup &&
                !GradeCalculator.IsResultValid(sheet.EvaluationMethod, item.Result))
                return ValidationProblem(sheet.EvaluationMethod == GradeEvaluationMethod.PassFail
                    ? "合格制成绩必须选择“合格”或“不合格”。"
                    : sheet.EvaluationMethod == GradeEvaluationMethod.LetterGrade
                        ? "等级制成绩必须选择 A、B、C、D 或 E。"
                        : "百分制成绩不能填写等级结果。");

            var record = records[item.Id];
            if (record.ExamStatus == GradeExamStatus.Disqualified || item.ExamStatus == GradeExamStatus.Disqualified)
                return ConflictProblem(SharedResourceText.Get("Grades.Messages.DisqualifiedGradeManagedByAttendance"));
            if (record.ScoreSubmissions.Count != 0 &&
                record.ExamStatus != item.ExamStatus)
                return ConflictProblem(SharedResourceText.Get("Grades.Errors.ExamStatusCannotBeChangedAfterAComponentIsSubmitted"));
            if (HasSubmission(record, GradeScoreComponentType.RegularScore) &&
                record.RegularScore != item.RegularScore)
                return ConflictProblem(SharedResourceText.Get("Grades.Errors.SubmittedCourseworkGradesCannotBeChanged"));
            if (HasSubmission(record, GradeScoreComponentType.FinalScore) &&
                record.FinalScore != item.FinalScore)
                return ConflictProblem(SharedResourceText.Get("Grades.Errors.SubmittedFinalExamGradesCannotBeChanged"));
            if (HasSubmission(record, GradeScoreComponentType.FinalEvaluation) &&
                record.Result != item.Result)
                return ConflictProblem(SharedResourceText.Get("Grades.Errors.SubmittedFinalEvaluationsCannotBeChanged"));
            if (record.ScoreSubmissions.Any(submission =>
                    submission.GradeSubmissionBatchId.HasValue) &&
                record.Notes != Normalize(item.Notes))
                return ConflictProblem(SharedResourceText.Get("Grades.Errors.NotesCannotBeChangedAfterGradesEnterTheReviewAndPublicationProcess"));
            record.RegularScore = item.RegularScore;
            record.FinalScore = item.FinalScore;
            record.ExamStatus = item.ExamStatus;
            record.Result = item.ExamStatus is GradeExamStatus.Normal or GradeExamStatus.Deferred or GradeExamStatus.Makeup
                ? item.Result
                : null;
            record.Notes = Normalize(item.Notes);

            if (item.ItemScores is not null)
            {
                var scoreMap = record.ItemScores.ToDictionary(s => s.GradeItemId);
                foreach (var scoreEntry in item.ItemScores)
                {
                    if (!ValidScore(scoreEntry.Score))
                        return ValidationProblem(SharedResourceText.Get("Grades.Errors.ComponentGradesMustBeBetween0And100"));
                    if (!itemsById.TryGetValue(
                            scoreEntry.GradeItemId,
                            out var gradeItem) ||
                        !scoreMap.TryGetValue(
                            scoreEntry.GradeItemId,
                            out var existing))
                        continue;
                    if (HasSubmission(
                            record,
                            GradeScoreComponentType.GradeItemScore,
                            scoreEntry.GradeItemId) &&
                        existing.Score != scoreEntry.Score)
                        return ConflictProblem(SharedResourceText.Get("Grades.Messages.SubmittedItemCannotEdit", gradeItem.Name));
                    if (gradeItem.SourceType ==
                            GradeItemSourceType.ExperimentSummary &&
                        existing.Score != scoreEntry.Score)
                        return ConflictProblem(
                            SharedResourceText.Get("Grades.Messages.LabSnapshotCannotEdit", gradeItem.Name));
                    existing.Score = scoreEntry.Score;
                }
            }

            Recalculate(sheet, record);
        }
        return await SaveAsync(id, false, cancellationToken);
    }

    [HttpPost("sheets/{id:guid}/partial-submit")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> PartialSubmit(
        Guid id,
        GradePartialSubmitRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyDraftOrReturnedGradeSheetsCanBeSubmittedInBatches"));

        var recordIds = request.RecordIds.Distinct().ToHashSet();
        if (recordIds.Count == 0 || recordIds.Count != request.RecordIds.Count)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.SelectDistinctStudentGradeRecords"));
        var records = sheet.Records.Where(x => recordIds.Contains(x.Id)).ToList();
        if (records.Count != recordIds.Count)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.SomeStudentRecordsDoNotBelongToThisGradeSheet"));

        var gradeItemIds = (request.GradeItemIds ?? []).Distinct().ToHashSet();
        if (gradeItemIds.Count != (request.GradeItemIds?.Count ?? 0) ||
            gradeItemIds.Any(itemId => sheet.Items.All(item => item.Id != itemId)))
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.TheRequestContainsInvalidOrDuplicateGradeComponents"));
        if (!request.RegularScore && !request.FinalScore &&
            !request.FinalEvaluation && gradeItemIds.Count == 0)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.SelectAtLeastOneGradeComponentToSubmit"));
        if (request.FinalEvaluation &&
            sheet.EvaluationMethod == GradeEvaluationMethod.Percentage)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.PercentageGradingHasNoSeparateFinalEvaluationComponent"));

        foreach (var record in records)
        {
            if (request.RegularScore &&
                record.ExamStatus == GradeExamStatus.Normal &&
                sheet.RegularWeight > 0 && !record.RegularScore.HasValue)
                return ConflictProblem(SharedResourceText.Get("Grades.Messages.CourseworkRequired", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
            if (request.FinalScore &&
                record.ExamStatus == GradeExamStatus.Normal &&
                sheet.FinalWeight > 0 && !record.FinalScore.HasValue)
                return ConflictProblem(SharedResourceText.Get("Grades.Messages.FinalExamRequired", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
            foreach (var gradeItemId in gradeItemIds)
            {
                var gradeItem = sheet.Items.Single(item => item.Id == gradeItemId);
                var score = record.ItemScores.Single(item => item.GradeItemId == gradeItemId);
                if (record.ExamStatus == GradeExamStatus.Normal &&
                    gradeItem.Weight > 0 && !score.Score.HasValue)
                    return ConflictProblem(
                        SharedResourceText.Get("Grades.Messages.ItemGradeRequired", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent"), gradeItem.Name));
            }
            if (request.FinalEvaluation &&
                record.ExamStatus == GradeExamStatus.Normal &&
                !GradeCalculator.IsResultValid(sheet.EvaluationMethod, record.Result))
                return ConflictProblem(SharedResourceText.Get("Grades.Messages.FinalEvaluationRequired", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
        }

        var now = DateTime.UtcNow;
        var submittedBy = currentUserDataScope.Current.UserId;
        var added = 0;
        foreach (var record in records)
        {
            added += AddSubmission(record, GradeScoreComponentType.RegularScore,
                Guid.Empty, request.RegularScore, submittedBy, now);
            foreach (var gradeItemId in gradeItemIds)
                added += AddSubmission(record, GradeScoreComponentType.GradeItemScore,
                    gradeItemId, true, submittedBy, now);
            added += AddSubmission(record, GradeScoreComponentType.FinalScore,
                Guid.Empty, request.FinalScore, submittedBy, now);
            added += AddSubmission(record, GradeScoreComponentType.FinalEvaluation,
                Guid.Empty, request.FinalEvaluation, submittedBy, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { SubmittedRecordCount = records.Count, SubmittedComponentCount = added });
    }

    [HttpPost("sheets/{id:guid}/submit-records")]
    [Authorize(Roles = SheetUsers)]
    [ApprovalWindow("GradeSubmissionBatch")]
    public async Task<ActionResult> SubmitRecords(
        Guid id,
        GradeRecordBatchRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.SelectedStudentGradesCannotBeSubmittedInTheCurrentState"));

        var recordIds = request.RecordIds.Distinct().ToHashSet();
        if (recordIds.Count == 0 || recordIds.Count != request.RecordIds.Count)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.SelectDistinctStudentGradeRecords"));
        var records = sheet.Records.Where(record => recordIds.Contains(record.Id)).ToList();
        if (records.Count != recordIds.Count)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.SomeStudentRecordsDoNotBelongToThisGradeSheet"));
        if (records.Any(record => record.PublishedAt.HasValue))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.SelectedStudentsIncludePublishedGradesThatCannotBeResubmitted"));
        if (records.Any(record => record.ScoreSubmissions.Any(
                submission => submission.GradeSubmissionBatchId.HasValue)))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.ASelectedStudentSGradeBatchIsAlreadyUnderReviewOrPublished"));

        foreach (var record in records)
        {
            Recalculate(sheet, record);
            if (sheet.EvaluationMethod == GradeEvaluationMethod.Percentage &&
                record.ExamStatus == GradeExamStatus.Normal &&
                !record.TotalScore.HasValue)
                return ConflictProblem(SharedResourceText.Get("Grades.Messages.RequiredItemMissing", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
            if (sheet.EvaluationMethod != GradeEvaluationMethod.Percentage &&
                record.ExamStatus == GradeExamStatus.Normal &&
                !GradeCalculator.IsResultValid(sheet.EvaluationMethod, record.Result))
                return ConflictProblem(SharedResourceText.Get("Grades.Messages.FinalEvaluationMissing", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
        }

        var now = DateTime.UtcNow;
        var batch = new GradeSubmissionBatch
        {
            GradeSheetId = sheet.Id,
            Status = GradeSheetStatus.Submitted,
            SubmittedByUserId = currentUserDataScope.Current.UserId,
            SubmittedAt = now
        };
        db.GradeSubmissionBatches.Add(batch);
        foreach (var record in records)
        {
            db.GradeSubmissionBatchRecords.Add(new GradeSubmissionBatchRecord
            {
                GradeSubmissionBatchId = batch.Id,
                GradeRecordId = record.Id
            });
            AddSubmission(record, GradeScoreComponentType.RegularScore,
                Guid.Empty, true, batch.SubmittedByUserId, now, batch.Id);
            foreach (var gradeItem in sheet.Items)
                AddSubmission(record, GradeScoreComponentType.GradeItemScore,
                    gradeItem.Id, true, batch.SubmittedByUserId, now, batch.Id);
            AddSubmission(record, GradeScoreComponentType.FinalScore,
                Guid.Empty, true, batch.SubmittedByUserId, now, batch.Id);
            AddSubmission(record, GradeScoreComponentType.FinalEvaluation,
                Guid.Empty,
                sheet.EvaluationMethod != GradeEvaluationMethod.Percentage,
                batch.SubmittedByUserId,
                now,
                batch.Id);
        }
        await db.SaveChangesAsync(cancellationToken);

        await NotificationService.SendToRoleAsync(db,
            SystemRoles.CollegeAdmin,
            SharedResourceText.GetDefault("Notifications.Templates.Grades.BatchPending"),
            SharedResourceText.GetDefault("Notifications.Templates.Grades.BatchPendingDetail", sheet.TeachingTask!.Course!.Name, records.Count),
            sheet.TeachingTask.Course.CollegeId,
            $"/grades?sheetId={sheet.Id}",
            cancellationToken,
            NotificationCategory.Grade);
        return Ok(new { batch.Id, StudentCount = records.Count });
    }

    [HttpPost("submission-batches/{batchId:guid}/approve")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> ApproveSubmissionBatch(
        Guid batchId,
        CancellationToken cancellationToken)
    {
        var batch = await db.GradeSubmissionBatches
            .Include(x => x.GradeSheet)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .ThenInclude(x => x!.College)
            .FirstOrDefaultAsync(x => x.Id == batchId, cancellationToken);
        if (batch is null) return NotFound();
        if (!IsReviewer()) return Forbid();
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            batch.GradeSheet!.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.YouCanOnlyReviewGradeBatchesForYourCollegeSCourses"));
        if (batch.Status != GradeSheetStatus.Submitted)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyPartialGradeBatchesAwaitingReviewCanBeApproved"));

        batch.Status = GradeSheetStatus.Approved;
        batch.ReviewedAt = DateTime.UtcNow;
        batch.ReviewedByUserId = currentUserDataScope.Current.UserId;
        batch.ReviewComment = null;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeSubmissionBatch", ApprovalId = batch.Id, ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = batch.ReviewedAt.Value, Approved = true });
        await db.SaveChangesAsync(cancellationToken);
        await NotifyGradeTeachersAsync(
            batch.GradeSheet!.TeachingTaskId,
            "部分成绩审核通过",
            $"《{batch.GradeSheet.TeachingTask!.Course!.Name}》的部分学生成绩已通过学院审核，等待校级发布。",
            cancellationToken);
        return NoContent();
    }

    [HttpPost("submission-batches/{batchId:guid}/return")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> ReturnSubmissionBatch(
        Guid batchId,
        GradeReviewRequest request,
        CancellationToken cancellationToken)
    {
        var batch = await db.GradeSubmissionBatches
            .Include(x => x.GradeSheet)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .ThenInclude(x => x!.College)
            .FirstOrDefaultAsync(x => x.Id == batchId, cancellationToken);
        if (batch is null) return NotFound();
        if (!IsReviewer()) return Forbid();
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            batch.GradeSheet!.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.YouCanOnlyReviewGradeBatchesForYourCollegeSCourses"));
        if (batch.Status != GradeSheetStatus.Submitted)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyPartialGradeBatchesAwaitingReviewCanBeReturned"));
        if (string.IsNullOrWhiteSpace(request.Comment))
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.EnterRevisionCommentsWhenReturningGrades"));

        batch.Status = GradeSheetStatus.Returned;
        batch.ReviewedAt = DateTime.UtcNow;
        batch.ReviewedByUserId = currentUserDataScope.Current.UserId;
        batch.ReviewComment = request.Comment.Trim();
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeSubmissionBatch", ApprovalId = batch.Id, ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = batch.ReviewedAt.Value, Approved = false, Comment = batch.ReviewComment });
        await db.GradeScoreSubmissions
            .Where(x => x.GradeSubmissionBatchId == batchId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await NotifyGradeTeachersAsync(
            batch.GradeSheet!.TeachingTaskId,
            "部分成绩被退回",
            $"《{batch.GradeSheet.TeachingTask!.Course!.Name}》的部分学生成绩被退回：{batch.ReviewComment}",
            cancellationToken);
        return NoContent();
    }

    [HttpPost("submission-batches/{batchId:guid}/publish")]
    [Authorize(Roles = Publishers)]
    public async Task<ActionResult> PublishSubmissionBatch(
        Guid batchId,
        CancellationToken cancellationToken)
    {
        var batch = await db.GradeSubmissionBatches
            .Include(x => x.Records)
            .ThenInclude(x => x.GradeRecord)
            .ThenInclude(x => x!.Student)
            .Include(x => x.GradeSheet)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == batchId, cancellationToken);
        if (batch is null) return NotFound();
        if (!IsPublisher()) return Forbid();
        if (batch.Status != GradeSheetStatus.Approved)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyApprovedPartialGradeBatchesCanBePublished"));

        var now = DateTime.UtcNow;
        batch.Status = GradeSheetStatus.Published;
        batch.PublishedAt = now;
        foreach (var item in batch.Records)
            item.GradeRecord!.PublishedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        if (studentAcademicStatistics is not null)
            await studentAcademicStatistics.RefreshAsync(
                batch.Records.Select(item => item.GradeRecord!.StudentId).ToArray(),
                cancellationToken);

        var studentUserIds = batch.Records
            .Select(item => item.GradeRecord!.Student!.UserId)
            .Where(userId => userId.HasValue)
            .Select(userId => userId!.Value)
            .Distinct()
            .ToList();
        await NotificationService.SendToUserIdsAsync(db, studentUserIds,
            SharedResourceText.GetDefault("Notifications.Templates.Grades.Published"),
            SharedResourceText.GetDefault("Notifications.Templates.Grades.PublishedDetail", batch.GradeSheet!.TeachingTask!.Course!.Name),
            "/grades", cancellationToken, NotificationCategory.Grade);
        return NoContent();
    }

    [HttpPost("sheets/{id:guid}/import-experiment-scores")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> ImportExperimentScores(
        Guid id,
        ImportExperimentScoresRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();
        if (sheet.Status is not (
                GradeSheetStatus.Draft or
                GradeSheetStatus.Returned))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.LabGradesCannotBeImportedAfterSubmission"));

        var targetItem = sheet.Items.FirstOrDefault(x =>
            x.Id == request.GradeItemId);
        if (targetItem is null)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.SelectAValidComponentFromTheCurrentGradeSheet"));
        var aggregate = await ExperimentGradeAggregationService.CalculateAsync(
            db,
            sheet.TeachingTaskId,
            sheet.Records.Select(x => x.StudentId).ToArray(),
            cancellationToken);
        if (aggregate.PublishedProjectCount == 0)
            return ConflictProblem(
                SharedResourceText.Get("Grades.Errors.ThereAreNoPublishedLabProjectGradesToImportForThisTeachingTask"));

        var imported = 0;
        var missing = 0;
        var locked = 0;
        foreach (var record in sheet.Records)
        {
            if (HasSubmission(
                    record,
                    GradeScoreComponentType.GradeItemScore,
                    targetItem.Id))
            {
                locked++;
                continue;
            }
            var targetScore = record.ItemScores.First(x =>
                x.GradeItemId == targetItem.Id);
            targetScore.Score = aggregate.Scores[record.StudentId];
            if (targetScore.Score.HasValue) imported++;
            else missing++;
            Recalculate(sheet, record);
        }
        targetItem.SourceType = GradeItemSourceType.ExperimentSummary;
        targetItem.SourceSnapshotAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new
        {
            aggregate.PublishedProjectCount,
            aggregate.Projects,
            ImportedCount = imported,
            MissingCount = missing,
            LockedCount = locked,
            targetItem.SourceSnapshotAt
        });
    }

    [HttpPost("sheets/{id:guid}/submit")]
    [Authorize(Roles = SheetUsers)]
    [ApprovalWindow("GradeSheet")]
    public async Task<ActionResult> Submit(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyDraftOrReturnedGradeSheetsCanBeSubmitted"));
        if (sheet.Records.Count == 0)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheGradeSheetHasNoStudentRecords"));
        if (await db.GradeSubmissionBatches.AnyAsync(batch =>
                batch.GradeSheetId == id &&
                (batch.Status == GradeSheetStatus.Submitted ||
                 batch.Status == GradeSheetStatus.Approved),
                cancellationToken))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.SomeStudentGradeBatchesAreStillUnderReviewOrAwaitingPublicationCompleteThemBeforeSubmittingTheFullSheet"));

        // Final recalculation pass before submit
        foreach (var record in sheet.Records)
            Recalculate(sheet, record);

        if (sheet.EvaluationMethod == GradeEvaluationMethod.Percentage &&
            sheet.Records.Any(x =>
                x.ExamStatus == GradeExamStatus.Normal &&
                !x.TotalScore.HasValue))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.SomeStudentsAreMissingRequiredGradeComponentsCompleteThemBeforeSubmitting"), "grades.required_entries_missing");
        if (sheet.EvaluationMethod != GradeEvaluationMethod.Percentage &&
            sheet.Records.Any(x =>
                x.ExamStatus == GradeExamStatus.Normal &&
                !GradeCalculator.IsResultValid(sheet.EvaluationMethod, x.Result)))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.SomeStudentsLackAFinalEvaluationUseTheGradingToolOrSelectEachResultFirst"), "grades.required_entries_missing");
        sheet.Status = GradeSheetStatus.Submitted;
        sheet.SubmittedAt = DateTime.UtcNow;
        sheet.ReviewComment = null;
        await db.SaveChangesAsync(cancellationToken);

        // Notify college admins
        var courseName = sheet.TeachingTask!.Course!.Name;
        var collegeId = sheet.TeachingTask.Course.CollegeId;
        await NotificationService.SendToRoleAsync(db,
            SystemRoles.CollegeAdmin,
            SharedResourceText.GetDefault("Notifications.Templates.Grades.Pending"),
            SharedResourceText.GetDefault("Notifications.Templates.Grades.PendingDetail", courseName),
            collegeId,
            $"/grades?sheetId={sheet.Id}",
            cancellationToken,
            NotificationCategory.Grade);
        return NoContent();
    }

    [HttpPost("sheets/{id:guid}/apply-evaluation-tool")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> ApplyEvaluationTool(
        Guid id,
        GradeEvaluationToolRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheGradingToolIsOnlyAvailableForDraftOrReturnedGradeSheets"));
        if (sheet.EvaluationMethod == GradeEvaluationMethod.Percentage)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.PercentageGradingDoesNotRequireTheGradingTool"));
        if (request.PassScore is < 0 or > 100 ||
            request.AMinimum is < 0 or > 100 ||
            request.BMinimum is < 0 or > 100 ||
            request.CMinimum is < 0 or > 100 ||
            request.DMinimum is < 0 or > 100)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.GradeThresholdsMustBeBetween0And100"));
        if (sheet.EvaluationMethod == GradeEvaluationMethod.LetterGrade &&
            !(request.AMinimum > request.BMinimum &&
              request.BMinimum > request.CMinimum &&
              request.CMinimum > request.DMinimum))
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.ABCDEThresholdsMustSatisfyABCD"));

        var updated = 0;
        foreach (var record in sheet.Records)
        {
            if (HasSubmission(record, GradeScoreComponentType.FinalEvaluation))
                continue;
            Recalculate(sheet, record);
            if (record.ExamStatus is not (GradeExamStatus.Normal or GradeExamStatus.Deferred or GradeExamStatus.Makeup) ||
                record.TotalScore is not decimal score)
                continue;
            record.Result = sheet.EvaluationMethod == GradeEvaluationMethod.PassFail
                ? score >= request.PassScore ? GradeResult.Pass : GradeResult.Fail
                : score >= request.AMinimum ? GradeResult.A
                : score >= request.BMinimum ? GradeResult.B
                : score >= request.CMinimum ? GradeResult.C
                : score >= request.DMinimum ? GradeResult.D
                : GradeResult.E;
            Recalculate(sheet, record);
            updated++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { Updated = updated });
    }

    [HttpPost("sheets/{id:guid}/approve")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Approve(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await db.GradeSheets
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .ThenInclude(x => x!.College)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!IsReviewer()) return Forbid();

        // College-specific check: CollegeAdmin must belong to the course's college
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            sheet.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return ConflictProblem(SharedResourceText.Get("Grades.Messages.CollegeScopeOnly", sheet.TeachingTask.Course.College!.Name));

        if (sheet.Status != GradeSheetStatus.Submitted)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyGradeSheetsAwaitingReviewCanBeApproved"));
        sheet.Status = GradeSheetStatus.Approved;
        sheet.ReviewedAt = DateTime.UtcNow;
        sheet.ReviewedByUserId = currentUserDataScope.Current.UserId;
        sheet.ReviewComment = null;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeSheet", ApprovalId = sheet.Id, ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = sheet.ReviewedAt.Value, Approved = true });
        await db.SaveChangesAsync(cancellationToken);

        // Notify teachers
        var teacherUserIds = await db.TeachingTaskTeachers
            .Where(x => x.TeachingTaskId == sheet.TeachingTaskId)
            .Select(x => x.Teacher!.UserId)
            .Where(id => id != null)
            .Select(id => id!.Value)
            .ToListAsync(cancellationToken);
        await NotificationService.SendToUserIdsAsync(db, teacherUserIds,
            SharedResourceText.GetDefault("Notifications.Templates.Grades.Approved"),
            SharedResourceText.GetDefault("Notifications.Templates.Grades.ApprovedDetail", sheet.TeachingTask!.Course!.Name),
            "/grades", cancellationToken, NotificationCategory.Grade);
        return NoContent();
    }

    [HttpPost("sheets/{id:guid}/return")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Return(
        Guid id,
        GradeReviewRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await db.GradeSheets
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .ThenInclude(x => x!.College)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!IsReviewer()) return Forbid();

        // College-specific check
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            sheet.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return ConflictProblem(SharedResourceText.Get("Grades.Messages.CollegeScopeOnly", sheet.TeachingTask.Course.College!.Name));

        if (sheet.Status != GradeSheetStatus.Submitted)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyGradeSheetsAwaitingReviewCanBeReturned"));
        if (string.IsNullOrWhiteSpace(request.Comment))
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.EnterRevisionCommentsWhenReturningGrades"));
        sheet.Status = GradeSheetStatus.Returned;
        sheet.ReviewedAt = DateTime.UtcNow;
        sheet.ReviewedByUserId = currentUserDataScope.Current.UserId;
        sheet.ReviewComment = request.Comment.Trim();
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeSheet", ApprovalId = sheet.Id, ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = sheet.ReviewedAt.Value, Approved = false, Comment = sheet.ReviewComment });
        await db.GradeScoreSubmissions
            .Where(x => x.GradeRecord!.GradeSheetId == id &&
                        x.GradeSubmissionBatchId == null)
            .ExecuteDeleteAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var teacherUserIds = await db.TeachingTaskTeachers
            .Where(x => x.TeachingTaskId == sheet.TeachingTaskId)
            .Select(x => x.Teacher!.UserId)
            .Where(id => id != null)
            .Select(id => id!.Value)
            .ToListAsync(cancellationToken);
        await NotificationService.SendToUserIdsAsync(db, teacherUserIds,
            SharedResourceText.GetDefault("Notifications.Templates.Grades.Returned"),
            SharedResourceText.GetDefault("Notifications.Templates.Grades.ReturnedDetail", sheet.TeachingTask!.Course!.Name, sheet.ReviewComment),
            "/grades", cancellationToken, NotificationCategory.Grade);
        return NoContent();
    }

    [HttpPost("sheets/{id:guid}/publish")]
    [Authorize(Roles = Publishers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.Records)
            .FirstOrDefaultAsync(
            x => x.Id == id,
            cancellationToken);
        if (sheet is null) return NotFound();
        if (!IsPublisher()) return Forbid();
        if (sheet.Status != GradeSheetStatus.Approved)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.OnlyApprovedGradeSheetsCanBePublished"));

        // Students already released through an earlier partial batch must not
        // receive a duplicate publication notification when the class finishes.
        var studentUserIds = await db.GradeRecords
            .Where(x => x.GradeSheetId == sheet.Id && x.PublishedAt == null)
            .Select(x => x.Student!.UserId)
            .Where(id => id != null)
            .Select(id => id!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        sheet.Status = GradeSheetStatus.Published;
        sheet.PublishedAt = DateTime.UtcNow;
        foreach (var record in sheet.Records)
            record.PublishedAt ??= sheet.PublishedAt;
        await db.SaveChangesAsync(cancellationToken);

        await NotificationService.SendToUserIdsAsync(db, studentUserIds,
            SharedResourceText.GetDefault("Notifications.Templates.Grades.Published"),
            SharedResourceText.GetDefault("Notifications.Templates.Grades.PublishedDetail", sheet.TeachingTask!.Course!.Name),
            "/grades", cancellationToken, NotificationCategory.Grade);
        return NoContent();
    }

    [HttpGet("sheets/{id:guid}/export.xlsx")]
    [Authorize(Roles = ExportUsers)]
    public async Task<IActionResult> ExportSheet(
        Guid id,
        CancellationToken cancellationToken,
        bool columnsOnly = false,
        string? columns = null,
        string? format = null)
    {
        var sheet = await AccessibleSheets().AsNoTracking()
            .Where(sheet => sheet.Id == id)
            .Select(sheet => new
            {
                TermName = sheet.TeachingTask!.AcademicTerm!.Name,
                CollegeName = sheet.TeachingTask.Course!.College!.Name,
                CourseCode = sheet.TeachingTask.Course.Code,
                CourseName = sheet.TeachingTask.Course.Name,
                sheet.TeachingTask.TaskNumber,
                Items = sheet.Items.OrderBy(item => item.SortOrder).ThenBy(item => item.Id)
                    .Select(item => new { item.Id, item.Name }).ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (sheet is null) return NotFound();

        var headers = TabularExport.LocalizeHeaders(
            "Term", "OfferingCollege", "CourseCode", "CourseName", "TeachingClass", "StudentNumber", "Name", "AdministrativeClass", "RegularScore").ToList();
        headers.AddRange(sheet.Items.Select(item => item.Name));
        headers.AddRange(TabularExport.LocalizeHeaders(
            "FinalScore", "OverallGrade", "GradePoint", "FinalEvaluation", "ExamStatus", "PublishedAtUtc", "Notes"));
        if (columnsOnly) return Ok(headers);

        var records = await db.GradeRecords.AsNoTracking()
            .Where(record => record.GradeSheetId == id)
            .OrderBy(record => record.Student!.StudentNumber)
            .Select(record => new
            {
                record.Student!.StudentNumber,
                record.Student.Name,
                ClassName = record.Student.AdministrativeClass!.Name,
                record.RegularScore,
                ItemScores = record.ItemScores.Select(score => new { score.GradeItemId, score.Score }).ToList(),
                record.FinalScore,
                record.TotalScore,
                record.GradePoint,
                record.Result,
                record.ExamStatus,
                PublishedAt = record.PublishedAt ?? record.GradeSheet!.PublishedAt,
                record.Notes
            })
            .ToListAsync(cancellationToken);
        var rows = records.Select(record =>
        {
            var values = new List<object?>
            {
                sheet.TermName, sheet.CollegeName, sheet.CourseCode, sheet.CourseName, sheet.TaskNumber,
                record.StudentNumber, record.Name, record.ClassName, record.RegularScore
            };
            var scores = record.ItemScores.ToDictionary(score => score.GradeItemId, score => score.Score);
            values.AddRange(sheet.Items.Select(item => (object?)scores.GetValueOrDefault(item.Id)));
            values.AddRange([
                record.FinalScore, record.TotalScore, record.GradePoint, GradeResultName(record.Result),
                GradeExamStatusName(record.ExamStatus), record.PublishedAt, record.Notes
            ]);
            return (IReadOnlyList<object?>)values;
        }).ToList();
        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.CourseGrades"), headers.ToArray(), rows, columns, format);
    }

    [HttpGet("sheets/{id:guid}/template")]
    [Authorize(Roles = SheetUsers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadTemplate(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.Items.OrderBy(i => i.SortOrder))
            .Include(x => x.Records.OrderBy(r => r.Student!.StudentNumber))
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .ThenInclude(x => x!.AdministrativeClass)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();

        var itemNames = sheet.Items.Select(i => i.Name).ToList();
        var headers = new List<string> { "学号", "姓名", "班级", "平时成绩" };
        headers.AddRange(itemNames);
        headers.AddRange(["期末成绩", "总分（自动计算）", "最终评价", "考试状态", "备注"]);

        var rows = sheet.Records.Select(record =>
        {
            var values = new List<object?>
            {
                record.Student!.StudentNumber,
                record.Student.Name,
                record.Student.AdministrativeClass!.Name,
                record.RegularScore
            };
            foreach (var item in sheet.Items)
            {
                var score = record.ItemScores
                    .FirstOrDefault(s => s.GradeItemId == item.Id)?.Score;
                values.Add(score);
            }
            values.Add(record.FinalScore);
            values.Add(record.ExamStatus == GradeExamStatus.Makeup ? record.TotalScore : null);
            values.Add(GradeResultName(record.Result));
            values.Add(GradeExamStatusName(record.ExamStatus));
            values.Add(record.Notes);
            return (IReadOnlyList<object?>)values;
        }).ToList();

        var instructions = new List<string>
        {
            "请勿修改第一行列名；学号、姓名、班级列请勿修改，用于匹配学生。",
            "成绩列填写 0—100 的数值，留空表示暂未录入。",
            "总分列用于预览加权成绩或查看已有补考总分，上传时系统不会采用该列结果。",
            sheet.EvaluationMethod == GradeEvaluationMethod.PassFail
                ? "最终评价填写合格或不合格；也可以导入分数后在系统中使用定级工具。"
                : sheet.EvaluationMethod == GradeEvaluationMethod.LetterGrade
                    ? "最终评价填写 A、B、C、D 或 E，其中 E 为不通过；也可以导入分数后在系统中使用定级工具。"
                    : "百分制无需填写最终评价。",
            "考试状态填写：正常、缺考、缓考或免修，留空默认为正常。",
            "补考和取消考试资格的记录仅供查看，导入时跳过这些学生。",
            "来自实验成绩汇总的分项请保留原值或留空，系统会保留已同步的分数。",
            $"本成绩单共 {sheet.Items.Count} 个分项：{string.Join("、", itemNames)}。",
            "导入后会自动重新计算总评成绩和绩点。"
        };

        var regularColumn = 4;
        var itemColumns = Enumerable.Range(5, sheet.Items.Count).ToArray();
        var finalColumn = regularColumn + itemColumns.Length + 1;
        var totalColumn = finalColumn + 1;
        var statusColumn = totalColumn + 2;
        var weightedColumns = new List<(int Column, decimal Weight)> { (regularColumn, sheet.RegularWeight) };
        weightedColumns.AddRange(sheet.Items.Select((item, index) =>
            (itemColumns[index], item.Weight)));
        weightedColumns.Add((finalColumn, sheet.FinalWeight));
        var requiredColumns = weightedColumns.Where(x => x.Weight > 0).ToArray();
        var scoreColumns = weightedColumns.Select(x => x.Column)
            .Append(totalColumn)
            .ToArray();

        var bytes = ExcelWorkbookHelper.Create(
            "成绩导入", headers, rows, instructions,
            (worksheet, rowNumber) =>
            {
                var componentReferences = requiredColumns
                    .Select(x => $"{ColumnLetter(x.Column)}{rowNumber}")
                    .ToArray();
                var weightedExpression = string.Join("+", requiredColumns.Select(x =>
                    $"{ColumnLetter(x.Column)}{rowNumber}*{x.Weight.ToString("G29", CultureInfo.InvariantCulture)}/100"));
                var statusReference = $"{ColumnLetter(statusColumn)}{rowNumber}";
                var formula =
                    $"=IF(OR({statusReference}=\"缺考\",{statusReference}=\"免修\",{statusReference}=\"取消考试资格\"),\"\",IF(COUNT({string.Join(",", componentReferences)})={requiredColumns.Length},ROUND({weightedExpression},1),\"\"))";
                var cell = worksheet.Cell(rowNumber, totalColumn);
                if (worksheet.Cell(rowNumber, statusColumn).GetString() != "补考")
                    cell.FormulaA1 = formula;
                cell.Style.NumberFormat.Format = "0.0";
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#E8F1FB");

                foreach (var scoreColumn in scoreColumns)
                {
                    var conditionalFormat = worksheet
                        .Range(rowNumber, scoreColumn, rowNumber, scoreColumn)
                        .AddConditionalFormat();
                    var failingScoreFormat = conditionalFormat.WhenLessThan(60);
                    failingScoreFormat.Fill.BackgroundColor =
                        ClosedXML.Excel.XLColor.FromHtml("#FDECEC");
                    failingScoreFormat.Font.FontColor =
                        ClosedXML.Excel.XLColor.FromHtml("#B42318");
                }
            }, validateTemplate: true,
            evaluationOptions: sheet.EvaluationMethod == GradeEvaluationMethod.PassFail
                ? ["合格", "不合格"]
                : sheet.EvaluationMethod == GradeEvaluationMethod.LetterGrade
                    ? ["A", "B", "C", "D", "E"] : null);
        var taskName = sheet.TeachingTask!.Name;
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Template("成绩", ".xlsx", taskName));
    }

    [HttpPost("sheets/{id:guid}/import")]
    [Authorize(Roles = SheetUsers)]
    [TrackExcelImport("grades", "sheet", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> ImportGrades(
        Guid id,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var sheet = await AccessibleSheets()
            .Include(x => x.Items.OrderBy(i => i.SortOrder))
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .ThenInclude(x => x!.AdministrativeClass)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return NotFound();
        if (!CanEditScores(sheet.TeachingTask!)) return Forbid();
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.GradesCanOnlyBeImportedIntoDraftOrReturnedGradeSheets"));
        var itemNames = sheet.Items.Select(i => i.Name).ToList();
        var headers = new List<string> { "学号", "姓名", "班级", "平时成绩" };
        headers.AddRange(itemNames);
        headers.AddRange(["期末成绩", "总分（自动计算）", "最终评价", "考试状态", "备注"]);

        IReadOnlyList<ExcelRow> rows;
        try
        {
            rows = await ExcelWorkbookHelper.ReadAsync(
                file,
                headers.Where(x => x is not ("总分（自动计算）" or "最终评价")).ToArray(),
                cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            return ValidationProblem(exception.Message);
        }

        if (rows.Count == 0)
            return ValidationProblem(SharedResourceText.Get("Grades.Errors.TheExcelFileContainsNoGradesToImport"));

        var studentMap = sheet.Records.ToDictionary(
            x => x.Student!.StudentNumber,
            StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var firstRowsByStudent = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var updated = 0;

        foreach (var row in rows)
        {
            var studentNumber = row["学号"]?.Trim();
            if (string.IsNullOrWhiteSpace(studentNumber))
            {
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.StudentNumberRequired", row.RowNumber));
                continue;
            }
            if (!studentMap.TryGetValue(studentNumber, out var record))
            {
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.StudentNotOnSheet", row.RowNumber, studentNumber));
                continue;
            }
            if (!firstRowsByStudent.TryAdd(studentNumber, row.RowNumber))
            {
                var firstRow = firstRowsByStudent[studentNumber];
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.DuplicateStudent", row.RowNumber, studentNumber, firstRow));
                continue;
            }
            var examStatusText = row["考试状态"];
            if (record.ExamStatus == GradeExamStatus.Disqualified)
            {
                if (examStatusText != "取消考试资格")
                    errors.Add(SharedResourceText.Get("Grades.Messages.Import.StudentDisqualified", row.RowNumber));
                continue;
            }
            if (record.ExamStatus == GradeExamStatus.Makeup || examStatusText == "补考")
            {
                if (record.ExamStatus != GradeExamStatus.Makeup || examStatusText != "补考")
                    errors.Add(SharedResourceText.Get("Grades.Messages.Import.ManageMakeupInMakeupExams", row.RowNumber));
                continue;
            }

            var errorCountBeforeRow = errors.Count;
            var regularScore = ParseOptionalDecimal(row, "平时成绩", 0, 100, errors);
            var finalScore = ParseOptionalDecimal(row, "期末成绩", 0, 100, errors);

            var currentItemScores = record.ItemScores.ToDictionary(score => score.GradeItemId);
            var itemScores = new List<(GradeItemScore Existing, decimal? Score)>();
            foreach (var item in sheet.Items)
            {
                var score = ParseOptionalDecimal(row, item.Name, 0, 100, errors);
                currentItemScores.TryGetValue(item.Id, out var existing);
                if (item.SourceType == GradeItemSourceType.ExperimentSummary)
                {
                    if (score.HasValue && score != existing?.Score)
                        errors.Add(SharedResourceText.Get("Grades.Messages.Import.LabSnapshotPreserveValue", row.RowNumber, item.Name));
                    continue;
                }
                if (existing is not null) itemScores.Add((existing, score));
            }

            var examStatus = examStatusText switch
            {
                "" or "正常" => (GradeExamStatus?)GradeExamStatus.Normal,
                "缺考" => GradeExamStatus.Absent,
                "缓考" => GradeExamStatus.Deferred,
                "免修" => GradeExamStatus.Exempt,
                _ => null
            };
            if (examStatus is null)
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.InvalidExamStatus", row.RowNumber, examStatusText));

            var result = ParseGradeResult(
                row["最终评价"], sheet.EvaluationMethod, row.RowNumber, errors);
            if (examStatus is null || errors.Count != errorCountBeforeRow) continue;
            var notes = Normalize(row["备注"]);

            if ((HasSubmission(record, GradeScoreComponentType.RegularScore) &&
                 record.RegularScore != regularScore) ||
                (HasSubmission(record, GradeScoreComponentType.FinalScore) &&
                 record.FinalScore != finalScore) ||
                (HasSubmission(record, GradeScoreComponentType.FinalEvaluation) &&
                 record.Result != result) ||
                (record.ScoreSubmissions.Count != 0 && record.ExamStatus != examStatus) ||
                (record.ScoreSubmissions.Any(submission =>
                    submission.GradeSubmissionBatchId.HasValue) && record.Notes != notes) ||
                itemScores.Any(itemScore =>
                    HasSubmission(
                        record,
                        GradeScoreComponentType.GradeItemScore,
                        itemScore.Existing.GradeItemId) &&
                    itemScore.Existing.Score != itemScore.Score))
            {
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.CannotOverwritePublished", row.RowNumber));
                continue;
            }

            record.RegularScore = regularScore;
            record.FinalScore = finalScore;
            record.ExamStatus = examStatus.Value;
            record.Result = result;
            record.Notes = notes;

            foreach (var (existing, score) in itemScores)
                existing.Score = score;

            Recalculate(sheet, record);
            updated++;
        }

        if (errors.Count > 0)
            return ImportValidationProblem(errors);

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { updated, total = rows.Count });
    }

    [HttpGet("student/transcript")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetStudentTranscript(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new
            {
                x.Id,
                x.StudentNumber,
                x.Name,
                ClassName = x.AdministrativeClass!.Name,
                MajorName = x.AdministrativeClass.Major!.Name
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"));

        var source = db.GradeRecords.AsNoTracking()
            .Where(x =>
                x.StudentId == student.Id &&
                (x.PublishedAt != null ||
                 x.GradeSheet!.Status == GradeSheetStatus.Published));
        if (academicTermId.HasValue)
            source = source.Where(x =>
                x.GradeSheet!.TeachingTask!.AcademicTermId == academicTermId);
        var records = await source
            .OrderByDescending(x => x.GradeSheet!.TeachingTask!.AcademicTerm!.StartDate)
            .ThenBy(x => x.GradeSheet!.TeachingTask!.Course!.Code)
            .Select(x => new
            {
                x.Id,
                GradeSheetId = x.GradeSheetId,
                AcademicTermId = x.GradeSheet!.TeachingTask!.AcademicTermId,
                TermName = x.GradeSheet.TeachingTask.AcademicTerm!.Name,
                x.GradeSheet.TeachingTaskId,
                x.GradeSheet.TeachingTask.TaskNumber,
                CourseCode = x.GradeSheet.TeachingTask.Course!.Code,
                CourseName = x.GradeSheet.TeachingTask.Course.Name,
                x.GradeSheet.TeachingTask.Course.Credits,
                x.RegularScore,
                x.GradeSheet.RegularWeight,
                ItemScores = x.ItemScores
                    .OrderBy(itemScore => itemScore.GradeItem!.SortOrder)
                    .Select(itemScore => new
                    {
                        itemScore.GradeItem!.Name,
                        itemScore.GradeItem!.Weight,
                        itemScore.Score
                    }),
                x.FinalScore,
                x.GradeSheet.FinalWeight,
                x.TotalScore,
                x.GradePoint,
                x.GradeSheet.EvaluationMethod,
                x.Result,
                x.IsPassed,
                x.ExamStatus,
                PublishedAt = x.PublishedAt ?? x.GradeSheet.PublishedAt
            })
            .ToListAsync(cancellationToken);
        return Ok(new { Student = student, Records = records });
    }

    /// <summary>
    /// Returns the student's all-term academic metrics and the corresponding
    /// rankings within their current administrative class, major and college.
    /// Only formally published course grades participate in this calculation.
    /// </summary>
    [HttpGet("student/academic-overview")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetStudentAcademicOverview(
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new StudentAcademicScope(
                x.Id,
                x.AdministrativeClassId,
                x.AdministrativeClass!.MajorId,
                x.AdministrativeClass.Major!.CollegeId))
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null)
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"));

        var overview = await (cache ?? NoOpAppCache.Instance).GetOrCreateAsync(
            AppCacheKeys.StudentAcademicOverview(student.Id),
            token => BuildStudentAcademicOverviewAsync(student, token),
            AppCacheProfile.Analytics,
            [AppCacheTags.StudentAcademicStatistics],
            cancellationToken);
        return Ok(overview);
    }

    private async Task<StudentAcademicOverviewResponse> BuildStudentAcademicOverviewAsync(
        StudentAcademicScope student,
        CancellationToken cancellationToken)
    {
        var summary = await db.StudentAcademicStatistics.AsNoTracking()
            .FirstOrDefaultAsync(x => x.StudentId == student.Id, cancellationToken);
        var students = await db.StudentAcademicStatistics.AsNoTracking()
            .Select(x => new StudentAcademicAggregate(
                x.StudentId,
                x.Student!.AdministrativeClassId,
                x.Student.AdministrativeClass!.MajorId,
                x.Student.AdministrativeClass.Major!.CollegeId,
                x.CourseCount,
                x.Gpa,
                x.WeightedAverageScore,
                x.AverageScore))
            .ToListAsync(cancellationToken);
        var current = summary is null
            ? StudentAcademicAggregate.Empty(
                student.Id,
                student.AdministrativeClassId,
                student.MajorId,
                student.CollegeId)
            : new StudentAcademicAggregate(
                student.Id,
                student.AdministrativeClassId,
                student.MajorId,
                student.CollegeId,
                summary.CourseCount,
                summary.Gpa,
                summary.WeightedAverageScore,
                summary.AverageScore);
        var termTrend = await db.StudentAcademicTermStatistics.AsNoTracking()
            .Where(x => x.StudentId == student.Id)
            .OrderBy(x => x.AcademicTerm!.StartDate)
            .Select(x => new StudentTermAcademicTrend(
                x.AcademicTermId,
                x.AcademicTerm!.Name,
                x.CourseCount,
                x.Gpa,
                x.WeightedAverageScore,
                x.AverageScore))
            .ToListAsync(cancellationToken);

        return new StudentAcademicOverviewResponse(
            summary is null,
            current.CourseCount,
            summary?.CalculatedAt,
            termTrend,
            new StudentAcademicMetrics(
                AcademicMetric.Create(current.Gpa, students, x => x.Gpa, current),
                AcademicMetric.Create(
                    current.WeightedAverageScore,
                    students,
                    x => x.WeightedAverageScore,
                    current),
                AcademicMetric.Create(
                    current.AverageScore,
                    students,
                    x => x.AverageScore,
                    current)));
    }

    [HttpGet("sheets/{id:guid}/statistics")]
    [Authorize(Roles = StatisticsUsers)]
    public async Task<ActionResult> GetCourseStatistics(
        Guid id,
        CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var sheet = await db.GradeSheets.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.Status,
                x.TeachingTask!.CourseId,
                x.TeachingTask.AcademicTermId,
                CourseName = x.TeachingTask.Course!.Name,
                CourseCode = x.TeachingTask.Course.Code,
                TermName = x.TeachingTask.AcademicTerm!.Name
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheet is null) return NotFound();

        Guid? classId = null;
        Guid? majorId = null;
        Guid? collegeId = null;
        var visibleClasses = new List<(Guid Id, string Name)>();
        if (scope.Scope == DataScope.College)
        {
            collegeId = scope.RestrictedCollegeId;
            if (collegeId == Guid.Empty || !scope.CanAccessCollege(
                    await db.Courses.Where(x => x.Id == sheet.CourseId)
                        .Select(x => x.CollegeId).FirstAsync(cancellationToken)))
                return Forbid();
        }
        else if (scope.Scope == DataScope.Class && scope.IsInRole(SystemRoles.Counselor))
        {
            var allowedClassIds = await db.AdministrativeClasses.AsNoTracking()
                .Where(x => x.CounselorUserId == scope.UserId)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            if (allowedClassIds.Count == 0) return Forbid();
            var visibleClassRows = await db.GradeRecords.AsNoTracking()
                .Where(x => x.GradeSheetId == id &&
                            allowedClassIds.Contains(x.Student!.AdministrativeClassId))
                .Select(x => new
                {
                    Id = x.Student!.AdministrativeClassId,
                    x.Student.AdministrativeClass!.Name
                })
                .Distinct()
                .OrderBy(x => x.Name)
                .ToListAsync(cancellationToken);
            if (visibleClassRows.Count == 0) return Forbid();
            visibleClasses.AddRange(visibleClassRows.Select(x => (x.Id, x.Name)));
            // A counselor sees their classes plus the matching major/college
            // benchmarks, never an unrelated class-level statistic.
            classId = visibleClassRows.First().Id;
            majorId = await db.AdministrativeClasses.Where(x => x.Id == classId)
                .Select(x => x.MajorId).FirstAsync(cancellationToken);
            collegeId = await db.Majors.Where(x => x.Id == majorId)
                .Select(x => x.CollegeId).FirstAsync(cancellationToken);
        }
        else if (scope.IsInRole(SystemRoles.Student))
        {
            var student = await db.GradeRecords.AsNoTracking()
                .Where(x => x.GradeSheetId == id &&
                            x.Student!.UserId == scope.UserId &&
                            (x.PublishedAt != null ||
                             x.GradeSheet!.Status == GradeSheetStatus.Published))
                .Select(x => new
                {
                    x.Student!.AdministrativeClassId,
                    ClassName = x.Student.AdministrativeClass!.Name,
                    MajorId = x.Student.AdministrativeClass!.MajorId,
                    CollegeId = x.Student.AdministrativeClass.Major!.CollegeId
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (student is null) return Forbid();
            classId = student.AdministrativeClassId;
            visibleClasses.Add((student.AdministrativeClassId, student.ClassName));
            majorId = student.MajorId;
            collegeId = student.CollegeId;
        }

        var cacheKey = AppCacheKeys.CourseGradeStatistics(id);
        var statistics = await (cache ?? NoOpAppCache.Instance).GetOrCreateAsync(cacheKey, async token =>
        {
            var source = db.CourseGradeStatistics.AsNoTracking()
                .Where(x => x.CourseId == sheet.CourseId &&
                            x.AcademicTermId == sheet.AcademicTermId);
            return await source.Select(x => new
            {
                x.Scope,
                x.ScopeEntityId,
                x.StudentCount,
                x.PassedCount,
                x.Below60Count,
                x.From60To69Count,
                x.From70To79Count,
                x.From80To89Count,
                x.From90To100Count,
                x.HighestScore,
                x.AverageScore,
                x.LowestScore,
                x.PassRate,
                x.CalculatedAt
            }).ToListAsync(token);
        }, AppCacheProfile.Analytics,
        [AppCacheTags.CourseGradeStatistics], cancellationToken);

        object? Find(CourseGradeStatisticScope statisticScope, Guid? entityId)
        {
            var item = statistics.FirstOrDefault(x => x.Scope == statisticScope &&
                x.ScopeEntityId == entityId);
            return item is null ? null : new
            {
                item.Scope,
                item.ScopeEntityId,
                item.StudentCount,
                item.PassedCount,
                item.HighestScore,
                item.AverageScore,
                item.LowestScore,
                item.PassRate,
                item.CalculatedAt,
                Distribution = new[]
                {
                    new { Range = "0–59", Count = item.Below60Count },
                    new { Range = "60–69", Count = item.From60To69Count },
                    new { Range = "70–79", Count = item.From70To79Count },
                    new { Range = "80–89", Count = item.From80To89Count },
                    new { Range = "90–100", Count = item.From90To100Count }
                }
            };
        }
        return Ok(new
        {
            sheet.CourseName,
            sheet.CourseCode,
            sheet.TermName,
            IsRefreshing = !statistics.Any(),
            Class = classId.HasValue ? Find(CourseGradeStatisticScope.AdministrativeClass, classId) : null,
            Classes = visibleClasses.Select(item => new
            {
                ClassId = item.Id,
                ClassName = item.Name,
                Statistics = Find(CourseGradeStatisticScope.AdministrativeClass, item.Id)
            }).Where(item => item.Statistics is not null).ToArray(),
            Major = majorId.HasValue ? Find(CourseGradeStatisticScope.Major, majorId) : null,
            College = collegeId.HasValue ? Find(CourseGradeStatisticScope.College, collegeId) : null,
            University = scope.Scope == DataScope.All || scope.IsInRole(SystemRoles.Student)
                ? Find(CourseGradeStatisticScope.University, null) : null
        });
    }

    private IQueryable<TeachingTask> AccessibleTasks()
    {
        var source = db.TeachingTasks.AsQueryable();
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x => x.Course!.CollegeId == scope.RestrictedCollegeId);
        if (scope.IsInRole(SystemRoles.Counselor))
        {
            return source.Where(task =>
                task.Classes.Any(item =>
                    item.AdministrativeClass!.CounselorUserId == scope.UserId) ||
                db.CourseEnrollments.Any(enrollment =>
                    enrollment.CourseSelectionOffering!.TeachingTaskId == task.Id &&
                    enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                    enrollment.Student!.AdministrativeClass!.CounselorUserId == scope.UserId));
        }
        if (scope.IsInRole(SystemRoles.Teacher))
            return source.Where(x =>
                x.Teachers.Any(item => item.Teacher!.UserId == scope.UserId));
        return source.Where(_ => false);
    }

    private IQueryable<GradeSheet> AccessibleSheets() =>
        db.GradeSheets.Where(x => AccessibleTasks().Any(task =>
            task.Id == x.TeachingTaskId));

    private bool CanInitialize(TeachingTask task) =>
        currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.CollegeAdmin) ||
        IsAssignedTeacher(task);

    private bool CanEditScores(TeachingTask task) =>
        currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        IsAssignedTeacher(task);

    private bool IsAssignedTeacher(TeachingTask task) =>
        task.Teachers.Any(x =>
            x.Teacher?.UserId == currentUserDataScope.Current.UserId);

    private bool IsReviewer() =>
        currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.CollegeAdmin);

    private bool IsPublisher() =>
        currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin);

    private static void Recalculate(GradeSheet sheet, GradeRecord record)
    {
        record.TotalScore = GradeCalculator.CalculateTotal(
            record.RegularScore,
            record.FinalScore,
            record.ItemScores.ToList(),
            sheet.RegularWeight,
            sheet.FinalWeight,
            sheet.Items.ToList(),
            record.ExamStatus);
        if (record.ExamStatus is not (GradeExamStatus.Normal or GradeExamStatus.Deferred or GradeExamStatus.Makeup))
            record.Result = null;
        record.IsPassed = GradeCalculator.CalculatePassed(
            sheet.EvaluationMethod, record.TotalScore, record.Result);
        record.GradePoint = GradeCalculator.CalculateGradePoint(
            sheet.EvaluationMethod, record.TotalScore, record.Result);
    }

    private static bool ValidScore(decimal? score) =>
        !score.HasValue || score.Value is >= 0 and <= 100;

    private static bool HasSubmission(
        GradeRecord record,
        GradeScoreComponentType componentType,
        Guid gradeItemId = default) =>
        record.ScoreSubmissions.Any(submission =>
            submission.ComponentType == componentType &&
            submission.GradeItemId == gradeItemId);

    private int AddSubmission(
        GradeRecord record,
        GradeScoreComponentType componentType,
        Guid gradeItemId,
        bool selected,
        Guid submittedByUserId,
        DateTime submittedAt,
        Guid? gradeSubmissionBatchId = null)
    {
        if (!selected) return 0;
        var existing = record.ScoreSubmissions.FirstOrDefault(submission =>
            submission.ComponentType == componentType &&
            submission.GradeItemId == gradeItemId);
        if (existing is not null)
        {
            if (gradeSubmissionBatchId.HasValue &&
                !existing.GradeSubmissionBatchId.HasValue)
                existing.GradeSubmissionBatchId = gradeSubmissionBatchId;
            return 0;
        }
        var submission = new GradeScoreSubmission
        {
            GradeRecordId = record.Id,
            ComponentType = componentType,
            GradeItemId = gradeItemId,
            SubmittedByUserId = submittedByUserId,
            SubmittedAt = submittedAt,
            GradeSubmissionBatchId = gradeSubmissionBatchId
        };
        record.ScoreSubmissions.Add(submission);
        db.GradeScoreSubmissions.Add(submission);
        return 1;
    }

    private async Task NotifyGradeTeachersAsync(
        Guid teachingTaskId,
        string title,
        string content,
        CancellationToken cancellationToken)
    {
        var teacherUserIds = await db.TeachingTaskTeachers
            .Where(x => x.TeachingTaskId == teachingTaskId)
            .Select(x => x.Teacher!.UserId)
            .Where(id => id != null)
            .Select(id => id!.Value)
            .ToListAsync(cancellationToken);
        await NotificationService.SendToUserIdsAsync(
            db,
            teacherUserIds,
            title,
            content,
            "/grades",
            cancellationToken,
            NotificationCategory.Grade);
    }

    private async Task<ActionResult> SaveAsync(
        Guid id,
        bool created,
        CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return created ? Created(string.Empty, new { id }) : NoContent();
        }
        catch (DbUpdateException)
        {
            return ConflictProblem(SharedResourceText.Get("Grades.Errors.TheGradeSheetAlreadyExistsOrItsStudentsOrTeachingClassHaveChanged"));
        }
    }

    private static readonly IReadOnlyDictionary<string, string> ErrorResourceKeys = new Dictionary<string, string>
    {
        ["平时、期末与所有分项的比例必须合计 100%。"] = "Grades.Errors.CourseworkFinalExamAndComponentWeightsMustTotal100",
        ["只有已发布或已结课的教学班可以建立成绩单。"] = "Grades.Errors.OnlyPublishedOrCompletedTeachingClassesCanHaveAGradeSheet",
        ["该教学班已经建立成绩单。"] = "Grades.Errors.AGradeSheetAlreadyExistsForThisTeachingClass",
        ["教学班当前没有有效学生，无法建立成绩单。"] = "Grades.Errors.TheTeachingClassHasNoEligibleStudentsForAGradeSheet",
        ["当前状态不能修改成绩构成。"] = "Grades.Errors.TheGradeStructureCannotBeChangedInTheCurrentState",
        ["已有成绩分项完成分批提交，不能再修改成绩构成。"] = "Grades.Errors.TheGradeStructureCannotBeChangedAfterComponentsHaveBeenSubmitted",
        ["成绩单提交后不能继续修改。"] = "Grades.Errors.TheGradeSheetCannotBeChangedAfterSubmission",
        ["包含无效或重复的成绩记录。"] = "Grades.Errors.TheRequestContainsInvalidOrDuplicateGradeRecords",
        ["成绩必须在 0—100 分之间。"] = "Grades.Errors.GradesMustBeBetween0And100",
        ["合格制成绩必须选择“合格”或“不合格”。"] = "Grades.Errors.ForPassFailGradingSelectPassOrFail",
        ["等级制成绩必须选择 A、B、C、D 或 E。"] = "Grades.Errors.ForLetterGradingSelectABCDOrE",
        ["百分制成绩不能填写等级结果。"] = "Grades.Errors.LetterResultsCannotBeEnteredForPercentageGrading",
        ["已有分项提交的学生不能修改考试状态。"] = "Grades.Errors.ExamStatusCannotBeChangedAfterAComponentIsSubmitted",
        ["已提交的平时成绩不能修改。"] = "Grades.Errors.SubmittedCourseworkGradesCannotBeChanged",
        ["已提交的期末成绩不能修改。"] = "Grades.Errors.SubmittedFinalExamGradesCannotBeChanged",
        ["已提交的最终评价不能修改。"] = "Grades.Errors.SubmittedFinalEvaluationsCannotBeChanged",
        ["已进入审核发布流程的学生成绩备注不能修改。"] = "Grades.Errors.NotesCannotBeChangedAfterGradesEnterTheReviewAndPublicationProcess",
        ["分项成绩必须在 0—100 分之间。"] = "Grades.Errors.ComponentGradesMustBeBetween0And100",
        ["请选择不重复的学生成绩记录。"] = "Grades.Errors.SelectDistinctStudentGradeRecords",
        ["包含不属于当前成绩单的学生记录。"] = "Grades.Errors.SomeStudentRecordsDoNotBelongToThisGradeSheet",
        ["包含无效或重复的成绩分项。"] = "Grades.Errors.TheRequestContainsInvalidOrDuplicateGradeComponents",
        ["请至少选择一个要提交的成绩分项。"] = "Grades.Errors.SelectAtLeastOneGradeComponentToSubmit",
        ["只有录入中或已退回的成绩单可以分批提交。"] = "Grades.Errors.OnlyDraftOrReturnedGradeSheetsCanBeSubmittedInBatches",
        ["百分制成绩没有单独的最终评价分项。"] = "Grades.Errors.PercentageGradingHasNoSeparateFinalEvaluationComponent",
        ["当前成绩单状态不能提交部分学生审核。"] = "Grades.Errors.SelectedStudentGradesCannotBeSubmittedInTheCurrentState",
        ["所选学生中包含已发布成绩，不能重复提交。"] = "Grades.Errors.SelectedStudentsIncludePublishedGradesThatCannotBeResubmitted",
        ["所选学生已有成绩批次正在审核或已经发布。"] = "Grades.Errors.ASelectedStudentSGradeBatchIsAlreadyUnderReviewOrPublished",
        ["您只能审核本学院课程的成绩批次。"] = "Grades.Errors.YouCanOnlyReviewGradeBatchesForYourCollegeSCourses",
        ["只有待审核的部分成绩批次可以通过审核。"] = "Grades.Errors.OnlyPartialGradeBatchesAwaitingReviewCanBeApproved",
        ["只有待审核的部分成绩批次可以退回。"] = "Grades.Errors.OnlyPartialGradeBatchesAwaitingReviewCanBeReturned",
        ["只有审核通过的部分成绩批次可以发布。"] = "Grades.Errors.OnlyApprovedPartialGradeBatchesCanBePublished",
        ["只有草稿或已退回成绩单可以提交。"] = "Grades.Errors.OnlyDraftOrReturnedGradeSheetsCanBeSubmitted",
        ["仍有部分学生成绩批次正在审核或等待发布，请处理完成后再提交整单。"] = "Grades.Errors.SomeStudentGradeBatchesAreStillUnderReviewOrAwaitingPublicationCompleteThemBeforeSubmittingTheFullSheet",
        ["仍有学生缺少必填成绩分项，请补充后再提交。"] = "Grades.Errors.SomeStudentsAreMissingRequiredGradeComponentsCompleteThemBeforeSubmitting",
        ["仍有学生未完成最终评价，请先使用定级工具或逐一选择结果。"] = "Grades.Errors.SomeStudentsLackAFinalEvaluationUseTheGradingToolOrSelectEachResultFirst",
        ["只有草稿或已退回成绩单可以使用定级工具。"] = "Grades.Errors.TheGradingToolIsOnlyAvailableForDraftOrReturnedGradeSheets",
        ["百分制成绩不需要定级工具。"] = "Grades.Errors.PercentageGradingDoesNotRequireTheGradingTool",
        ["只有草稿或已退回成绩单可以导入成绩。"] = "Grades.Errors.GradesCanOnlyBeImportedIntoDraftOrReturnedGradeSheets",
        ["成绩单已存在，或关联学生与教学班已发生变化。"] = "Grades.Errors.TheGradeSheetAlreadyExistsOrItsStudentsOrTeachingClassHaveChanged",
        ["退回时必须填写修改意见。"] = "Grades.Errors.EnterRevisionCommentsWhenReturningGrades",
        ["只有审核通过的成绩单可以发布。"] = "Grades.Errors.OnlyApprovedGradeSheetsCanBePublished",
        ["只有待审核成绩单可以通过审核。"] = "Grades.Errors.OnlyGradeSheetsAwaitingReviewCanBeApproved",
        ["只有待审核成绩单可以退回。"] = "Grades.Errors.OnlyGradeSheetsAwaitingReviewCanBeReturned",
        ["成绩单提交后不能导入实验成绩。"] = "Grades.Errors.LabGradesCannotBeImportedAfterSubmission",
        ["该教学任务尚无已发布的实验项目成绩，无法导入。"] = "Grades.Errors.ThereAreNoPublishedLabProjectGradesToImportForThisTeachingTask",
        ["请选择当前成绩单中的有效分项。"] = "Grades.Errors.SelectAValidComponentFromTheCurrentGradeSheet",
        ["成绩单没有学生记录。"] = "Grades.Errors.TheGradeSheetHasNoStudentRecords",
        ["当前账号未关联有效学生档案。"] = "Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord",
        ["Excel 中没有可导入的成绩数据。"] = "Grades.Errors.TheExcelFileContainsNoGradesToImport",
        ["定级分数线必须在 0—100 分之间。"] = "Grades.Errors.GradeThresholdsMustBeBetween0And100",
        ["ABCDE 分数线必须满足 A > B > C > D。"] = "Grades.Errors.ABCDEThresholdsMustSatisfyABCD",
    };

    private string LocalizeGradeError(string detail) =>
        ErrorResourceKeys.TryGetValue(detail, out var key)
            ? SharedResourceText.Get(localizer, key)
            : detail;

    private ActionResult ValidationProblem(string detail) => base.ValidationProblem(detail: LocalizeGradeError(detail));

    private ActionResult ConflictProblem(string detail, string? code = null)
    {
        var problem = new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "Grades.Errors.OperationFailedTitle"),
            Detail = LocalizeGradeError(detail),
            Status = StatusCodes.Status409Conflict
        };
        if (code is not null) problem.Extensions["code"] = code;
        return Conflict(problem);
    }

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50))
            ModelState.AddModelError("file", error);
        if (errors.Count > 50)
            ModelState.AddModelError("file", SharedResourceText.Get("Grades.Messages.Import.MoreErrors", errors.Count - 50));
        return base.ValidationProblem(ModelState);
    }

    private static decimal? ParseOptionalDecimal(
        ExcelRow row,
        string header,
        decimal minimum,
        decimal maximum,
        List<string> errors)
    {
        var value = row[header];
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (decimal.TryParse(
                value,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var result) &&
            result >= minimum &&
            result <= maximum)
            return result;
        errors.Add(SharedResourceText.Get("Grades.Messages.Import.NumericRange", row.RowNumber, header, minimum, maximum));
        return null;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static GradeResult? ParseGradeResult(
        string? value,
        GradeEvaluationMethod method,
        int row,
        List<string> errors)
    {
        value = value?.Trim();
        if (method == GradeEvaluationMethod.Percentage)
            return null;
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (method == GradeEvaluationMethod.PassFail)
        {
            if (value is "合格" or "通过") return GradeResult.Pass;
            if (value is "不合格" or "未通过") return GradeResult.Fail;
            errors.Add(SharedResourceText.Get("Grades.Messages.Import.InvalidPassFail", row));
            return null;
        }
        if (Enum.TryParse<GradeResult>(value, true, out var result) &&
            result is >= GradeResult.A and <= GradeResult.E)
            return result;
        errors.Add(SharedResourceText.Get("Grades.Messages.Import.InvalidLetterGrade", row));
        return null;
    }

    private static string GradeExamStatusName(GradeExamStatus status) => status switch
    {
        GradeExamStatus.Absent => "缺考",
        GradeExamStatus.Deferred => "缓考",
        GradeExamStatus.Exempt => "免修",
        GradeExamStatus.Makeup => "补考",
        GradeExamStatus.Disqualified => "取消考试资格",
        _ => "正常"
    };

    private static string? GradeResultName(GradeResult? result) => result switch
    {
        GradeResult.Pass => "合格",
        GradeResult.Fail => "不合格",
        GradeResult.A => "A",
        GradeResult.B => "B",
        GradeResult.C => "C",
        GradeResult.D => "D",
        GradeResult.E => "E",
        _ => null
    };

    private static string ColumnLetter(int column)
    {
        var result = string.Empty;
        while (column > 0)
        {
            column--;
            result = (char)('A' + column % 26) + result;
            column /= 26;
        }
        return result;
    }
}

public sealed record GradeSheetRequest(
    Guid TeachingTaskId,
    [Range(typeof(decimal), "0", "100")] decimal RegularWeight,
    [Range(typeof(decimal), "0", "100")] decimal FinalWeight,
    IReadOnlyCollection<GradeItemRequest>? Items);

public sealed record GradeItemRequest(
    [MaxLength(60)] string Name,
    [Range(typeof(decimal), "0", "100")] decimal Weight);

public sealed record GradeWeightsRequest(
    [Range(typeof(decimal), "0", "100")] decimal RegularWeight,
    [Range(typeof(decimal), "0", "100")] decimal FinalWeight,
    IReadOnlyCollection<GradeItemRequest>? Items);

public sealed record GradeRecordsRequest(
    IReadOnlyCollection<GradeRecordRequest> Records);

public sealed record GradeRecordRequest(
    Guid Id,
    decimal? RegularScore,
    decimal? FinalScore,
    IReadOnlyCollection<GradeItemScoreRequest>? ItemScores,
    GradeExamStatus ExamStatus,
    [MaxLength(300)] string? Notes,
    GradeResult? Result = null);

public sealed record GradeItemScoreRequest(
    Guid GradeItemId,
    decimal? Score);

public sealed record GradePartialSubmitRequest(
    IReadOnlyCollection<Guid> RecordIds,
    bool RegularScore,
    bool FinalScore,
    IReadOnlyCollection<Guid>? GradeItemIds,
    bool FinalEvaluation = false);

public sealed record GradeRecordBatchRequest(
    [MinLength(1)] IReadOnlyCollection<Guid> RecordIds);

public sealed record GradeEvaluationToolRequest(
    [Range(typeof(decimal), "0", "100")] decimal PassScore = 60,
    [Range(typeof(decimal), "0", "100")] decimal AMinimum = 90,
    [Range(typeof(decimal), "0", "100")] decimal BMinimum = 80,
    [Range(typeof(decimal), "0", "100")] decimal CMinimum = 70,
    [Range(typeof(decimal), "0", "100")] decimal DMinimum = 60);

public sealed record ImportExperimentScoresRequest(Guid GradeItemId);

public sealed record GradeReviewRequest(
    [MaxLength(500)] string? Comment);

internal sealed record StudentAcademicScope(
    Guid Id,
    Guid AdministrativeClassId,
    Guid MajorId,
    Guid CollegeId);

internal sealed record StudentAcademicOverviewResponse(
    bool IsRefreshing,
    int CourseCount,
    DateTime? CalculatedAt,
    IReadOnlyCollection<StudentTermAcademicTrend> TermTrend,
    StudentAcademicMetrics Metrics);

internal sealed record StudentAcademicMetrics(
    AcademicMetric Gpa,
    AcademicMetric WeightedAverageScore,
    AcademicMetric AverageScore);

internal sealed record StudentAcademicAggregate(
    Guid StudentId,
    Guid ClassId,
    Guid MajorId,
    Guid CollegeId,
    int CourseCount,
    decimal? Gpa,
    decimal? WeightedAverageScore,
    decimal? AverageScore)
{
    public static StudentAcademicAggregate Empty(
        Guid studentId,
        Guid classId,
        Guid majorId,
        Guid collegeId) => new(studentId, classId, majorId, collegeId, 0, null, null, null);
}

internal sealed record AcademicMetric(
    decimal? Value,
    AcademicRank ClassRank,
    AcademicRank MajorRank,
    AcademicRank CollegeRank)
{
    public static AcademicMetric Create(
        decimal? value,
        IReadOnlyCollection<StudentAcademicAggregate> students,
        Func<StudentAcademicAggregate, decimal?> selector,
        StudentAcademicAggregate current) => new(
            value.HasValue ? Math.Round(value.Value, 2, MidpointRounding.AwayFromZero) : null,
            Rank(value, students.Where(x => x.ClassId == current.ClassId), selector),
            Rank(value, students.Where(x => x.MajorId == current.MajorId), selector),
            Rank(value, students.Where(x => x.CollegeId == current.CollegeId), selector));

    private static AcademicRank Rank(
        decimal? value,
        IEnumerable<StudentAcademicAggregate> peers,
        Func<StudentAcademicAggregate, decimal?> selector)
    {
        var values = peers.Select(selector).Where(x => x.HasValue).Select(x => x!.Value).ToList();
        if (!value.HasValue) return new AcademicRank(null, values.Count);
        return new AcademicRank(values.Count(x => x > value.Value) + 1, values.Count);
    }
}

internal sealed record AcademicRank(int? Rank, int PeerCount);

internal sealed record StudentTermAcademicTrend(
    Guid AcademicTermId,
    string TermName,
    int CourseCount,
    decimal? Gpa,
    decimal? WeightedAverageScore,
    decimal? AverageScore);
