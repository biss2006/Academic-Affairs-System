using System.Text.Json;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using System.Globalization;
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

public sealed class ClassroomReservationsControllerTests
{
    [Theory]
    [InlineData("zh-CN", "无法识别当前登录账号。")]
    [InlineData("en-US", "The signed-in account could not be identified.")]
    public async Task OptionsAndCreate_LocalizeMissingApplicant(string locale, string expected)
    {
        await using var fixture = await ReservationFixture.CreateAsync();
        var controller = fixture.Controller(new FixedScope(fixture.ApplicantScope.Current with { UserId = Guid.Empty }));
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(locale);
            var result = Assert.IsType<OkObjectResult>(await controller.GetOptions(fixture.Term.Id, default));
            Assert.Equal(expected, JsonSerializer.SerializeToElement(result.Value).GetProperty("ApplicantProblem").GetString());
            var request = fixture.Request(fixture.AvailableClassroom.Id, fixture.ReservationDate, 1, 2);
            var conflict = Assert.IsType<ConflictObjectResult>(await controller.Create(request, default));
            Assert.Equal(expected, Assert.IsType<ProblemDetails>(conflict.Value).Detail);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task ReservationPages_SeparateApplicantAndReviewingCollege()
    {
        await using var fixture = await ReservationFixture.CreateAsync();
        fixture.AddSubmittedReservation(fixture.AvailableClassroom.Id, fixture.ReservationDate, 1, 2);
        await fixture.Db.SaveChangesAsync();
        var applicant = fixture.Controller(fixture.ApplicantScope);
        var reviewer = fixture.Controller(fixture.CollegeAReviewerScope);
        var other = fixture.Controller(fixture.CollegeBReviewerScope);

        static PagedResult<ClassroomReservationDto> Page(ActionResult<PagedResult<ClassroomReservationDto>> result) =>
            Assert.IsType<PagedResult<ClassroomReservationDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);

        var mine = Assert.Single(Page(await applicant.GetMine(null)).Items);
        Assert.Equal(mine.Id, Assert.Single(Page(await reviewer.GetReviewQueue(null)).Items).Id);
        Assert.Empty(Page(await reviewer.GetMine(null)).Items);
        Assert.Empty(Page(await other.GetReviewQueue(null)).Items);
        Assert.IsType<ForbidResult>((await applicant.GetReviewQueue(null)).Result);
    }

    [Fact]
    public async Task Create_UsesApplicantsCollegeAndRejectsPublishedClassConflict()
    {
        await using var fixture = await ReservationFixture.CreateAsync();
        var controller = fixture.Controller(fixture.ApplicantScope);
        var conflictedRequest = fixture.Request(
            fixture.ScheduledClassroom.Id,
            fixture.ReservationDate,
            1,
            2);

        var conflicted = await controller.Create(
            conflictedRequest,
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(conflicted);
        Assert.Empty(fixture.Db.ClassroomReservations);

        var created = await controller.Create(
            fixture.Request(
                fixture.AvailableClassroom.Id,
                fixture.ReservationDate,
                1,
                2),
            CancellationToken.None);

        Assert.IsType<CreatedResult>(created);
        var reservation = Assert.Single(fixture.Db.ClassroomReservations);
        Assert.Equal(fixture.Applicant.Id, reservation.ApplicantUserId);
        Assert.Equal(fixture.CollegeA.Id, reservation.ApplicantCollegeId);
        Assert.Equal(ClassroomReservationStatus.Submitted, reservation.Status);
    }

    [Theory]
    [InlineData("zh-CN", "您已提交过同一教室、重叠时段的申请。")]
    [InlineData("en-US", "You already have a reservation request for this room at an overlapping time.")]
    public async Task Create_LocalizesOverlappingReservationConflict(string locale, string expectedDetail)
    {
        await using var fixture = await ReservationFixture.CreateAsync();
        fixture.AddSubmittedReservation(fixture.AvailableClassroom.Id, fixture.ReservationDate, 1, 2);
        await fixture.Db.SaveChangesAsync();
        var controller = fixture.Controller(fixture.ApplicantScope);
        var request = fixture.Request(fixture.AvailableClassroom.Id, fixture.ReservationDate, 2, 2);

        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(locale);
            var response = Assert.IsType<ConflictObjectResult>(await controller.Create(request, CancellationToken.None));
            var problem = Assert.IsType<ProblemDetails>(response.Value);
            Assert.Equal(409, problem.Status);
            Assert.Equal(expectedDetail, problem.Detail);
            Assert.Single(fixture.Db.ClassroomReservations);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task Reject_RecordsOneDecisionAndNotifiesApplicantWithTrimmedComment()
    {
        await using var fixture = await ReservationFixture.CreateAsync();
        var db = fixture.Db;
        var item = fixture.AddSubmittedReservation(fixture.AvailableClassroom.Id, fixture.ReservationDate, 3, 2);
        await db.SaveChangesAsync();
        var controller = fixture.Controller(fixture.CollegeAReviewerScope);
        var request = new ReviewClassroomReservationRequest("  Please change the time  ");

        Assert.IsType<NoContentResult>(await controller.Reject(item.Id, request, default));
        Assert.IsType<ConflictObjectResult>(await controller.Reject(item.Id, request, default));

        var stored = await db.ClassroomReservations.AsNoTracking().SingleAsync(x => x.Id == item.Id);
        Assert.Equal(ClassroomReservationStatus.Rejected, stored.Status);
        Assert.Equal("Please change the time", stored.ReviewComment);
        var decision = await db.ApprovalReviewEvents.SingleAsync(x => x.ApprovalId == item.Id);
        Assert.False(decision.Approved);
        Assert.Equal(fixture.CollegeAReviewer.Id, decision.ReviewerUserId);
        var notice = await db.Notifications.SingleAsync(x =>
            x.UserId == fixture.Applicant.Id && x.LinkUrl == "/classroom-reservations");
        Assert.Equal(stored.ReviewComment, notice.Content);
    }

    [Fact]
    public async Task Review_NotificationFailureLeavesReservationPendingWithoutDecision()
    {
        await using var fixture = await ReservationFixture.CreateAsync();
        var db = fixture.Db;
        var item = fixture.AddSubmittedReservation(fixture.AvailableClassroom.Id, fixture.ReservationDate, 3, 2);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER fail_notification BEFORE INSERT ON Notifications
            BEGIN SELECT RAISE(ABORT, 'notification failure'); END;
            """);

        var controller = fixture.Controller(fixture.CollegeAReviewerScope);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            controller.Approve(item.Id, new ReviewClassroomReservationRequest("ok"), CancellationToken.None));
        Assert.Contains("notification failure", error.GetBaseException().Message);
        db.ChangeTracker.Clear();
        var stored = await db.ClassroomReservations.SingleAsync(x => x.Id == item.Id);
        Assert.Equal(ClassroomReservationStatus.Submitted, stored.Status);
        Assert.Null(stored.ReviewedAt);
        Assert.False(await db.ApprovalReviewEvents.AnyAsync(x => x.ApprovalId == item.Id));
    }

    [Fact]
    public async Task Review_OnlyAllowsApplicantCollegeAndApprovesAvailableRoom()
    {
        await using var fixture = await ReservationFixture.CreateAsync();
        var reservation = fixture.AddSubmittedReservation(
            fixture.AvailableClassroom.Id,
            fixture.ReservationDate,
            3,
            2);
        await fixture.Db.SaveChangesAsync();

        var wrongCollege = await fixture.Controller(fixture.CollegeBReviewerScope)
            .Approve(
                reservation.Id,
                new ReviewClassroomReservationRequest(""),
                CancellationToken.None);

        Assert.IsType<ForbidResult>(wrongCollege);
        Assert.Equal(
            ClassroomReservationStatus.Submitted,
            reservation.Status);

        var approved = await fixture.Controller(fixture.CollegeAReviewerScope)
            .Approve(
                reservation.Id,
                new ReviewClassroomReservationRequest("同意"),
                CancellationToken.None);

        Assert.IsType<NoContentResult>(approved);
        var stored = await fixture.Db.ClassroomReservations
            .AsNoTracking()
            .SingleAsync(item => item.Id == reservation.Id);
        Assert.Equal(ClassroomReservationStatus.Approved, stored.Status);
        Assert.Equal(fixture.CollegeAReviewer.Id, stored.ReviewedByUserId);
    }

    [Fact]
    public async Task Approve_RechecksApprovedReservationConflict()
    {
        await using var fixture = await ReservationFixture.CreateAsync();
        fixture.Db.ClassroomReservations.Add(new ClassroomReservation
        {
            ApplicantUserId = fixture.Applicant.Id,
            ApplicantName = fixture.Applicant.DisplayName,
            ApplicantCollegeId = fixture.CollegeA.Id,
            AcademicTermId = fixture.Term.Id,
            ClassroomId = fixture.AvailableClassroom.Id,
            ReservationDate = fixture.ReservationDate,
            StartPeriod = 5,
            PeriodCount = 2,
            AttendeeCount = 20,
            Purpose = "已批准活动",
            ContactPhone = "13800000000",
            Status = ClassroomReservationStatus.Approved
        });
        var competing = fixture.AddSubmittedReservation(
            fixture.AvailableClassroom.Id,
            fixture.ReservationDate,
            6,
            2);
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.Controller(fixture.CollegeAReviewerScope)
            .Approve(
                competing.Id,
                new ReviewClassroomReservationRequest(null),
                CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        var stored = await fixture.Db.ClassroomReservations
            .AsNoTracking()
            .SingleAsync(item => item.Id == competing.Id);
        Assert.Equal(ClassroomReservationStatus.Submitted, stored.Status);
    }

    private sealed class ReservationFixture : IAsyncDisposable
    {
        private ReservationFixture(
            SqliteConnection connection,
            AppDbContext db,
            College collegeA,
            ApplicationUser applicant,
            ApplicationUser collegeAReviewer,
            AcademicTerm term,
            Classroom scheduledClassroom,
            Classroom availableClassroom,
            DateOnly reservationDate,
            ICurrentUserDataScope applicantScope,
            ICurrentUserDataScope collegeAReviewerScope,
            ICurrentUserDataScope collegeBReviewerScope)
        {
            Connection = connection;
            Db = db;
            CollegeA = collegeA;
            Applicant = applicant;
            CollegeAReviewer = collegeAReviewer;
            Term = term;
            ScheduledClassroom = scheduledClassroom;
            AvailableClassroom = availableClassroom;
            ReservationDate = reservationDate;
            ApplicantScope = applicantScope;
            CollegeAReviewerScope = collegeAReviewerScope;
            CollegeBReviewerScope = collegeBReviewerScope;
        }

        private SqliteConnection Connection { get; }
        public AppDbContext Db { get; }
        public College CollegeA { get; }
        public ApplicationUser Applicant { get; }
        public ApplicationUser CollegeAReviewer { get; }
        public AcademicTerm Term { get; }
        public Classroom ScheduledClassroom { get; }
        public Classroom AvailableClassroom { get; }
        public DateOnly ReservationDate { get; }
        public ICurrentUserDataScope ApplicantScope { get; }
        public ICurrentUserDataScope CollegeAReviewerScope { get; }
        public ICurrentUserDataScope CollegeBReviewerScope { get; }

        public static async Task<ReservationFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options;
            var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();

            var campus = new Campus { Code = "MAIN", Name = "主校区" };
            var building = new Building
            {
                Code = "A",
                Name = "明德楼",
                CampusId = campus.Id
            };
            var scheduledClassroom = new Classroom
            {
                Code = "A101",
                Name = "A101",
                BuildingId = building.Id,
                Capacity = 60
            };
            var availableClassroom = new Classroom
            {
                Code = "A102",
                Name = "A102",
                BuildingId = building.Id,
                Capacity = 80
            };
            var collegeA = new College
            {
                Code = "CS",
                Name = "计算机学院"
            };
            var collegeB = new College
            {
                Code = "EE",
                Name = "电子工程学院"
            };
            var applicant = User("student", "测试申请人", collegeA.Id);
            var collegeAReviewer = User(
                "college-a",
                "计算机学院审核人",
                collegeA.Id);
            var collegeBReviewer = User(
                "college-b",
                "电子工程学院审核人",
                collegeB.Id);
            var term = new AcademicTerm
            {
                Code = "2099-1",
                Name = "2099—2100 学年第一学期",
                AcademicYear = "2099-2100",
                Season = TermSeason.Autumn,
                StartDate = new DateOnly(2099, 9, 1),
                EndDate = new DateOnly(2100, 1, 31),
                IsCurrent = true
            };
            var course = new Course
            {
                Code = "CS101",
                Name = "程序设计基础",
                CollegeId = collegeA.Id,
                Credits = 3,
                TotalHours = 48,
                LectureHours = 32,
                PracticeHours = 16,
                Nature = CourseNature.MajorRequired,
                AssessmentMethod = AssessmentMethod.Examination
            };
            var teachingTask = new TeachingTask
            {
                TaskNumber = "2099-1-CS101-01",
                Name = "程序设计基础教学班",
                AcademicTermId = term.Id,
                CourseId = course.Id,
                Capacity = 60,
                Status = TeachingTaskStatus.Published
            };
            var reservationDate = term.StartDate;
            var (_, dayOfWeek) =
                ClassroomReservationAvailabilityService.ResolveTeachingWeek(
                    term,
                    reservationDate);
            var plan = new SchedulePlan
            {
                AcademicTermId = term.Id,
                Name = "正式课表",
                Version = "v1",
                Status = SchedulePlanStatus.Published,
                Entries =
                [
                    new ScheduleEntry
                    {
                        TeachingTaskId = teachingTask.Id,
                        ClassroomId = scheduledClassroom.Id,
                        DayOfWeek = dayOfWeek,
                        StartPeriod = 1,
                        PeriodCount = 2,
                        StartWeek = 1,
                        EndWeek = 18,
                        WeekPattern = WeekPattern.All
                    }
                ]
            };
            db.AddRange(
                campus,
                building,
                scheduledClassroom,
                availableClassroom,
                collegeA,
                collegeB,
                applicant,
                collegeAReviewer,
                collegeBReviewer,
                term,
                course,
                teachingTask,
                plan);
            await db.SaveChangesAsync();

            return new ReservationFixture(
                connection,
                db,
                collegeA,
                applicant,
                collegeAReviewer,
                term,
                scheduledClassroom,
                availableClassroom,
                reservationDate,
                Scope(applicant, SystemRoles.Student),
                Scope(collegeAReviewer, SystemRoles.CollegeAdmin),
                Scope(collegeBReviewer, SystemRoles.CollegeAdmin));
        }

        public ClassroomReservationsController Controller(
            ICurrentUserDataScope currentScope) =>
            new(
                Db,
                currentScope,
                new ClassroomReservationAvailabilityService(Db));

        public CreateClassroomReservationRequest Request(
            Guid classroomId,
            DateOnly date,
            int startPeriod,
            int periodCount) =>
            new(
                Term.Id,
                classroomId,
                date,
                startPeriod,
                periodCount,
                30,
                "学院学术活动",
                "13800000000",
                null);

        public ClassroomReservation AddSubmittedReservation(
            Guid classroomId,
            DateOnly date,
            int startPeriod,
            int periodCount)
        {
            var reservation = new ClassroomReservation
            {
                ApplicantUserId = Applicant.Id,
                ApplicantName = Applicant.DisplayName,
                ApplicantCollegeId = CollegeA.Id,
                AcademicTermId = Term.Id,
                ClassroomId = classroomId,
                ReservationDate = date,
                StartPeriod = startPeriod,
                PeriodCount = periodCount,
                AttendeeCount = 20,
                Purpose = "学院交流活动",
                ContactPhone = "13800000000"
            };
            Db.ClassroomReservations.Add(reservation);
            return reservation;
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await Connection.DisposeAsync();
        }

        private static ApplicationUser User(
            string userName,
            string displayName,
            Guid collegeId) =>
            new()
            {
                Id = Guid.NewGuid(),
                UserName = userName,
                NormalizedUserName = userName.ToUpperInvariant(),
                DisplayName = displayName,
                CollegeId = collegeId,
                IsEnabled = true
            };

        private static ICurrentUserDataScope Scope(
            ApplicationUser user,
            string role) =>
            new FixedScope(new CurrentUserScope(
                user.Id,
                user.DisplayName,
                user.CollegeId,
                role == SystemRoles.CollegeAdmin
                    ? DataScope.College
                    : DataScope.Self,
                new HashSet<string>([role])));
    }

    private sealed class FixedScope(CurrentUserScope current)
        : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = current;
    }
}
