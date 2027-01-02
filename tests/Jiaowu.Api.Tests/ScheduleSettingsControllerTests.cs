using Jiaowu.Api.Controllers;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.Collections;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Jiaowu.Api.Tests;

public sealed class ScheduleSettingsControllerTests
{
    [Fact]
    public async Task Setup_copies_only_reviewed_slots_once_to_an_active_empty_term()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        static AcademicTerm Term(string code) => new()
        {
            Code = code, Name = code, AcademicYear = "2026-2027", Season = TermSeason.Autumn,
            StartDate = new(2026, 9, 7), EndDate = new(2026, 9, 20)
        };
        var source = Term("previous");
        var target = Term("next");
        db.AcademicTerms.AddRange(source, target);
        await db.SaveChangesAsync();
        var api = new ScheduleSettingsController(db, NoOpAppCache.Instance);
        var slot = new ScheduleTimeSlotRequest(1, "Morning", new(8, 0), new(8, 45), true);
        Assert.IsType<NoContentResult>(await api.ReplaceTimeSlots(source.Id, [slot], default));
        Assert.IsType<ConflictObjectResult>(await api.CopySlots(target.Id, source.Id, [slot with { Name = "changed" }], default));
        Assert.False(await db.ScheduleTimeSlots.AnyAsync(x => x.AcademicTermId == target.Id));
        Assert.IsType<NoContentResult>(await api.CopySlots(target.Id, source.Id, [slot], default));
        Assert.IsType<ConflictObjectResult>(await api.CopySlots(target.Id, source.Id, [slot], default));
        var result = Assert.IsType<OkObjectResult>(await api.GetTermSetup(target.Id, default));
        var data = JsonSerializer.SerializeToElement(result.Value);
        Assert.Equal(2, data.GetProperty("CalendarWeeks").GetInt32());
        Assert.Equal(1, data.GetProperty("EnabledSlots").GetInt32());
        Assert.Equal(0, data.GetProperty("Published").GetInt32());
        await db.AcademicTerms.Where(x => x.Id == target.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsArchived, true));
        Assert.IsType<NotFoundResult>(await api.GetTermSetup(target.Id, default));
        var rejected = Assert.IsAssignableFrom<ObjectResult>(await api.CopySlots(target.Id, source.Id, [slot], default));
        Assert.Equal(400, rejected.StatusCode);
    }

    [Fact]
    public async Task Optimization_settings_return_defaults_then_persist_per_term_weights()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var term = new AcademicTerm
        {
            Code = "2026-F",
            Name = "2026 秋季",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 7),
            EndDate = new DateOnly(2027, 1, 17)
        };
        db.AcademicTerms.Add(term);
        await db.SaveChangesAsync();
        var controller = new ScheduleSettingsController(db, NoOpAppCache.Instance);

        var defaults = Assert.IsType<OkObjectResult>(await controller
            .GetOptimizationSettings(term.Id, CancellationToken.None));
        Assert.Contains("120", JsonSerializer.Serialize(defaults.Value));
        Assert.Equal(60, JsonSerializer.SerializeToElement(defaults.Value).GetProperty("LongBreakMinutes").GetInt32());
        Assert.Empty(await db.ScheduleOptimizationSettings.ToListAsync());

        var saved = Assert.IsType<OkObjectResult>(await controller
            .SaveOptimizationSettings(
                term.Id,
                new ScheduleOptimizationSettingsRequest(200, 180, 300, 90, 40, 50, 2,
                    TeacherGapWeight: 0, DailyOverloadWeight: 275, DailyPeriodTarget: 5,
                    ClassConsecutivePeriodTarget: 3, CrossCampusTransferMinutes: 45, LongBreakMinutes: 75),
                CancellationToken.None));
        Assert.Contains("300", JsonSerializer.Serialize(saved.Value));
        Assert.Equal(45, JsonSerializer.SerializeToElement(saved.Value).GetProperty("CrossCampusTransferMinutes").GetInt32());

        await controller.SaveOptimizationSettings(
            term.Id,
            new ScheduleOptimizationSettingsRequest(200, 180, 300, 90, 40, 50, 2,
                TeacherGapWeight: 0, DailyOverloadWeight: 275),
            CancellationToken.None);
        db.ChangeTracker.Clear();
        var settings = await db.ScheduleOptimizationSettings.SingleAsync();
        Assert.Equal(200, settings.TeacherSameDayWeight);
        Assert.Equal(300, settings.ClassGapWeight);
        Assert.Equal(2, settings.RoomCapacityWasteWeight);
        Assert.Equal(32, settings.GeneticPopulationSize);
        Assert.Equal(80, settings.GeneticGenerationCount);
        Assert.Equal(12, settings.GeneticMutationRatePercent);
        Assert.Equal(0, settings.TeacherGapWeight);
        Assert.Equal(275, settings.DailyOverloadWeight);
        Assert.Equal(ScheduleOptimizationSettings.DefaultCrossCampusTransferWeight, settings.CrossCampusTransferWeight);
        Assert.Equal(5, settings.DailyPeriodTarget);
        Assert.Equal(3, settings.ClassConsecutivePeriodTarget);
        Assert.Equal(45, settings.CrossCampusTransferMinutes);
        Assert.Equal(75, settings.LongBreakMinutes);
    }

    [Fact]
    public async Task Failed_time_slot_replacement_preserves_previous_period_and_allows_retry()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var term = new AcademicTerm
        {
            Code = "2026-F",
            Name = "2026 秋季",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 7),
            EndDate = new DateOnly(2027, 1, 17)
        };
        db.AcademicTerms.Add(term);
        await db.SaveChangesAsync();
        var controller = new ScheduleSettingsController(db, NoOpAppCache.Instance);

        var slot = new ScheduleTimeSlotRequest(1, "Original", new(8, 0), new(8, 45), true);
        Assert.IsType<NoContentResult>(await controller.ReplaceTimeSlots(term.Id, [slot], CancellationToken.None));
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_slot BEFORE INSERT ON ScheduleTimeSlots
            BEGIN SELECT RAISE(ABORT, 'reject slot'); END;
            """);
        var replacement = slot with { Name = "Replacement" };
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            controller.ReplaceTimeSlots(term.Id, [replacement], CancellationToken.None));
        Assert.Empty(db.ChangeTracker.Entries());
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_slot");
        Assert.Equal(slot.Name, (await db.ScheduleTimeSlots.AsNoTracking().SingleAsync()).Name);
        Assert.IsType<NoContentResult>(await controller.ReplaceTimeSlots(term.Id, [replacement], CancellationToken.None));
        Assert.Equal(replacement.Name, (await db.ScheduleTimeSlots.AsNoTracking().SingleAsync()).Name);
    }

    [Fact]
    public async Task Batch_constraints_assign_same_classroom_scope_to_all_tasks()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var campus = new Campus { Code = "MAIN", Name = "主校区" };
        var building = new Building
        {
            Code = "J1",
            Name = "第一教学楼",
            Campus = campus
        };
        var classroom = new Classroom
        {
            Code = "J1-201",
            Name = "J1-201",
            Building = building,
            Capacity = 80
        };
        var college = new College { Code = "CS", Name = "计算机学院" };
        var course = new Course
        {
            Code = "CS101",
            Name = "程序设计基础",
            College = college,
            Credits = 4,
            TotalHours = 64,
            LectureHours = 48,
            PracticeHours = 16
        };
        var term = new AcademicTerm
        {
            Code = "2026-F",
            Name = "2026 秋季",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 7),
            EndDate = new DateOnly(2027, 1, 17)
        };
        var firstTask = NewTask("TASK-01", course, term);
        var secondTask = NewTask("TASK-02", course, term);
        db.AddRange(
            campus,
            building,
            classroom,
            college,
            course,
            term,
            firstTask,
            secondTask);
        await db.SaveChangesAsync();

        var controller = new ScheduleSettingsController(db, NoOpAppCache.Instance);
        var result = await controller.SaveConstraintsBatch(
            new TeachingTaskScheduleConstraintBatchRequest(
                term.Id,
                [firstTask.Id, secondTask.Id],
                null,
                null,
                null,
                true,
                campus.Id,
                building.Id,
                [classroom.Id],
                false,
                null,
                null,
                UpdateExperimentClassroomScope: true,
                AllowedExperimentVenueNatures: TeachingVenueNature.Laboratory,
                AllowedExperimentClassroomIds: [classroom.Id],
                ExperimentRequiredCampusId: campus.Id,
                ExperimentRequiredBuildingId: building.Id),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        db.ChangeTracker.Clear();
        var constraints = await db.TeachingTaskScheduleConstraints
            .Include(item => item.AllowedClassrooms)
            .Include(item => item.AllowedExperimentClassrooms)
            .OrderBy(item => item.TeachingTaskId)
            .ToListAsync();
        Assert.Equal(2, constraints.Count);
        Assert.All(constraints, constraint =>
        {
            Assert.True(constraint.RequiresClassroom);
            Assert.Equal(campus.Id, constraint.RequiredCampusId);
            Assert.Equal(building.Id, constraint.RequiredBuildingId);
            Assert.Equal(
                classroom.Id,
                Assert.Single(constraint.AllowedClassrooms).ClassroomId);
            Assert.Equal(campus.Id, constraint.ExperimentRequiredCampusId);
            Assert.Equal(building.Id, constraint.ExperimentRequiredBuildingId);
            Assert.Equal(
                classroom.Id,
                Assert.Single(constraint.AllowedExperimentClassrooms).ClassroomId);
        });
    }

    [Fact]
    public async Task Get_constraints_materializes_teachers_and_allowed_classrooms()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var college = new College { Code = "CS", Name = "计算机学院" };
        var course = new Course
        {
            Code = "CS101",
            Name = "程序设计基础",
            College = college,
            Credits = 4,
            TotalHours = 64,
            LectureHours = 48,
            PracticeHours = 16
        };
        var term = new AcademicTerm
        {
            Code = "2026-F",
            Name = "2026 秋季",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 7),
            EndDate = new DateOnly(2027, 1, 17)
        };
        var teacher = new Teacher
        {
            TeacherNumber = "T001",
            Name = "测试教师",
            College = college
        };
        var classroom = new Classroom
        {
            Code = "J1-201",
            Name = "J1-201",
            Capacity = 80,
            Building = new Building
            {
                Code = "J1",
                Name = "第一教学楼",
                Campus = new Campus { Code = "MAIN", Name = "主校区" }
            }
        };
        var task = NewTask("TASK-01", course, term);
        task.Teachers.Add(new TeachingTaskTeacher
        {
            Teacher = teacher,
            IsPrimary = true
        });
        var constraint = new TeachingTaskScheduleConstraint
        {
            TeachingTask = task,
            AllowedDayOfWeeks = "1,3,5",
            EarliestPeriod = 1,
            LatestPeriod = 8,
            PreferredDayOfWeeks = "2,4",
            PreferredEarliestPeriod = 3,
            PreferredLatestPeriod = 6,
            AllowedClassrooms =
            [
                new TeachingTaskAllowedClassroom { Classroom = classroom }
            ]
        };
        db.AddRange(college, course, term, teacher, classroom, task, constraint);
        await db.SaveChangesAsync();

        var result = await new ScheduleSettingsController(db, NoOpAppCache.Instance)
            .GetConstraints(term.Id, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var payload = Assert.IsAssignableFrom<IEnumerable>(ok.Value);
        Assert.Single(payload.Cast<object>());
        var json = JsonSerializer.Serialize(
            ok.Value,
            new JsonSerializerOptions
            {
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
        Assert.Contains("测试教师", json);
        Assert.Contains(classroom.Id.ToString(), json);
        Assert.Contains("\"WeeklyHours\":4", json);
        Assert.Contains("\"CoursePracticeHours\":16", json);
        Assert.Contains("\"PreferredDayOfWeeks\":[2,4]", json);
    }

    [Fact]
    public async Task MySql_schedule_settings_materialize_time_slots_and_constraints()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("JIAOWU_TEST_MYSQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            return;

        var previousConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__MySql");
        AppDbContext db;
        try
        {
            Environment.SetEnvironmentVariable(
                "ConnectionStrings__MySql",
                connectionString);
            db = new AppDbContextFactory().CreateDbContext([]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(
                "ConnectionStrings__MySql",
                previousConnectionString);
        }
        await using var ownedDb = db;
        await VerifyScheduleSettingsAsync(db);
    }

    internal static async Task VerifyScheduleSettingsAsync(AppDbContext db)
    {
        var term = await db.AcademicTerms.FirstAsync();
        var course = await db.Courses.FirstAsync();
        var teacher = await db.Teachers.FirstAsync(
            item => item.CollegeId == course.CollegeId);
        var classroom = await db.Classrooms.FirstAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var periodNumber = await db.ScheduleTimeSlots
            .Where(item => item.AcademicTermId == term.Id)
            .Select(item => (int?)item.PeriodNumber)
            .MaxAsync() ?? 0;

        var task = new TeachingTask
        {
            TaskNumber = $"MYSQL-{Guid.NewGuid():N}"[..22],
            Name = "MySQL 排课约束回归",
            AcademicTermId = term.Id,
            CourseId = course.Id,
            Capacity = 60,
            WeeklyHours = 2,
            StartWeek = 1,
            EndWeek = 16,
            Status = TeachingTaskStatus.Published,
            Teachers =
            [
                new TeachingTaskTeacher
                {
                    TeacherId = teacher.Id,
                    IsPrimary = true
                }
            ]
        };
        db.Add(task);
        db.Add(new ScheduleTimeSlot
        {
            AcademicTermId = term.Id,
            PeriodNumber = periodNumber + 1,
            Name = "MySQL 回归节次",
            StartsAt = new TimeOnly(8, 0),
            EndsAt = new TimeOnly(8, 45)
        });
        db.Add(new TeachingTaskScheduleConstraint
        {
            TeachingTask = task,
            AllowedDayOfWeeks = "1,3,5",
            EarliestPeriod = 1,
            LatestPeriod = 8,
            AllowedClassrooms =
            [
                new TeachingTaskAllowedClassroom { ClassroomId = classroom.Id }
            ]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await new ScheduleSettingsController(db, NoOpAppCache.Instance)
            .GetConstraints(term.Id, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var payload = Assert.IsAssignableFrom<IEnumerable>(ok.Value);
        Assert.Contains(payload.Cast<object>(), item =>
            JsonSerializer.Serialize(item).Contains(task.TaskNumber));
        var timeSlotsResult = await new ScheduleSettingsController(
                db,
                NoOpAppCache.Instance)
            .GetTimeSlots(term.Id, CancellationToken.None);
        var timeSlotsOk = Assert.IsType<OkObjectResult>(timeSlotsResult);
        var timeSlotsJson = JsonSerializer.Serialize(timeSlotsOk.Value);
        Assert.Contains("08:00", timeSlotsJson);

        var examTimeSlotsResult = await new ExamsController(
                db,
                null!,
                NoOpAppCache.Instance)
            .GetTimeSlotsForTerm(term.Id, CancellationToken.None);
        var examTimeSlotsOk =
            Assert.IsType<OkObjectResult>(examTimeSlotsResult);
        Assert.Contains(
            "08:00",
            JsonSerializer.Serialize(examTimeSlotsOk.Value));

        var makeupTimeSlotsResult = await new MakeupExamsController(
                db,
                null!,
                null!)
            .GetTimeSlotsForTerm(term.Id, CancellationToken.None);
        var makeupTimeSlotsOk =
            Assert.IsType<OkObjectResult>(makeupTimeSlotsResult);
        Assert.Contains(
            "08:00",
            JsonSerializer.Serialize(makeupTimeSlotsOk.Value));
        await transaction.RollbackAsync();
    }

    private static TeachingTask NewTask(
        string taskNumber,
        Course course,
        AcademicTerm term) =>
        new()
        {
            TaskNumber = taskNumber,
            Name = $"{course.Name}教学班",
            Course = course,
            AcademicTerm = term,
            Capacity = 60,
            WeeklyHours = 4,
            StartWeek = 1,
            EndWeek = 16,
            Status = TeachingTaskStatus.Published
        };
}
