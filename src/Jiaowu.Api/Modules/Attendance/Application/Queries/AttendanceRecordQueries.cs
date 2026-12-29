using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Attendance.Application.Queries;

internal sealed class AttendanceRecordQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<AttendanceRecordResult> GetMyRecords(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return new AttendanceRecordResult.Conflict("Attendance.StudentProfile.NotLinked");

        var source = SubmittedRecords(academicTermId)
            .Where(r => r.StudentId == studentId.Value);

        return new AttendanceRecordResult.Records(await source
            .OrderByDescending(r => r.AttendanceSheet!.AttendanceDate)
            .Select(r => new
            {
                r.AttendanceSheetId,
                r.AttendanceSheet!.TeachingTaskId,
                SheetName = r.AttendanceSheet!.Name,
                r.AttendanceSheet.AttendanceDate,
                TaskNumber = r.AttendanceSheet.TeachingTask!.TaskNumber,
                CourseCode = r.AttendanceSheet.TeachingTask.Course!.Code,
                CourseName = r.AttendanceSheet.TeachingTask.Course.Name,
                TeacherNames = r.AttendanceSheet.TeachingTask.Teachers
                    .OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name),
                r.Status,
                r.Notes,
                r.AppealStatus,
                r.AppealReason,
                r.AppealSubmittedAt,
                r.AppealReviewComment,
                r.AppealReviewedAt
            })
            .ToListAsync(cancellationToken));
    }

    public async Task<AttendanceRecordResult> GetCounselorRecords(
        Guid? academicTermId,
        Guid? classId,
        bool? withAppeal,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var classIds = await db.AdministrativeClasses
            .Where(c => c.CounselorUserId == userId)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);
        if (classIds.Count == 0)
            return new AttendanceRecordResult.Conflict("Attendance.Counselor.NoClassesLinked");

        if (classId.HasValue && !classIds.Contains(classId.Value))
            return new AttendanceRecordResult.Conflict("Attendance.Counselor.NotAssignedToClass");

        var targetClassIds = classId.HasValue
            ? [classId.Value]
            : classIds;

        var source = SubmittedRecords(academicTermId)
            .WhereIn(targetClassIds, r => r.Student!.AdministrativeClassId);
        if (withAppeal == true)
            source = source.Where(r => r.AppealStatus == AttendanceAppealStatus.Pending);

        return new AttendanceRecordResult.Records(await source
            .OrderByDescending(r => r.AttendanceSheet!.AttendanceDate)
            .Select(r => new
            {
                r.AttendanceSheetId,
                SheetName = r.AttendanceSheet!.Name,
                r.AttendanceSheet.AttendanceDate,
                TaskNumber = r.AttendanceSheet.TeachingTask!.TaskNumber,
                CourseCode = r.AttendanceSheet.TeachingTask.Course!.Code,
                CourseName = r.AttendanceSheet.TeachingTask.Course.Name,
                StudentNumber = r.Student!.StudentNumber,
                StudentName = r.Student.Name,
                ClassName = r.Student.AdministrativeClass!.Name,
                r.Status,
                r.Notes,
                r.AppealStatus,
                r.AppealReason,
                r.AppealSubmittedAt,
                r.AppealReviewComment
            })
            .ToListAsync(cancellationToken));
    }

    private IQueryable<AttendanceRecord> SubmittedRecords(Guid? academicTermId)
    {
        var source = db.AttendanceRecords.AsNoTracking()
            .Where(r => r.AttendanceSheet!.Status == AttendanceSheetStatus.Submitted);
        return academicTermId.HasValue
            ? source.Where(r => r.AttendanceSheet!.TeachingTask!.AcademicTermId == academicTermId)
            : source;
    }
}
