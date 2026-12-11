using System.Numerics;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Scheduling;

public sealed class AutomaticScheduleGenerator(AppDbContext db)
{
    public Task<AutomaticScheduleResult> GenerateAsync(
        SchedulePlan plan,
        CancellationToken cancellationToken) =>
        GenerateAsync(plan, null, true, cancellationToken);

    public async Task<AutomaticScheduleResult> GenerateAsync(
        SchedulePlan plan,
        Func<AutomaticScheduleProgress, CancellationToken, Task>? reportProgress,
        bool saveChanges,
        CancellationToken cancellationToken)
    {
        var timeSlots = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == plan.AcademicTermId)
            .OrderBy(x => x.PeriodNumber)
            .ToListAsync(cancellationToken);
        var activePeriods = timeSlots.Where(x => x.IsEnabled).Select(x => x.PeriodNumber).ToHashSet();
        if (activePeriods.Count == 0)
            return new(0, 0, ["请先维护该学期的上课时间表。"]);

        var tasks = await db.TeachingTasks
             .Where(x =>
                 x.AcademicTermId == plan.AcademicTermId &&
                 x.Status == TeachingTaskStatus.Published &&
                 x.SchedulingMode == TeachingTaskSchedulingMode.Standard)
            .Include(x => x.Teachers)
            .Include(x => x.Classes)
            .ThenInclude(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Students)
            .Include(x => x.Course)
            .OrderByDescending(x => x.Classes.Count + x.Teachers.Count)
            .ThenByDescending(x => x.Capacity)
            .ThenBy(x => x.TaskNumber)
            .ToListAsync(cancellationToken);
        var taskIds = tasks.Select(task => task.Id).ToArray();
        var constraints = await db.TeachingTaskScheduleConstraints.AsNoTracking()
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .Include(x => x.AllowedClassrooms)
            .Include(x => x.AllowedExperimentClassrooms)
            .ToDictionaryAsync(x => x.TeachingTaskId, cancellationToken);
        var classrooms = await db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled && x.AvailabilityStatus == ClassroomAvailabilityStatus.Normal)
            .Include(x => x.Building)
            .OrderBy(x => x.Capacity)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);
        var entries = await db.ScheduleEntries
            .Where(x => x.SchedulePlanId == plan.Id)
            .Include(x => x.Classroom)
            .ThenInclude(x => x!.Building)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Classes)
            .ToListAsync(cancellationToken);
        var optimization = await db.ScheduleOptimizationSettings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.AcademicTermId == plan.AcademicTermId, cancellationToken)
            ?? ScheduleOptimizationSettings.CreateDefault(plan.AcademicTermId);

        var messages = new List<string>();
        if (reportProgress is not null)
        {
            await reportProgress(
                new(tasks.Count, 0, 0, 0),
                cancellationToken);
        }

        var optimizer = new GeneticScheduleOptimizer(
            plan.Id,
            tasks,
            constraints,
            activePeriods,
            timeSlots,
            classrooms,
            entries,
            optimization);
        var result = await optimizer.OptimizeAsync(
            async (currentGeneration, totalGenerations, progressCancellationToken) =>
            {
                if (reportProgress is not null)
                {
                    await reportProgress(
                        new(tasks.Count, 0, 0, 0, currentGeneration, totalGenerations),
                        progressCancellationToken);
                }
            },
            cancellationToken);
        db.ScheduleEntries.AddRange(result.Entries);
        messages.AddRange(result.Messages);

        if (reportProgress is not null)
        {
            await reportProgress(
                new(
                    tasks.Count,
                    tasks.Count,
                    result.Entries.Count,
                    result.CompletedTasks,
                    result.TotalGenerations,
                    result.TotalGenerations),
                cancellationToken);
        }
        if (result.Entries.Count > 0 && saveChanges)
            await db.SaveChangesAsync(cancellationToken);
        return new(
            result.Entries.Count,
            result.CompletedTasks,
            messages,
            tasks.Count,
            tasks.Count,
            result.TotalGenerations);
    }

    /// <summary>
    /// 遗传搜索以完整排课方案作为个体。候选生成、交叉和变异均经修复，
    /// 因而冲突、容量和课程可用范围始终是不可违反的硬约束。
    /// </summary>
    private sealed class GeneticScheduleOptimizer(
        Guid planId,
        IReadOnlyList<TeachingTask> tasks,
        IReadOnlyDictionary<Guid, TeachingTaskScheduleConstraint> constraints,
        HashSet<int> activePeriods,
        IReadOnlyList<ScheduleTimeSlot> timeSlots,
        IReadOnlyList<Classroom> classrooms,
        IReadOnlyList<ScheduleEntry> baselineEntries,
        ScheduleOptimizationSettings settings)
    {
        private readonly Random random = new();
        private readonly Dictionary<Guid, Classroom> classroomsById = classrooms.ToDictionary(room => room.Id);
        private readonly Dictionary<Guid, bool> groundFloorByTask = tasks.ToDictionary(task => task.Id, RequiresGroundFloor);
        private readonly Dictionary<Guid, int[]> preferredDaysByTask = constraints.ToDictionary(
            pair => pair.Key, pair => ParsePreferredDays(pair.Value.PreferredDayOfWeeks));
        private readonly Dictionary<int, List<ScheduleEntry>> baselineByDay = baselineEntries
            .GroupBy(entry => entry.DayOfWeek)
            .ToDictionary(group => group.Key, group => group.ToList());
        private readonly int firstActivePeriod = activePeriods.Min();
        private readonly int lastActivePeriod = activePeriods.Max();
        private readonly Dictionary<Guid, Participant[]> participantsByTask = tasks
            .Concat(baselineEntries.Select(entry => entry.TeachingTask!))
            .DistinctBy(task => task.Id)
            .ToDictionary(task => task.Id, task => task.Teachers
                .Select(teacher => new Participant(teacher.TeacherId, true))
                .Concat(task.Classes.Select(@class => new Participant(@class.AdministrativeClassId, false)))
                .Distinct()
                .ToArray());
        private readonly AutomaticSchedulePreferences preferences = new(
            settings, timeSlots, classrooms.ToDictionary(room => room.Id));

        public async Task<GeneticScheduleOptimizationResult> OptimizeAsync(
            Func<int, int, CancellationToken, Task>? reportProgress,
            CancellationToken cancellationToken)
        {
            var messages = new List<string>();
            var invalidTaskIds = new HashSet<Guid>();
            var demands = new List<ScheduleDemand>();
            var candidates = new List<List<ScheduleEntry>>();
            foreach (var demand in BuildDemands(messages, invalidTaskIds))
            {
                var placements = BuildCandidates(demand, cancellationToken);
                if (placements.Count == 0 && demand.PeriodCount == 2)
                {
                    var singlePeriod = demand with { PeriodCount = 1 };
                    var singlePlacements = BuildCandidates(singlePeriod, cancellationToken);
                    if (singlePlacements.Count > 0)
                    {
                        demands.Add(singlePeriod);
                        candidates.Add(singlePlacements);
                        // Each demand owns its entries even when their feasible placements are identical.
                        demands.Add(singlePeriod);
                        candidates.Add(BuildCandidates(singlePeriod, cancellationToken));
                        continue;
                    }
                }
                demands.Add(demand);
                candidates.Add(placements);
            }
            if (demands.Count == 0)
                return new([], tasks.Count - invalidTaskIds.Count, messages, 0);

            var populationSize = Math.Clamp(settings.GeneticPopulationSize, 12, 64);
            var generationCount = Math.Clamp(settings.GeneticGenerationCount, 12, 160);
            var population = Enumerable.Range(0, populationSize)
                .Select(_ => CreateIndividual(demands, candidates, cancellationToken))
                .ToList();

            for (var generation = 0; generation < generationCount; generation++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                population = population.OrderBy(individual => individual.Fitness).ToList();
                var nextGeneration = new List<GeneticIndividual>
                {
                    population[0],
                    population[1]
                };
                while (nextGeneration.Count < populationSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var firstParent = SelectParent(population);
                    var secondParent = SelectParent(population);
                    var child = Crossover(firstParent, secondParent, demands, candidates);
                    Mutate(child, candidates);
                    child.Fitness = CalculateFitness(child.Genes, demands);
                    nextGeneration.Add(child);
                }
                population = nextGeneration;
                if (reportProgress is not null &&
                    (generation == 0 || generation + 1 == generationCount || generation % 5 == 4))
                {
                    await reportProgress(generation + 1, generationCount, cancellationToken);
                }
            }

            var best = population.MinBy(individual => individual.Fitness)!;
            var unscheduled = demands.Select((demand, index) => new { demand, entry = best.Genes[index] })
                .Where(item => item.entry is null)
                .GroupBy(item => new { item.demand.Task, item.demand.Kind });
            foreach (var group in unscheduled)
            {
                invalidTaskIds.Add(group.Key.Task.Id);
                var hours = group.Sum(item => item.demand.PeriodCount * item.demand.OccurrenceCount);
                var label = group.Key.Kind == ScheduleEntryKind.Experiment ? "实验课" : "理论课";
                messages.Add(
                    $"{group.Key.Task.TaskNumber} · {group.Key.Task.Name} 仍有 {hours} 个{label}学时无法安排，" +
                    (group.Key.Kind == ScheduleEntryKind.Experiment
                        ? "请检查实验室/机房容量、教师班级冲突或时间约束。"
                        : "请检查教师/班级冲突或场地与时间约束。"));
            }
            return new(
                best.Genes.Where(entry => entry is not null).Select(entry => entry!).ToList(),
                CountCompletedTasks(best.Genes, invalidTaskIds, demands),
                messages,
                generationCount);
        }

        private List<ScheduleDemand> BuildDemands(
            ICollection<string> messages,
            ISet<Guid> invalidTaskIds)
        {
            var result = new List<ScheduleDemand>();
            var scheduledHoursByTask = baselineEntries.GroupBy(entry => (entry.TeachingTaskId, entry.Kind))
                .ToDictionary(group => group.Key, group => group.Sum(TeachingTaskHours.ScheduledHours));
            foreach (var task in tasks)
            {
                constraints.TryGetValue(task.Id, out var constraint);
                foreach (var kind in new[] { ScheduleEntryKind.Lecture, ScheduleEntryKind.Experiment })
                {
                    var targetHours = TeachingTaskHours.TargetHours(task.Course!, kind);
                    var scheduledHours = scheduledHoursByTask.GetValueOrDefault((task.Id, kind));
                    var label = kind == ScheduleEntryKind.Experiment ? "实验课" : "理论课";
                    if (scheduledHours > targetHours)
                    {
                        invalidTaskIds.Add(task.Id);
                        messages.Add(
                            $"{task.TaskNumber} · {task.Name} 的{label}已安排 {scheduledHours} 学时，" +
                            $"超过课程规定的 {targetHours} 学时，请先删除多余课次。");
                        continue;
                    }

                    var remainingHours = targetHours - scheduledHours;
                    var weekCount = task.EndWeek - task.StartWeek + 1;
                    while (remainingHours > 0)
                    {
                        var periodCount = remainingHours >= 2 ? 2 : 1;
                        var occurrenceCount = Math.Min(weekCount, remainingHours / periodCount);
                        if (occurrenceCount == 0)
                        {
                            periodCount = 1;
                            occurrenceCount = 1;
                        }
                        result.Add(new(task, constraint, kind, periodCount, occurrenceCount));
                        remainingHours -= periodCount * occurrenceCount;
                    }
                }
            }
            return result;
        }

        private List<ScheduleEntry> BuildCandidates(ScheduleDemand demand, CancellationToken cancellationToken)
        {
            var allowedDays = ParseAllowedDays(demand.Constraint?.AllowedDayOfWeeks);
            var firstPeriod = demand.Constraint?.EarliestPeriod ?? firstActivePeriod;
            var lastPeriod = demand.Constraint?.LatestPeriod ?? lastActivePeriod;
            var rooms = EligibleRooms(demand.Task, demand.Constraint, demand.Kind, classrooms);
            if ((demand.Constraint?.RequiresClassroom ?? true) && rooms.Count == 0)
                return [];

            var candidates = new List<ScheduleEntry>();
            var roomOptions = demand.Kind != ScheduleEntryKind.Experiment &&
                              demand.Constraint?.RequiresClassroom == false
                ? new Classroom?[] { null }
                : rooms.Cast<Classroom?>().ToArray();
            for (var startWeek = demand.Task.StartWeek;
                 startWeek + demand.OccurrenceCount - 1 <= demand.Task.EndWeek;
                 startWeek++)
            foreach (var day in allowedDays)
            for (var start = firstPeriod; start + demand.PeriodCount - 1 <= lastPeriod; start++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Enumerable.Range(start, demand.PeriodCount).Any(period => !activePeriods.Contains(period)))
                    continue;
                foreach (var room in roomOptions)
                {
                    var candidate = CreateEntry(demand, startWeek, day, start, room);
                    if (CanAdd(candidate, baselineByDay.GetValueOrDefault(day) ?? []))
                        candidates.Add(candidate);
                }
            }
            return candidates;
        }

        private GeneticIndividual CreateIndividual(
            IReadOnlyList<ScheduleDemand> demands,
            IReadOnlyList<List<ScheduleEntry>> candidates,
            CancellationToken cancellationToken)
        {
            var genes = new ScheduleEntry?[demands.Count];
            var state = CreateState();
            foreach (var index in Enumerable.Range(0, demands.Count)
                         .OrderBy(index => candidates[index].Count)
                         .ThenBy(_ => random.Next()))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var selected = SelectFeasibleCandidate(candidates[index], state);
                if (selected is null) continue;
                genes[index] = selected;
                state.Add(selected);
            }
            return new(genes) { Fitness = CalculateFitness(genes, demands) };
        }

        private GeneticIndividual Crossover(
            GeneticIndividual first,
            GeneticIndividual second,
            IReadOnlyList<ScheduleDemand> demands,
            IReadOnlyList<List<ScheduleEntry>> candidates)
        {
            var genes = new ScheduleEntry?[demands.Count];
            var state = CreateState();
            foreach (var index in Enumerable.Range(0, demands.Count)
                         .OrderBy(index => candidates[index].Count)
                         .ThenBy(_ => random.Next()))
            {
                var firstChoice = random.Next(2) == 0 ? first.Genes[index] : second.Genes[index];
                var secondChoice = ReferenceEquals(firstChoice, first.Genes[index])
                    ? second.Genes[index]
                    : first.Genes[index];
                var selected = FeasibleChoice(firstChoice, state) ??
                               FeasibleChoice(secondChoice, state) ??
                               SelectFeasibleCandidate(candidates[index], state);
                if (selected is null) continue;
                genes[index] = selected;
                state.Add(selected);
            }
            return new(genes);
        }

        private void Mutate(GeneticIndividual individual, IReadOnlyList<List<ScheduleEntry>> candidates)
        {
            var state = CreateState();
            foreach (var entry in individual.Genes.OfType<ScheduleEntry>())
                state.Add(entry);
            var mutationCount = Math.Max(
                1,
                (int)Math.Ceiling(
                    individual.Genes.Length * settings.GeneticMutationRatePercent / 100d));
            for (var mutation = 0; mutation < mutationCount; mutation++)
            {
                var index = random.Next(individual.Genes.Length);
                var original = individual.Genes[index];
                if (original is not null) state.Remove(original);
                var replacement = SelectFeasibleCandidate(candidates[index], state) ?? original;
                individual.Genes[index] = replacement;
                if (replacement is not null) state.Add(replacement);
            }
        }

        private GeneticIndividual SelectParent(IReadOnlyList<GeneticIndividual> population)
        {
            var first = population[random.Next(population.Count)];
            var second = population[random.Next(population.Count)];
            return first.Fitness.CompareTo(second.Fitness) <= 0 ? first : second;
        }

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

        private (int MissingHours, int MissingDemands, long Penalty) CalculateFitness(
            IReadOnlyList<ScheduleEntry?> genes,
            IReadOnlyList<ScheduleDemand> demands)
        {
            var state = CreateState();
            var missingHours = 0;
            var missingDemands = 0;
            long penalty = 0;
            for (var index = 0; index < genes.Count; index++)
            {
                if (genes[index] is not { } entry)
                {
                    missingHours += demands[index].PeriodCount * demands[index].OccurrenceCount;
                    missingDemands++;
                    continue;
                }
                var weeks = AutomaticSchedulePreferences.WeekMask(entry);
                penalty += TimeScore(entry, state, weeks) + RoomPenalty(entry, RoomOf(entry)) * BitOperations.PopCount(weeks);
                state.Add(entry);
            }
            return (missingHours, missingDemands, penalty);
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
                ScheduleConflictDetector.TimeOverlaps(existing, candidate) &&
                (existing.TeachingTaskId == candidate.TeachingTaskId ||
                 ScheduleConflictDetector.ConflictReasonKey(existing, candidate) is not null));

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
            WeekPattern = WeekPattern.All,
            Notes = demand.Kind == ScheduleEntryKind.Experiment
                ? "自动排课 · 遗传算法 · 实验课"
                : "自动排课 · 遗传算法 · 理论课"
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

        private sealed record ScheduleDemand(
            TeachingTask Task,
            TeachingTaskScheduleConstraint? Constraint,
            ScheduleEntryKind Kind,
            int PeriodCount,
            int OccurrenceCount);

        private sealed class GeneticIndividual(ScheduleEntry?[] genes)
        {
            public ScheduleEntry?[] Genes { get; } = genes;
            public (int MissingHours, int MissingDemands, long Penalty) Fitness { get; set; }
        }
    }

    private sealed record GeneticScheduleOptimizationResult(
        IReadOnlyList<ScheduleEntry> Entries,
        int CompletedTasks,
        IReadOnlyList<string> Messages,
        int TotalGenerations);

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

public sealed record AutomaticScheduleResult(
    int CreatedEntries,
    int CompletedTasks,
    IReadOnlyList<string> Messages,
    int TotalTasks = 0,
    int ProcessedTasks = 0,
    int TotalGenerations = 0);

public sealed record AutomaticScheduleProgress(
    int TotalTasks,
    int ProcessedTasks,
    int CreatedEntries,
    int CompletedTasks,
    int CurrentGeneration = 0,
    int TotalGenerations = 0);
