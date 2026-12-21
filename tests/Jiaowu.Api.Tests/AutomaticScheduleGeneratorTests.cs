using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jiaowu.Api.Tests;

public sealed class AutomaticScheduleGeneratorTests
{
    [Fact]
    public async Task Development_migration_chain_accepts_current_sqlite_schema()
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
            Code = "LEGACY", Name = "既有学期", AcademicYear = "2026-2027", Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 15)
        };
        db.ScheduleOptimizationSettings.Add(new() { AcademicTerm = term, ClassGapWeight = 456 });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ScheduleOptimizationSettings DROP COLUMN TeacherGapWeight");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ScheduleOptimizationSettings DROP COLUMN DailyOverloadWeight");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ScheduleOptimizationSettings DROP COLUMN CrossCampusTransferWeight");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ScheduleOptimizationSettings DROP COLUMN LongBreakWeight");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ScheduleOptimizationSettings DROP COLUMN DailyPeriodTarget");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ScheduleOptimizationSettings DROP COLUMN ClassConsecutivePeriodTarget");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ScheduleOptimizationSettings DROP COLUMN CrossCampusTransferMinutes");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ScheduleOptimizationSettings DROP COLUMN LongBreakMinutes");
        await db.Database.ExecuteSqlRawAsync(
            "DROP TABLE \"BackgroundJobOutboxMessages\"");
        await db.Database.ExecuteSqlRawAsync(
            "DROP TABLE \"ExamRoomInvigilators\"");
        await db.Database.ExecuteSqlRawAsync(
            "DROP TABLE \"ExamSeats\"");
        await db.Database.ExecuteSqlRawAsync(
            "DROP TABLE \"ExamRoomSessions\"");
        await db.Database.ExecuteSqlRawAsync(
            "DROP TABLE \"ExamRooms\"");

        var migrator = new DevelopmentSqliteMigrator(
            db,
            NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync();

        var settings = await db.ScheduleOptimizationSettings.SingleAsync();
        Assert.Equal(456, settings.ClassGapWeight);
        Assert.Equal(ScheduleOptimizationSettings.DefaultTeacherGapWeight, settings.TeacherGapWeight);
        Assert.Equal(ScheduleOptimizationSettings.DefaultDailyOverloadWeight, settings.DailyOverloadWeight);
        Assert.Equal(ScheduleOptimizationSettings.DefaultCrossCampusTransferWeight, settings.CrossCampusTransferWeight);
        Assert.Equal(ScheduleOptimizationSettings.DefaultLongBreakWeight, settings.LongBreakWeight);
        Assert.Equal(ScheduleOptimizationSettings.DefaultDailyPeriodTarget, settings.DailyPeriodTarget);
        Assert.Equal(ScheduleOptimizationSettings.DefaultClassConsecutivePeriodTarget, settings.ClassConsecutivePeriodTarget);
        Assert.Equal(ScheduleOptimizationSettings.DefaultCrossCampusTransferMinutes, settings.CrossCampusTransferMinutes);
        Assert.Equal(ScheduleOptimizationSettings.DefaultLongBreakMinutes, settings.LongBreakMinutes);
        Assert.True(await db.ScheduleTimeSlots.CountAsync() == 0);
        Assert.True(await db.AutomaticScheduleJobs.CountAsync() == 0);
        Assert.True(await db.BackgroundJobOutboxMessages.CountAsync() == 0);
        Assert.True(await db.ExamRooms.CountAsync() == 0);
        Assert.True(await db.ExamRoomSessions.CountAsync() == 0);
        Assert.True(await db.ExamSeats.CountAsync() == 0);
        Assert.True(await db.ExamRoomInvigilators.CountAsync() == 0);
        Assert.True(await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_index_list('BackgroundJobOutboxMessages')
                WHERE name = 'IX_BackgroundJobOutboxMessages_State_CompletedAt'
                """)
            .AnyAsync(value => value > 0));
        Assert.True(await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('ScheduleEntries')
                WHERE name = 'ClassroomId' AND "notnull" = 0
                """)
            .AnyAsync(value => value > 0));
        Assert.True(await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('TeachingTasks')
                WHERE name = 'SchedulingMode'
                """)
            .AnyAsync(value => value > 0));
        Assert.True(await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('Classrooms')
                WHERE name = 'Floor'
                """)
            .AnyAsync(value => value > 0));
    }

    [Fact]
    public async Task Generator_skips_flexible_courses()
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
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 15)
        };
        var college = new College { Code = "PUBLIC", Name = "公共教学部" };
        var course = new Course
        {
            Code = "FLEX-01",
            Name = "社会实践",
            College = college,
            Credits = 1,
            TotalHours = 16,
            PracticeHours = 16
        };
        var task = new TeachingTask
        {
            TaskNumber = "TASK-FLEX",
            Name = "社会实践教学班",
            AcademicTerm = term,
            Course = course,
            Capacity = 100,
            StartWeek = 1,
            EndWeek = 16,
            WeeklyHours = 1,
            SchedulingMode = TeachingTaskSchedulingMode.Flexible,
            Status = TeachingTaskStatus.Published
        };
        var plan = new SchedulePlan
        {
            AcademicTerm = term,
            Name = "非排时课程测试",
            Version = "V1"
        };
        db.AddRange(term, college, course, task, plan);
        db.ScheduleTimeSlots.Add(new ScheduleTimeSlot
        {
            AcademicTerm = term,
            PeriodNumber = 1,
            Name = "第 1 节",
            StartsAt = new TimeOnly(8, 0),
            EndsAt = new TimeOnly(8, 45)
        });
        await db.SaveChangesAsync();

        var result = await new AutomaticScheduleGenerator(db)
            .GenerateAsync(plan, CancellationToken.None);

        Assert.Equal(0, result.TotalTasks);
        Assert.Equal(0, result.CreatedEntries);
        Assert.Empty(await db.ScheduleEntries.ToListAsync());
    }

    [Fact]
    public async Task Generator_excludes_practice_hours_from_regular_schedule()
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
            Code = "2026-LAB",
            Name = "2026 实验学时测试",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 15)
        };
        var college = new College { Code = "LAB", Name = "实验学院" };
        var campus = new Campus { Code = "LAB-CAMPUS", Name = "实验校区" };
        var building = new Building
        {
            Code = "LAB-BUILDING",
            Name = "实验楼",
            Campus = campus
        };
        var laboratory = new Classroom
        {
            Code = "LAB-101",
            Name = "实验室 101",
            Building = building,
            Capacity = 40,
            RoomType = "实验室",
            TeachingVenueNature = TeachingVenueNature.Laboratory
        };
        var course = new Course
        {
            Code = "LAB-01",
            Name = "实验混合课程",
            College = college,
            Credits = 2,
            TotalHours = 32,
            LectureHours = 16,
            PracticeHours = 16
        };
        var task = new TeachingTask
        {
            TaskNumber = "TASK-LAB",
            Name = "实验混合教学班",
            AcademicTerm = term,
            Course = course,
            Capacity = 30,
            StartWeek = 1,
            EndWeek = 16,
            WeeklyHours = 2,
            Status = TeachingTaskStatus.Published
        };
        var plan = new SchedulePlan
        {
            AcademicTerm = term,
            Name = "实验学时拆分测试",
            Version = "V1"
        };
        db.AddRange(term, college, campus, building, laboratory, course, task, plan);
        db.ScheduleTimeSlots.AddRange(
            new ScheduleTimeSlot
            {
                AcademicTerm = term,
                PeriodNumber = 1,
                Name = "第 1 节",
                StartsAt = new TimeOnly(8, 0),
                EndsAt = new TimeOnly(8, 45)
            },
            new ScheduleTimeSlot
            {
                AcademicTerm = term,
                PeriodNumber = 2,
                Name = "第 2 节",
                StartsAt = new TimeOnly(8, 55),
                EndsAt = new TimeOnly(9, 40)
            });
        await db.SaveChangesAsync();

        var result = await new AutomaticScheduleGenerator(db)
            .GenerateAsync(plan, CancellationToken.None);

        Assert.Equal(2, result.CreatedEntries);
        Assert.Equal(1, result.CompletedTasks);
        var entries = await db.ScheduleEntries.OrderBy(x => x.Kind).ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, x =>
            x.Kind == ScheduleEntryKind.Lecture &&
            TeachingTaskHours.ScheduledHours(x) == 16);
        Assert.Contains(entries, x =>
            x.Kind == ScheduleEntryKind.Experiment &&
            x.ClassroomId == laboratory.Id &&
            TeachingTaskHours.ScheduledHours(x) == 16);
    }

    [Theory]
    [InlineData(false, false, 60, 1)]
    [InlineData(true, false, 60, 1)]
    [InlineData(false, true, 60, 2)]
    [InlineData(false, true, 240, 1)]
    public async Task Generator_schedules_roomless_course_within_allowed_time(
        bool separatePeriods, bool lunchBreak, int longBreakMinutes, int firstPeriod)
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
            Code = "2026-A",
            Name = "2026 秋季",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 15)
        };
        var college = new College { Code = "CS", Name = "计算机学院" };
        var course = new Course
        {
            Code = "MOOC-01",
            Name = "在线专题",
            College = college,
            Credits = 1,
            TotalHours = 32,
            LectureHours = 32
        };
        var task = new TeachingTask
        {
            TaskNumber = "TASK-MOOC",
            Name = "在线专题教学班",
            AcademicTerm = term,
            Course = course,
            Capacity = 200,
            StartWeek = 1,
            EndWeek = 16,
            WeeklyHours = 2,
            Status = TeachingTaskStatus.Published
        };
        var plan = new SchedulePlan
        {
            AcademicTerm = term,
            Name = "自动排课测试",
            Version = "V1"
        };
        db.AddRange(term, college, course, task, plan);
        db.ScheduleTimeSlots.AddRange(
            new ScheduleTimeSlot
            {
                AcademicTerm = term,
                PeriodNumber = 1,
                Name = "第 1 节",
                StartsAt = new TimeOnly(8, 0),
                EndsAt = new TimeOnly(8, 45)
            },
            new ScheduleTimeSlot
            {
                AcademicTerm = term,
                PeriodNumber = separatePeriods ? 3 : 2,
                Name = "第 2 节",
                StartsAt = lunchBreak ? new TimeOnly(12, 0) : new TimeOnly(8, 55),
                EndsAt = lunchBreak ? new TimeOnly(12, 45) : new TimeOnly(9, 40)
            });
        if (lunchBreak)
            db.ScheduleTimeSlots.Add(new ScheduleTimeSlot
            {
                AcademicTerm = term, PeriodNumber = 3, Name = "第 3 节",
                StartsAt = new TimeOnly(12, 55), EndsAt = new TimeOnly(13, 40)
            });
        db.TeachingTaskScheduleConstraints.Add(new TeachingTaskScheduleConstraint
        {
            TeachingTask = task,
            RequiresClassroom = false,
            AllowedDayOfWeeks = "3",
            EarliestPeriod = 1,
            LatestPeriod = separatePeriods || lunchBreak ? 3 : 2
        });
        db.ScheduleOptimizationSettings.Add(new()
        {
            AcademicTerm = term,
            LongBreakMinutes = longBreakMinutes,
            EarlyPeriodPenalty = 0,
            LatePeriodPenalty = 100
        });
        await db.SaveChangesAsync();

        var progressUpdates = new List<AutomaticScheduleProgress>();
        var result = await new AutomaticScheduleGenerator(db)
            .GenerateAsync(
                plan,
                (progress, _) =>
                {
                    progressUpdates.Add(progress);
                    return Task.CompletedTask;
                },
                true,
                CancellationToken.None);
        var entries = await db.ScheduleEntries.OrderBy(entry => entry.StartPeriod).ToListAsync();

        Assert.Equal(separatePeriods ? 2 : 1, result.CreatedEntries);
        Assert.Equal(32, entries.Sum(TeachingTaskHours.ScheduledHours));
        Assert.Empty(result.Messages);
        var initialProgress = progressUpdates.First();
        Assert.Equal(1, initialProgress.TotalTasks);
        Assert.Equal(0, initialProgress.ProcessedTasks);
        Assert.Contains(progressUpdates, progress => progress.CurrentGeneration > 0);
        var finalProgress = progressUpdates.Last();
        Assert.Equal(1, finalProgress.TotalTasks);
        Assert.Equal(1, finalProgress.ProcessedTasks);
        Assert.Equal(result.CreatedEntries, finalProgress.CreatedEntries);
        Assert.Equal(finalProgress.TotalGenerations, finalProgress.CurrentGeneration);
        Assert.Equal(separatePeriods ? [1, 3] : [firstPeriod], entries.Select(entry => entry.StartPeriod));
        Assert.All(entries, entry =>
        {
            Assert.Equal(3, entry.DayOfWeek);
            Assert.Equal(separatePeriods ? 1 : 2, entry.PeriodCount);
            Assert.Null(entry.ClassroomId);
            Assert.Contains("遗传算法", entry.Notes);
        });
    }

    [Fact]
    public async Task Generator_uses_scoped_rooms_without_attaching_duplicate_buildings()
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
            Code = "2026-B",
            Name = "2026 秋季",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 15)
        };
        var campus = new Campus { Code = "MAIN", Name = "主校区" };
        var building = new Building
        {
            Code = "A",
            Name = "教学楼 A",
            Campus = campus
        };
        var smallRoom = new Classroom
        {
            Code = "A101",
            Name = "A101",
            Building = building,
            Capacity = 20
        };
        var largeRoom = new Classroom
        {
            Code = "A102",
            Name = "A102",
            Building = building,
            Capacity = 30
        };
        var college = new College { Code = "CS", Name = "计算机学院" };
        var course = new Course
        {
            Code = "CS-01",
            Name = "程序设计",
            College = college,
            Credits = 2,
            TotalHours = 32,
            LectureHours = 32
        };
        var smallTask = new TeachingTask
        {
            TaskNumber = "TASK-SMALL",
            Name = "小班教学任务",
            AcademicTerm = term,
            Course = course,
            Capacity = 20,
            StartWeek = 1,
            EndWeek = 16,
            WeeklyHours = 2,
            Status = TeachingTaskStatus.Published
        };
        var largeTask = new TeachingTask
        {
            TaskNumber = "TASK-LARGE",
            Name = "大班教学任务",
            AcademicTerm = term,
            Course = course,
            Capacity = 30,
            StartWeek = 1,
            EndWeek = 16,
            WeeklyHours = 2,
            Status = TeachingTaskStatus.Published
        };
        var plan = new SchedulePlan
        {
            AcademicTerm = term,
            Name = "同楼多教室排课",
            Version = "V1"
        };
        db.AddRange(
            term,
            campus,
            building,
            smallRoom,
            largeRoom,
            college,
            course,
            smallTask,
            largeTask,
            plan);
        db.ScheduleTimeSlots.AddRange(
            new ScheduleTimeSlot
            {
                AcademicTerm = term,
                PeriodNumber = 1,
                Name = "第 1 节",
                StartsAt = new TimeOnly(8, 0),
                EndsAt = new TimeOnly(8, 45)
            },
            new ScheduleTimeSlot
            {
                AcademicTerm = term,
                PeriodNumber = 2,
                Name = "第 2 节",
                StartsAt = new TimeOnly(8, 55),
                EndsAt = new TimeOnly(9, 40)
            });
        await db.SaveChangesAsync();
        db.TeachingTaskScheduleConstraints.AddRange(
            new TeachingTaskScheduleConstraint
            {
                TeachingTaskId = smallTask.Id,
                RequiredCampusId = campus.Id,
                RequiredBuildingId = building.Id,
                AllowedClassrooms =
                [
                    new TeachingTaskAllowedClassroom
                    {
                        ClassroomId = smallRoom.Id
                    }
                ]
            },
            new TeachingTaskScheduleConstraint
            {
                TeachingTaskId = largeTask.Id,
                RequiredCampusId = campus.Id,
                RequiredBuildingId = building.Id,
                AllowedClassrooms =
                [
                    new TeachingTaskAllowedClassroom
                    {
                        ClassroomId = largeRoom.Id
                    }
                ]
            });
        await db.SaveChangesAsync();

        db.ChangeTracker.Clear();
        plan = await db.SchedulePlans.SingleAsync();

        var result = await new AutomaticScheduleGenerator(db)
            .GenerateAsync(plan, CancellationToken.None);
        var entries = await db.ScheduleEntries
            .OrderBy(x => x.TeachingTaskId)
            .ToListAsync();

        Assert.Equal(2, result.CreatedEntries);
        Assert.Empty(result.Messages);
        Assert.Equal(2, entries.Count);
        Assert.True(
            new HashSet<Guid> { smallRoom.Id, largeRoom.Id }
                .SetEquals(entries.Select(x => x.ClassroomId!.Value)));
        Assert.Equal(1, await db.Buildings.CountAsync());
        Assert.Equal(2, await db.Classrooms.CountAsync());
    }

    [Fact]
    public async Task Generator_prefers_ground_floor_for_class_with_mobility_accessibility_need()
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
            Code = "2026-A11Y", Name = "无障碍排课测试", AcademicYear = "2026-2027",
            Season = TermSeason.Autumn, StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 15)
        };
        var college = new College { Code = "A11Y", Name = "无障碍学院" };
        var major = new Major
        {
            Code = "A11Y-M", Name = "无障碍专业", College = college,
            DegreeType = "本科", SchoolingYears = 4
        };
        var administrativeClass = new AdministrativeClass
        {
            Code = "A11Y-01", Name = "无障碍一班", Major = major, Grade = 2026
        };
        var student = new Student
        {
            StudentNumber = "A11Y-001", Name = "学生甲", AdministrativeClass = administrativeClass,
            EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1),
            SpecialTags = "肢体残疾，听力障碍"
        };
        var campus = new Campus { Code = "A11Y-C", Name = "无障碍校区" };
        var building = new Building { Code = "A11Y-B", Name = "无障碍教学楼", Campus = campus };
        var groundFloorRoom = new Classroom
        {
            Code = "A11Y-101", Name = "首层教室", Building = building, Capacity = 30, Floor = 1
        };
        var upperFloorRoom = new Classroom
        {
            Code = "A11Y-301", Name = "三层教室", Building = building, Capacity = 30, Floor = 3
        };
        var course = new Course
        {
            Code = "A11Y-COURSE", Name = "无障碍课程", College = college,
            Credits = 1, TotalHours = 2, LectureHours = 2
        };
        var task = new TeachingTask
        {
            TaskNumber = "A11Y-TASK", Name = "无障碍教学班", AcademicTerm = term,
            Course = course, Capacity = 1, StartWeek = 1, EndWeek = 1, WeeklyHours = 2,
            Status = TeachingTaskStatus.Published,
            Classes = [new TeachingTaskClass { AdministrativeClass = administrativeClass }]
        };
        var plan = new SchedulePlan { AcademicTerm = term, Name = "无障碍方案", Version = "V1" };
        db.AddRange(term, college, major, administrativeClass, student, campus, building,
            groundFloorRoom, upperFloorRoom, course, task, plan);
        db.ScheduleTimeSlots.AddRange(
            new ScheduleTimeSlot
            {
                AcademicTerm = term, PeriodNumber = 1, Name = "第 1 节",
                StartsAt = new TimeOnly(8, 0), EndsAt = new TimeOnly(8, 45)
            },
            new ScheduleTimeSlot
            {
                AcademicTerm = term, PeriodNumber = 2, Name = "第 2 节",
                StartsAt = new TimeOnly(8, 55), EndsAt = new TimeOnly(9, 40)
            });
        await db.SaveChangesAsync();

        var result = await new AutomaticScheduleGenerator(db)
            .GenerateAsync(plan, CancellationToken.None);

        var entry = Assert.Single(await db.ScheduleEntries.ToListAsync());
        Assert.Equal(1, result.CompletedTasks);
        Assert.Equal(groundFloorRoom.Id, entry.ClassroomId);
    }
}
