using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Modules.Experiments.Domain;
using static Jiaowu.Api.Modules.Experiments.Domain.ExperimentScoreRules;

namespace Jiaowu.Api.Modules.Experiments.Application.Queries;

internal sealed class ExperimentScoreQueries(AppDbContext db, ExperimentScoreAccess access)
{
    public async Task<ExperimentResult> GetManagement(
        Guid? academicTermId,
        ExperimentGradeSheetStatus? status,
        Guid? collegeId = null,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        Guid? sheetId = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 50);
        keyword = Normalize(keyword);
        var source = access.Scope.ScopedProjects().AsNoTracking()
            .Where(x =>
                x.Status == ExperimentProjectStatus.Published ||
                x.Status == ExperimentProjectStatus.Closed);
        if (academicTermId.HasValue)
            source = source.Where(x =>
                x.TeachingTask!.AcademicTermId == academicTermId);
        if (status.HasValue)
            source = source.Where(x =>
                x.GradeSheet != null &&
                x.GradeSheet.Status == status.Value);
        if (sheetId.HasValue)
            source = source.Where(x =>
                x.GradeSheet != null && x.GradeSheet.Id == sheetId.Value);
        if (collegeId.HasValue)
            source = source.Where(x =>
                x.TeachingTask!.Course!.CollegeId == collegeId.Value);
        if (keyword is not null)
            source = source.Where(x =>
                x.Code.Contains(keyword) ||
                x.Name.Contains(keyword) ||
                x.TeachingTask!.TaskNumber.Contains(keyword) ||
                x.TeachingTask.Name.Contains(keyword) ||
                x.TeachingTask.Course!.Code.Contains(keyword) ||
                x.TeachingTask.Course.Name.Contains(keyword) ||
                x.TeachingTask.Teachers.Any(item =>
                    item.Teacher!.TeacherNumber.Contains(keyword) ||
                    item.Teacher.Name.Contains(keyword)));

        var total = await source.Select(x => x.TeachingTaskId)
            .Distinct()
            .CountAsync(cancellationToken);
        var taskIds = await source
            .GroupBy(x => new
            {
                x.TeachingTaskId,
                TaskStatus = x.TeachingTask!.Status,
                StartDate = x.TeachingTask!.AcademicTerm!.StartDate,
                x.TeachingTask.TaskNumber
            })
            .OrderByDescending(x => x.Key.StartDate)
            .ThenBy(x => x.Key.TaskNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => x.Key.TeachingTaskId)
            .ToListAsync(cancellationToken);
        var projects = await source
            .Where(x => taskIds.Contains(x.TeachingTaskId))
            .OrderBy(x => x.ScheduleWeek ?? int.MaxValue)
            .ThenBy(x => x.ScheduleEntry == null ? int.MaxValue : x.ScheduleEntry.DayOfWeek)
            .ThenBy(x => x.ScheduleEntry == null ? int.MaxValue : x.ScheduleEntry.StartPeriod)
            .ThenBy(x => x.StartDate)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.ArrangementMode,
                x.ScheduleWeek,
                ProjectStatus = x.Status,
                x.TeachingTaskId,
                TaskStatus = x.TeachingTask!.Status,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                AcademicTermId = x.TeachingTask.AcademicTermId,
                TermName = x.TeachingTask.AcademicTerm!.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                CollegeName = x.TeachingTask.Course.College!.Name,
                TeacherNames = x.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                ScheduleEntry = x.ScheduleEntry == null
                    ? null
                    : new
                    {
                        x.ScheduleEntry.DayOfWeek,
                        x.ScheduleEntry.StartPeriod,
                        x.ScheduleEntry.PeriodCount
                    },
                Sheet = x.GradeSheet == null
                    ? null
                    : new
                    {
                        x.GradeSheet.Id,
                        x.GradeSheet.Status,
                        x.GradeSheet.ContributionWeight,
                        x.GradeSheet.PassScore,
                        ItemCount = x.GradeSheet.Items.Count,
                        StudentCount = x.GradeSheet.Records.Count,
                        CompletedCount = x.GradeSheet.Records.Count(record =>
                            record.ParticipationStatus !=
                                ExperimentParticipationStatus.Pending),
                        ScoredCount = x.GradeSheet.Records.Count(record =>
                            record.TotalScore != null),
                        PassedCount = x.GradeSheet.Records.Count(record =>
                            record.IsPassed == true),
                        x.GradeSheet.SubmittedAt,
                        x.GradeSheet.ReviewedAt,
                        x.GradeSheet.PublishedAt
                    }
            })
            .ToListAsync(cancellationToken);
        var order = taskIds.Select((id, index) => new { id, index })
            .ToDictionary(x => x.id, x => x.index);
        var items = projects.GroupBy(x => x.TeachingTaskId)
            .OrderBy(group => order[group.Key])
            .Select(group =>
            {
                var first = group.First();
                return new
                {
                    TeachingTaskId = group.Key,
                    first.TaskNumber,
                    first.TaskName,
                    first.AcademicTermId,
                    first.TermName,
                    first.CourseCode,
                    first.CourseName,
                    first.CollegeName,
                    first.TeacherNames,
                    ProjectCount = group.Count(),
                    SheetCount = group.Count(project => project.Sheet != null),
                    ScoredCount = group.Sum(project => project.Sheet?.ScoredCount ?? 0),
                    StudentCount = group.Sum(project => project.Sheet?.StudentCount ?? 0),
                    Projects = group.ToList()
                };
            })
            .ToList();
        return ExperimentResult.Found(new
        {
            Items = items,
            Total = total,
            Page = page,
            PageSize = pageSize
        });
    }

    public async Task<ExperimentResult> GetMine(CancellationToken cancellationToken)
    {
        var student = await access.CurrentStudentAsync(cancellationToken);
        if (student is null)
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.StudentProfile.NotLinked"));

        var results = await db.ExperimentGradeRecords.AsNoTracking()
            .Where(x =>
                x.StudentId == student.Id &&
                x.ExperimentGradeSheet!.Status ==
                    ExperimentGradeSheetStatus.Published)
            .OrderByDescending(x =>
                x.ExperimentGradeSheet!.PublishedAt)
            .ThenBy(x =>
                x.ExperimentGradeSheet!.ExperimentProject!.Code)
            .Select(x => new
            {
                x.Id,
                x.ExperimentGradeSheetId,
                ProjectId = x.ExperimentGradeSheet!.ExperimentProjectId,
                ProjectCode =
                    x.ExperimentGradeSheet.ExperimentProject!.Code,
                ProjectName =
                    x.ExperimentGradeSheet.ExperimentProject.Name,
                x.ExperimentGradeSheet.ExperimentProject.ArrangementMode,
                TeachingTaskId = x.ExperimentGradeSheet.ExperimentProject
                    .TeachingTaskId,
                AcademicTermId = x.ExperimentGradeSheet.ExperimentProject
                    .TeachingTask!.AcademicTermId,
                TaskNumber = x.ExperimentGradeSheet.ExperimentProject
                    .TeachingTask.TaskNumber,
                CourseCode = x.ExperimentGradeSheet.ExperimentProject
                    .TeachingTask!.Course!.Code,
                CourseName = x.ExperimentGradeSheet.ExperimentProject
                    .TeachingTask.Course.Name,
                TermName = x.ExperimentGradeSheet.ExperimentProject
                    .TeachingTask.AcademicTerm!.Name,
                x.ExperimentGradeSheet.ContributionWeight,
                x.ExperimentGradeSheet.PassScore,
                x.ParticipationStatus,
                x.TotalScore,
                x.IsPassed,
                x.SafetyViolation,
                x.AttemptNumber,
                x.SubmissionReference,
                x.SubmittedAt,
                x.IsLate,
                x.TeacherComment,
                Items = x.ItemScores
                    .OrderBy(score =>
                        score.ExperimentGradeItem!.SortOrder)
                    .Select(score => new
                    {
                        score.ExperimentGradeItemId,
                        score.ExperimentGradeItem!.Name,
                        score.ExperimentGradeItem.Kind,
                        score.ExperimentGradeItem.Weight,
                        score.Score,
                        score.Comment
                    }),
                x.ExperimentGradeSheet.PublishedAt
            })
            .ToListAsync(cancellationToken);
        var taskIds = results.Select(x => x.TeachingTaskId).Distinct().ToArray();
        var aggregates = await db.ExperimentCourseGrades.AsNoTracking()
            .Where(x => x.StudentId == student.Id)
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .ToDictionaryAsync(x => x.TeachingTaskId, cancellationToken);
        var courses = results
            .GroupBy(x => x.TeachingTaskId)
            .Select(group =>
            {
                var first = group.First();
                aggregates.TryGetValue(group.Key, out var aggregate);
                return new
                {
                    TeachingTaskId = group.Key,
                    first.AcademicTermId,
                    first.TermName,
                    first.TaskNumber,
                    first.CourseCode,
                    first.CourseName,
                    ExperimentCourseScore = aggregate?.WeightedAverageScore,
                    PublishedProjectCount =
                        aggregate?.PublishedProjectCount ?? group.Count(),
                    TotalWeight = aggregate?.TotalWeight ??
                        group.Sum(x => x.ContributionWeight),
                    RefreshedAt = aggregate?.RefreshedAt,
                    Projects = group.OrderBy(x => x.ProjectCode).ToList()
                };
            })
            .OrderByDescending(x => x.Projects.Max(project => project.PublishedAt))
            .ThenBy(x => x.CourseCode)
            .ToList();
        return ExperimentResult.Found(courses);
    }

    public async Task<ExperimentResult> GetSheet(
        Guid id,
        int recordPage = 1,
        int recordPageSize = 50,
        string? studentKeyword = null,
        CancellationToken cancellationToken = default)
    {
        recordPage = Math.Max(1, recordPage);
        recordPageSize = Math.Clamp(recordPageSize, 10, 100);
        studentKeyword = string.IsNullOrWhiteSpace(studentKeyword)
            ? null
            : studentKeyword.Trim();

        var sheet = await access.Scope.ScopedSheets().AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.ExperimentProjectId,
                ProjectCode = x.ExperimentProject!.Code,
                ProjectName = x.ExperimentProject.Name,
                x.ExperimentProject.ArrangementMode,
                x.ExperimentProject.ScheduleWeek,
                ScheduleEntry = x.ExperimentProject.ScheduleEntry == null
                    ? null
                    : new
                    {
                        x.ExperimentProject.ScheduleEntry.DayOfWeek,
                        x.ExperimentProject.ScheduleEntry.StartPeriod,
                        x.ExperimentProject.ScheduleEntry.PeriodCount
                    },
                x.ExperimentProject.TeachingTaskId,
                x.ExperimentProject.TeachingTask!.TaskNumber,
                TaskName = x.ExperimentProject.TeachingTask.Name,
                AcademicTermId =
                    x.ExperimentProject.TeachingTask.AcademicTermId,
                TermName = x.ExperimentProject.TeachingTask
                    .AcademicTerm!.Name,
                CourseCollegeId = x.ExperimentProject.TeachingTask
                    .Course!.CollegeId,
                CourseCollegeName = x.ExperimentProject.TeachingTask
                    .Course.College!.Name,
                CourseCode =
                    x.ExperimentProject.TeachingTask.Course.Code,
                CourseName =
                    x.ExperimentProject.TeachingTask.Course.Name,
                TeacherNames = x.ExperimentProject.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                x.ContributionWeight,
                x.PassScore,
                Items = x.Items.OrderBy(item => item.SortOrder)
                    .Select(item => new
                    {
                        item.Id,
                        item.Name,
                        item.Kind,
                        item.Weight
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
        if (sheet is null) return ExperimentResult.Missing();

        var recordsSource = db.ExperimentGradeRecords.AsNoTracking()
            .Where(x => x.ExperimentGradeSheetId == id);
        var scope = access.Current;
        var isBoundInstructor = scope.Scope == DataScope.Self &&
                                scope.IsInRole(SystemRoles.Teacher) &&
                                sheet.ArrangementMode == ExperimentArrangementMode.SelfScheduled;
        if (isBoundInstructor)
            recordsSource = recordsSource.Where(x =>
                x.ExperimentSession != null && x.ExperimentSession.Instructors.Any(
                    instructor => instructor.Teacher!.UserId == scope.UserId));
        if (studentKeyword is not null)
            recordsSource = recordsSource.Where(x =>
                x.Student!.StudentNumber.Contains(studentKeyword) ||
                x.Student.Name.Contains(studentKeyword) ||
                x.Student.AdministrativeClass!.Name.Contains(studentKeyword));
        var recordTotal = await recordsSource.CountAsync(cancellationToken);
        var records = await recordsSource
            .OrderBy(x => x.Student!.StudentNumber)
            .Skip((recordPage - 1) * recordPageSize)
            .Take(recordPageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                x.ExperimentSessionId,
                Session = x.ExperimentSession == null
                    ? null
                    : new
                    {
                        x.ExperimentSession.SessionDate,
                        x.ExperimentSession.StartPeriod,
                        x.ExperimentSession.PeriodCount,
                        ClassroomName =
                            x.ExperimentSession.Classroom!.Name
                    },
                x.ParticipationStatus,
                x.TotalScore,
                x.IsPassed,
                x.SafetyViolation,
                x.AttemptNumber,
                x.SubmissionReference,
                x.SubmittedAt,
                x.IsLate,
                x.TeacherComment,
                ItemScores = x.ItemScores
                    .OrderBy(score =>
                        score.ExperimentGradeItem!.SortOrder)
                    .Select(score => new
                    {
                        score.ExperimentGradeItemId,
                        score.ExperimentGradeItem!.Name,
                        score.Score,
                        score.Comment
                    }),
                x.UpdatedAt
            })
            .ToListAsync(cancellationToken);

        var task = await db.TeachingTasks.AsNoTracking()
            .Include(x => x.Teachers)
            .ThenInclude(x => x.Teacher)
            .SingleAsync(
                x => x.Id == sheet.TeachingTaskId,
                cancellationToken);
        var isTaskOperable = ExperimentRules.IsTaskOperable(task);
        var canReview = isTaskOperable && access.Scope.CanReviewCollege(sheet.CourseCollegeId) &&
                        sheet.Status ==
                            ExperimentGradeSheetStatus.Submitted;
        return ExperimentResult.Found(new
        {
            Sheet = new
            {
                sheet.Id,
                sheet.ExperimentProjectId,
                sheet.ProjectCode,
                sheet.ProjectName,
                sheet.ArrangementMode,
                sheet.TeachingTaskId,
                sheet.TaskNumber,
                sheet.TaskName,
                sheet.AcademicTermId,
                sheet.TermName,
                sheet.CourseCollegeName,
                sheet.CourseCode,
                sheet.CourseName,
                sheet.TeacherNames,
                sheet.ContributionWeight,
                sheet.PassScore,
                sheet.Items,
                sheet.Status,
                sheet.ReviewComment,
                sheet.SubmittedAt,
                sheet.ReviewedAt,
                sheet.PublishedAt,
                RecordTotal = recordTotal,
                RecordPage = recordPage,
                RecordPageSize = recordPageSize,
                Records = records,
                sheet.CreatedAt,
                sheet.UpdatedAt
            },
            CanEdit = isTaskOperable && (access.CanEdit(task) || isBoundInstructor) &&
                sheet.Status is
                    ExperimentGradeSheetStatus.Draft or
                    ExperimentGradeSheetStatus.Returned,
            CanReview = canReview,
            CanPublish = isTaskOperable && access.IsPublisher() &&
                sheet.Status == ExperimentGradeSheetStatus.Approved
        });
    }
}
