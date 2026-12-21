using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Modules.Scheduling.Domain;

namespace Jiaowu.Api.Tests;

public sealed class AutomaticSchedulePreferencesTests
{
    [Fact]
    public void Gap_penalty_counts_empty_periods_only_in_shared_teaching_weeks()
    {
        var preferences = new AutomaticSchedulePreferences(
            new() { TeacherSameDayWeight = 0, TeacherGapWeight = 90 },
            [
                Slot(1, 8, 0), Slot(2, 8, 55), Slot(3, 9, 50),
                Slot(4, 13, 0), Slot(5, 13, 55)
            ],
            []);
        var oddWeekLesson = Entry(1, pattern: WeekPattern.Odd);
        var candidate = Entry(3);
        var weeks = AutomaticSchedulePreferences.WeekMask(candidate);
        Assert.Equal(180L, preferences.ParticipantPenalty(candidate, [oddWeekLesson], weeks, true));

        var evening = Entry(5);
        Assert.Equal(0L, preferences.ParticipantPenalty(evening, [oddWeekLesson], weeks, true));
        Assert.Equal(-180L,
            preferences.ParticipantPenalty(Entry(2), [oddWeekLesson, Entry(3, pattern: WeekPattern.Odd)], weeks, true));
    }

    [Theory]
    [InlineData(6, 4, 960)]
    [InlineData(7, 4, 240)]
    [InlineData(6, 5, 720)]
    public void Dense_day_penalties_respect_configured_period_targets(
        int dailyTarget, int consecutiveTarget, long penalty)
    {
        var preferences = new AutomaticSchedulePreferences(
            new()
            {
                ClassSameDayWeight = 0, ClassGapWeight = 0, DailyOverloadWeight = 180,
                ConsecutiveClassWeight = 60, LongBreakWeight = 350,
                DailyPeriodTarget = dailyTarget, ClassConsecutivePeriodTarget = consecutiveTarget
            },
            [
                Slot(1, 8, 0), Slot(2, 8, 55), Slot(3, 9, 50), Slot(4, 10, 45),
                Slot(5, 11, 40), Slot(6, 14, 0), Slot(7, 14, 55)
            ],
            []);
        var candidate = Entry(5, 2);
        Assert.Equal(350L, preferences.PlacementPenalty(candidate));
        Assert.Equal(penalty, preferences.ParticipantPenalty(
            candidate, [Entry(1, 4), Entry(7)], AutomaticSchedulePreferences.WeekMask(candidate), false));
    }

    [Theory]
    [InlineData(10, 0, 0)]
    [InlineData(11, 800, 0)]
    [InlineData(76, 800, 800)]
    public void Cross_campus_penalty_uses_configured_clock_time_and_respects_alternating_weeks(
        int transferMinutes, long nearPenalty, long laterPenalty)
    {
        var firstRoom = Room();
        var secondRoom = Room();
        var preferences = new AutomaticSchedulePreferences(
            new()
            {
                TeacherSameDayWeight = 0, TeacherGapWeight = 0, CrossCampusTransferWeight = 400,
                CrossCampusTransferMinutes = transferMinutes
            },
            [Slot(1, 8, 0), Slot(2, 8, 55), Slot(3, 10, 0)],
            new() { [firstRoom.Id] = firstRoom, [secondRoom.Id] = secondRoom });
        var existing = Entry(1, pattern: WeekPattern.Even);
        existing.ClassroomId = firstRoom.Id;
        var nearby = Entry(2);
        nearby.ClassroomId = secondRoom.Id;
        var later = Entry(3);
        later.ClassroomId = secondRoom.Id;
        Assert.Equal(nearPenalty,
            preferences.ParticipantPenalty(nearby, [existing], AutomaticSchedulePreferences.WeekMask(nearby), true));
        Assert.Equal(laterPenalty,
            preferences.ParticipantPenalty(later, [existing], AutomaticSchedulePreferences.WeekMask(later), true));
        nearby.WeekPattern = WeekPattern.Odd;
        Assert.Equal(0L,
            preferences.ParticipantPenalty(nearby, [existing], AutomaticSchedulePreferences.WeekMask(nearby), true));
    }

    private static ScheduleEntry Entry(int start, int count = 1, WeekPattern pattern = WeekPattern.All) =>
        new() { StartPeriod = start, PeriodCount = count, StartWeek = 1, EndWeek = 4, WeekPattern = pattern };

    private static ScheduleTimeSlot Slot(int period, int hour, int minute)
    {
        var start = new TimeOnly(hour, minute);
        return new() { PeriodNumber = period, Name = period.ToString(), StartsAt = start, EndsAt = start.AddMinutes(45) };
    }

    private static Classroom Room() => new()
    {
        Code = "ROOM", Name = "Room",
        Building = new() { Code = "BLDG", Name = "Building", CampusId = Guid.NewGuid() }
    };
}
