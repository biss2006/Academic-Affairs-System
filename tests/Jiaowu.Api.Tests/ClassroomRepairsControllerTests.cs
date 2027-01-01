using Jiaowu.Api.Modules.Facilities.Contracts;
using System.Security.Claims;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Facilities;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jiaowu.Api.Tests;

public sealed class ClassroomRepairsControllerTests
{
    [Fact]
    public void PublicReportsAreRateLimitedAndOnlyManagersCanAssign()
    {
        var create = typeof(ClassroomRepairsController).GetMethod(nameof(ClassroomRepairsController.Create))!;
        Assert.NotNull(Attribute.GetCustomAttribute(create, typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute)));
        var rate = Assert.IsType<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>(
            Attribute.GetCustomAttribute(create, typeof(Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute)));
        Assert.Equal("classroom-repair-report", rate.PolicyName);
        var assign = typeof(ClassroomRepairsController).GetMethod(nameof(ClassroomRepairsController.Assign))!;
        var authorize = Assert.IsType<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>(
            Attribute.GetCustomAttribute(assign, typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute)));
        Assert.Contains(SystemRoles.MaintenanceAdmin, authorize.Roles!);
        Assert.DoesNotContain(SystemRoles.MaintenanceStaff, authorize.Roles!);
    }

    [Fact]
    public async Task ReportsWaitForAssignmentAndOnlyConfirmedRepairsAffectAvailability()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var campus = new Campus { Code = "C", Name = "Campus" };
        var building = new Building { Code = "B", Name = "Building", CampusId = campus.Id };
        var room = new Classroom { Code = "R", Name = "Room", BuildingId = building.Id, Capacity = 30 };
        var equipment = new ClassroomEquipment { ClassroomId = room.Id, Name = "Projector", Category = ClassroomEquipmentCategory.Multimedia };
        var worker = new ApplicationUser { UserName = "worker", DisplayName = "Worker", IsEnabled = true };
        var role = new ApplicationRole { Name = SystemRoles.MaintenanceStaff, NormalizedName = SystemRoles.MaintenanceStaff.ToUpperInvariant(), Description = "Worker" };
        db.AddRange(campus, building, room, equipment, worker, role);
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid> { UserId = worker.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        var context = new DefaultHttpContext();
        var controller = new ClassroomRepairsController(db, new ClassroomRepairNotificationService(db), NullLogger<ClassroomRepairsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
        var request = new ClassroomRepairCreateRequest(equipment.Id, ClassroomEquipmentCategory.Multimedia, "Fault", "Details", "Test", "Test");
        for (var i = 0; i < 3; i++)
            Assert.IsType<CreatedResult>(await controller.Create(room.Id, request, CancellationToken.None));
        var tickets = await db.ClassroomRepairTickets.OrderBy(x => x.CreatedAt).ToListAsync();
        Assert.Equal(ClassroomAvailabilityStatus.Normal, room.AvailabilityStatus);
        Assert.True(equipment.IsAvailable);
        Assert.All(tickets, ticket => Assert.Null(ticket.InitialTeacherNotifiedAt));

        context.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, worker.Id.ToString()),
            new Claim(ClaimTypes.Role, SystemRoles.MaintenanceAdmin)], "test"));
        Assert.IsType<NoContentResult>(await controller.Assign(tickets[0].Id, new(worker.Id), CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.Assign(tickets[1].Id, new(worker.Id), CancellationToken.None));
        Assert.Equal(ClassroomAvailabilityStatus.UnderRepair, room.AvailabilityStatus);
        Assert.False(equipment.IsAvailable);
        Assert.NotNull(tickets[0].InitialTeacherNotifiedAt);
        Assert.IsType<NoContentResult>(await controller.Complete(tickets[0].Id, new("Fixed"), CancellationToken.None));
        Assert.Equal(ClassroomAvailabilityStatus.UnderRepair, room.AvailabilityStatus);
        Assert.False(equipment.IsAvailable);
        Assert.IsType<NoContentResult>(await controller.Complete(tickets[1].Id, new("Fixed"), CancellationToken.None));
        Assert.Equal(ClassroomAvailabilityStatus.Normal, room.AvailabilityStatus);
        Assert.True(equipment.IsAvailable);

        room.AvailabilityStatus = ClassroomAvailabilityStatus.UnderRepair;
        equipment.IsAvailable = false;
        await db.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await controller.Complete(tickets[2].Id, new("Invalid report"), CancellationToken.None));
        Assert.Equal(ClassroomAvailabilityStatus.UnderRepair, room.AvailabilityStatus);
        Assert.False(equipment.IsAvailable);

        // A pre-upgrade submitted ticket already disabled the resources and notified teachers.
        Assert.IsType<CreatedResult>(await controller.Create(room.Id, request, CancellationToken.None));
        var legacy = await db.ClassroomRepairTickets.SingleAsync(x => x.Status == ClassroomRepairTicketStatus.Submitted);
        legacy.InitialTeacherNotifiedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await controller.Complete(legacy.Id, new("Fixed"), CancellationToken.None));
        Assert.Equal(ClassroomAvailabilityStatus.Normal, room.AvailabilityStatus);
        Assert.True(equipment.IsAvailable);
    }
}
