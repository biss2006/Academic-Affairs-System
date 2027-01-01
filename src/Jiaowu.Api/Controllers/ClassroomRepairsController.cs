using Jiaowu.Api.Modules.Facilities.Application;
using Jiaowu.Api.Modules.Facilities.Application.Commands;
using Jiaowu.Api.Modules.Facilities.Contracts;
using System.Security.Claims;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Facilities;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using QRCoder;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/classroom-repairs")]
public sealed class ClassroomRepairsController(
    AppDbContext db,
    ClassroomRepairNotificationService notificationService,
    ILogger<ClassroomRepairsController> logger) : ControllerBase
{
    private ClassroomRepairCommands Commands => new(db, notificationService, logger, User);

    private ActionResult Respond(RepairResult result) => result switch
    {
        RepairResult.Missing => NotFound(),
        RepairResult.Denied => Forbid(),
        RepairResult.Invalid error => ValidationProblem(error.Detail),
        RepairResult.Conflict error => Conflict(error.Detail),
        RepairResult.Saved => NoContent(),
        RepairResult.Reported ticket => Created($"api/classroom-repairs/{ticket.Id}", new { ticket.Id }),
        RepairResult.EquipmentAdded(var item) => Created(
            $"api/classroom-repairs/classrooms/{item.ClassroomId}/equipment/{item.Id}", item),
        _ => throw new InvalidOperationException()
    };

    private const string Managers = SystemRoles.SuperAdmin + "," +
                                    SystemRoles.AcademicAdmin + "," +
                                    SystemRoles.MaintenanceAdmin;
    private const string Workers = Managers + "," + SystemRoles.MaintenanceStaff;

    [AllowAnonymous]
    [HttpGet("report/{classroomId:guid}")]
    public async Task<ActionResult> GetReportOptions(Guid classroomId, CancellationToken cancellationToken)
    {
        var room = await db.Classrooms.AsNoTracking().Where(x => x.Id == classroomId && x.IsEnabled)
            .Select(x => new { x.Id, x.Code, x.Name, BuildingName = x.Building!.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (room is null) return NotFound();
        var equipment = await db.ClassroomEquipment.AsNoTracking().Where(x => x.ClassroomId == classroomId)
            .OrderBy(x => x.Category).ThenBy(x => x.Name)
            .Select(x => new { x.Id, x.Name, x.Category, x.IsAvailable, x.Notes })
            .ToListAsync(cancellationToken);
        return Ok(new { classroom = room, equipment, categories = Enum.GetValues<ClassroomEquipmentCategory>() });
    }

    [AllowAnonymous]
    [HttpGet("report/{classroomId:guid}/qr")]
    public async Task<IActionResult> GetReportQrCode(
        Guid classroomId,
        CancellationToken cancellationToken)
    {
        if (!await db.Classrooms.AsNoTracking().AnyAsync(
                x => x.Id == classroomId && x.IsEnabled, cancellationToken))
            return NotFound();
        var reportUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}" +
                        $"/classroom-repairs/report/{classroomId}";
        using var generator = new QRCodeGenerator();
        using var qrData = generator.CreateQrCode(reportUrl, QRCodeGenerator.ECCLevel.Q);
        var svg = new SvgQRCode(qrData).GetGraphic(8);
        return Content(svg, "image/svg+xml");
    }

    [AllowAnonymous]
    [EnableRateLimiting("classroom-repair-report")]
    [HttpPost("report/{classroomId:guid}")]
    public async Task<ActionResult> Create(
        Guid classroomId,
        ClassroomRepairCreateRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.CreateAsync(classroomId, request, cancellationToken));

    [Authorize(Roles = Workers)]
    [HttpGet]
    public async Task<ActionResult> List(
        ClassroomRepairTicketStatus? status,
        string? keyword,
        CancellationToken cancellationToken)
    {
        var query = db.ClassroomRepairTickets.AsNoTracking();
        if (!User.ManagesRepairs())
            query = query.Where(x => x.AssignedToUserId == User.RepairUserId());
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            query = query.Where(x => x.FaultItem.Contains(keyword) || x.Description.Contains(keyword) ||
                                     x.Classroom!.Name.Contains(keyword) || x.Classroom.Building!.Name.Contains(keyword));
        }
        var result = await query.OrderByDescending(x => x.Status != ClassroomRepairTicketStatus.Completed)
            .ThenByDescending(x => x.CreatedAt).Select(x => new
            {
                x.Id, x.ClassroomId, ClassroomName = x.Classroom!.Name, BuildingName = x.Classroom.Building!.Name,
                x.ClassroomEquipmentId, EquipmentName = x.ClassroomEquipment != null ? x.ClassroomEquipment.Name : null,
                x.Category, x.FaultItem, x.Description, x.ReporterName, x.ReporterContact, x.Status,
                x.AssignedToUserId, AssigneeName = x.AssignedToUser != null ? x.AssignedToUser.DisplayName : null,
                x.AssignedAt, x.StartedAt, x.CompletedAt, x.RepairResult, x.CreatedAt
            }).ToListAsync(cancellationToken);
        return Ok(result);
    }

    [Authorize(Roles = Managers)]
    [HttpGet("workers")]
    public async Task<ActionResult> GetWorkers(CancellationToken cancellationToken) =>
        Ok(await (from user in db.Users.AsNoTracking()
                  join userRole in db.UserRoles on user.Id equals userRole.UserId
                  join role in db.Roles on userRole.RoleId equals role.Id
                  where user.IsEnabled && role.Name == SystemRoles.MaintenanceStaff
                  orderby user.DisplayName
                  select new { user.Id, user.DisplayName, user.UserName, user.StaffNumber })
            .Distinct().ToListAsync(cancellationToken));

    [Authorize(Roles = Managers)]
    [HttpPut("{id:guid}/assign")]
    public async Task<ActionResult> Assign(Guid id, ClassroomRepairAssignRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.AssignAsync(id, request, cancellationToken));

    [Authorize(Roles = Workers)]
    [HttpPut("{id:guid}/start")]
    public async Task<ActionResult> Start(Guid id, CancellationToken cancellationToken) =>
        Respond(await Commands.StartAsync(id, cancellationToken));

    [Authorize(Roles = Workers)]
    [HttpPut("{id:guid}/complete")]
    public async Task<ActionResult> Complete(Guid id, ClassroomRepairCompleteRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.CompleteAsync(id, request, cancellationToken));

    [Authorize(Roles = Managers)]
    [HttpGet("classrooms")]
    public async Task<ActionResult> GetClassrooms(CancellationToken cancellationToken) =>
        Ok(await db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.Building!.Campus!.SortOrder).ThenBy(x => x.Building!.SortOrder).ThenBy(x => x.Code)
            .Select(x => new { x.Id, x.Code, x.Name, BuildingName = x.Building!.Name, x.AvailabilityStatus })
            .ToListAsync(cancellationToken));

    [Authorize(Roles = Managers)]
    [HttpGet("classrooms/{classroomId:guid}/equipment")]
    public async Task<ActionResult> GetEquipment(Guid classroomId, CancellationToken cancellationToken) =>
        Ok(await db.ClassroomEquipment.AsNoTracking().Where(x => x.ClassroomId == classroomId)
            .OrderBy(x => x.Category).ThenBy(x => x.Name).ToListAsync(cancellationToken));

    [Authorize(Roles = Managers)]
    [HttpPost("classrooms/{classroomId:guid}/equipment")]
    public async Task<ActionResult> CreateEquipment(Guid classroomId, ClassroomEquipmentRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.CreateEquipmentAsync(classroomId, request, cancellationToken));
}
