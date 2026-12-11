using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Facilities;

public sealed class ClassroomRepairNotificationService(AppDbContext db)
{
    public async Task NotifyInitialTeachersAsync(
        ClassroomRepairTicket ticket,
        CancellationToken cancellationToken)
    {
        if (ticket.InitialTeacherNotifiedAt.HasValue) return;
        var reportDate = ChinaToday(ticket.AssignedAt ?? ticket.CreatedAt);
        await NotifyTeachersAsync(ticket, reportDate.AddDays(1), reportDate.AddDays(2), cancellationToken);
        ticket.InitialTeacherNotifiedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> NotifyEscalatedTeachersAsync(CancellationToken cancellationToken)
    {
        var now = ChinaNow();
        if (now.TimeOfDay < new TimeSpan(18, 0, 0)) return 0;
        var tickets = await db.ClassroomRepairTickets
            .Where(x => (x.Status == ClassroomRepairTicketStatus.Assigned || x.Status == ClassroomRepairTicketStatus.InProgress) &&
                        x.InitialTeacherNotifiedAt != null &&
                        x.EscalationTeacherNotifiedAt == null)
            .ToListAsync(cancellationToken);
        var sent = 0;
        foreach (var ticket in tickets)
        {
            var reportDate = ChinaToday(ticket.AssignedAt ?? ticket.CreatedAt);
            if (now.Date < reportDate.AddDays(2).ToDateTime(TimeOnly.MinValue)) continue;
            await NotifyTeachersAsync(ticket, reportDate.AddDays(3), reportDate.AddDays(4), cancellationToken);
            ticket.EscalationTeacherNotifiedAt = DateTime.UtcNow;
            sent++;
        }
        if (sent > 0) await db.SaveChangesAsync(cancellationToken);
        return sent;
    }

    private async Task NotifyTeachersAsync(
        ClassroomRepairTicket ticket,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var terms = await db.AcademicTerms.AsNoTracking()
            .Where(x => !x.IsArchived && x.StartDate <= toDate && x.EndDate >= fromDate)
            .ToListAsync(cancellationToken);
        var userIds = new HashSet<Guid>();
        foreach (var term in terms)
        {
            for (var date = Max(fromDate, term.StartDate); date <= Min(toDate, term.EndDate); date = date.AddDays(1))
            {
                var (week, day) = ClassroomReservationAvailabilityService.ResolveTeachingWeek(term, date);
                var ids = await db.ScheduleEntries.AsNoTracking()
                    .Where(x => x.ClassroomId == ticket.ClassroomId &&
                                x.SchedulePlan!.AcademicTermId == term.Id &&
                                x.SchedulePlan.Status == SchedulePlanStatus.Published &&
                                x.DayOfWeek == day && x.StartWeek <= week && x.EndWeek >= week)
                    .SelectMany(x => x.TeachingTask!.Teachers
                        .Where(teacher => teacher.Teacher!.UserId.HasValue)
                        .Select(teacher => new { x.WeekPattern, UserId = teacher.Teacher!.UserId!.Value }))
                    .ToListAsync(cancellationToken);
                foreach (var item in ids.Where(x => FreeClassroomRules.MatchesWeek(x.WeekPattern, week)))
                    userIds.Add(item.UserId);
            }
        }

        if (userIds.Count == 0) return;
        var classroomName = await db.Classrooms.AsNoTracking().Where(x => x.Id == ticket.ClassroomId)
            .Select(x => x.Building!.Name + " · " + x.Name).FirstAsync(cancellationToken);
        await NotificationService.SendToUserIdsAsync(
            db, userIds, NotificationText.Resource("Notifications.Templates.ClassroomRepairs.FaultTitle"),
            NotificationText.Resource("Notifications.Templates.ClassroomRepairs.FaultDetail", classroomName, ticket.FaultItem),
            "/course-adjustments", cancellationToken, NotificationCategory.Schedule);
    }

    private static DateTime ChinaNow() => DateTime.UtcNow.AddHours(8);
    private static DateOnly ChinaToday(DateTime utc) => DateOnly.FromDateTime(utc.AddHours(8));
    private static DateOnly Max(DateOnly left, DateOnly right) => left > right ? left : right;
    private static DateOnly Min(DateOnly left, DateOnly right) => left < right ? left : right;
}

public sealed class ClassroomRepairNotificationWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ClassroomRepairNotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<ClassroomRepairNotificationService>();
                var pending = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ClassroomRepairTickets
                    .Where(x => (x.Status == ClassroomRepairTicketStatus.Assigned || x.Status == ClassroomRepairTicketStatus.InProgress) && x.InitialTeacherNotifiedAt == null)
                    .ToListAsync(stoppingToken);
                foreach (var ticket in pending)
                {
                    try { await service.NotifyInitialTeachersAsync(ticket, stoppingToken); }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        logger.LogWarning(exception, "Failed to retry initial teacher notification for repair ticket {TicketId}.", ticket.Id);
                    }
                }
                var count = await service.NotifyEscalatedTeachersAsync(stoppingToken);
                if (count > 0) logger.LogInformation("Sent repair escalation notifications for {Count} tickets.", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogError(exception, "Repair notification scan failed."); }
            if (!await timer.WaitForNextTickAsync(stoppingToken)) break;
        }
    }
}
