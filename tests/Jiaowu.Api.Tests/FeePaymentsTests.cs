using System.Security.Claims;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class FeePaymentsTests
{
    private static ControllerContext Context(Guid userId, string role) => new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role)], "test")) } };

    [Fact]
    public async Task CatalogPayment_IsIdempotent_AndInsufficientBalanceRollsBack()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync(); await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=OFF");
        var user = Guid.NewGuid(); var student = new Student { StudentNumber = "S1", Name = "Student", UserId = user };
        var wallet = new CampusWalletAccount { StudentId = student.Id, Balance = 30m };
        var item = new FeeCatalogItem { Name = "证件补办", PresetAmountsJson = "[10,40]", IsEnabled = true };
        db.AddRange(student, wallet, item); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var controller = new FeeCatalogController(db) { ControllerContext = Context(user, SystemRoles.Student) };
        var request = new FeePayRequest(10m, Guid.NewGuid());
        Assert.IsType<OkObjectResult>(await controller.Pay(item.Id, request, default));
        Assert.IsType<OkObjectResult>(await controller.Pay(item.Id, request, default));
        Assert.IsType<ConflictObjectResult>(await controller.Pay(item.Id, new FeePayRequest(40m, Guid.NewGuid()), default));
        Assert.IsType<BadRequestObjectResult>(await controller.Pay(item.Id, new FeePayRequest(5m, Guid.NewGuid()), default));
        db.ChangeTracker.Clear();
        Assert.Equal(20m, (await db.CampusWalletAccounts.SingleAsync()).Balance);
        Assert.Single(await db.FeeCatalogPayments.ToListAsync());
        var transaction = Assert.Single(await db.CampusWalletTransactions.ToListAsync());
        Assert.Equal(-10m, transaction.Amount); Assert.Equal(20m, transaction.BalanceAfter);
    }

    [Fact]
    public async Task TuitionCharge_RollsBackWhenInsufficient_AndCannotChargeTwice()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync(); await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=OFF");
        var user = Guid.NewGuid(); var student = new Student { StudentNumber = "S1", Name = "Student", UserId = user };
        var term = new AcademicTerm { Code = "T", Name = "Term", AcademicYear = "2026", StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 6, 1) };
        var bill = new TuitionBill { AcademicTermId = term.Id, StudentId = student.Id, CreditFee = 25m };
        db.AddRange(student, term, bill, new TuitionTermSetting { AcademicTermId = term.Id, Status = TuitionTermStatus.OpenForPayment }, new CampusWalletAccount { StudentId = student.Id, Balance = 20m });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var controller = new TuitionController(db) { ControllerContext = Context(Guid.NewGuid(), SystemRoles.SuperAdmin) };
        Assert.IsType<ConflictObjectResult>(await controller.ChargeStudentBalance(bill.Id, TuitionFeeItem.CreditFee, default));
        Assert.Equal(0m, (await db.TuitionBills.AsNoTracking().SingleAsync()).CreditPaid);
        await db.CampusWalletAccounts.ExecuteUpdateAsync(s => s.SetProperty(x => x.Balance, 30m));
        Assert.IsType<NoContentResult>(await controller.ChargeStudentBalance(bill.Id, TuitionFeeItem.CreditFee, default));
        Assert.IsType<ConflictObjectResult>(await controller.ChargeStudentBalance(bill.Id, TuitionFeeItem.CreditFee, default));
        Assert.Equal(5m, (await db.CampusWalletAccounts.AsNoTracking().SingleAsync()).Balance);
        Assert.Equal(25m, (await db.TuitionBills.AsNoTracking().SingleAsync()).CreditPaid);
        Assert.Single(await db.TuitionPayments.ToListAsync()); Assert.Single(await db.CampusWalletTransactions.ToListAsync());
    }

    [Fact]
    public async Task RecalculateCredits_ClearsDroppedEnrollments_AndKeepsPayments()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync(); await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=OFF");
        var student = new Student { StudentNumber = "S1", Name = "Student" };
        var term = new AcademicTerm { Code = "T", Name = "Term", AcademicYear = "2026", StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 6, 1) };
        db.AddRange(student, term, new TuitionBill { AcademicTermId = term.Id, StudentId = student.Id, CreditCount = 3, CreditFee = 300, CreditPaid = 300 }, new TuitionTermSetting { AcademicTermId = term.Id, Status = TuitionTermStatus.OpenForPayment, CreditUnitPrice = 100 });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var controller = new TuitionController(db) { ControllerContext = Context(Guid.NewGuid(), SystemRoles.SuperAdmin) };
        Assert.IsType<OkObjectResult>(await controller.LockCredits(term.Id, default));
        Assert.IsType<OkObjectResult>(await controller.LockCredits(term.Id, default));
        var bill = await db.TuitionBills.AsNoTracking().SingleAsync();
        Assert.Equal(0, bill.CreditCount); Assert.Equal(0, bill.CreditFee); Assert.Equal(300, bill.CreditPaid);
        Assert.Equal(TuitionTermStatus.OpenForPayment, (await db.TuitionTermSettings.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task CreditSnapshots_PreserveCoursesAndPreviousCalculations()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync(); await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=OFF");
        var classId = Guid.NewGuid();
        var student = new Student { StudentNumber = "S1", Name = "Student", AdministrativeClassId = classId };
        var term = new AcademicTerm { Code = "T", Name = "Term", AcademicYear = "2026", StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 6, 1) };
        var course = new Course { Code = "C1", Name = "Original", Credits = 3, CollegeId = Guid.NewGuid() };
        var task = new TeachingTask { TaskNumber = "T1", Name = "Task", CourseId = course.Id, AcademicTermId = term.Id, Status = TeachingTaskStatus.Published,
            Classes = [new TeachingTaskClass { AdministrativeClassId = classId }] };
        var actor = Guid.NewGuid();
        db.AddRange(student, term, course, task, new TuitionTermSetting { AcademicTermId = term.Id, CreditUnitPrice = 100 });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var controller = new TuitionController(db) { ControllerContext = Context(actor, SystemRoles.SuperAdmin) };
        Assert.IsType<OkObjectResult>(await controller.LockCredits(term.Id, default));
        var bill = await db.TuitionBills.AsNoTracking().SingleAsync();
        var initialId = bill.CurrentCreditSnapshotId;
        await db.Courses.Where(x => x.Id == course.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, "Changed").SetProperty(x => x.Credits, 4));
        var firstResponse = Assert.IsType<OkObjectResult>(await controller.CreditDetails(bill.Id, default));
        var json = System.Text.Json.JsonSerializer.Serialize(firstResponse.Value);
        Assert.Contains("Original", json); Assert.DoesNotContain("Changed", json);
        db.ChangeTracker.Clear();
        Assert.IsType<OkObjectResult>(await controller.LockCredits(term.Id, default));
        var current = await db.TuitionBills.AsNoTracking().SingleAsync();
        Assert.NotEqual(initialId, current.CurrentCreditSnapshotId);
        Assert.Equal(4, current.CreditCount); Assert.Equal(400, current.CreditFee);
        var history = await db.TuitionCreditSnapshots.AsNoTracking().OrderBy(x => x.CalculatedAt).ToListAsync();
        Assert.Equal(2, history.Count); Assert.Equal(3, history[0].CreditCount); Assert.Equal(actor, history[0].CalculatedByUserId);
        Assert.Contains("Original", history[0].CoursesJson); Assert.Contains("Changed", history[1].CoursesJson);
    }

    [Fact]
    public async Task CreditDetails_LegacyBillReportsMissingSnapshot_AndEnforcesOwnership()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync(); await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=OFF");
        var userId = Guid.NewGuid();
        var student = new Student { StudentNumber = "S1", Name = "Student", UserId = userId };
        var bill = new TuitionBill { StudentId = student.Id, AcademicTermId = Guid.NewGuid(), CreditCount = 3, CreditFee = 300 };
        db.AddRange(student, bill); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var own = new TuitionController(db) { ControllerContext = Context(userId, SystemRoles.Student) };
        var response = Assert.IsType<OkObjectResult>(await own.CreditDetails(bill.Id, default));
        var json = System.Text.Json.JsonSerializer.Serialize(response.Value);
        Assert.Contains("\"HasSnapshot\":false", json);
        var other = new TuitionController(db) { ControllerContext = Context(Guid.NewGuid(), SystemRoles.Student) };
        Assert.IsType<ForbidResult>(await other.CreditDetails(bill.Id, default));
    }

    [Fact]
    public async Task Catalog_AllowsCustomAmountsOnlyWhileEnabled()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync(); await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=OFF");
        var user = Guid.NewGuid(); var student = new Student { StudentNumber = "S1", Name = "Student", UserId = user };
        var item = new FeeCatalogItem { Name = "工本费", PresetAmountsJson = "[10]", AllowCustomAmount = true, IsEnabled = true };
        db.AddRange(student, item, new CampusWalletAccount { StudentId = student.Id, Balance = 20 }); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var controller = new FeeCatalogController(db) { ControllerContext = Context(user, SystemRoles.Student) };
        Assert.IsType<OkObjectResult>(await controller.Pay(item.Id, new FeePayRequest(3.25m, Guid.NewGuid()), default));
        await db.FeeCatalogItems.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsEnabled, false));
        Assert.IsType<NotFoundResult>(await controller.Pay(item.Id, new FeePayRequest(3.25m, Guid.NewGuid()), default));
        Assert.Equal(16.75m, (await db.CampusWalletAccounts.AsNoTracking().SingleAsync()).Balance);
    }

    [Fact]
    public async Task WalletAdjustment_RejectsStaleBalance()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var first = new AppDbContext(options); await first.Database.EnsureCreatedAsync(); await first.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=OFF");
        first.Add(new CampusWalletAccount { StudentId = Guid.NewGuid(), Balance = 20 }); await first.SaveChangesAsync();
        var stale = await first.CampusWalletAccounts.SingleAsync();
        await using var second = new AppDbContext(options);
        await second.CampusWalletAccounts.ExecuteUpdateAsync(s => s.SetProperty(x => x.Balance, 10));
        stale.Balance = 25;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => first.SaveChangesAsync());
        Assert.Equal(10, (await second.CampusWalletAccounts.AsNoTracking().SingleAsync()).Balance);
    }
}
