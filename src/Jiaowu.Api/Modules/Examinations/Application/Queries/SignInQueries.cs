using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal sealed record SignInFile(byte[] Bytes, string Name);

internal sealed class SignInQueries(AppDbContext db)
{
    public async Task<ExamResult> StatusAsync(Guid jobId, CancellationToken token)
    {
        var job = await db.ExamSignInExportJobs.AsNoTracking()
            .Where(x => x.Id == jobId && db.ExamPlans.Any(plan => plan.Id == x.PlanId))
            .Select(x => new
            {
                x.Id, x.PlanId, x.Status, x.FileName, x.FileSize, x.CurrentStep, x.ErrorMessage,
                x.CreatedAt, x.StartedAt, x.CompletedAt
            }).SingleOrDefaultAsync(token);
        if (job is null) return ExamResult.Missing();
        return ExamResult.Found(new
        {
            job.Id, job.PlanId, Status = job.Status.ToString(), job.FileName, job.FileSize,
            CurrentStep = ExamJobText.Read(job.CurrentStep),
            ErrorMessage = ExamJobText.Read(job.ErrorMessage),
            job.CreatedAt, job.StartedAt, job.CompletedAt
        });
    }

    public async Task<ExamResult> DownloadAsync(Guid jobId, CancellationToken token)
    {
        var file = await db.ExamSignInExportJobs.AsNoTracking()
            .Where(x => x.Id == jobId && x.Status == ExamSignInExportJobStatus.Succeeded &&
                db.ExamPlans.Any(plan => plan.Id == x.PlanId))
            .Select(x => new { x.FileBytes, x.FileName }).SingleOrDefaultAsync(token);
        if (file?.FileBytes is not { Length: > 0 }) return ExamResult.Missing();
        return ExamResult.Found(new SignInFile(file.FileBytes, file.FileName ??
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.ExamAttendanceSheet"), ".xlsx")));
    }

    public async Task<ExamResult> ExportAsync(Guid id, SignInFilter filter, CancellationToken token)
    {
        var plan = await db.ExamPlans.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Name, TermName = x.AcademicTerm!.Name }).SingleOrDefaultAsync(token);
        if (plan is null) return ExamResult.Missing();

        var roomQuery = db.ExamRooms.AsNoTracking()
            .Include(x => x.Course)
            .Include(x => x.Classroom)
                .ThenInclude(x => x!.Building)
            .Include(x => x.Invigilators)
                .ThenInclude(x => x.Teacher)
            .Include(x => x.SessionLinks)
                .ThenInclude(x => x.ExamSession)
                    .ThenInclude(x => x!.TeachingTask)
            .Include(x => x.Seats)
                .ThenInclude(x => x.Student)
                    .ThenInclude(x => x!.AdministrativeClass)
            .Where(x => x.ExamPlanId == id);
        if (filter.StartDate.HasValue)
            roomQuery = roomQuery.Where(x => x.ExamDate >= filter.StartDate.Value);
        if (filter.EndDate.HasValue)
            roomQuery = roomQuery.Where(x => x.ExamDate <= filter.EndDate.Value);
        if (filter.BuildingId.HasValue)
            roomQuery = roomQuery.Where(
                x => x.Classroom!.BuildingId == filter.BuildingId.Value);
        if (filter.ClassroomId.HasValue)
            roomQuery = roomQuery.Where(
                x => x.ClassroomId == filter.ClassroomId.Value);
        if (filter.Keyword is not null)
        {
            roomQuery = roomQuery.Where(x =>
                x.Course!.Code.Contains(filter.Keyword) ||
                x.Course.Name.Contains(filter.Keyword) ||
                x.SessionLinks.Any(link =>
                    link.ExamSession!.TeachingTask!.TaskNumber.Contains(filter.Keyword) ||
                    link.ExamSession.TeachingTask.Course!.Code.Contains(filter.Keyword) ||
                    link.ExamSession.TeachingTask.Course.Name.Contains(filter.Keyword)));
        }

        var rooms = await roomQuery
            .OrderBy(x => x.ExamDate)
            .ThenBy(x => x.StartPeriod)
            .ThenBy(x => x.Classroom!.Building!.Name)
            .ThenBy(x => x.Classroom!.Name).ThenBy(x => x.Id)
            .AsSplitQuery()
            .ToListAsync(token);

        var legacySessionQuery = db.ExamSessions.AsNoTracking()
            .Where(x => x.ExamPlanId == id)
            .Where(x => !x.RoomLinks.Any());
        if (filter.StartDate.HasValue)
            legacySessionQuery = legacySessionQuery.Where(
                x => x.ExamDate >= filter.StartDate.Value);
        if (filter.EndDate.HasValue)
            legacySessionQuery = legacySessionQuery.Where(
                x => x.ExamDate <= filter.EndDate.Value);
        if (filter.BuildingId.HasValue)
            legacySessionQuery = legacySessionQuery.Where(
                x => x.Classroom != null &&
                     x.Classroom.BuildingId == filter.BuildingId.Value);
        if (filter.ClassroomId.HasValue)
            legacySessionQuery = legacySessionQuery.Where(
                x => x.ClassroomId == filter.ClassroomId.Value);
        if (filter.Keyword is not null)
        {
            legacySessionQuery = legacySessionQuery.Where(x =>
                x.TeachingTask!.TaskNumber.Contains(filter.Keyword) ||
                x.TeachingTask.Course!.Code.Contains(filter.Keyword) ||
                x.TeachingTask.Course.Name.Contains(filter.Keyword));
        }

        var legacySessions = await legacySessionQuery
            .OrderBy(x => x.ExamDate)
            .ThenBy(x => x.StartPeriod).ThenBy(x => x.Id)
            .Select(session => new
            {
                session.Id,
                session.TeachingTaskId,
                session.ExamDate,
                session.StartsAt,
                session.EndsAt,
                CourseCode = session.TeachingTask!.Course!.Code,
                CourseName = session.TeachingTask.Course.Name,
                session.TeachingTask.TaskNumber,
                BuildingName = session.Classroom != null
                    ? session.Classroom.Building!.Name
                    : null,
                ClassroomName = session.Classroom != null
                    ? session.Classroom.Name
                    : null,
                InvigilatorNames = session.Invigilators
                    .OrderBy(item => item.Teacher!.TeacherNumber)
                    .Select(item => item.Teacher!.Name)
            })
            .ToListAsync(token);

        if (rooms.Count == 0 && legacySessions.Count == 0)
            return ExamResult.Conflict(SharedResourceText.Get(filter.HasConditions
                ? "Exams.Job.SignInEmpty" : "Exams.Export.NoSessions"));

        var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(
            db,
            legacySessions.Select(x => x.TeachingTaskId),
            token);
        var studentsByTask = roster.ToLookup(x => x.TeachingTaskId);
        var seatSessionIds = rooms.SelectMany(room => room.Seats).Select(seat => seat.ExamSessionId).Distinct().ToArray();
        var taskBySession = seatSessionIds.Length == 0 ? new Dictionary<Guid, Guid>() :
            await db.ExamSessions.AsNoTracking().WhereIn(seatSessionIds, session => session.Id)
                .ToDictionaryAsync(session => session.Id, session => session.TeachingTaskId, token);
        var blockedSeats = await TeachingTaskRosterQuery.LoadBlockedPairsAsync(db, taskBySession.Values,
            rooms.SelectMany(room => room.Seats).Select(seat => seat.StudentId), token);
        var approvalExclusions = await ExamApprovalExclusions.LoadAsync(db,
            taskBySession.Values.Concat(legacySessions.Select(x => x.TeachingTaskId)), token);

        var sheets = rooms.Select(room => new ExamSignInSessionData(
                room.Id,
                room.ExamDate,
                room.StartsAt,
                room.EndsAt,
                room.Course!.Code,
                room.Course.Name,
                string.Join(
                    SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"),
                    room.SessionLinks
                        .Select(link =>
                            link.ExamSession!.TeachingTask!.TaskNumber)
                        .Distinct()
                        .OrderBy(x => x)),
                room.Classroom!.Building!.Name,
                room.Classroom.Name,
                room.Invigilators
                    .OrderBy(item => item.Teacher!.TeacherNumber)
                    .Select(item => item.Teacher!.Name)
                    .ToList(),
                room.Seats
                    .Where(seat => taskBySession.TryGetValue(seat.ExamSessionId, out var taskId) &&
                        !blockedSeats.Contains((taskId, seat.StudentId)) && !approvalExclusions.Contains((taskId, seat.StudentId)))
                    .OrderBy(seat => seat.SeatNumber)
                    .Select(seat => new ExamSignInStudentData(
                        seat.StudentId,
                        seat.Student!.StudentNumber,
                        seat.Student.Name,
                        seat.Student.AdministrativeClass!.Name,
                        seat.SeatNumber))
                    .ToList()))
            .Concat(legacySessions.Select(session =>
                new ExamSignInSessionData(
                    session.Id,
                    session.ExamDate,
                    session.StartsAt,
                    session.EndsAt,
                    session.CourseCode,
                    session.CourseName,
                    session.TaskNumber,
                    session.BuildingName,
                    session.ClassroomName,
                    session.InvigilatorNames.ToList(),
                    studentsByTask[session.TeachingTaskId]
                        .Select((student, index) =>
                            new ExamSignInStudentData(
                                student.StudentId,
                                student.StudentNumber,
                                student.Name,
                                student.ClassName,
                                index + 1)).Where(student => !approvalExclusions.Contains((session.TeachingTaskId, student.StudentId)))
                        .ToList())))
            .ToList();

        var data = new ExamSignInWorkbookData(plan.Name, plan.TermName, sheets);
        token.ThrowIfCancellationRequested();
        var bytes = ExamSignInWorkbookExporter.Create(data);
        return ExamResult.Found(new SignInFile(bytes, DownloadFileName.Export(
            SharedResourceText.Get("Exports.FileNames.ExamAttendanceSheet"), ".xlsx", plan.Name)));
    }
}
