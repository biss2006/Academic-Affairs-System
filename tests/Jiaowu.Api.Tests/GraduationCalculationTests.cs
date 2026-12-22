using System.Globalization;
using ClosedXML.Excel;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jiaowu.Api.Tests;

public sealed class GraduationCalculationTests
{
    [Fact]
    public void CollegeReview_DoesNotExpandWithAdditionalRoles()
    {
        var college = Guid.NewGuid();
        var scope = new CurrentUserScope(Guid.NewGuid(), null, college, DataScope.All,
            new HashSet<string> { SystemRoles.AcademicAdmin, SystemRoles.CollegeAdmin });
        Assert.Equal(college, scope.ReviewCollege());
        Assert.Equal(Guid.Empty, (scope with { CollegeId = null }).ReviewCollege());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProvisionalAudit_MustBePublishedWithSameDecisionBeforeAwardPublication(bool changed)
    {
        await using var db = await CreateAsync();
        var scope = new Scope();
        var audits = new GraduationAuditsController(db, scope);
        var awards = new DegreeAwardsController(db, scope);
        var audit = await db.GraduationAuditBatches.SingleAsync();
        var award = await db.DegreeAwardBatches.SingleAsync();
        Assert.IsType<OkObjectResult>(await audits.CalculateNow(audit.Id, default));
        var rows = await db.GraduationAuditResults.AsNoTracking().ToArrayAsync();
        Assert.Equal(2, rows.Length);
        Assert.IsType<OkObjectResult>(await awards.CalculateNow(award.Id, default));
        var results = await db.DegreeAwardResults.AsNoTracking().ToArrayAsync();
        Assert.All(results, x => Assert.Equal(GraduationAuditConclusion.Ineligible, x.GraduationConclusionSnapshot));
        Assert.IsType<ConflictObjectResult>(await awards.Publish(award.Id, default));
        var outside = new Scope(Guid.NewGuid());
        Assert.IsType<ForbidResult>(await new DegreeAwardsController(db, outside).Review(results[0].Id,
            new(DegreeAwardConclusion.Granted, "Outside"), default));
        Assert.IsType<ForbidResult>(await new GraduationAuditsController(db, outside).ReviewResult(rows[0].Id,
            new(GraduationAuditConclusion.Eligible, "Outside"), default));
        Assert.IsType<NoContentResult>(await awards.Review(results[0].Id, new(DegreeAwardConclusion.NotGranted, "Checked"), default));
        if (changed)
            Assert.IsType<NoContentResult>(await audits.ReviewResult(rows[0].Id, new(GraduationAuditConclusion.Eligible, "Approved"), default));
        Assert.IsType<NoContentResult>(await audits.Publish(audit.Id, default));
        Assert.Equal(changed ? 1 : 0, await db.Students.CountAsync(x => x.Status == StudentStatus.Graduated));
        if (changed)
        {
            Assert.IsType<ConflictObjectResult>(await awards.Publish(award.Id, default));
            Assert.Equal(DegreeAwardBatchStatus.Draft, (await db.DegreeAwardBatches.AsNoTracking().SingleAsync()).Status);
            Assert.Equal("Checked", (await db.DegreeAwardResults.AsNoTracking().SingleAsync(x => x.Id == results[0].Id)).ReviewComment);
            Assert.IsType<OkObjectResult>(await awards.CalculateNow(award.Id, default));
        }
        Assert.IsType<NoContentResult>(await awards.Publish(award.Id, default));
        Assert.IsType<ConflictObjectResult>(await awards.Publish(award.Id, default));
        Assert.IsType<ConflictObjectResult>(await audits.QueueCalculation(audit.Id, default));
    }

    [Fact]
    public async Task Publication_RejectsMissingOrSupersededSourceEvenWhenDecisionMatches()
    {
        await using var db = await CreateAsync();
        var scope = new Scope();
        var audits = new GraduationAuditsController(db, scope);
        var awards = new DegreeAwardsController(db, scope);
        var id = (await db.DegreeAwardBatches.SingleAsync()).Id;
        Assert.IsType<OkObjectResult>(await awards.CalculateNow(id, default));
        Assert.IsType<ConflictObjectResult>(await awards.Publish(id, default));
        var first = await db.GraduationAuditBatches.SingleAsync();
        await audits.CalculateNow(first.Id, default);
        await audits.Publish(first.Id, default);
        await awards.CalculateNow(id, default);
        var newer = new GraduationAuditBatch { Name = "New", GraduationYear = 2030, EnrollmentYear = 2026 };
        db.GraduationAuditBatches.Add(newer);
        await db.SaveChangesAsync();
        await audits.CalculateNow(newer.Id, default);
        await db.GraduationAuditBatches.Where(x => x.Id == first.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CalculatedAt, new DateTime(2020, 1, 1)));
        await audits.Publish(newer.Id, default);
        Assert.IsType<ConflictObjectResult>(await awards.Publish(id, default));
        await awards.CalculateNow(id, default);
        Assert.IsType<NoContentResult>(await awards.Publish(id, default));
    }

    [Fact]
    public async Task AuditReplacement_RollsBackLinksAndResultsThenInvalidatesDraftSources()
    {
        await using var db = await CreateAsync();
        var scope = new Scope();
        var audits = new GraduationAuditsController(db, scope);
        var awards = new DegreeAwardsController(db, scope);
        var audit = await db.GraduationAuditBatches.SingleAsync();
        var award = await db.DegreeAwardBatches.SingleAsync();
        await audits.CalculateNow(audit.Id, default);
        await awards.CalculateNow(award.Id, default);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER fail_recalculation BEFORE INSERT ON GraduationAuditResults
            BEGIN SELECT RAISE(ABORT, 'rollback'); END;
            """);
        await Assert.ThrowsAsync<DbUpdateException>(() => audits.CalculateNow(audit.Id, default));
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.GraduationAuditResults.CountAsync());
        Assert.Equal(2, await db.DegreeAwardResults.CountAsync(x => x.GraduationAuditResultId != null));
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_recalculation");
        Assert.IsType<OkObjectResult>(await audits.CalculateNow(audit.Id, default));
        Assert.Equal(2, await db.DegreeAwardResults.CountAsync(x => x.GraduationAuditResultId == null));
        Assert.IsType<NoContentResult>(await audits.Publish(audit.Id, default));
        Assert.IsType<ConflictObjectResult>(await awards.Publish(award.Id, default));
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var language in new[] { "zh-CN", "en-US", "zh-CN" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                var export = Assert.IsType<FileContentResult>(await awards.Export(award.Id, "Class", null, null, null, null, null, default));
                using var book = new XLWorkbook(new MemoryStream(export.FileContents));
                var sheet = book.Worksheet(1);
                Assert.Equal("001", sheet.Cell(2, 1).GetString());
                Assert.Contains(language == "en-US" ? "Graduation requirements" : "毕业", sheet.Cell(2, 8).GetString());
            }
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public async Task Jobs_RecheckManagerAndResetAttemptsWithoutRepeatingSuccessfulCalculation()
    {
        await using var db = await CreateAsync();
        var scope = new Scope();
        var audits = new GraduationAuditsController(db, scope);
        var id = (await db.GraduationAuditBatches.SingleAsync()).Id;
        var user = new ApplicationUser { Id = scope.Current.UserId, UserName = "manager", DisplayName = "Manager" };
        var role = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.AcademicAdmin };
        db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        Assert.IsType<AcceptedResult>(await audits.QueueCalculation(id, default));
        Assert.IsType<ConflictObjectResult>(await audits.QueueCalculation(id, default));
        Assert.IsType<ConflictObjectResult>(await audits.Publish(id, default));
        Assert.IsType<ConflictObjectResult>(await audits.Delete(id, default));
        await db.Users.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsEnabled, false));
        var job = new GraduationAuditCalculation(db);
        await job.ProcessAsync(id, default);
        Assert.Equal(AuditCalculationStatus.Failed, (await db.GraduationAuditBatches.SingleAsync()).CalculationStatus);
        Assert.Empty(await db.GraduationAuditResults.ToListAsync());
        var message = await db.BackgroundJobOutboxMessages.SingleAsync();
        message.ProcessingAttempts = 99;
        message.State = BackgroundJobOutboxState.Completed;
        await db.SaveChangesAsync();
        await db.Users.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsEnabled, true));
        Assert.IsType<AcceptedResult>(await audits.QueueCalculation(id, default));
        Assert.Equal(0, (await db.BackgroundJobOutboxMessages.SingleAsync()).ProcessingAttempts);
        await job.ProcessAsync(id, default);
        var ids = await db.GraduationAuditResults.Select(x => x.Id).ToListAsync();
        await job.ProcessAsync(id, default);
        Assert.Equal(2, await db.GraduationAuditResults.CountAsync(x => ids.Contains(x.Id)));
        Assert.Equal(AuditCalculationStatus.Succeeded, (await db.GraduationAuditBatches.SingleAsync()).CalculationStatus);
    }

    [Fact]
    public async Task Upgrade_PreservesOldDraftAndRejectsMissingRequesterAndLegacySnapshot()
    {
        await using var db = await CreateAsync();
        var scope = new Scope();
        var audits = new GraduationAuditsController(db, scope);
        var awards = new DegreeAwardsController(db, scope);
        var audit = await db.GraduationAuditBatches.SingleAsync();
        var award = await db.DegreeAwardBatches.SingleAsync();
        await audits.CalculateNow(audit.Id, default);
        await audits.Publish(audit.Id, default);
        await awards.CalculateNow(award.Id, default);
        db.ChangeTracker.Clear();
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE DegreeAwardResults ALTER COLUMN GraduationAuditResultId SET NOT NULL;
            ALTER TABLE GraduationAuditBatches DROP COLUMN CalculationRequestedByUserId;
            ALTER TABLE DegreeAwardBatches DROP COLUMN CalculationRequestedByUserId;
            ALTER TABLE DegreeAwardResults DROP COLUMN GraduationConclusionSnapshot;
            ALTER TABLE DegreeAwardResults DROP COLUMN ExceptionReasonEn;
            ALTER TABLE GraduationAuditResults DROP COLUMN MissingCourseNamesEn;
            """);
        var migrator = new DevelopmentSqliteMigrator(db, NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync();
        await migrator.MigrateAsync();
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>(
            """SELECT "notnull" AS "Value" FROM pragma_table_info('DegreeAwardResults') WHERE name = 'GraduationAuditResultId'""").SingleAsync());
        Assert.IsType<ConflictObjectResult>(await awards.Publish(award.Id, default));
        await db.DegreeAwardBatches.ExecuteUpdateAsync(s => s.SetProperty(x => x.CalculationStatus, AuditCalculationStatus.Queued));
        var result = await new DegreeAwardCalculation(db).CalculateAsync(award.Id, true, default);
        Assert.Equal(GraduationStatus.Failed, result.Status);
        Assert.Equal(2, await db.DegreeAwardResults.CountAsync());
        Assert.IsType<OkObjectResult>(await awards.CalculateNow(award.Id, default));
        Assert.IsType<NoContentResult>(await awards.Publish(award.Id, default));
    }

    private static async Task<AppDbContext> CreateAsync()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var college = new College { Code = "C", Name = "College" };
        var major = new Major { Code = "M", Name = "Major", CollegeId = college.Id, DegreeType = "Engineering" };
        var cls = new AdministrativeClass { Code = "A", Name = "Class", MajorId = major.Id, Grade = 2026 };
        db.AddRange(college, major, cls,
            new GraduationAuditBatch { Name = "Graduation", EnrollmentYear = 2026, GraduationYear = 2030 },
            new DegreeAwardBatch { Name = "Award", DegreeName = "Science", EnrollmentYear = 2026, GraduationYear = 2030 });
        foreach (var number in new[] { "001", "002" })
            db.Students.Add(new Student { StudentNumber = number, Name = number, AdministrativeClassId = cls.Id,
                EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1) });
        await db.SaveChangesAsync();
        return db;
    }

    private sealed class Scope(Guid? college = null) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(Guid.NewGuid(), null, college,
            college.HasValue ? DataScope.College : DataScope.All,
            new HashSet<string> { college.HasValue ? SystemRoles.CollegeAdmin : SystemRoles.AcademicAdmin });
    }
}
