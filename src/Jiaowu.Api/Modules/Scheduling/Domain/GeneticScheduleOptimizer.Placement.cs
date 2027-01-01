using System.Numerics;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Domain;

internal sealed partial class GeneticScheduleOptimizer
{
    private ScheduleEntry? SelectFeasibleCandidate(
        IReadOnlyList<ScheduleEntry> candidates,
        ScheduleState state)
    {
        if (candidates.Count == 0) return null;

        const int shortlistSize = 8;
        var shortlist = new PriorityQueue<ScheduleEntry, (long Score, int Tie)>(shortlistSize);
        var timeScoresByCampus = new Dictionary<ValueTuple<Guid?>, long>();
        (int Day, int Period, int Week) lastTime = default;
        var feasibleCount = 0;
        foreach (var candidate in candidates)
        {
            if (FeasibleChoice(candidate, state) is null) continue;
            feasibleCount++;
            var time = (candidate.DayOfWeek, candidate.StartPeriod, candidate.StartWeek);
            if (time != lastTime)
            {
                timeScoresByCampus.Clear();
                lastTime = time;
            }
            var weeks = AutomaticSchedulePreferences.WeekMask(candidate);
            var room = RoomOf(candidate);
            var campus = ValueTuple.Create(settings.CrossCampusTransferWeight == 0 ? null : room?.Building?.CampusId);
            if (!timeScoresByCampus.TryGetValue(campus, out var timeScore))
                timeScoresByCampus[campus] = timeScore = TimeScore(candidate, state, weeks);
            var score = timeScore + RoomPenalty(candidate, room) * BitOperations.PopCount(weeks);
            // The smallest priority is the worst placement on the shortlist.
            var priority = (-score, random.Next());
            if (shortlist.Count < shortlistSize)
                shortlist.Enqueue(candidate, priority);
            else
                shortlist.EnqueueDequeue(candidate, priority);
        }
        if (feasibleCount == 0) return null;
        var sampleSize = Math.Min((feasibleCount - 1) / 4 + 1, shortlistSize);
        var discardCount = shortlist.Count - sampleSize + random.Next(sampleSize);
        for (var i = 0; i < discardCount; i++)
            shortlist.Dequeue();
        return shortlist.Dequeue();
    }

    private Classroom? RoomOf(ScheduleEntry candidate) =>
        candidate.ClassroomId is Guid roomId ? classroomsById.GetValueOrDefault(roomId) : null;

    private long RoomPenalty(ScheduleEntry candidate, Classroom? room)
    {
        if (room is null) return 0;
        var waste = Math.Max(0, room.Capacity - candidate.TeachingTask!.Capacity);
        var experimentPenalty =
            candidate.Kind == ScheduleEntryKind.Experiment &&
            room.TeachingVenueNature == TeachingVenueNature.GeneralClassroom
                ? 100_000
                : 0;
        var accessibilityPenalty = groundFloorByTask.GetValueOrDefault(candidate.TeachingTaskId) && room.Floor > 1
            ? 100_000
            : 0;
        return (long)(waste / 10) * settings.RoomCapacityWasteWeight + experimentPenalty + accessibilityPenalty;
    }

    private long TimeScore(ScheduleEntry candidate, ScheduleState state, uint weeks)
    {
        long dayPenalty = 0;
        foreach (var entry in state.EntriesOn(candidate.DayOfWeek))
        {
            var overlap = weeks & AutomaticSchedulePreferences.WeekMask(entry);
            var weight = entry.TeachingTaskId == candidate.TeachingTaskId ? 1010 : 10;
            dayPenalty += (long)weight * BitOperations.PopCount(overlap);
        }
        constraints.TryGetValue(candidate.TeachingTaskId, out var constraint);
        var preferredDays = preferredDaysByTask.GetValueOrDefault(candidate.TeachingTaskId) ?? [];
        var preferencePenalty =
            (preferredDays.Length > 0 && !preferredDays.Contains(candidate.DayOfWeek)
                ? settings.CoursePreferenceWeight
                : 0) +
            (constraint?.PreferredEarliestPeriod is int preferredEarliest &&
             candidate.StartPeriod < preferredEarliest
                ? settings.CoursePreferenceWeight
                : 0) +
            (constraint?.PreferredLatestPeriod is int preferredLatest &&
             candidate.StartPeriod + candidate.PeriodCount - 1 > preferredLatest
                ? settings.CoursePreferenceWeight
                : 0);
        foreach (var participant in participantsByTask[candidate.TeachingTaskId])
            dayPenalty += preferences.ParticipantPenalty(
                candidate, state.EntriesFor(candidate.DayOfWeek, participant), weeks, participant.IsTeacher);

        var earlyPenalty = candidate.StartPeriod == firstActivePeriod ? settings.EarlyPeriodPenalty : 0;
        var latePenalty = candidate.StartPeriod + candidate.PeriodCount - 1 == lastActivePeriod
            ? settings.LatePeriodPenalty
            : 0;
        var placementPenalty = preferences.PlacementPenalty(candidate) + preferencePenalty + earlyPenalty + latePenalty;
        return dayPenalty + placementPenalty * BitOperations.PopCount(weeks);
    }

    private ScheduleState CreateState()
    {
        var state = new ScheduleState(participantsByTask);
        foreach (var entry in baselineEntries)
            state.Add(entry);
        return state;
    }

    private static bool RequiresGroundFloor(TeachingTask task) => task.Classes
        .SelectMany(item => item.AdministrativeClass?.Students ?? [])
        .Any(student => HasMobilityAccessibilityNeed(student.SpecialTags));

    private static bool HasMobilityAccessibilityNeed(string? tags)
    {
        if (string.IsNullOrWhiteSpace(tags)) return false;
        var values = tags.Split([',', '，', ';', '；', '、'], StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim());
        return values.Any(value => value is "肢体残疾" or "行动不便" or "轮椅使用者" ||
            value.Contains("行动不便", StringComparison.Ordinal));
    }

    private int CountCompletedTasks(
        IReadOnlyList<ScheduleEntry?> genes,
        ISet<Guid> invalidTaskIds,
        IReadOnlyList<ScheduleDemand> demands)
    {
        var missingTaskIds = demands.Where((_, index) => genes[index] is null)
            .Select(demand => demand.Task.Id)
            .ToHashSet();
        return tasks.Count(task => !invalidTaskIds.Contains(task.Id) &&
            !missingTaskIds.Contains(task.Id));
    }

    private static bool CanAdd(ScheduleEntry candidate, IEnumerable<ScheduleEntry> state) =>
        !state.Any(existing =>
            ScheduleConflictRules.TimeOverlaps(existing, candidate) &&
            (existing.TeachingTaskId == candidate.TeachingTaskId ||
             ScheduleConflictRules.ConflictReasonKey(existing, candidate) is not null));

    private static ScheduleEntry? FeasibleChoice(ScheduleEntry? candidate, ScheduleState state) =>
        candidate is not null && CanAdd(candidate, state.EntriesOn(candidate.DayOfWeek)) ? candidate : null;

    private ScheduleEntry CreateEntry(
        ScheduleDemand demand,
        int startWeek,
        int day,
        int startPeriod,
        Classroom? room) => new()
    {
        SchedulePlanId = planId,
        TeachingTaskId = demand.Task.Id,
        TeachingTask = demand.Task,
        Kind = demand.Kind,
        ClassroomId = room?.Id,
        DayOfWeek = day,
        StartPeriod = startPeriod,
        PeriodCount = demand.PeriodCount,
        StartWeek = startWeek,
        EndWeek = startWeek + demand.OccurrenceCount - 1,
        WeekPattern = WeekPattern.All
    };

    private readonly record struct Participant(Guid Id, bool IsTeacher);

    private sealed class ScheduleState(Dictionary<Guid, Participant[]> participants)
    {
        private readonly Dictionary<int, List<ScheduleEntry>> byDay = [];
        private readonly Dictionary<(int Day, Participant Participant), List<ScheduleEntry>> byParticipant = [];

        public IReadOnlyList<ScheduleEntry> EntriesOn(int day) =>
            byDay.TryGetValue(day, out var entries) ? entries : [];

        public IReadOnlyList<ScheduleEntry> EntriesFor(int day, Participant participant) =>
            byParticipant.TryGetValue((day, participant), out var entries) ? entries : [];

        public void Add(ScheduleEntry entry)
        {
            if (!byDay.TryGetValue(entry.DayOfWeek, out var dayEntries))
                byDay[entry.DayOfWeek] = dayEntries = [];
            dayEntries.Add(entry);
            foreach (var participant in participants[entry.TeachingTaskId])
            {
                var key = (entry.DayOfWeek, participant);
                if (!byParticipant.TryGetValue(key, out var entries))
                    byParticipant[key] = entries = [];
                entries.Add(entry);
            }
        }

        public void Remove(ScheduleEntry entry)
        {
            byDay[entry.DayOfWeek].Remove(entry);
            foreach (var participant in participants[entry.TeachingTaskId])
                byParticipant[(entry.DayOfWeek, participant)].Remove(entry);
        }
    }

    private static IReadOnlyList<Classroom> EligibleRooms(
        TeachingTask task,
        TeachingTaskScheduleConstraint? constraint,
        ScheduleEntryKind kind,
        IReadOnlyList<Classroom> classrooms)
    {
        if (kind != ScheduleEntryKind.Experiment &&
            constraint?.RequiresClassroom == false) return [];
        var allowedRoomIds = constraint?.AllowedClassrooms
            .Select(x => x.ClassroomId)
            .ToHashSet() ?? [];
        var allowedExperimentRoomIds = constraint?.AllowedExperimentClassrooms
            .Select(x => x.ClassroomId)
            .ToHashSet() ?? [];
        var minimumCapacity = Math.Max(
            task.Capacity,
            task.Classes.Sum(x =>
                x.AdministrativeClass?.Students.Count(student =>
                    student.Status == StudentStatus.Active) ?? 0));
        return classrooms.Where(room =>
                room.Capacity >= minimumCapacity &&
                (kind == ScheduleEntryKind.Experiment ||
                 constraint?.RequiredCampusId is not Guid requiredCampusId ||
                    room.Building!.CampusId == requiredCampusId) &&
                (kind == ScheduleEntryKind.Experiment ||
                 constraint?.RequiredBuildingId is not Guid requiredBuildingId ||
                    room.BuildingId == requiredBuildingId) &&
                (kind != ScheduleEntryKind.Experiment ||
                 constraint?.ExperimentRequiredCampusId is not Guid experimentCampusId ||
                 room.Building!.CampusId == experimentCampusId) &&
                (kind != ScheduleEntryKind.Experiment ||
                 constraint?.ExperimentRequiredBuildingId is not Guid experimentBuildingId ||
                 room.BuildingId == experimentBuildingId) &&
                (kind == ScheduleEntryKind.Experiment ||
                 allowedRoomIds.Count == 0 || allowedRoomIds.Contains(room.Id)) &&
                (kind != ScheduleEntryKind.Experiment || constraint is null ||
                  constraint.AllowedExperimentVenueNatures == 0 ||
                  (room.TeachingVenueNature & constraint.AllowedExperimentVenueNatures) != 0) &&
                 (kind != ScheduleEntryKind.Experiment || allowedExperimentRoomIds.Count == 0 ||
                  allowedExperimentRoomIds.Contains(room.Id)))
            .ToList();
    }


    private static int[] ParseAllowedDays(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [1, 2, 3, 4, 5];
        var days = value.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(item => int.TryParse(item, out var day) ? day : 0)
            .Where(day => day is >= 1 and <= 7)
            .Distinct()
            .Order()
            .ToArray();
        return days.Length == 0 ? [1, 2, 3, 4, 5] : days;
    }

    private static int[] ParsePreferredDays(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(item => int.TryParse(item, out var day) ? day : 0)
                .Where(day => day is >= 1 and <= 7)
                .Distinct()
                .Order()
                .ToArray();
}
