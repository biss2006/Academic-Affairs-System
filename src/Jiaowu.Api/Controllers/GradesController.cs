using Jiaowu.Api.Infrastructure.Notifications;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Modules.Grades.Application;
using Jiaowu.Api.Modules.Grades.Application.Commands;
using Jiaowu.Api.Modules.Grades.Application.Queries;
using static Jiaowu.Api.Modules.Grades.Domain.GradeRecordRules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.Grades.Domain;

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
        CancellationToken cancellationToken) =>
        EntryResponse(await EntryCommands.CreateSheetAsync(request, cancellationToken));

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
        var isCourseCollegeReviewer = access.IsReviewer() &&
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
            CanEdit = access.CanEditScores(task) &&
                sheet.Status is GradeSheetStatus.Draft or GradeSheetStatus.Returned,
            CanReview = isCourseCollegeReviewer && sheet.Status == GradeSheetStatus.Submitted,
            CanPublish = access.IsPublisher() && sheet.Status == GradeSheetStatus.Approved,
            CanReviewBatches = isCourseCollegeReviewer,
            CanPublishBatches = access.IsPublisher(),
            NeedsCollegeReview = sheet.CourseCollegeName
        });
    }

    [HttpPut("sheets/{id:guid}/weights")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> UpdateWeights(
        Guid id,
        GradeWeightsRequest request,
        CancellationToken cancellationToken) =>
        EntryResponse(await EntryCommands.UpdateWeightsAsync(id, request, cancellationToken));

    [HttpPut("sheets/{id:guid}/records")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> UpdateRecords(
        Guid id,
        GradeRecordsRequest request,
        CancellationToken cancellationToken) =>
        EntryResponse(await EntryCommands.UpdateRecordsAsync(id, request, cancellationToken));

    [HttpPost("sheets/{id:guid}/partial-submit")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> PartialSubmit(
        Guid id,
        GradePartialSubmitRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await access.AccessibleSheets()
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
        if (!access.CanEditScores(sheet.TeachingTask!)) return Forbid();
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
        var sheet = await access.AccessibleSheets()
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
        if (!access.CanEditScores(sheet.TeachingTask!)) return Forbid();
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
            NotificationText.Resource("Notifications.Templates.Grades.BatchPending"),
            NotificationText.Resource("Notifications.Templates.Grades.BatchPendingDetail", sheet.TeachingTask!.Course!.Name, records.Count),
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
        CancellationToken cancellationToken) =>
        EntryResponse(await ReviewCommands.ReviewBatchAsync(batchId, true, null, cancellationToken));

    [HttpPost("submission-batches/{batchId:guid}/return")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> ReturnSubmissionBatch(
        Guid batchId,
        GradeReviewRequest request,
        CancellationToken cancellationToken) =>
        EntryResponse(await ReviewCommands.ReviewBatchAsync(batchId, false, request.Comment, cancellationToken));

    [HttpPost("submission-batches/{batchId:guid}/publish")]
    [Authorize(Roles = Publishers)]
    public async Task<ActionResult> PublishSubmissionBatch(
        Guid batchId,
        CancellationToken cancellationToken) =>
        EntryResponse(await ReviewCommands.PublishBatchAsync(batchId, cancellationToken));

    [HttpPost("sheets/{id:guid}/import-experiment-scores")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> ImportExperimentScores(
        Guid id,
        ImportExperimentScoresRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await access.AccessibleSheets()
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
        if (!access.CanEditScores(sheet.TeachingTask!)) return Forbid();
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
        var sheet = await access.AccessibleSheets()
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
        if (!access.CanEditScores(sheet.TeachingTask!)) return Forbid();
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
            NotificationText.Resource("Notifications.Templates.Grades.Pending"),
            NotificationText.Resource("Notifications.Templates.Grades.PendingDetail", courseName),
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
        var sheet = await access.AccessibleSheets()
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
        if (!access.CanEditScores(sheet.TeachingTask!)) return Forbid();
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
    public async Task<ActionResult> Approve(Guid id, CancellationToken cancellationToken) =>
        EntryResponse(await ReviewCommands.ReviewSheetAsync(id, true, null, cancellationToken));

    [HttpPost("sheets/{id:guid}/return")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Return(
        Guid id,
        GradeReviewRequest request,
        CancellationToken cancellationToken) =>
        EntryResponse(await ReviewCommands.ReviewSheetAsync(id, false, request.Comment, cancellationToken));

    [HttpPost("sheets/{id:guid}/publish")]
    [Authorize(Roles = Publishers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken cancellationToken) =>
        EntryResponse(await ReviewCommands.PublishSheetAsync(id, cancellationToken));

    [HttpGet("sheets/{id:guid}/export.xlsx")]
    [Authorize(Roles = ExportUsers)]
    public async Task<IActionResult> ExportSheet(
        Guid id,
        CancellationToken cancellationToken,
        bool columnsOnly = false,
        string? columns = null,
        string? format = null)
    {
        var export = await new GradeWorkbookQuery(db, access).ExportAsync(id, columnsOnly, cancellationToken);
        if (export is null) return NotFound();
        if (columnsOnly) return Ok(export.Headers);
        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.CourseGrades"),
            export.Headers.ToArray(), export.Rows, columns, format);
    }

    [HttpGet("sheets/{id:guid}/template")]
    [Authorize(Roles = SheetUsers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadTemplate(
        Guid id,
        CancellationToken cancellationToken)
    {
        var (forbidden, file) = await new GradeWorkbookQuery(db, access).TemplateAsync(id, cancellationToken);
        if (forbidden) return Forbid();
        return file is null ? NotFound() : File(file.Content, ExcelWorkbookHelper.ContentType, file.Name);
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
        var result = await new GradeImportCommand(db, access).ExecuteAsync(id, file, cancellationToken);
        if (result.Failure is not null) return EntryResponse(result.Failure);
        if (result.Errors is not null) return ImportValidationProblem(result.Errors);
        return Ok(new { updated = result.Updated, total = result.Total });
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
        var query = new StudentAcademicOverviewQuery(db, currentUserDataScope, cache ?? NoOpAppCache.Instance);
        var overview = await query.ExecuteAsync(cancellationToken);
        return overview is null
            ? ConflictProblem(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"))
            : Ok(overview);
    }

    [HttpGet("sheets/{id:guid}/statistics")]
    [Authorize(Roles = StatisticsUsers)]
    public async Task<ActionResult> GetCourseStatistics(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new CourseStatisticsQuery(db, access, currentUserDataScope, cache ?? NoOpAppCache.Instance);
        var (forbidden, data) = await query.ExecuteAsync(id, cancellationToken);
        if (forbidden) return Forbid();
        return data is null ? NotFound() : Ok(data);
    }

    private readonly GradeSheetAccess access = new(db, currentUserDataScope);
    private GradeReviewCommands ReviewCommands => new(db, access, currentUserDataScope, studentAcademicStatistics);
    private GradeEntryCommands EntryCommands => new(db, access, localizer);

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


    private ActionResult EntryResponse(GradeEntryResult result) => result.Status switch
    {
        GradeEntryStatus.Created => Created(string.Empty, new { id = result.Id }),
        GradeEntryStatus.Updated => NoContent(),
        GradeEntryStatus.NotFound => NotFound(),
        GradeEntryStatus.Forbidden => Forbid(),
        GradeEntryStatus.Invalid when result.Detail is { } detail => ValidationProblem(detail),
        GradeEntryStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ActionResult ValidationProblem(string detail) => base.ValidationProblem(detail: detail);

    private ActionResult ConflictProblem(string detail, string? code = null)
    {
        var problem = new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "Grades.Errors.OperationFailedTitle"),
            Detail = detail,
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
}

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
