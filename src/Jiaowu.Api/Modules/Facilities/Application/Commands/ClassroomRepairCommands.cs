using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Localization;
using System.Security.Claims;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Facilities;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Facilities.Contracts;

namespace Jiaowu.Api.Modules.Facilities.Application.Commands;

internal abstract record RepairResult
{
    internal sealed record Missing : RepairResult;
    internal sealed record Denied : RepairResult;
    internal sealed record Invalid(string Detail) : RepairResult;
    internal sealed record Conflict(string Detail) : RepairResult;
    internal sealed record Saved : RepairResult;
    internal sealed record Reported(Guid Id) : RepairResult;
    internal sealed record EquipmentAdded(ClassroomEquipment Equipment) : RepairResult;
}

internal sealed class ClassroomRepairCommands(
    AppDbContext db,
    ClassroomRepairNotificationService notificationService,
    ILogger logger,
    ClaimsPrincipal actor)
{
    public async Task<RepairResult> CreateAsync(
        Guid classroomId,
        ClassroomRepairCreateRequest request,
        CancellationToken cancellationToken)
    {
        var classroom = await db.Classrooms.FirstOrDefaultAsync(x => x.Id == classroomId && x.IsEnabled, cancellationToken);
        if (classroom is null) return new RepairResult.Missing();
        ClassroomEquipment? equipment = null;
        if (request.ClassroomEquipmentId.HasValue)
        {
            equipment = await db.ClassroomEquipment.FirstOrDefaultAsync(
                x => x.Id == request.ClassroomEquipmentId && x.ClassroomId == classroomId, cancellationToken);
            if (equipment is null) return new RepairResult.Invalid(SharedResourceText.Get("ClassroomRepairs.Messages.EquipmentOutsideClassroom"));
        }
        var ticket = new ClassroomRepairTicket
        {
            ClassroomId = classroomId,
            ClassroomEquipmentId = equipment?.Id,
            Category = request.Category,
            FaultItem = request.FaultItem.Trim(),
            Description = request.Description.Trim(),
            ReporterName = request.ReporterName.Trim(),
            ReporterContact = request.ReporterContact.Trim(),
            ReporterUserId = actor.RepairUserId()
        };
        db.ClassroomRepairTickets.Add(ticket);
        await db.SaveChangesAsync(cancellationToken);
        await NotificationService.SendToRoleAsync(db, SystemRoles.MaintenanceAdmin,
            NotificationText.Resource("Notifications.Templates.ClassroomRepairs.NewTicket"), NotificationText.Resource("Notifications.Templates.ClassroomRepairs.NewTicketDetail", classroom.Name, ticket.FaultItem),
            linkUrl: "/classroom-repairs", cancellationToken: cancellationToken,
            category: NotificationCategory.Schedule);
        return new RepairResult.Reported(ticket.Id);
    }

    public async Task<RepairResult> AssignAsync(Guid id, ClassroomRepairAssignRequest request, CancellationToken cancellationToken)
    {
        var ticket = await db.ClassroomRepairTickets.FindAsync([id], cancellationToken);
        if (ticket is null) return new RepairResult.Missing();
        if (ticket.Status == ClassroomRepairTicketStatus.Completed) return new RepairResult.Conflict(SharedResourceText.Get("ClassroomRepairs.Messages.CannotReassignCompleted"));
        var workerExists = await (from userRole in db.UserRoles
                                  join role in db.Roles on userRole.RoleId equals role.Id
                                  join user in db.Users on userRole.UserId equals user.Id
                                  where userRole.UserId == request.AssignedToUserId && user.IsEnabled &&
                                        role.Name == SystemRoles.MaintenanceStaff
                                  select user.Id).AnyAsync(cancellationToken);
        if (!workerExists) return new RepairResult.Invalid(SharedResourceText.Get("ClassroomRepairs.Messages.InvalidAssignee"));
        var firstConfirmation = ticket.Status == ClassroomRepairTicketStatus.Submitted;
        if (firstConfirmation)
        {
            var classroom = await db.Classrooms.FindAsync([ticket.ClassroomId], cancellationToken);
            if (classroom is null) return new RepairResult.Missing();
            classroom.AvailabilityStatus = ClassroomAvailabilityStatus.UnderRepair;
            if (ticket.ClassroomEquipmentId.HasValue)
            {
                var equipment = await db.ClassroomEquipment.FindAsync([ticket.ClassroomEquipmentId.Value], cancellationToken);
                if (equipment is not null) equipment.IsAvailable = false;
            }
        }
        ticket.AssignedToUserId = request.AssignedToUserId;
        ticket.AssignedByUserId = actor.RepairUserId();
        ticket.AssignedAt = DateTime.UtcNow;
        ticket.Status = ClassroomRepairTicketStatus.Assigned;
        await db.SaveChangesAsync(cancellationToken);
        if (firstConfirmation)
        {
            try { await notificationService.NotifyInitialTeachersAsync(ticket, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Initial teacher notification failed for repair ticket {TicketId}; the notification worker will retry.", ticket.Id);
            }
        }
        await NotificationService.SendAsync(db, request.AssignedToUserId, NotificationText.Resource("Notifications.Templates.ClassroomRepairs.Assigned"),
            NotificationText.Resource("Notifications.Templates.ClassroomRepairs.AssignedDetail", ticket.FaultItem), "/classroom-repairs", cancellationToken,
            NotificationCategory.Schedule);
        return new RepairResult.Saved();
    }

    public async Task<RepairResult> StartAsync(Guid id, CancellationToken cancellationToken)
    {
        var ticket = await FindWorkerTicketAsync(id, cancellationToken);
        if (ticket is null) return new RepairResult.Denied();
        if (ticket.Status == ClassroomRepairTicketStatus.Completed) return new RepairResult.Conflict(SharedResourceText.Get("ClassroomRepairs.Messages.OrderCompleted"));
        if (!ticket.AssignedToUserId.HasValue) return new RepairResult.Conflict(SharedResourceText.Get("ClassroomRepairs.Messages.AssigneeMissing"));
        ticket.Status = ClassroomRepairTicketStatus.InProgress;
        ticket.StartedAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new RepairResult.Saved();
    }

    public async Task<RepairResult> CompleteAsync(Guid id, ClassroomRepairCompleteRequest request, CancellationToken cancellationToken)
    {
        var ticket = await FindWorkerTicketAsync(id, cancellationToken);
        if (ticket is null) return new RepairResult.Denied();
        if (ticket.Status == ClassroomRepairTicketStatus.Completed) return new RepairResult.Conflict(SharedResourceText.Get("ClassroomRepairs.Messages.OrderCompleted"));
        // Older submitted tickets already marked resources unavailable when first reported.
        var wasConfirmed = ticket.Status is ClassroomRepairTicketStatus.Assigned or ClassroomRepairTicketStatus.InProgress ||
            (ticket.Status == ClassroomRepairTicketStatus.Submitted && ticket.InitialTeacherNotifiedAt.HasValue);
        ticket.Status = ClassroomRepairTicketStatus.Completed;
        ticket.CompletedAt = DateTime.UtcNow;
        ticket.RepairResult = request.RepairResult.Trim();
        if (wasConfirmed && ticket.ClassroomEquipmentId.HasValue)
        {
            var hasOtherEquipmentRepair = await db.ClassroomRepairTickets.AnyAsync(x =>
                x.Id != ticket.Id && x.ClassroomEquipmentId == ticket.ClassroomEquipmentId &&
                (x.Status == ClassroomRepairTicketStatus.Assigned || x.Status == ClassroomRepairTicketStatus.InProgress ||
                 (x.Status == ClassroomRepairTicketStatus.Submitted && x.InitialTeacherNotifiedAt != null)), cancellationToken);
            if (!hasOtherEquipmentRepair)
            {
                var equipment = await db.ClassroomEquipment.FindAsync([ticket.ClassroomEquipmentId.Value], cancellationToken);
                if (equipment is not null) equipment.IsAvailable = true;
            }
        }
        if (wasConfirmed)
        {
            var hasOtherConfirmedRepair = await db.ClassroomRepairTickets.AnyAsync(x =>
                x.ClassroomId == ticket.ClassroomId && x.Id != ticket.Id &&
                (x.Status == ClassroomRepairTicketStatus.Assigned || x.Status == ClassroomRepairTicketStatus.InProgress ||
                 (x.Status == ClassroomRepairTicketStatus.Submitted && x.InitialTeacherNotifiedAt != null)), cancellationToken);
            if (!hasOtherConfirmedRepair)
            {
                var classroom = await db.Classrooms.FindAsync([ticket.ClassroomId], cancellationToken);
                if (classroom is not null) classroom.AvailabilityStatus = ClassroomAvailabilityStatus.Normal;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return new RepairResult.Saved();
    }

    public async Task<RepairResult> CreateEquipmentAsync(Guid classroomId, ClassroomEquipmentRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Classrooms.AnyAsync(x => x.Id == classroomId, cancellationToken)) return new RepairResult.Missing();
        var entity = new ClassroomEquipment { ClassroomId = classroomId, Name = request.Name.Trim(), Category = request.Category, Notes = request.Notes?.Trim() };
        db.ClassroomEquipment.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return new RepairResult.EquipmentAdded(entity);
    }

    private async Task<ClassroomRepairTicket?> FindWorkerTicketAsync(Guid id, CancellationToken cancellationToken)
    {
        var ticket = await db.ClassroomRepairTickets.FindAsync([id], cancellationToken);
        if (ticket is null) return null;
        var isManager = actor.ManagesRepairs();
        return isManager || ticket.AssignedToUserId == actor.RepairUserId() ? ticket : null;
    }
}
