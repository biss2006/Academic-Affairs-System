using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using Jiaowu.Api.Modules.CourseSelection.Contracts;
using Jiaowu.Api.Modules.CourseSelection.Application;
using Jiaowu.Api.Modules.CourseSelection.Application.Queries;
using ClosedXML.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using System.Globalization;
using System.Text.Json;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Jiaowu.Api.Tests;

public sealed class CourseSelectionsControllerTests
{
    [Theory]
    [InlineData(null, 1, 1, 4)]
    [InlineData("2026", 1, 1, 6)]
    [InlineData("2026001", 1, 0, 4)]
    [InlineData("2026002", 0, 1, 5)]
    [InlineData("missing", 0, 0, 3)]
    public async Task Roster_batches_counts_and_preserves_unfiltered_options(
        string? keyword, int students, int waiters, int maxCommands)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var commands = 0;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .LogTo(_ => commands++, [RelationalEventId.CommandExecuted]).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var waiter = await db.Students.SingleAsync(x => x.Id == data.FirstWaiterStudentId);
        var otherClass = new AdministrativeClass
        {
            Code = "OTHER", Name = "Other class", Grade = 2025,
            MajorId = await db.AdministrativeClasses.Select(x => x.MajorId).SingleAsync()
        };
        db.AdministrativeClasses.Add(otherClass);
        waiter.AdministrativeClass = otherClass;
        db.CourseEnrollments.Add(new CourseEnrollment
        {
            CourseSelectionOfferingId = data.OfferingId,
            StudentId = data.FirstWaiterStudentId,
            Status = CourseEnrollmentStatus.Waitlisted,
            WaitlistedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        var controller = new CourseSelectionsController(db, new AdminDataScope());
        commands = 0;
        var result = Assert.IsType<OkObjectResult>(await controller.GetRoster(data.OfferingId, keyword: keyword));
        var roster = JsonSerializer.SerializeToElement(result.Value);
        Assert.Equal(1, roster.GetProperty("EnrolledCount").GetInt32());
        Assert.Equal(1, roster.GetProperty("WaitlistedCount").GetInt32());
        Assert.Equal(students, roster.GetProperty("StudentTotal").GetInt32());
        Assert.Equal(waiters, roster.GetProperty("WaitlistTotal").GetInt32());
        Assert.Equal(students, roster.GetProperty("Students").GetArrayLength());
        Assert.Equal(waiters, roster.GetProperty("Waitlist").GetArrayLength());
        var options = roster.GetProperty("FilterOptions");
        Assert.Equal(2, options.GetProperty("Classes").GetArrayLength());
        Assert.Equal(2, options.GetProperty("Grades").GetArrayLength());
        Assert.Equal(1, options.GetProperty("Majors").GetArrayLength());
        Assert.InRange(commands, 1, maxCommands);
    }

    [Fact]
    public async Task Proxy_enrollment_checks_all_places_and_credits_before_changing_the_roster()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var offering = await db.CourseSelectionOfferings.Include(x => x.TeachingTask).ThenInclude(x => x!.Course)
            .Include(x => x.CourseSelectionRound).SingleAsync();
        var task = Assert.IsType<TeachingTask>(offering.TeachingTask);
        var course = Assert.IsType<Course>(task.Course);
        course.Nature = CourseNature.GeneralRequired;
        task.Capacity = 3;
        offering.Capacity = 2;
        await db.SaveChangesAsync();
        var controller = new CourseSelectionsController(db, new AdminDataScope());
        var request = new AdminEnrollmentRequest([data.FirstWaiterStudentId, data.SecondWaiterStudentId]);
        Assert.IsType<ConflictObjectResult>(await controller.AdminEnroll(data.OfferingId, request, default));
        Assert.Single(await db.CourseEnrollments.ToListAsync());

        var updated = await db.CourseSelectionOfferings.Include(x => x.CourseSelectionRound).SingleAsync();
        updated.Capacity = 3;
        updated.CourseSelectionRound!.MaxCredits = course.Credits - 1;
        await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await controller.AdminEnroll(data.OfferingId, request, default));
        Assert.Single(await db.CourseEnrollments.ToListAsync());
        var round = await db.CourseSelectionRounds.SingleAsync();
        round.MaxCredits = course.Credits;
        await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await controller.AdminEnroll(data.OfferingId, request, default));
        Assert.Equal(3, await db.CourseEnrollments.CountAsync(x => x.Status == CourseEnrollmentStatus.Enrolled));
    }

    [Fact]
    public void MySql_waitlist_ranks_compare_ids_in_the_database_for_exact_ties()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;").Options);
        var targets = db.CourseEnrollments.Where(x => x.Status == CourseEnrollmentStatus.Waitlisted);
        var sql = WaitlistOrder.Ranked(db, targets).ToQueryString();
        Assert.Contains("COUNT(", sql);
        Assert.Contains("WaitlistedAt", sql);
        Assert.Contains("CreatedAt", sql);
        Assert.Contains("`Id` <", sql);
    }

    [Theory]
    [InlineData(null, null, 0)]
    [InlineData(null, 0, -1)]
    [InlineData(0, 0, -1)]
    [InlineData(0, 1, 0)]
    public async Task Waitlist_ranks_match_database_order_in_one_query_per_lookup(
        int? firstMinute, int? secondMinute, int creationOffset)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var commands = 0;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .LogTo(_ => commands++, [RelationalEventId.CommandExecuted]).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var time = new DateTime(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc);
        CourseEnrollment Entry(Guid student, int? minute, int offset) => new()
        {
            CourseSelectionOfferingId = data.OfferingId,
            StudentId = student,
            Status = CourseEnrollmentStatus.Waitlisted,
            WaitlistedAt = minute.HasValue ? time.AddMinutes(minute.Value) : null,
            CreatedAt = time.AddMinutes(offset)
        };
        var first = Entry(data.FirstWaiterStudentId, firstMinute, 0);
        var second = Entry(data.SecondWaiterStudentId, secondMinute, creationOffset);
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        var ordered = await WaitlistOrder.Ordered(db.CourseEnrollments
            .Where(x => x.Status == CourseEnrollmentStatus.Waitlisted)).Select(x => x.Id).ToListAsync();

        commands = 0;
        var positions = await WaitlistOrder.RosterPositionsAsync(db, data.OfferingId,
            [second.Id, first.Id, data.EnrollmentId], default);
        Assert.Equal(2, positions.Count);
        Assert.Equal(1, positions[ordered[0]]);
        Assert.Equal(2, positions[ordered[1]]);
        Assert.Equal(1, commands);

        commands = 0;
        var studentPositions = await WaitlistOrder.PositionsAsync(db, [data.OfferingId], second.StudentId, default);
        Assert.Equal(positions[second.Id], studentPositions[data.OfferingId]);
        Assert.Equal(1, commands);
    }

    [Fact]
    public async Task Identical_waitlist_timestamps_have_the_same_order_in_options_and_promotion()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var first = new CourseSelectionsController(db, new StudentDataScope(data.FirstWaiterUserId));
        var second = new CourseSelectionsController(db, new StudentDataScope(data.SecondWaiterUserId));
        Assert.IsType<AcceptedResult>(await first.JoinWaitlist(new(data.OfferingId), default));
        Assert.IsType<AcceptedResult>(await second.JoinWaitlist(new(data.OfferingId), default));
        var timestamp = DateTime.UtcNow;
        await db.CourseEnrollments.Where(x => x.Status == CourseEnrollmentStatus.Waitlisted)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.WaitlistedAt, timestamp).SetProperty(x => x.CreatedAt, timestamp));
        db.ChangeTracker.Clear();
        async Task<int?> Position(CourseSelectionsController controller)
        {
            var result = Assert.IsType<OkObjectResult>(await controller.GetStudentOptions(data.RoundId, default));
            return Assert.Single(ReadProperty<IEnumerable<StudentOfferingDto>>(result.Value, "Offerings")).WaitlistPosition;
        }
        var firstPosition = await Position(first);
        var secondPosition = await Position(second);
        Assert.Equal(new int?[] { 1, 2 }, new[] { firstPosition, secondPosition }.Order());
        var secondInQueue = firstPosition == 2 ? data.FirstWaiterStudentId : data.SecondWaiterStudentId;
        var number = await db.Students.Where(x => x.Id == secondInQueue).Select(x => x.StudentNumber).SingleAsync();
        var admin = new CourseSelectionsController(db, new AdminDataScope());
        var roster = Assert.IsType<OkObjectResult>(await admin.GetRoster(data.OfferingId, keyword: number));
        var waiter = Assert.Single(ReadProperty<IEnumerable<object>>(roster.Value, "Waitlist"));
        Assert.Equal(2, ReadProperty<int>(waiter, "Position"));

        var enrolled = new CourseSelectionsController(db, new StudentDataScope(data.EnrolledUserId));
        Assert.IsType<OkObjectResult>(await enrolled.Withdraw(data.EnrollmentId, default));
        Assert.Equal(firstPosition == 1 ? data.FirstWaiterStudentId : data.SecondWaiterStudentId,
            await db.CourseEnrollments.Where(x => x.Status == CourseEnrollmentStatus.Enrolled)
                .Select(x => x.StudentId).SingleAsync());
    }

    [Fact]
    public async Task Concurrent_students_cannot_both_claim_the_last_regular_seat()
    {
        var path = Path.Combine(Path.GetTempPath(), $"jiaowu-selection-{Guid.NewGuid():N}.sqlite");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()).Options;
        try
        {
            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var data = await SeedFullOfferingAsync(db);
            var controller = new CourseSelectionsController(db, new StudentDataScope(data.EnrolledUserId));
            Assert.IsType<OkObjectResult>(await controller.Withdraw(data.EnrollmentId, default));

            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<ActionResult> EnrollAsync(Guid userId)
            {
                await using var other = new AppDbContext(options);
                var student = new CourseSelectionsController(other, new StudentDataScope(userId));
                await start.Task;
                return await student.Enroll(new StudentEnrollmentRequest(data.OfferingId), default);
            }
            var first = EnrollAsync(data.FirstWaiterUserId);
            var second = EnrollAsync(data.SecondWaiterUserId);
            start.SetResult();
            var results = await Task.WhenAll(first, second);
            Assert.Single(results, result => result is CreatedResult);
            Assert.Single(results, result => result is ConflictObjectResult);
            Assert.Equal(1, await db.CourseEnrollments.CountAsync(x =>
                x.CourseSelectionOfferingId == data.OfferingId && x.Status == CourseEnrollmentStatus.Enrolled));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + "-wal");
            File.Delete(path + "-shm");
        }
    }

    [Fact]
    public async Task Promotion_failure_rolls_back_withdrawal_and_notifications()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var waiter = new CourseSelectionsController(db, new StudentDataScope(data.FirstWaiterUserId));
        Assert.IsType<AcceptedResult>(await waiter.JoinWaitlist(new(data.OfferingId), default));
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER fail_promotion BEFORE INSERT ON Notifications
            BEGIN SELECT RAISE(ABORT, 'test promotion failure'); END;
            """);
        var controller = new CourseSelectionsController(db, new StudentDataScope(data.EnrolledUserId));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => controller.Withdraw(data.EnrollmentId, default));
        Assert.Contains("test promotion failure", error.GetBaseException().Message);
        db.ChangeTracker.Clear();
        var rows = await db.CourseEnrollments.ToDictionaryAsync(x => x.StudentId);
        Assert.Equal(CourseEnrollmentStatus.Enrolled, rows[data.EnrolledStudentId].Status);
        Assert.Equal(CourseEnrollmentStatus.Waitlisted, rows[data.FirstWaiterStudentId].Status);
        Assert.Empty(await db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task Retroactively_created_leave_term_offering_cannot_be_selected_or_force_enrolled()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var termId = await db.CourseSelectionRounds.Where(x => x.Id == data.RoundId).Select(x => x.AcademicTermId).SingleAsync();
        var laterTerm = new AcademicTerm { Code = "LATER", Name = "复学学期", AcademicYear = "2027-2028",
            Season = TermSeason.Spring, StartDate = new DateOnly(2027, 2, 20), EndDate = new DateOnly(2027, 7, 1) };
        var leave = new StudentStatusChange { StudentId = data.FirstWaiterStudentId, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "休学",
            State = StudentStatusChangeState.Approved, AffectedTermId = termId, ApprovedAt = DateTime.UtcNow.AddMonths(-3) };
        var resumption = new StudentStatusChange { StudentId = data.FirstWaiterStudentId, Type = StudentStatusChangeType.Resumption,
            OriginalStatus = StudentStatus.Suspended, TargetStatus = StudentStatus.Active, Reason = "复学",
            State = StudentStatusChangeState.Approved, AffectedTermId = laterTerm.Id, ApprovedAt = DateTime.UtcNow.AddMonths(-1) };
        db.AddRange(laterTerm, leave, resumption);
        await db.SaveChangesAsync();
        var student = new CourseSelectionsController(db, new StudentDataScope(data.FirstWaiterUserId));
        Assert.IsType<ConflictObjectResult>(await student.JoinWaitlist(new StudentEnrollmentRequest(data.OfferingId), CancellationToken.None));
        var staff = new CourseSelectionsController(db, new AdminDataScope());
        Assert.IsType<ConflictObjectResult>(await staff.ForceEnroll(data.OfferingId,
            new ForceEnrollmentRequest([data.FirstWaiterStudentId]), CancellationToken.None));
    }

    [Fact]
    public async Task Suspension_releases_seat_and_promotes_waitlisted_student_in_same_transaction()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var waiter = new CourseSelectionsController(db, new StudentDataScope(data.FirstWaiterUserId));
        Assert.IsType<AcceptedResult>(await waiter.JoinWaitlist(new StudentEnrollmentRequest(data.OfferingId), CancellationToken.None));
        var termId = await db.CourseSelectionRounds.Where(x => x.Id == data.RoundId).Select(x => x.AcademicTermId).SingleAsync();
        var student = await db.Students.FindAsync(data.EnrolledStudentId);
        var change = new StudentStatusChange { StudentId = student!.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended,
            Reason = "申请休学", State = StudentStatusChangeState.CollegeApproved,
            AffectedTermId = termId, OriginalClassId = student.AdministrativeClassId };
        db.StudentStatusChanges.Add(change);
        await db.SaveChangesAsync();
        var statusController = new StudentStatusChangesController(db, new AdminDataScope());
        Assert.IsType<NoContentResult>(await statusController.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Equal(CourseEnrollmentStatus.Withdrawn, (await db.CourseEnrollments.FindAsync(data.EnrollmentId))!.Status);
        Assert.Equal(CourseEnrollmentStatus.Enrolled, await db.CourseEnrollments.Where(x =>
            x.CourseSelectionOfferingId == data.OfferingId && x.StudentId == data.FirstWaiterStudentId)
            .Select(x => x.Status).SingleAsync());
    }

    [Fact]
    public async Task Force_enrollment_without_failed_history_is_normal_not_retake()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var controller = new CourseSelectionsController(db, new AdminDataScope());
        Assert.IsType<OkObjectResult>(await controller.ForceEnroll(data.OfferingId,
            new ForceEnrollmentRequest([data.FirstWaiterStudentId]), CancellationToken.None));
        Assert.Equal(EnrollmentType.Normal, await db.CourseEnrollments
            .Where(x => x.StudentId == data.FirstWaiterStudentId && x.CourseSelectionOfferingId == data.OfferingId)
            .Select(x => x.EnrollmentType).SingleAsync());
    }

    [Fact]
    public async Task Suspended_student_with_existing_enrollment_is_excluded_from_all_live_roster_queries()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var taskId = await db.CourseSelectionOfferings.Where(x => x.Id == data.OfferingId)
            .Select(x => x.TeachingTaskId).SingleAsync();
        var student = await db.Students.FindAsync(data.EnrolledStudentId);
        Assert.Contains(student!.Id, await TeachingTaskRosterQuery.ForTask(db, taskId).Select(x => x.Id).ToListAsync());
        student.Status = StudentStatus.Suspended;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        Assert.DoesNotContain(data.EnrolledStudentId, await TeachingTaskRosterQuery.ForTask(db, taskId).Select(x => x.Id).ToListAsync());
        Assert.DoesNotContain(taskId, await TeachingTaskRosterQuery.TaskIdsForStudent(db, data.EnrolledStudentId).ToListAsync());
        var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(db, [taskId], CancellationToken.None);
        Assert.DoesNotContain(roster, x => x.StudentId == data.EnrolledStudentId);
    }

    [Fact]
    public async Task Resumed_student_without_a_published_failed_attempt_is_not_treated_as_a_retake()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var student = await db.Students.FindAsync(data.FirstWaiterStudentId);
        var selectionOffering = await db.CourseSelectionOfferings.FindAsync(data.OfferingId);
        selectionOffering!.Capacity = 2;
        student!.Status = StudentStatus.Suspended;
        await db.SaveChangesAsync();
        student.Status = StudentStatus.Active;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = new CourseSelectionsController(db, new StudentDataScope(data.FirstWaiterUserId));
        var result = Assert.IsType<OkObjectResult>(await controller.GetStudentOptions(data.RoundId, CancellationToken.None));
        var offering = Assert.Single(ReadProperty<IEnumerable<StudentOfferingDto>>(result.Value, "Offerings"));
        Assert.False(offering.IsRetake);
        Assert.IsType<CreatedResult>(await controller.Enroll(new StudentEnrollmentRequest(data.OfferingId), CancellationToken.None));
        Assert.Equal(EnrollmentType.Normal, await db.CourseEnrollments
            .Where(x => x.StudentId == data.FirstWaiterStudentId && x.CourseSelectionOfferingId == data.OfferingId)
            .Select(x => x.EnrollmentType).SingleAsync());
    }

    [Fact]
    public async Task Student_enrollment_summaries_return_an_empty_page_without_querying_an_empty_id_collection()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var controller = new CourseSelectionsController(db, new AdminDataScope());

        var result = Assert.IsType<OkObjectResult>(await controller
            .GetStudentEnrollmentSummaries(
                new CourseEnrollmentQuery(null, null, null, null, null, null, null,
                    null, null, null, null),
                CancellationToken.None));
        var page = Assert.IsType<PagedResult<StudentEnrollmentSummary>>(result.Value);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.Total);
        Assert.Equal(1, page.Page);
        Assert.Equal(20, page.PageSize);
    }

    [Fact]
    public async Task Student_enrollment_summaries_load_paged_enrollments_with_a_database_subquery()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var controller = new CourseSelectionsController(db, new AdminDataScope());

        var result = Assert.IsType<OkObjectResult>(await controller
            .GetStudentEnrollmentSummaries(
                new CourseEnrollmentQuery(null, null, null, null, null, null, null,
                    null, null, null, null),
                CancellationToken.None));
        var page = Assert.IsType<PagedResult<StudentEnrollmentSummary>>(result.Value);
        var summary = Assert.Single(page.Items);

        Assert.Equal(data.EnrolledStudentId, summary.StudentId);
        Assert.Equal("2026001", summary.StudentNumber);
        Assert.Equal(1, summary.CourseCount);
        Assert.Equal(4, summary.ActiveCredits);
        Assert.Single(summary.Courses);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task Offering_projection_uses_split_queries_for_multiple_collections()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .ConfigureWarnings(warnings => warnings.Throw(
                RelationalEventId.MultipleCollectionIncludeWarning))
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var controller = new CourseSelectionsController(db, new AdminDataScope());

        var result = Assert.IsType<OkObjectResult>(await controller.GetOfferings(
            data.RoundId,
            CancellationToken.None));

        Assert.NotNull(result.Value);
    }

    [Fact]
    public async Task Withdrawal_skips_invalid_waiter_and_promotes_next_student()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);

        var firstController = new CourseSelectionsController(
            db,
            new StudentDataScope(data.FirstWaiterUserId));
        var firstResult = await firstController.JoinWaitlist(
            new StudentEnrollmentRequest(data.OfferingId),
            CancellationToken.None);
        Assert.IsType<AcceptedResult>(firstResult);

        var secondController = new CourseSelectionsController(
            db,
            new StudentDataScope(data.SecondWaiterUserId));
        var secondResult = await secondController.JoinWaitlist(
            new StudentEnrollmentRequest(data.OfferingId),
            CancellationToken.None);
        Assert.IsType<AcceptedResult>(secondResult);

        db.ChangeTracker.Clear();
        var firstWaiter = await db.Students.SingleAsync(
            x => x.UserId == data.FirstWaiterUserId);
        firstWaiter.Status = StudentStatus.Suspended;
        await db.SaveChangesAsync();

        var enrolledController = new CourseSelectionsController(
            db,
            new StudentDataScope(data.EnrolledUserId));
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_promotion BEFORE INSERT ON Notifications
            BEGIN SELECT RAISE(ABORT, 'promotion failed'); END;
            """);
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => enrolledController.Withdraw(
            data.EnrollmentId, default));
        Assert.Contains("promotion failed", failure.InnerException?.Message);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_promotion");
        Assert.Empty(db.ChangeTracker.Entries());
        await db.SaveChangesAsync();
        Assert.Equal(CourseEnrollmentStatus.Enrolled, await db.CourseEnrollments
            .Where(x => x.Id == data.EnrollmentId).Select(x => x.Status).SingleAsync());
        Assert.Equal(2, await db.CourseEnrollments.CountAsync(x => x.Status == CourseEnrollmentStatus.Waitlisted));
        Assert.False(await db.Notifications.AnyAsync());

        var withdrawResult = await enrolledController.Withdraw(
            data.EnrollmentId,
            CancellationToken.None);
        var response = Assert.IsType<OkObjectResult>(withdrawResult);
        Assert.Null(response.Value?.GetType().GetProperty("PromotedStudentId")?.GetValue(response.Value));

        db.ChangeTracker.Clear();
        var enrollments = await db.CourseEnrollments
            .OrderBy(x => x.StudentId)
            .ToListAsync();
        Assert.Equal(
            CourseEnrollmentStatus.Withdrawn,
            enrollments.Single(x => x.StudentId == data.EnrolledStudentId).Status);
        Assert.Equal(
            CourseEnrollmentStatus.Expired,
            enrollments.Single(x => x.StudentId == data.FirstWaiterStudentId).Status);
        Assert.Equal(
            CourseEnrollmentStatus.Enrolled,
            enrollments.Single(x => x.StudentId == data.SecondWaiterStudentId).Status);
        Assert.Equal(
            2,
            await db.Notifications.CountAsync(x =>
                x.Title == "课程候补已失效" ||
                x.Title == "课程候补递补成功"));
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "zh-CN", "en-US", "zh-CN" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                var result = Assert.IsType<OkObjectResult>(await secondController.GetStudentEnrollments(null, default));
                var enrollment = Assert.Single(JsonSerializer.SerializeToElement(result.Value).EnumerateArray());
                Assert.Equal(culture == "en-US"
                    ? "A place opened and you were enrolled in waitlist order."
                    : "名额释放，已按候补顺位自动递补。", enrollment.GetProperty("WaitlistResolutionReason").GetString());
            }
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public async Task Closing_round_expires_remaining_waitlist_and_notifies_student()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var failure = new CommitFailureInterceptor(afterCommit: false);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection).AddInterceptors(failure)
            .ReplaceService<IExecutionStrategyFactory, CommitRetryStrategyFactory>()
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);

        var studentController = new CourseSelectionsController(
            db,
            new StudentDataScope(data.FirstWaiterUserId));
        Assert.IsType<AcceptedResult>(await studentController.JoinWaitlist(
            new StudentEnrollmentRequest(data.OfferingId),
            CancellationToken.None));

        var adminController = new CourseSelectionsController(
            db,
            new AdminDataScope());
        failure.Armed = true;
        var closeResult = Assert.IsType<OkObjectResult>(await adminController.CloseRound(
            data.RoundId,
            CancellationToken.None));
        Assert.Equal(1, failure.Failures);
        Assert.Equal(2, ReadIntProperty(closeResult.Value, "NotifiedStudentCount"));

        db.ChangeTracker.Clear();
        var waitlist = await db.CourseEnrollments.SingleAsync(
            x => x.StudentId == data.FirstWaiterStudentId);
        Assert.Equal(CourseEnrollmentStatus.Expired, waitlist.Status);
        Assert.NotNull(waitlist.WithdrawnAt);
        var resultNotifications = await db.Notifications
            .Where(x => x.Title == "第一轮选课结果")
            .OrderBy(x => x.UserId)
            .ToListAsync();
        Assert.Equal(2, resultNotifications.Count);
        var selectedNotification = Assert.Single(
            resultNotifications,
            x => x.UserId == data.EnrolledUserId);
        Assert.Contains("最终选中 1 门", selectedNotification.Content);
        Assert.Contains("《程序设计基础》", selectedNotification.Content);
        var waitlistNotification = Assert.Single(
            resultNotifications,
            x => x.UserId == data.FirstWaiterUserId);
        Assert.Contains("本轮未选中课程", waitlistNotification.Content);
        Assert.Contains("候补未成功 1 门", waitlistNotification.Content);
        Assert.Equal(NotificationCategory.CourseSelection, waitlistNotification.Category);
        Assert.Equal("/course-selections", waitlistNotification.LinkUrl);
    }

    [Fact]
    public async Task Student_cannot_join_waitlist_outside_the_round_grade_scope()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);

        db.CourseSelectionRoundGrades.Add(new CourseSelectionRoundGrade
        {
            CourseSelectionRoundId = data.RoundId,
            Grade = 2025
        });
        await db.SaveChangesAsync();

        var controller = new CourseSelectionsController(
            db,
            new StudentDataScope(data.FirstWaiterUserId));
        var result = await controller.JoinWaitlist(
            new StudentEnrollmentRequest(data.OfferingId),
            CancellationToken.None);

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(conflict.Value);
        Assert.Equal("你所在的年级不属于本轮选课对象。", problem.Detail);
        Assert.False(await db.CourseEnrollments.AnyAsync(x =>
            x.StudentId == data.FirstWaiterStudentId));
    }

    [Fact]
    public async Task Draft_round_rejects_cross_term_edits_and_rechecks_tasks_on_open()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var round = await db.CourseSelectionRounds.SingleAsync();
        round.Status = CourseSelectionRoundStatus.Draft;
        var term = new AcademicTerm
        {
            Code = "NEXT", Name = "Next", AcademicYear = "2026-2027", Season = TermSeason.Spring,
            StartDate = new DateOnly(2027, 2, 20), EndDate = new DateOnly(2027, 7, 1)
        };
        db.Add(term);
        await db.SaveChangesAsync();
        var controller = new CourseSelectionsController(db, new AdminDataScope());
        var request = new CourseSelectionRoundRequest(term.Id, "Changed", round.StartsAt, round.EndsAt,
            round.WithdrawalEndsAt, 30, null, [], null);
        var edit = Assert.IsAssignableFrom<ObjectResult>(await controller.UpdateRound(data.RoundId, request, default));
        Assert.Equal(SharedResourceText.Get("CourseSelection.Errors.TheTeachingClassAndEnrollmentRoundMustBelongToTheSameTerm"),
            Assert.IsType<ValidationProblemDetails>(edit.Value).Detail);
        Assert.Equal(round.AcademicTermId, await db.CourseSelectionRounds.Select(x => x.AcademicTermId).SingleAsync());

        await db.TeachingTasks.ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, TeachingTaskStatus.Draft));
        var open = Assert.IsAssignableFrom<ObjectResult>(await controller.OpenRound(data.RoundId, default));
        Assert.Equal(SharedResourceText.Get("CourseSelection.Errors.OnlyPublishedTeachingClassesCanBeOfferedForEnrollment"),
            Assert.IsType<ValidationProblemDetails>(open.Value).Detail);
        Assert.Equal(CourseSelectionRoundStatus.Draft, await db.CourseSelectionRounds.Select(x => x.Status).SingleAsync());
        await db.TeachingTasks.ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, TeachingTaskStatus.Published));
        Assert.IsType<NoContentResult>(await controller.OpenRound(data.RoundId, default));
        Assert.IsType<ConflictObjectResult>(await controller.DeleteOffering(data.RoundId, data.OfferingId, default));
    }

    [Fact]
    public async Task Roster_and_exports_enforce_scope_and_refresh_labels_per_language()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var outside = new CourseSelectionsController(db, new OtherCollegeScope());
        Assert.IsType<ForbidResult>(await outside.GetRoster(data.OfferingId));
        Assert.IsType<ForbidResult>(await outside.ExportRoster(data.OfferingId, default));
        var query = new CourseEnrollmentQuery(null, null, null, null, null, null, null, null, null, null, null);
        var empty = Assert.IsType<FileContentResult>(await outside.ExportEnrollments(query, default, format: "txt"));
        Assert.DoesNotContain("CS101", System.Text.Encoding.UTF8.GetString(empty.FileContents));

        var admin = new CourseSelectionsController(db, new AdminDataScope());
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "zh-CN", "en-US", "zh-CN" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                var english = culture == "en-US";
                var file = Assert.IsType<FileContentResult>(await admin.ExportRoster(data.OfferingId, default));
                using var stream = new MemoryStream(file.FileContents);
                using var workbook = new XLWorkbook(stream);
                var sheet = workbook.Worksheet(1);
                Assert.Equal(english ? "Enrollment roster" : "选课名单", sheet.Name);
                Assert.Equal(english ? "Selected at" : "选课时间", sheet.Cell(1, 5).GetString());
                var detail = Assert.IsType<FileContentResult>(await admin.ExportEnrollments(query, default, format: "txt"));
                var summary = Assert.IsType<FileContentResult>(await admin.ExportStudentEnrollmentSummaries(query, default, format: "txt"));
                Assert.Contains(english ? "Regular" : "正常选课", System.Text.Encoding.UTF8.GetString(detail.FileContents));
                Assert.Contains(english ? "(Enrolled)" : "（已选课）", System.Text.Encoding.UTF8.GetString(summary.FileContents));
            }
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Enrollment_exports_translate_to_ordered_mysql_queries(bool byStudent)
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;").Options);
        var query = new CourseEnrollmentQuery(null, null, null, null, null, null, null,
            CourseEnrollmentStatus.Enrolled, null, ApprovalStatus.Approved, null);
        var sql = new EnrollmentQueries(db, new OtherCollegeScope()).Export(query, byStudent).ToQueryString();
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("CollegeId", sql);
    }

    private sealed class OtherCollegeScope : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(Guid.NewGuid(), null, Guid.NewGuid(),
            DataScope.College, new HashSet<string>([SystemRoles.CollegeAdmin]));
    }

    [Fact]
    public async Task Updating_round_preserves_an_unchanged_grade_without_duplicate_rows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);

        var round = await db.CourseSelectionRounds.FindAsync(data.RoundId);
        round!.Status = CourseSelectionRoundStatus.Draft;
        db.CourseSelectionRoundGrades.Add(new CourseSelectionRoundGrade
        {
            CourseSelectionRoundId = data.RoundId,
            Grade = 2026
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var request = new CourseSelectionRoundRequest(
            round.AcademicTermId,
            "2026 级第一轮选课",
            DateTime.UtcNow.AddHours(-1),
            DateTime.UtcNow.AddDays(7),
            DateTime.UtcNow.AddDays(14),
            30,
            6,
            [2026],
            null);
        var controller = new CourseSelectionsController(db, new AdminDataScope());

        Assert.IsType<NoContentResult>(await controller.UpdateRound(
            data.RoundId,
            request,
            CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.IsType<NoContentResult>(await controller.UpdateRound(
            data.RoundId,
            request,
            CancellationToken.None));
        Assert.Equal(
            1,
            await db.CourseSelectionRoundGrades.CountAsync(x =>
                x.CourseSelectionRoundId == data.RoundId &&
                x.Grade == 2026));
    }

    [Fact]
    public async Task Student_options_include_an_administrator_assigned_offering_outside_the_students_class_scope()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);

        var originalClass = await db.AdministrativeClasses.SingleAsync();
        var otherClass = new AdministrativeClass
        {
            Code = "CS2026-02",
            Name = "计科 2026-2 班",
            MajorId = originalClass.MajorId,
            Grade = 2026
        };
        var taskId = await db.CourseSelectionOfferings
            .Where(x => x.Id == data.OfferingId)
            .Select(x => x.TeachingTaskId)
            .SingleAsync();
        var task = await db.TeachingTasks
            .Include(x => x.Classes)
            .SingleAsync(x => x.Id == taskId);
        task.Classes.Clear();
        task.Classes.Add(new TeachingTaskClass { AdministrativeClassId = otherClass.Id });
        task.SchedulingMode = TeachingTaskSchedulingMode.Standard;
        var termId = await db.CourseSelectionRounds
            .Where(x => x.Id == data.RoundId)
            .Select(x => x.AcademicTermId)
            .SingleAsync();
        var plan = new SchedulePlan
        {
            AcademicTermId = termId,
            Name = "正式课表",
            Version = "V1",
            Status = SchedulePlanStatus.Published,
            PublishedAt = DateTime.UtcNow
        };
        db.AddRange(otherClass, plan);
        await db.SaveChangesAsync();
        db.ScheduleEntries.Add(new ScheduleEntry
        {
            SchedulePlanId = plan.Id,
            TeachingTaskId = task.Id,
            DayOfWeek = 1,
            StartPeriod = 1,
            PeriodCount = 2,
            StartWeek = 1,
            EndWeek = 16,
            WeekPattern = WeekPattern.All
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = new CourseSelectionsController(
            db,
            new StudentDataScope(data.EnrolledUserId));
        var result = Assert.IsType<OkObjectResult>(await controller.GetStudentOptions(
            data.RoundId,
            CancellationToken.None));
        var offerings = ReadProperty<IEnumerable<StudentOfferingDto>>(
            result.Value, "Offerings");
        var assignedOffering = Assert.Single(offerings);

        Assert.Equal(data.OfferingId, assignedOffering.Id);
        Assert.Equal(CourseEnrollmentStatus.Enrolled, assignedOffering.EnrollmentStatus);
        Assert.Single(assignedOffering.Schedules);
    }

    [Fact]
    public async Task Student_options_identify_retake_from_unpassed_published_grades_only()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);

        var courseId = await db.CourseSelectionOfferings
            .Where(x => x.Id == data.OfferingId)
            .Select(x => x.TeachingTask!.CourseId)
            .SingleAsync();
        var historicalTerm = new AcademicTerm
        {
            Code = "2025-2",
            Name = "2025—2026 学年第二学期",
            AcademicYear = "2025-2026",
            Season = TermSeason.Spring,
            StartDate = new DateOnly(2026, 2, 23),
            EndDate = new DateOnly(2026, 7, 12)
        };
        var historicalTask = new TeachingTask
        {
            TaskNumber = "2025-2-CS101-01",
            Name = "程序设计基础历史教学班",
            AcademicTermId = historicalTerm.Id,
            CourseId = courseId,
            Capacity = 40,
            SchedulingMode = TeachingTaskSchedulingMode.Flexible,
            Status = TeachingTaskStatus.Published
        };
        var gradeSheet = new GradeSheet
        {
            TeachingTaskId = historicalTask.Id,
            Status = GradeSheetStatus.Published,
            PublishedAt = DateTime.UtcNow.AddDays(-1)
        };
        db.AddRange(historicalTerm, historicalTask, gradeSheet);
        await db.SaveChangesAsync();
        db.GradeRecords.AddRange(
            new GradeRecord
            {
                GradeSheetId = gradeSheet.Id,
                StudentId = data.FirstWaiterStudentId,
                TotalScore = 55
            },
            new GradeRecord
            {
                GradeSheetId = gradeSheet.Id,
                StudentId = data.SecondWaiterStudentId,
                TotalScore = 85
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var failedStudentController = new CourseSelectionsController(
            db,
            new StudentDataScope(data.FirstWaiterUserId));
        var failedResult = Assert.IsType<OkObjectResult>(await failedStudentController
            .GetStudentOptions(data.RoundId, CancellationToken.None));
        var failedOffering = Assert.Single(ReadProperty<IEnumerable<StudentOfferingDto>>(
            failedResult.Value, "Offerings"));
        Assert.True(failedOffering.IsRetake);
        Assert.IsType<CreatedResult>(await failedStudentController.Enroll(
            new StudentEnrollmentRequest(data.OfferingId),
            CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.Equal(
            EnrollmentType.Retake,
            await db.CourseEnrollments
                .Where(x =>
                    x.CourseSelectionOfferingId == data.OfferingId &&
                    x.StudentId == data.FirstWaiterStudentId)
                .Select(x => x.EnrollmentType)
                .SingleAsync());

        var passedStudentController = new CourseSelectionsController(
            db,
            new StudentDataScope(data.SecondWaiterUserId));
        var passedResult = Assert.IsType<OkObjectResult>(await passedStudentController
            .GetStudentOptions(data.RoundId, CancellationToken.None));
        var passedOffering = Assert.Single(ReadProperty<IEnumerable<StudentOfferingDto>>(
            passedResult.Value, "Offerings"));
        Assert.False(passedOffering.IsRetake);

        var round = await db.CourseSelectionRounds.FindAsync(data.RoundId);
        round!.Scope = CourseSelectionScope.RetakeOnly;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var retakeOnlyResult = Assert.IsType<OkObjectResult>(await passedStudentController
            .GetStudentOptions(data.RoundId, CancellationToken.None));
        Assert.Empty(ReadProperty<IEnumerable<StudentOfferingDto>>(
            retakeOnlyResult.Value, "Offerings"));
        var blockedResult = Assert.IsType<ConflictObjectResult>(await passedStudentController
            .Enroll(new StudentEnrollmentRequest(data.OfferingId), CancellationToken.None));
        var problem = Assert.IsType<ProblemDetails>(blockedResult.Value);
        Assert.Equal("该批次仅限有未通过历史成绩的学生办理重修选课。", problem.Detail);
    }

    [Fact]
    public async Task PlanningMatchesCourseIdsAndOnlyOwnOtherRoundClasses()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var task = await db.TeachingTasks.SingleAsync();
        var second = new CourseSelectionRound
        {
            Name = "Second", AcademicTermId = task.AcademicTermId, Status = CourseSelectionRoundStatus.Open
        };
        db.Add(second);
        await db.SaveChangesAsync();
        async Task<StudentSelectionOptions> Read(Guid user, Guid round)
        {
            var controller = new CourseSelectionsController(db, new StudentDataScope(user));
            return Assert.IsType<StudentSelectionOptions>(Assert.IsType<OkObjectResult>(
                await controller.GetStudentOptions(round, default)).Value);
        }
        Assert.Equal(task.CourseId, Assert.Single((await Read(data.EnrolledUserId, data.RoundId)).Offerings).CourseId);
        Assert.Equal(task.CourseId, Assert.Single((await Read(data.EnrolledUserId, second.Id)).OtherRoundClasses).CourseId);
        Assert.Empty((await Read(data.FirstWaiterUserId, second.Id)).OtherRoundClasses);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SwapPreservesOriginalOnFailureAndPromotesOnlyAfterSuccess(bool sameCourse)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var task = await db.TeachingTasks.SingleAsync();
        var courseId = task.CourseId;
        if (!sameCourse)
        {
            var course = new Course
            {
                Code = "CS102", Name = "数据结构", CollegeId = (await db.Courses.SingleAsync()).CollegeId,
                Credits = 3, TotalHours = 48, LectureHours = 48, Nature = CourseNature.MajorRequired,
                AssessmentMethod = AssessmentMethod.Examination
            };
            db.Add(course);
            courseId = course.Id;
        }
        var target = new CourseSelectionOffering
        {
            CourseSelectionRoundId = data.RoundId, Capacity = 1, IsOpenToAll = true,
            TeachingTask = new TeachingTask
            {
                TaskNumber = "2026-1-CS101-02", Name = "B", AcademicTermId = task.AcademicTermId,
                CourseId = courseId, Capacity = 1, SchedulingMode = TeachingTaskSchedulingMode.Flexible,
                Status = TeachingTaskStatus.Published
            }
        };
        db.Add(target);
        await db.SaveChangesAsync();
        var student = new CourseSelectionsController(db, new StudentDataScope(data.EnrolledUserId));
        var waiter = new CourseSelectionsController(db, new StudentDataScope(data.FirstWaiterUserId));
        var other = new CourseSelectionsController(db, new StudentDataScope(data.SecondWaiterUserId));
        Assert.IsType<AcceptedResult>(await waiter.JoinWaitlist(new(data.OfferingId), default));
        Assert.IsType<NotFoundResult>(await waiter.Swap(data.EnrollmentId, new(target.Id), default));
        Assert.IsType<CreatedResult>(await other.Enroll(new(target.Id), default));
        Assert.IsType<ConflictObjectResult>(await student.Swap(data.EnrollmentId, new(target.Id), default));
        Assert.True(await db.CourseEnrollments.AnyAsync(x => x.Id == data.EnrollmentId && x.Status == CourseEnrollmentStatus.Enrolled));
        Assert.Empty(await db.Notifications.ToListAsync());

        var occupied = await db.CourseEnrollments.SingleAsync(x => x.CourseSelectionOfferingId == target.Id);
        Assert.IsType<OkObjectResult>(await other.Withdraw(occupied.Id, default));
        var queued = new CourseEnrollment
        {
            CourseSelectionOfferingId = target.Id, StudentId = data.FirstWaiterStudentId,
            Status = CourseEnrollmentStatus.Waitlisted, WaitlistedAt = DateTime.UtcNow
        };
        db.Add(queued);
        await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await student.Swap(data.EnrollmentId, new(target.Id), default));
        Assert.IsType<OkObjectResult>(await waiter.Withdraw(queued.Id, default));
        Assert.IsType<CreatedResult>(await student.Swap(data.EnrollmentId, new(target.Id), default));
        Assert.IsType<ConflictObjectResult>(await student.Swap(data.EnrollmentId, new(target.Id), default));
        Assert.Equal(2, await db.CourseEnrollments.CountAsync(x => x.Status == CourseEnrollmentStatus.Enrolled));
        Assert.True(await db.CourseEnrollments.AnyAsync(x => x.Id == data.EnrollmentId && x.Status == CourseEnrollmentStatus.Withdrawn));
        Assert.Equal(2, await db.Notifications.CountAsync());
    }

    [Fact]
    public void DemandRankingTranslatesForMySqlWithCollegeAndRoomLimits()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;").Options);
        var demand = new SelectionDemand(db, new EnrollmentAccess(db, new OtherCollegeScope()));
        var sql = demand.Ranked(demand.Offerings(Guid.NewGuid(), true), 1).ToQueryString();
        Assert.Contains("CollegeId", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("MIN(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sql);
    }

    [Fact]
    public async Task DemandUsesActiveQueuesScopedClassesAndLocalizedWorkbook()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var data = await SeedFullOfferingAsync(db);
        var manager = new CourseSelectionsController(db, new AdminDataScope());
        async Task<DemandReport> Read(CourseSelectionsController controller, bool waitingOnly = true) =>
            Assert.IsType<DemandReport>(Assert.IsType<OkObjectResult>(
                await controller.GetDemand(data.RoundId, waitingOnly, default)).Value);
        Assert.Empty((await Read(manager)).Items);
        var student = new CourseSelectionsController(db, new StudentDataScope(data.FirstWaiterUserId));
        Assert.IsType<AcceptedResult>(await student.JoinWaitlist(new(data.OfferingId), default));
        var report = await Read(manager);
        Assert.Equal((1, 1, 1), (report.Total, report.Enrolled, report.Waiting));
        Assert.Equal(0, Assert.Single(report.Items).ExtraSeats);
        var task = await db.TeachingTasks.SingleAsync();
        task.Capacity = 3;
        db.Add(new TeachingTaskTeacher
        {
            TeachingTaskId = task.Id,
            Teacher = new Teacher { TeacherNumber = "T1", Name = "Teacher", CollegeId = (await db.Courses.SingleAsync()).CollegeId }
        });
        await db.SaveChangesAsync();
        Assert.Equal(1, Assert.Single((await Read(manager)).Items).ExtraSeats);
        task.SchedulingMode = TeachingTaskSchedulingMode.Standard;
        await db.SaveChangesAsync();
        Assert.Equal(0, Assert.Single((await Read(manager)).Items).ExtraSeats);
        Assert.Empty((await Read(new CourseSelectionsController(db, new OtherCollegeScope()), false)).Items);
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "en-US", "zh-CN" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                var file = Assert.IsType<FileContentResult>(await manager.ExportDemand(data.RoundId, true, default));
                using var book = new XLWorkbook(new MemoryStream(file.FileContents));
                var sheet = book.Worksheet(1);
                Assert.Equal(culture == "en-US" ? "Waiting" : "候补人次", sheet.Cell(1, 6).GetString());
                Assert.Equal(1, sheet.Cell(2, 6).GetValue<int>());
                Assert.Equal((await Read(manager)).Items.Single().Advice, sheet.Cell(2, 12).GetString());
            }
        }
        finally { CultureInfo.CurrentUICulture = saved; }
        var waiter = await db.CourseEnrollments.SingleAsync(x => x.Status == CourseEnrollmentStatus.Waitlisted);
        Assert.IsType<OkObjectResult>(await student.Withdraw(waiter.Id, default));
        Assert.Empty((await Read(manager)).Items);
        Assert.Equal(1, (await Read(manager, false)).Enrolled);
    }

    private static async Task<SeededSelection> SeedFullOfferingAsync(AppDbContext db)
    {
        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major
        {
            Code = "080901",
            Name = "计算机科学与技术",
            CollegeId = college.Id,
            DegreeType = "工学学士"
        };
        var administrativeClass = new AdministrativeClass
        {
            Code = "CS2026-01",
            Name = "计科 2026-1 班",
            MajorId = major.Id,
            Grade = 2026
        };
        var term = new AcademicTerm
        {
            Code = "2026-1",
            Name = "2026—2027 学年第一学期",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 20)
        };
        var course = new Course
        {
            Code = "CS101",
            Name = "程序设计基础",
            CollegeId = college.Id,
            Credits = 4,
            TotalHours = 64,
            LectureHours = 48,
            PracticeHours = 16,
            Nature = CourseNature.MajorRequired,
            AssessmentMethod = AssessmentMethod.Examination
        };
        var task = new TeachingTask
        {
            TaskNumber = "2026-1-CS101-01",
            Name = "程序设计基础教学班",
            AcademicTermId = term.Id,
            CourseId = course.Id,
            Capacity = 1,
            SchedulingMode = TeachingTaskSchedulingMode.Flexible,
            Status = TeachingTaskStatus.Published,
            Classes =
            [
                new TeachingTaskClass
                {
                    AdministrativeClassId = administrativeClass.Id
                }
            ]
        };
        var round = new CourseSelectionRound
        {
            AcademicTermId = term.Id,
            Name = "第一轮选课",
            StartsAt = DateTime.UtcNow.AddHours(-1),
            EndsAt = DateTime.UtcNow.AddHours(1),
            WithdrawalEndsAt = DateTime.UtcNow.AddHours(2),
            MaxCredits = 30,
            Status = CourseSelectionRoundStatus.Open
        };
        var offering = new CourseSelectionOffering
        {
            CourseSelectionRoundId = round.Id,
            TeachingTaskId = task.Id,
            Capacity = 1
        };
        var enrolledUser = CreateUser("2026001", "已选学生");
        var firstWaiterUser = CreateUser("2026002", "候补甲");
        var secondWaiterUser = CreateUser("2026003", "候补乙");
        var enrolledStudent = CreateStudent(
            "2026001",
            "已选学生",
            enrolledUser.Id,
            administrativeClass.Id);
        var firstWaiter = CreateStudent(
            "2026002",
            "候补甲",
            firstWaiterUser.Id,
            administrativeClass.Id);
        var secondWaiter = CreateStudent(
            "2026003",
            "候补乙",
            secondWaiterUser.Id,
            administrativeClass.Id);
        var enrollment = new CourseEnrollment
        {
            CourseSelectionOfferingId = offering.Id,
            StudentId = enrolledStudent.Id
        };

        db.Add(college);
        await db.SaveChangesAsync();

        db.AddRange(
            major,
            term,
            course,
            enrolledUser,
            firstWaiterUser,
            secondWaiterUser);
        await db.SaveChangesAsync();

        db.Add(administrativeClass);
        await db.SaveChangesAsync();

        db.AddRange(
            enrolledStudent,
            firstWaiter,
            secondWaiter);
        await db.SaveChangesAsync();

        db.AddRange(task, round);
        await db.SaveChangesAsync();

        db.Add(offering);
        await db.SaveChangesAsync();

        db.Add(enrollment);
        await db.SaveChangesAsync();
        return new SeededSelection(
            round.Id,
            offering.Id,
            enrollment.Id,
            enrolledStudent.Id,
            firstWaiter.Id,
            secondWaiter.Id,
            enrolledUser.Id,
            firstWaiterUser.Id,
            secondWaiterUser.Id);
    }

    private static ApplicationUser CreateUser(string userName, string displayName) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserName = userName,
            NormalizedUserName = userName,
            DisplayName = displayName
        };

    private static int ReadIntProperty(object? value, string propertyName)
    {
        Assert.NotNull(value);
        var property = value.GetType().GetProperty(propertyName);
        Assert.NotNull(property);
        return Assert.IsType<int>(property.GetValue(value));
    }

    private static T ReadProperty<T>(object? value, string propertyName)
    {
        Assert.NotNull(value);
        var property = value.GetType().GetProperty(propertyName);
        Assert.NotNull(property);
        return Assert.IsAssignableFrom<T>(property.GetValue(value));
    }

    private static Student CreateStudent(
        string number,
        string name,
        Guid userId,
        Guid classId) =>
        new()
        {
            StudentNumber = number,
            Name = name,
            UserId = userId,
            AdministrativeClassId = classId,
            EnrollmentYear = 2026,
            EnrollmentDate = new DateOnly(2026, 9, 1),
            Status = StudentStatus.Active
        };

    private sealed class StudentDataScope(Guid userId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            userId,
            "测试学生",
            null,
            DataScope.Self,
            new HashSet<string>([SystemRoles.Student]));
    }

    private sealed class AdminDataScope : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(),
            "测试管理员",
            null,
            DataScope.All,
            new HashSet<string>([SystemRoles.SuperAdmin]));
    }

    private sealed record SeededSelection(
        Guid RoundId,
        Guid OfferingId,
        Guid EnrollmentId,
        Guid EnrolledStudentId,
        Guid FirstWaiterStudentId,
        Guid SecondWaiterStudentId,
        Guid EnrolledUserId,
        Guid FirstWaiterUserId,
        Guid SecondWaiterUserId);
}
