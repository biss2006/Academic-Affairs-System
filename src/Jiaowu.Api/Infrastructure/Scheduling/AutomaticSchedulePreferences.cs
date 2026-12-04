using System.Numerics;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Infrastructure.Scheduling;

internal sealed class AutomaticSchedulePreferences
{
    private const int MaxWeek = 30;
    private static readonly TimeSpan LongBreak = TimeSpan.FromHours(1);
    private static readonly TimeSpan CampusTransfer = TimeSpan.FromMinutes(30);
    private const int DailyPeriodTarget = 6;
    private const int ConsecutivePeriodTarget = 4;
    private const uint OddWeeks = 0x55555555;

    private readonly ScheduleOptimizationSettings settings;
    private readonly Dictionary<int, ScheduleTimeSlot> slots;
    private readonly Dictionary<Guid, Classroom> rooms;
    private readonly uint[] sections;
    private readonly int[] longBreakStarts;

    public AutomaticSchedulePreferences(
        ScheduleOptimizationSettings settings,
        IReadOnlyList<ScheduleTimeSlot> timeSlots,
        Dictionary<Guid, Classroom> rooms)
    {
        this.settings = settings;
        this.rooms = rooms;
        slots = timeSlots.ToDictionary(slot => slot.PeriodNumber);

        var sectionMasks = new List<uint>();
        var breakStarts = new List<int>();
        ScheduleTimeSlot? previous = null;
        uint section = 0;
        foreach (var slot in timeSlots.Where(slot => slot.IsEnabled))
        {
            if (previous is not null && slot.StartsAt.ToTimeSpan() - previous.EndsAt.ToTimeSpan() >= LongBreak)
            {
                sectionMasks.Add(section);
                section = 0;
                breakStarts.Add(slot.PeriodNumber);
            }
            section |= 1u << (slot.PeriodNumber - 1);
            previous = slot;
        }
        sectionMasks.Add(section);
        sections = sectionMasks.ToArray();
        longBreakStarts = breakStarts.ToArray();
    }

    public long PlacementPenalty(ScheduleEntry entry) =>
        (long)settings.LongBreakWeight * longBreakStarts.Count(period =>
            entry.StartPeriod < period && period < entry.StartPeriod + entry.PeriodCount);

    public long ParticipantPenalty(
        ScheduleEntry candidate,
        IReadOnlyList<ScheduleEntry> entries,
        uint weeks,
        bool isTeacher)
    {
        if (entries.Count == 0) return 0;

        Span<uint> occupied = stackalloc uint[MaxWeek];
        occupied.Clear();
        var gapWeight = isTeacher ? settings.TeacherGapWeight : settings.ClassGapWeight;
        var sameDayWeight = isTeacher ? settings.TeacherSameDayWeight : settings.ClassSameDayWeight;
        var consecutiveWeight = isTeacher ? 0 : settings.ConsecutiveClassWeight;
        var candidateCampus = CampusOf(candidate);
        long penalty = 0;
        uint weeksWithClasses = 0;
        foreach (var entry in entries)
        {
            var overlap = weeks & WeekMask(entry);
            if (overlap == 0) continue;

            var sharedWeeks = BitOperations.PopCount(overlap);
            penalty += (long)sameDayWeight * sharedWeeks;
            if (settings.CrossCampusTransferWeight > 0 && candidateCampus is Guid campus &&
                CampusOf(entry) is Guid otherCampus && otherCampus != campus &&
                HasShortTransfer(candidate, entry))
                penalty += (long)settings.CrossCampusTransferWeight * sharedWeeks;

            weeksWithClasses |= overlap;
            var periods = RangeMask(entry.StartPeriod, entry.StartPeriod + entry.PeriodCount - 1);
            for (var remaining = overlap; remaining != 0; remaining &= remaining - 1)
                occupied[BitOperations.TrailingZeroCount(remaining)] |= periods;
        }

        var candidatePeriods = RangeMask(candidate.StartPeriod, candidate.StartPeriod + candidate.PeriodCount - 1);
        uint previous = 0;
        long weeklyPenalty = 0;
        for (var remaining = weeksWithClasses; remaining != 0; remaining &= remaining - 1)
        {
            var before = occupied[BitOperations.TrailingZeroCount(remaining)];
            // Recurring lessons commonly have the same timetable in several weeks.
            if (before != previous)
            {
                weeklyPenalty = OccupancyPenalty(before, before | candidatePeriods, gapWeight, consecutiveWeight);
                previous = before;
            }
            penalty += weeklyPenalty;
        }
        return penalty;
    }

    private long OccupancyPenalty(uint before, uint after, int gapWeight, int consecutiveWeight)
    {
        var penalty = (long)settings.DailyOverloadWeight * (Overload(after) - Overload(before));
        foreach (var section in sections)
        {
            var beforeSection = before & section;
            var afterSection = after & section;
            if (beforeSection == afterSection) continue;
            if (gapWeight != 0)
                penalty += (long)gapWeight *
                    (GapPeriods(afterSection, section) - GapPeriods(beforeSection, section));
            if (consecutiveWeight != 0)
                penalty += (long)consecutiveWeight *
                    (ExcessConsecutivePeriods(afterSection) - ExcessConsecutivePeriods(beforeSection));
        }
        return penalty;
    }

    internal static uint WeekMask(ScheduleEntry entry)
    {
        var weeks = RangeMask(entry.StartWeek, entry.EndWeek);
        return entry.WeekPattern switch
        {
            WeekPattern.Odd => weeks & OddWeeks,
            WeekPattern.Even => weeks & ~OddWeeks,
            _ => weeks
        };
    }

    private Guid? CampusOf(ScheduleEntry entry) =>
        entry.ClassroomId is Guid roomId
            ? (entry.Classroom ?? rooms.GetValueOrDefault(roomId))?.Building?.CampusId
            : null;

    private bool HasShortTransfer(ScheduleEntry first, ScheduleEntry second)
    {
        if (first.StartPeriod > second.StartPeriod)
            (first, second) = (second, first);
        if (!slots.TryGetValue(first.StartPeriod + first.PeriodCount - 1, out var earlier) ||
            !slots.TryGetValue(second.StartPeriod, out var later))
            return false;
        var minutes = later.StartsAt.ToTimeSpan() - earlier.EndsAt.ToTimeSpan();
        return minutes >= TimeSpan.Zero && minutes < CampusTransfer;
    }

    private static uint RangeMask(int first, int last) =>
        ((1u << last) - 1) & ~((1u << (first - 1)) - 1);

    private static int GapPeriods(uint occupied, uint section)
    {
        if (occupied == 0) return 0;
        var first = BitOperations.TrailingZeroCount(occupied) + 1;
        var last = 32 - BitOperations.LeadingZeroCount(occupied);
        return BitOperations.PopCount(RangeMask(first, last) & section & ~occupied);
    }

    private static int Overload(uint occupied) =>
        Math.Max(0, BitOperations.PopCount(occupied) - DailyPeriodTarget);

    private static int ExcessConsecutivePeriods(uint occupied)
    {
        var window = occupied;
        for (var offset = 1; offset <= ConsecutivePeriodTarget; offset++)
            window &= occupied >> offset;
        return BitOperations.PopCount(window);
    }
}
