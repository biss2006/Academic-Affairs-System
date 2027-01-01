using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class TimetableAccessTests
{
    private sealed record Scope(CurrentUserScope Current) : ICurrentUserDataScope;

    [Fact]
    public async Task Mixed_college_exports_reject_the_entire_batch_in_both_formats()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        static AdministrativeClass CreateClass(string code) => new()
        {
            Name = code, Code = code, Grade = 2026,
            Major = new Major
            {
                Name = code, Code = code, DegreeType = "BA",
                College = new College { Name = code, Code = code }
            }
        };
        var own = CreateClass("A");
        var outside = CreateClass("B");
        var term = new AcademicTerm
        {
            Name = "Term", Code = "T", AcademicYear = "2026",
            StartDate = new DateOnly(2026, 3, 2), EndDate = new DateOnly(2026, 6, 30)
        };
        db.AddRange(own, outside, term);
        await db.SaveChangesAsync();
        var scope = new Scope(new CurrentUserScope(Guid.NewGuid(), null, own.Major!.CollegeId,
            DataScope.College, new HashSet<string> { SystemRoles.CollegeAdmin }));
        var controller = new TimetableManagementController(db, new TimetableDataService(db), scope, new(), new());
        var request = new TimetableBatchExportRequest(TimetableResourceType.Class, [own.Id, outside.Id], term.Id, null);
        Assert.IsType<OkObjectResult>(await controller.Query(request.ResourceType, own.Id, term.Id, null, default));
        Assert.IsType<ForbidResult>(await controller.ExportBatch(request, default));
        Assert.IsType<ForbidResult>(await controller.ExportBatchPdf(request, default));
        var rooms = new FreeClassroomsController(db, new ClassroomReservationAvailabilityService(db));
        Assert.IsType<NotFoundResult>(await rooms.Get(Guid.NewGuid(), 1, 1, 1));
        Assert.IsType<ConflictObjectResult>(await rooms.Get(term.Id, 1, 1, 1));
    }
}
