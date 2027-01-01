using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed partial class ApprovalsControllerTests
{
    [Theory]
    [InlineData(false, false, CampusRegistrationApplicationStatus.Confirmed)]
    [InlineData(false, true, CampusRegistrationApplicationStatus.Waitlisted)]
    [InlineData(true, false, CampusRegistrationApplicationStatus.PendingReview)]
    public async Task CampusApply_UsesStoredCollegeAndCapacityWithoutLoadingOtherApplications(
        bool requiresReview, bool full, CampusRegistrationApplicationStatus expected)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var userId = fixture.Student.UserId!.Value;
        var otherCollege = new College { Code = "OTHER", Name = "Other" };
        db.Colleges.Add(otherCollege);
        CampusRegistrationProject Project(string code, Guid collegeId) => new()
        {
            Code = code, Name = code, CollegeId = collegeId, Capacity = 1, RequiresReview = requiresReview,
            Status = CampusRegistrationProjectStatus.Published, CreatedByUserId = userId,
            RegistrationStartsAt = DateTime.UtcNow.AddDays(-1), RegistrationEndsAt = DateTime.UtcNow.AddDays(1)
        };
        var own = Project("OWN", fixture.CurrentCourse.CollegeId);
        var outside = Project("OUTSIDE", otherCollege.Id);
        db.AddRange(own, outside);
        if (full)
        {
            var other = new Student
            {
                StudentNumber = "202601002", Name = "Other student",
                AdministrativeClassId = fixture.Student.AdministrativeClassId, EnrollmentYear = 2026,
                EnrollmentDate = new DateOnly(2026, 9, 1)
            };
            db.CampusRegistrationApplications.Add(new CampusRegistrationApplication
            {
                Project = own, Student = other, Status = CampusRegistrationApplicationStatus.Confirmed
            });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = new CampusRegistrationsController(db, new StudentDataScope(userId));
        var ct = CancellationToken.None;
        Assert.IsType<NotFoundResult>(await controller.Apply(outside.Id, new("outside"), ct));
        var created = Assert.IsType<CreatedResult>(await controller.Apply(own.Id, new("  note  "), ct));
        Assert.Single(db.ChangeTracker.Entries<CampusRegistrationApplication>());
        Assert.IsType<ConflictObjectResult>(await controller.Apply(own.Id, new(null), ct));
        var item = await db.CampusRegistrationApplications.AsNoTracking().SingleAsync(x => x.StudentId == fixture.Student.Id);
        Assert.Equal($"api/campus-registrations/applications/{item.Id}", created.Location);
        var payload = JsonSerializer.SerializeToElement(created.Value);
        Assert.Equal(item.Id, payload.GetProperty("Id").GetGuid());
        Assert.Equal((int)expected, payload.GetProperty("Status").GetInt32());
        Assert.Equal(own.Id, item.ProjectId);
        Assert.Equal(expected, item.Status);
        Assert.Equal("note", item.ApplicantNote);
        var orders = await db.CampusPaymentOrders.Where(x => x.ApplicationId == item.Id).ToListAsync();
        if (expected == CampusRegistrationApplicationStatus.Confirmed)
            Assert.Equal(CampusPaymentOrderStatus.Paid, Assert.Single(orders).Status);
        else
            Assert.Empty(orders);
    }

    [Fact]
    public async Task CampusReview_ConcurrentUpdateKeepsMessageEnvelopeAndRollsBackOrder()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var scope = new ManagerDataScope();
        db.Users.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "campus-reviewer", DisplayName = "Reviewer" });
        var item = new CampusRegistrationApplication
        {
            Project = new CampusRegistrationProject
            {
                Code = "STALE", Name = "Registration", Capacity = 1, RequiresReview = true, CreatedByUserId = scope.Current.UserId
            },
            StudentId = fixture.Student.Id, Status = CampusRegistrationApplicationStatus.PendingReview
        };
        db.Add(item);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER stale_registration BEFORE UPDATE ON CampusRegistrationApplications
            BEGIN SELECT RAISE(IGNORE); END;
            """);

        var controller = new CampusRegistrationsController(db, scope);
        var result = await controller.Review(item.Id, new(true, "approve"), CancellationToken.None);
        var body = JsonSerializer.SerializeToElement(Assert.IsType<ConflictObjectResult>(result).Value);
        Assert.Equal(Jiaowu.Api.Infrastructure.Localization.SharedResourceText.Get("CampusRegistrations.Messages.RegistrationAlreadyHandled"),
            body.GetProperty("message").GetString());
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.False(await db.CampusPaymentOrders.AnyAsync());
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
        Assert.Equal(CampusRegistrationApplicationStatus.PendingReview, (await db.CampusRegistrationApplications.SingleAsync()).Status);
    }

    [Theory]
    [InlineData(true, 0, CampusRegistrationApplicationStatus.Confirmed)]
    [InlineData(true, 20, CampusRegistrationApplicationStatus.PendingPayment)]
    [InlineData(false, 20, CampusRegistrationApplicationStatus.Rejected)]
    public async Task CampusReview_StoresDecisionAndCreatesOrderOnlyOnce(bool approved, int fee, CampusRegistrationApplicationStatus expected)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var scope = new ManagerDataScope();
        db.Users.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "registration-reviewer", DisplayName = "Reviewer" });
        var project = new CampusRegistrationProject
        {
            Code = "REG", Name = "Registration", CollegeId = fixture.CurrentCourse.CollegeId, Capacity = 1,
            RequiresReview = true, FeeAmount = fee, CreatedByUserId = scope.Current.UserId
        };
        var item = new CampusRegistrationApplication
        {
            Project = project, StudentId = fixture.Student.Id, Status = CampusRegistrationApplicationStatus.PendingReview
        };
        db.CampusRegistrationApplications.Add(item);
        await db.SaveChangesAsync();
        var request = new ReviewRequest(approved, "  decision  ");
        var outside = new CampusRegistrationsController(db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<ForbidResult>(await outside.Review(item.Id, request, CancellationToken.None));
        var controller = new CampusRegistrationsController(db, scope);
        Assert.IsType<NoContentResult>(await controller.Review(item.Id, request, CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await controller.Review(item.Id, request, CancellationToken.None));
        var stored = await db.CampusRegistrationApplications.SingleAsync(x => x.Id == item.Id);
        Assert.Equal(expected, stored.Status);
        var decision = await db.ApprovalReviewEvents.SingleAsync(x => x.ApprovalId == item.Id);
        Assert.Equal("CampusRegistration", decision.Type);
        Assert.Equal("decision", decision.Comment);
        Assert.Equal(approved, decision.Approved);
        Assert.Equal(stored.ReviewedAt, decision.ReviewedAt);
        var orders = await db.CampusPaymentOrders.Where(x => x.ApplicationId == item.Id).ToListAsync();
        if (approved)
            Assert.Equal(fee == 0 ? CampusPaymentOrderStatus.Paid : CampusPaymentOrderStatus.Pending, Assert.Single(orders).Status);
        else
            Assert.Empty(orders);
    }

    [Theory]
    [InlineData("en-US", "zh-CN", "Adjustment Amount")]
    [InlineData("zh-CN", "en-US", "调整金额")]
    public async Task CampusWallet_ValidatesWholeBatchBeforeRecordingAdjustments(string source, string target, string header)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var scope = new CollegeDataScope(fixture.CurrentCourse.CollegeId);
        db.Users.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "wallet-manager", DisplayName = "Manager" });
        await db.SaveChangesAsync();
        var controller = new CampusRegistrationsController(db, scope);
        var outside = new CampusRegistrationsController(db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<ForbidResult>(await outside.AdjustWallet(fixture.Student.Id, new(5, "test"), default));
        Assert.IsType<ForbidResult>(await outside.ExportWallets(null, null, fixture.CurrentCourse.CollegeId, null, null, default));
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(source);
            var template = Assert.IsType<FileContentResult>(controller.DownloadWalletAdjustmentTemplate());
            using var stream = new MemoryStream();
            stream.Write(template.FileContents);
            stream.Position = 0;
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet(2);
            Assert.Equal(header, sheet.Cell("B1").GetString());
            foreach (var row in new[] { 2, 3 })
            {
                sheet.Cell(row, 1).Value = fixture.Student.StudentNumber;
                sheet.Cell(row, 3).Value = "test";
            }
            sheet.Cell("B2").Value = 20;
            sheet.Cell("B3").Value = -21;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(target);
            async Task<ActionResult> Import(CampusRegistrationsController endpoint)
            {
                workbook.Save();
                stream.Position = 0;
                return await endpoint.ImportWalletAdjustments(new FormFile(stream, 0, stream.Length, "file", template.FileDownloadName), default);
            }
            Assert.IsType<BadRequestObjectResult>(await Import(controller));
            sheet.Cell("B3").Value = -5;
            Assert.IsType<BadRequestObjectResult>(await Import(outside));
            Assert.Empty(db.ChangeTracker.Entries<CampusWalletTransaction>());
            Assert.IsType<OkObjectResult>(await Import(controller));
            Assert.Equal(15m, (await db.CampusWalletAccounts.AsNoTracking().SingleAsync()).Balance);
            var transactions = await db.CampusWalletTransactions.AsNoTracking().ToListAsync();
            Assert.Equal(2, transactions.Count);
            Assert.Contains(transactions, t => t.Amount == 20m && t.BalanceAfter == 20m);
            Assert.Contains(transactions, t => t.Amount == -5m && t.BalanceAfter == 15m);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task CampusPayment_DebitsOnlyOwnerOnceAndLinksOrder()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var userId = fixture.Student.UserId!.Value;
        var order = new CampusPaymentOrder
        {
            OrderNumber = "REG-01", Amount = 15m, PaymentMethod = CampusPaymentMethod.Balance,
            Application = new CampusRegistrationApplication
            {
                Project = new CampusRegistrationProject { Code = "PAY", Name = "Project", Capacity = 1, CreatedByUserId = userId },
                StudentId = fixture.Student.Id, Status = CampusRegistrationApplicationStatus.PendingPayment
            }
        };
        db.AddRange(order, new CampusWalletAccount { StudentId = fixture.Student.Id, Balance = 20m });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var other = new CampusRegistrationsController(db, new StudentDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await other.PayByBalance(order.Id, default));
        var owner = new CampusRegistrationsController(db, new StudentDataScope(userId));
        Assert.IsType<NoContentResult>(await owner.PayByBalance(order.Id, default));
        db.ChangeTracker.Clear();
        Assert.IsType<ConflictObjectResult>(await owner.PayByBalance(order.Id, default));
        Assert.Equal(5m, (await db.CampusWalletAccounts.AsNoTracking().SingleAsync()).Balance);
        Assert.Equal(order.Id, (await db.CampusWalletTransactions.SingleAsync()).PaymentOrderId);
        Assert.Equal(CampusPaymentOrderStatus.Paid, (await db.CampusPaymentOrders.AsNoTracking().SingleAsync()).Status);
    }
}
