using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.TeachingMonitoring.Contracts;

namespace Jiaowu.Api.Modules.TeachingMonitoring.Application;

internal sealed class MonitoringAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal bool SchoolManager => currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin);
    internal bool CanManage => SchoolManager || currentUserDataScope.Current.IsInRole(SystemRoles.CollegeAdmin);

    internal Guid UserId => currentUserDataScope.Current.UserId;

    internal IQueryable<TeachingTask> ScopedTasks()
    {
        var source = db.TeachingTasks.AsQueryable();
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College && scope.CollegeId.HasValue)
            return source.Where(task => task.Course!.CollegeId == scope.CollegeId.Value);
        return source.Where(_ => false);
    }

    internal IQueryable<TeachingTask> VisibleTasks() => ScopedTasks().AsNoTracking()
        .Where(task => task.Status == TeachingTaskStatus.Published || task.Status == TeachingTaskStatus.Closed);

    internal const int DefaultGraceDays = 7;

    internal static DateTime DefaultDeadline(DateOnly endDate) =>
        endDate.ToDateTime(TimeOnly.MaxValue).AddDays(DefaultGraceDays);

    internal async Task<TeachingMonitoringSettingDto?> GetEffectiveSettingAsync(
        Guid academicTermId,
        CancellationToken cancellationToken)
    {
        var value = await db.TeachingMonitoringSettings.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId)
            .Select(x => new TeachingMonitoringSettingDto(x.AcademicTermId, x.GradeDeadline,
                x.ExperimentGradeDeadline, x.ReminderCooldownHours, true))
            .FirstOrDefaultAsync(cancellationToken);
        if (value is not null) return value;
        var term = await db.AcademicTerms.AsNoTracking().Where(x => x.Id == academicTermId)
            .Select(x => new { x.Id, x.EndDate }).FirstOrDefaultAsync(cancellationToken);
        if (term is null) return null;
        var deadline = DefaultDeadline(term.EndDate);
        return new TeachingMonitoringSettingDto(term.Id, deadline, deadline, 24, false);
    }
}
