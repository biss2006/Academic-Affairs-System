using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application;

internal sealed class TeacherCourseAccess(AppDbContext db, CurrentUserScope current)
{
    public IQueryable<TeacherCourseApplication> Applications =>
        current.RestrictedCollegeId is { } collegeId
            ? db.TeacherCourseApplications.Where(x => x.Teacher!.CollegeId == collegeId)
            : db.TeacherCourseApplications;

    private IQueryable<Teacher> ActiveTeachers =>
        db.Teachers.Where(x => x.Status == TeacherStatus.Active && !x.IsArchived);

    public Task<Guid?> CurrentTeacherIdAsync(CancellationToken ct) =>
        ActiveTeachers.Where(x => x.UserId == current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);

    public Task<bool> CanAssignAsync(Guid teacherId, CancellationToken ct)
    {
        var teachers = ActiveTeachers.Where(x => x.Id == teacherId);
        if (current.RestrictedCollegeId is { } collegeId)
            teachers = teachers.Where(x => x.CollegeId == collegeId);
        return teachers.AnyAsync(ct);
    }
}
