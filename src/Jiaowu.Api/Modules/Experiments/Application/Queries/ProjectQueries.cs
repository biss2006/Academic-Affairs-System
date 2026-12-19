using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Experiments.Domain.ExperimentRules;

namespace Jiaowu.Api.Modules.Experiments.Application.Queries;

internal sealed class ProjectQueries(
    AppDbContext db, ExperimentAccess access)
{
    public async Task<ExperimentResult> GetOptions(
        Guid? academicTermId,
        Guid? offeringCollegeId,
        string? courseKeyword,
        CancellationToken cancellationToken)
    {
        var tasks = access.AccessibleTeachingTasks().AsNoTracking()
            .Where(x => x.Status == TeachingTaskStatus.Published);
        if (academicTermId.HasValue)
            tasks = tasks.Where(x => x.AcademicTermId == academicTermId);
        if (offeringCollegeId.HasValue)
            tasks = tasks.Where(x => x.Course!.CollegeId == offeringCollegeId);
        var normalizedCourseKeyword = Normalize(courseKeyword);
        if (normalizedCourseKeyword is not null)
            tasks = tasks.Where(x =>
                x.Course!.Code.Contains(normalizedCourseKeyword) ||
                x.Course.Name.Contains(normalizedCourseKeyword));

        var scheduleEntries = db.ScheduleEntries.AsNoTracking()
            .Where(x => x.SchedulePlan!.Status == SchedulePlanStatus.Published &&
                        x.Kind == ScheduleEntryKind.Experiment &&
                        x.ClassroomId.HasValue &&
                        access.AccessibleTeachingTasks().Select(task => task.Id).Contains(x.TeachingTaskId))
            .Where(x => !academicTermId.HasValue || x.SchedulePlan!.AcademicTermId == academicTermId.Value)
            .Where(x => !offeringCollegeId.HasValue || x.TeachingTask!.Course!.CollegeId == offeringCollegeId.Value)
            .Where(x => normalizedCourseKeyword == null ||
                        x.TeachingTask!.Course!.Code.Contains(normalizedCourseKeyword) ||
                        x.TeachingTask.Course.Name.Contains(normalizedCourseKeyword));
        var taskTotal = await tasks.CountAsync(cancellationToken);
        var scheduleEntryTotal = await scheduleEntries.CountAsync(cancellationToken);

        var periods = db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.IsEnabled);
        if (academicTermId.HasValue)
            periods = periods.Where(x => x.AcademicTermId == academicTermId);
        var periodItems = await periods
            .OrderBy(x => x.PeriodNumber)
            .Select(x => new ExperimentPeriodOption(
                x.AcademicTermId,
                x.PeriodNumber,
                x.Name,
                x.StartsAt.ToString("HH:mm"),
                x.EndsAt.ToString("HH:mm")))
            .ToListAsync(cancellationToken);
        if (academicTermId.HasValue && periodItems.Count == 0)
        {
            periodItems = Enumerable.Range(1, 12)
                .Select(period => new ExperimentPeriodOption(
                    academicTermId.Value,
                    period,
                    SharedResourceText.Get("Exports.Timetable.Period", period),
                    "",
                    ""))
                .ToList();
        }

        return ExperimentResult.Found(new
        {
            TaskTotal = taskTotal,
            TasksTruncated = taskTotal > 200,
            Tasks = await tasks
                .OrderByDescending(x => x.AcademicTerm!.StartDate)
                .ThenBy(x => x.Course!.Code)
                .ThenBy(x => x.TaskNumber)
                .Select(x => new
                {
                    x.Id,
                    x.TaskNumber,
                    x.Name,
                    x.AcademicTermId,
                    x.CourseId,
                    x.SchedulingMode,
                    TermName = x.AcademicTerm!.Name,
                    TermStartDate = x.AcademicTerm.StartDate,
                    TermEndDate = x.AcademicTerm.EndDate,
                    CourseCode = x.Course!.Code,
                    CourseName = x.Course.Name,
                    CollegeName = x.Course.College!.Name,
                    TeacherNames = x.Teachers
                        .OrderByDescending(item => item.IsPrimary)
                        .ThenBy(item => item.Teacher!.TeacherNumber)
                        .Select(item => item.Teacher!.Name),
                    ClassNames = x.Classes
                        .OrderBy(item => item.AdministrativeClass!.Code)
                        .Select(item => item.AdministrativeClass!.Name)
                })
                .Take(200)
                .ToListAsync(cancellationToken),
            Colleges = await access.AccessibleTeachingTasks().AsNoTracking()
                .Where(x => !academicTermId.HasValue || x.AcademicTermId == academicTermId.Value)
                .Select(x => new { x.Course!.CollegeId, CollegeName = x.Course.College!.Name })
                .Distinct()
                .OrderBy(x => x.CollegeName)
                .ToListAsync(cancellationToken),
            ScheduleEntryTotal = scheduleEntryTotal,
            ScheduleEntriesTruncated = scheduleEntryTotal > 500,
            ScheduleEntries = await scheduleEntries
                .OrderBy(x => x.TeachingTask!.Course!.Code)
                .ThenBy(x => x.TeachingTask!.TaskNumber)
                .ThenBy(x => x.DayOfWeek)
                .ThenBy(x => x.StartPeriod)
                .Select(x => new
                {
                    x.Id,
                    x.TeachingTaskId,
                    TaskNumber = x.TeachingTask!.TaskNumber,
                    CourseCode = x.TeachingTask.Course!.Code,
                    CourseName = x.TeachingTask.Course.Name,
                    x.DayOfWeek,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartWeek,
                    x.EndWeek,
                    x.WeekPattern,
                    ClassNames = x.TeachingTask!.Classes
                        .OrderBy(item => item.AdministrativeClass!.Code)
                        .Select(item => item.AdministrativeClass!.Name),
                    ClassroomName = x.Classroom!.Name,
                    BuildingName = x.Classroom.Building!.Name,
                    CampusName = x.Classroom.Building.Campus!.Name
                })
                .Take(500)
                .ToListAsync(cancellationToken),
            Classrooms = await db.Classrooms.AsNoTracking()
                .Where(x => x.IsEnabled && x.AvailabilityStatus == ClassroomAvailabilityStatus.Normal)
                .OrderBy(x => x.Building!.Campus!.SortOrder)
                .ThenBy(x => x.Building!.SortOrder)
                .ThenBy(x => x.SortOrder)
                .Select(x => new
                {
                    x.Id,
                    x.Name,
                    BuildingName = x.Building!.Name,
                    CampusName = x.Building.Campus!.Name,
                    x.Capacity
                    ,
                    x.TeachingVenueNature
                })
                .ToListAsync(cancellationToken),
            Teachers = await access.AccessibleTeachingTasks().AsNoTracking()
                .SelectMany(x => x.Teachers)
                .Where(x => x.Teacher != null && x.Teacher.Status == TeacherStatus.Active)
                .Select(x => new
                {
                    x.TeachingTaskId,
                    x.TeacherId,
                    TeacherNumber = x.Teacher!.TeacherNumber,
                    TeacherName = x.Teacher.Name
                })
                .Distinct()
                .OrderBy(x => x.TeacherNumber)
                .ToListAsync(cancellationToken),
            Periods = periodItems
        });
    }

    public async Task<ExperimentResult> GetManagementProjects(
        Guid? academicTermId,
        ExperimentArrangementMode? arrangementMode,
        ExperimentProjectStatus? status,
        Guid? offeringCollegeId,
        string? courseKeyword,
        string? classKeyword,
        string? teacherKeyword,
        string? taskKeyword,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = 20)
    {
        // 项目列表按任课教学任务授权。场次的名单、取消和代选仍由
        // CanManageSession 限制到已绑定的指导教师，不能以此反向过滤项目：
        // 草稿尚未安排场次，集中安排项目也没有独立的场次指导教师绑定。
        var source = access.ScopedProjects().AsNoTracking();
        var scope = access.Scope;
        if (academicTermId.HasValue)
            source = source.Where(x =>
                x.TeachingTask!.AcademicTermId == academicTermId);
        if (arrangementMode.HasValue)
            source = source.Where(x =>
                x.ArrangementMode == arrangementMode);
        if (status.HasValue)
            source = source.Where(x => x.Status == status);

        var normalizedCourseKeyword = Normalize(courseKeyword);
        var normalizedClassKeyword = Normalize(classKeyword);
        var normalizedTeacherKeyword = Normalize(teacherKeyword);
        var normalizedTaskKeyword = Normalize(taskKeyword);
        var taskSource = access.AccessibleTeachingTasks().AsNoTracking()
            .Where(task => source.Select(project => project.TeachingTaskId).Contains(task.Id));
        if (academicTermId.HasValue)
            taskSource = taskSource.Where(x => x.AcademicTermId == academicTermId);
        if (offeringCollegeId.HasValue)
            taskSource = taskSource.Where(x => x.Course!.CollegeId == offeringCollegeId);
        if (normalizedCourseKeyword is not null)
            taskSource = taskSource.Where(x =>
                x.Course!.Code.Contains(normalizedCourseKeyword) ||
                x.Course.Name.Contains(normalizedCourseKeyword));
        if (normalizedClassKeyword is not null)
            taskSource = taskSource.Where(x => x.Classes.Any(item =>
                item.AdministrativeClass!.Code.Contains(normalizedClassKeyword) ||
                item.AdministrativeClass.Name.Contains(normalizedClassKeyword)));
        if (normalizedTeacherKeyword is not null)
            taskSource = taskSource.Where(x => x.Teachers.Any(item =>
                item.Teacher!.TeacherNumber.Contains(normalizedTeacherKeyword) ||
                item.Teacher.Name.Contains(normalizedTeacherKeyword)));
        if (normalizedTaskKeyword is not null)
            taskSource = taskSource.Where(x =>
                x.TaskNumber.Contains(normalizedTaskKeyword) ||
                x.Name.Contains(normalizedTaskKeyword));

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var total = await taskSource.CountAsync(cancellationToken);
        var taskIds = await taskSource
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var items = await source
            .Where(x => taskIds.Contains(x.TeachingTaskId))
            .OrderByDescending(x => x.Status == ExperimentProjectStatus.Published)
            .ThenBy(x => x.StartDate)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.ScheduleEntryId,
                x.ScheduleWeek,
                x.Code,
                x.Name,
                x.ArrangementMode,
                x.Description,
                x.Requirements,
                x.StartDate,
                x.EndDate,
                x.SelectionStartsAt,
                x.SelectionEndsAt,
                x.Status,
                x.PublishedAt,
                x.ClosedAt,
                TeachingTaskStatus = x.TeachingTask!.Status,
                AcademicTermId = x.TeachingTask!.AcademicTermId,
                TermName = x.TeachingTask.AcademicTerm!.Name,
                TaskNumber = x.TeachingTask.TaskNumber,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                CollegeName = x.TeachingTask.Course.College!.Name,
                TeacherNames = x.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                ClassNames = x.TeachingTask.Classes
                    .OrderBy(item => item.AdministrativeClass!.Code)
                    .Select(item => item.AdministrativeClass!.Name),
                ScheduleEntry = x.ScheduleEntryId == null ? null : new
                {
                    x.ScheduleEntry!.DayOfWeek,
                    x.ScheduleEntry.StartPeriod,
                    x.ScheduleEntry.PeriodCount,
                    x.ScheduleEntry.StartWeek,
                    x.ScheduleEntry.EndWeek,
                    x.ScheduleEntry.WeekPattern,
                    ProjectWeek = x.ScheduleWeek,
                    ClassroomName = x.ScheduleEntry.Classroom!.Name,
                    BuildingName = x.ScheduleEntry.Classroom.Building!.Name,
                    CampusName = x.ScheduleEntry.Classroom.Building.Campus!.Name
                },
                Sessions = x.Sessions
                    .OrderBy(item => item.SessionDate)
                    .ThenBy(item => item.StartPeriod)
                    .Select(item => new
                    {
                        item.Id,
                        item.SessionDate,
                        item.StartPeriod,
                        item.PeriodCount,
                        item.Capacity,
                        item.ReservedCount,
                        item.Notes,
                        item.Status,
                        item.ClassroomId,
                        ClassroomName = item.Classroom!.Name,
                        BuildingName = item.Classroom.Building!.Name,
                        CampusName = item.Classroom.Building.Campus!.Name
                        ,
                        InstructorNames = item.Instructors
                            .OrderBy(instructor => instructor.Teacher!.TeacherNumber)
                            .Select(instructor => instructor.Teacher!.Name)
                        ,
                        InstructorTeacherIds = item.Instructors
                            .Select(instructor => instructor.TeacherId)
                        ,
                        CanManage = scope.Scope != DataScope.Self ||
                            item.Instructors.Any(instructor =>
                                instructor.Teacher!.UserId == scope.UserId)
                    })
            })
            .ToListAsync(cancellationToken);

        return ExperimentResult.Found(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    public async Task<ExperimentResult> GetStudentProjects(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var student = await access.CurrentStudentAsync(cancellationToken);
        if (student is null)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.StudentProfile.NotLinked"));

        var taskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, student.Id);
        var source = db.ExperimentProjects.AsNoTracking()
            .Where(x =>
                taskIds.Contains(x.TeachingTaskId) &&
                (x.Status == ExperimentProjectStatus.Published ||
                 x.Status == ExperimentProjectStatus.Closed));
        if (academicTermId.HasValue)
            source = source.Where(x =>
                x.TeachingTask!.AcademicTermId == academicTermId);

        return ExperimentResult.Found(await source
            .OrderByDescending(x => x.Status == ExperimentProjectStatus.Published)
            .ThenBy(x => x.EndDate)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.ArrangementMode,
                x.ScheduleEntryId,
                x.ScheduleWeek,
                x.Description,
                x.Requirements,
                x.StartDate,
                x.EndDate,
                x.SelectionStartsAt,
                x.SelectionEndsAt,
                x.Status,
                TeachingTaskStatus = x.TeachingTask!.Status,
                AcademicTermId = x.TeachingTask!.AcademicTermId,
                TermName = x.TeachingTask.AcademicTerm!.Name,
                TaskNumber = x.TeachingTask.TaskNumber,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                TeacherNames = x.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                ScheduleEntry = x.ScheduleEntryId == null ? null : new
                {
                    x.ScheduleEntry!.DayOfWeek,
                    x.ScheduleEntry.StartPeriod,
                    x.ScheduleEntry.PeriodCount,
                    x.ScheduleEntry.StartWeek,
                    x.ScheduleEntry.EndWeek,
                    x.ScheduleEntry.WeekPattern,
                    ProjectWeek = x.ScheduleWeek,
                    ClassroomName = x.ScheduleEntry.Classroom!.Name,
                    BuildingName = x.ScheduleEntry.Classroom.Building!.Name,
                    CampusName = x.ScheduleEntry.Classroom.Building.Campus!.Name
                },
                Sessions = x.Sessions
                    .Where(item => item.Status == ExperimentSessionStatus.Scheduled)
                    .OrderBy(item => item.SessionDate)
                    .ThenBy(item => item.StartPeriod)
                    .Select(item => new
                    {
                        item.Id,
                        item.SessionDate,
                        item.StartPeriod,
                        item.PeriodCount,
                        item.Capacity,
                        item.ReservedCount,
                        RemainingCount = item.Capacity - item.ReservedCount,
                        item.Notes,
                        ClassroomName = item.Classroom!.Name,
                        BuildingName = item.Classroom.Building!.Name,
                        CampusName = item.Classroom.Building.Campus!.Name
                        ,
                        InstructorNames = item.Instructors
                            .OrderBy(instructor => instructor.Teacher!.TeacherNumber)
                            .Select(instructor => instructor.Teacher!.Name)
                    }),
                MyBooking = x.Bookings
                    .Where(item =>
                        item.StudentId == student.Id &&
                        item.Status == ExperimentBookingStatus.Booked)
                    .Select(item => new
                    {
                        item.Id,
                        item.ExperimentSessionId,
                        item.BookedAt
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken));
    }

    public async Task<ExperimentResult> GetPublishJob(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.ExamPublishJobs.AsNoTracking().FirstOrDefaultAsync(x =>
            x.Id == jobId && x.Kind == ExamPublishJobKind.ExperimentProjects &&
            x.RequestedByUserId == access.Scope.UserId,
            cancellationToken);
        if (job is null) return ExperimentResult.Missing();
        return ExperimentResult.Found(new
        {
            job.Id,
            job.Status,
            CurrentStep = SharedResourceText.Get($"Experiments.Job.{job.Status}"),
            ErrorMessage = job.Status == ExamPublishJobStatus.Failed
                ? ExperimentPublication.ErrorMessage(job.ErrorMessage) : null,
            job.StartedAt,
            job.CompletedAt
        });
    }
}
