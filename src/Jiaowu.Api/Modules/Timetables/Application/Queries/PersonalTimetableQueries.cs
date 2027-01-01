using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Timetables.Application.Queries;

internal sealed class PersonalTimetableQueries(AppDbContext db, TimetableDataService timetableDataService)
{
    public Task<Guid?> ClassIdAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => (Guid?)x.AdministrativeClassId)
            .FirstOrDefaultAsync(cancellationToken);

    // Personal rosters must not use the shared published class cache.
    public async Task<(bool Linked, TimetableData? Data)> LoadAsync(
        Guid userId, Guid? academicTermId, CancellationToken cancellationToken)
    {
        var student = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new { x.Id, x.AdministrativeClassId, x.StudentNumber, x.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (student is not null)
        {
            var result = await timetableDataService.BuildAsync(
                TimetableResourceType.Class, student.AdministrativeClassId, academicTermId, null,
                false, student.Id, new TimetableStudentDto(student.StudentNumber, student.Name),
                cancellationToken);
            return (true, result);
        }

        var teacher = await db.Teachers.AsNoTracking()
            .Where(x => x.UserId == userId && x.Status == TeacherStatus.Active)
            .Select(x => new { x.Id })
            .FirstOrDefaultAsync(cancellationToken);
        if (teacher is null) return (false, null);
        var teacherResult = await timetableDataService.BuildAsync(
            TimetableResourceType.Teacher, teacher.Id, academicTermId, null, false, null, null,
            cancellationToken);
        return (true, teacherResult);
    }
}
