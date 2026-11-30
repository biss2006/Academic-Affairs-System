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
            .Where(x => x.AcademicTermId == plan.AcademicTermId && x.IsEnabled)
            .OrderBy(x => x.PeriodNumber)
            .ToListAsync(cancellationToken);
        if (timeSlots.Count == 0)
            return new(0, 0, ["请先维护该学期的上课时间表。"]);

        var activePeriods = timeSlots.Select(x => x.PeriodNumber).ToHashSet();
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

        public async Task<GeneticScheduleOptimizationResult> OptimizeAsync(
            Func<int, int, CancellationToken, Task>? reportProgress,
            CancellationToken cancellationToken)
        {
            var messages = new List<string>();
            var invalidTaskIds = new HashSet<Guid>();
            var demands = BuildDemands(messages, invalidTaskIds);
            if (demands.Count == 0)
                return new([], tasks.Count - invalidTaskIds.Count, messages, 0);

            var candidates = demands.Select(BuildCandidates).ToList();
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
                    population[0].Clone(),
                    population[1].Clone()
                };
                while (nextGeneration.Count < populationSize)
                {
                    var firstParent = SelectParent(population);
                    var secondParent = SelectParent(population);
                    var child = Crossover(firstParent, secondParent, demands, candidates);
                    Mutate(child, candidates);
                    child.Fitness = CalculateFitness(child.Genes);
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

        private List<ScheduleEntry> BuildCandidates(ScheduleDemand demand)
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
            var state = baselineEntries.ToList();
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
            return new(genes) { Fitness = CalculateFitness(genes) };
        }

        private GeneticIndividual Crossover(
            GeneticIndividual first,
            GeneticIndividual second,
            IReadOnlyList<ScheduleDemand> demands,
            IReadOnlyList<List<ScheduleEntry>> candidates)
        {
            var genes = new ScheduleEntry?[demands.Count];
            var state = baselineEntries.ToList();
            foreach (var index in Enumerable.Range(0, demands.Count)
                         .OrderBy(index => candidates[index].Count)
                         .ThenBy(_ => random.Next()))
            {
                var firstChoice = random.Next(2) == 0 ? first.Genes[index] : second.Genes[index];
                var secondChoice = ReferenceEquals(firstChoice, first.Genes[index])
                    ? second.Genes[index]
                    : first.Genes[index];
                var selected = TryAddClone(firstChoice, state) ??
                               TryAddClone(secondChoice, state) ??
                               SelectFeasibleCandidate(candidates[index], state);
                if (selected is null) continue;
                genes[index] = selected;
                state.Add(selected);
            }
            return new(genes);
        }

        private void Mutate(GeneticIndividual individual, IReadOnlyList<List<ScheduleEntry>> candidates)
        {
            var mutationCount = Math.Max(
                1,
                (int)Math.Ceiling(
                    individual.Genes.Length * settings.GeneticMutationRatePercent / 100d));
            for (var mutation = 0; mutation < mutationCount; mutation++)
            {
                var index = random.Next(individual.Genes.Length);
                var state = baselineEntries.Concat(individual.Genes
                    .Where((_, geneIndex) => geneIndex != index)
                    .Where(entry => entry is not null)
                    .Select(entry => entry!)).ToList();
                var replacement = SelectFeasibleCandidate(candidates[index], state);
                if (replacement is not null) individual.Genes[index] = replacement;
            }
        }

        private GeneticIndividual SelectParent(IReadOnlyList<GeneticIndividual> population)
        {
            var first = population[random.Next(population.Count)];
            var second = population[random.Next(population.Count)];
            return first.Fitness <= second.Fitness ? first : second;
        }

        private ScheduleEntry? SelectFeasibleCandidate(
            IReadOnlyList<ScheduleEntry> candidates,
            IReadOnlyList<ScheduleEntry> state)
        {
            // Both conflict detection and candidate scoring only depend on entries on the same day.
            var stateByDay = state.GroupBy(entry => entry.DayOfWeek)
                .ToDictionary(group => group.Key, group => group.ToList());
            IReadOnlyList<ScheduleEntry> StateFor(ScheduleEntry candidate) =>
                stateByDay.TryGetValue(candidate.DayOfWeek, out var entries) ? entries : [];
            var feasible = candidates.Where(candidate => CanAdd(candidate, StateFor(candidate)))
                .OrderBy(candidate => CandidateScore(candidate, StateFor(candidate)))
                .ToList();
            if (feasible.Count == 0) return null;
            var sampleSize = Math.Clamp((int)Math.Ceiling(feasible.Count / 4d), 1, 8);
            return CloneEntry(feasible[random.Next(sampleSize)]);
        }

        private int CandidateScore(ScheduleEntry candidate, IReadOnlyList<ScheduleEntry> state)
        {
            var task = candidate.TeachingTask!;
            var room = candidate.ClassroomId is Guid classroomId
                ? classroomsById.GetValueOrDefault(classroomId)
                : null;
            var roomWaste = room is null ? 0 : Math.Max(0, room.Capacity - task.Capacity);
            var sameTaskDay = state.Count(entry =>
                entry.TeachingTaskId == candidate.TeachingTaskId &&
                entry.DayOfWeek == candidate.DayOfWeek);
            var dayLoad = state.Count(entry => entry.DayOfWeek == candidate.DayOfWeek);
            var experimentGeneralClassroomPenalty =
                candidate.Kind == ScheduleEntryKind.Experiment &&
                room?.TeachingVenueNature == TeachingVenueNature.GeneralClassroom
                    ? 100_000
                    : 0;
            var accessibilityPenalty = room is not null &&
                groundFloorByTask.GetValueOrDefault(task.Id) && room.Floor > 1
                ? 100_000
                : 0;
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
            return sameTaskDay * 1000 + dayLoad * 10 +
                   roomWaste / 10 * settings.RoomCapacityWasteWeight +
                   CalculateSoftConstraintPenalty(
                       task,
                       candidate,
                       state,
                       settings,
                       firstActivePeriod,
                       lastActivePeriod) +
                   preferencePenalty +
                   accessibilityPenalty +
                   experimentGeneralClassroomPenalty;
        }

        private int CalculateFitness(IEnumerable<ScheduleEntry?> genes)
        {
            var scheduled = genes.Where(entry => entry is not null).Select(entry => entry!).ToList();
            var missingPenalty = (genes.Count(entry => entry is null)) * 1_000_000;
            var score = scheduled.Sum(entry => CandidateScore(entry, baselineEntries.Concat(scheduled)
                .Where(other => !ReferenceEquals(other, entry)).ToList()));
            return missingPenalty + score;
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
                ScheduleConflictDetector.ConflictReason(existing, candidate) is not null);

        private static ScheduleEntry? TryAddClone(ScheduleEntry? candidate, IReadOnlyList<ScheduleEntry> state) =>
            candidate is not null && CanAdd(candidate, state) ? CloneEntry(candidate) : null;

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

        private static ScheduleEntry CloneEntry(ScheduleEntry source) => new()
        {
            SchedulePlanId = source.SchedulePlanId,
            TeachingTaskId = source.TeachingTaskId,
            TeachingTask = source.TeachingTask,
            Kind = source.Kind,
            ClassroomId = source.ClassroomId,
            DayOfWeek = source.DayOfWeek,
            StartPeriod = source.StartPeriod,
            PeriodCount = source.PeriodCount,
            StartWeek = source.StartWeek,
            EndWeek = source.EndWeek,
            WeekPattern = source.WeekPattern,
            Notes = source.Notes
        };

        private sealed record ScheduleDemand(
            TeachingTask Task,
            TeachingTaskScheduleConstraint? Constraint,
            ScheduleEntryKind Kind,
            int PeriodCount,
            int OccurrenceCount);

        private sealed class GeneticIndividual(ScheduleEntry?[] genes)
        {
            public ScheduleEntry?[] Genes { get; } = genes;
            public int Fitness { get; set; }
            public GeneticIndividual Clone() => new(Genes.Select(entry => entry is null ? null : CloneEntry(entry)).ToArray())
            {
                Fitness = Fitness
            };
        }
    }

    private sealed record GeneticScheduleOptimizationResult(
        IReadOnlyList<ScheduleEntry> Entries,
        int CompletedTasks,
        IReadOnlyList<string> Messages,
        int TotalGenerations);

    private static ScheduleEntry? FindBestCandidateForHours(
        Guid planId,
        TeachingTask task,
        TeachingTaskScheduleConstraint? constraint,
        ScheduleEntryKind kind,
        int remainingHours,
        HashSet<int> activePeriods,
        IReadOnlyList<Classroom> classrooms,
        IReadOnlyList<ScheduleEntry> entries,
        ScheduleOptimizationSettings optimization,
        CancellationToken cancellationToken)
    {
        var weekCount = task.EndWeek - task.StartWeek + 1;
        foreach (var periodCount in remainingHours >= 2
                     ? new[] { 2, 1 }
                     : new[] { 1 })
        {
            var maxOccurrences = Math.Min(
                weekCount,
                remainingHours / periodCount);
            for (var occurrences = maxOccurrences; occurrences >= 1; occurrences--)
            {
                var candidate = FindBestCandidate(
                    planId,
                    task,
                    constraint,
                    kind,
                    periodCount,
                    occurrences,
                    activePeriods,
                    classrooms,
                    entries,
                    optimization,
                    cancellationToken);
                if (candidate is not null) return candidate;
            }
        }
        return null;
    }

    private static ScheduleEntry? FindBestCandidate(
        Guid planId,
        TeachingTask task,
        TeachingTaskScheduleConstraint? constraint,
        ScheduleEntryKind kind,
        int periodCount,
        int occurrenceCount,
        HashSet<int> activePeriods,
        IReadOnlyList<Classroom> classrooms,
        IReadOnlyList<ScheduleEntry> entries,
        ScheduleOptimizationSettings optimization,
        CancellationToken cancellationToken)
    {
        var allowedDays = ParseAllowedDays(constraint?.AllowedDayOfWeeks);
        var firstPeriod = constraint?.EarliestPeriod ?? activePeriods.Min();
        var lastPeriod = constraint?.LatestPeriod ?? activePeriods.Max();
        var rooms = EligibleRooms(task, constraint, kind, classrooms);
        if ((constraint?.RequiresClassroom ?? true) && rooms.Count == 0)
            return null;

        var candidates = new List<(ScheduleEntry Entry, int Score)>();
        for (var startWeek = task.StartWeek;
             startWeek + occurrenceCount - 1 <= task.EndWeek;
             startWeek++)
        {
            foreach (var day in allowedDays)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var start = firstPeriod; start + periodCount - 1 <= lastPeriod; start++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (Enumerable.Range(start, periodCount).Any(period => !activePeriods.Contains(period)))
                        continue;

                    var roomOptions = kind != ScheduleEntryKind.Experiment &&
                                      constraint?.RequiresClassroom == false
                        ? new Classroom?[] { null }
                        : rooms.Cast<Classroom?>().ToArray();
                    foreach (var room in roomOptions)
                    {
                        var proposed = new ScheduleEntry
                        {
                            SchedulePlanId = planId,
                            TeachingTaskId = task.Id,
                            TeachingTask = task,
                            Kind = kind,
                            ClassroomId = room?.Id,
                            DayOfWeek = day,
                            StartPeriod = start,
                            PeriodCount = periodCount,
                            StartWeek = startWeek,
                            EndWeek = startWeek + occurrenceCount - 1,
                            WeekPattern = WeekPattern.All,
                            Notes = kind == ScheduleEntryKind.Experiment
                                ? "自动排课 · 实验课"
                                : "自动排课 · 理论课"
                        };
                        if (entries.Any(existing =>
                                ScheduleConflictDetector.TimeOverlaps(existing, proposed) &&
                                ScheduleConflictDetector.ConflictReason(existing, proposed) is not null))
                            continue;

                        var sameTaskDay = entries.Count(x =>
                            x.TeachingTaskId == task.Id && x.DayOfWeek == day);
                        var dayLoad = entries.Count(x => x.DayOfWeek == day);
                        var roomWaste = room is null ? 0 : Math.Max(0, room.Capacity - task.Capacity);
                        var experimentGeneralClassroomPenalty =
                            kind == ScheduleEntryKind.Experiment &&
                            constraint?.AllowedExperimentVenueNatures == 0 &&
                            room?.TeachingVenueNature == TeachingVenueNature.GeneralClassroom
                                ? 100_000
                                : 0;
                        var score = sameTaskDay * 1000 + dayLoad * 10 + start +
                                    roomWaste / 10 * optimization.RoomCapacityWasteWeight + startWeek +
                                    CalculateSoftConstraintPenalty(
                                        task,
                                        proposed,
                                        entries,
                                        optimization,
                                        activePeriods.Min(),
                                        activePeriods.Max()) +
                                    experimentGeneralClassroomPenalty;
                        candidates.Add((proposed, score));
                    }
                }
            }
        }
        return candidates
            .OrderBy(x => x.Score)
            .ThenBy(x => x.Entry.DayOfWeek)
            .ThenBy(x => x.Entry.StartPeriod)
            .Select(x => x.Entry)
            .FirstOrDefault();
    }

    private static int CalculateSoftConstraintPenalty(
        TeachingTask task,
        ScheduleEntry proposed,
        IReadOnlyList<ScheduleEntry> entries,
        ScheduleOptimizationSettings settings,
        int firstPeriod,
        int lastPeriod)
    {
        var teacherIds = task.Teachers.Select(x => x.TeacherId).ToHashSet();
        var classIds = task.Classes.Select(x => x.AdministrativeClassId).ToHashSet();
        var related = entries.Where(existing =>
            existing.DayOfWeek == proposed.DayOfWeek &&
            WeeksOverlap(existing, proposed)).ToList();
        var teacherEntries = related.Where(existing => existing.TeachingTask!.Teachers
            .Any(teacher => teacherIds.Contains(teacher.TeacherId))).ToList();
        var classEntries = related.Where(existing => existing.TeachingTask!.Classes
            .Any(@class => classIds.Contains(@class.AdministrativeClassId))).ToList();
        var earlyPenalty = proposed.StartPeriod == firstPeriod ? settings.EarlyPeriodPenalty : 0;
        var latePenalty = proposed.StartPeriod + proposed.PeriodCount - 1 == lastPeriod
            ? settings.LatePeriodPenalty
            : 0;
        var gapCount = classEntries.Count(existing =>
            existing.StartPeriod + existing.PeriodCount < proposed.StartPeriod - 1 ||
            proposed.StartPeriod + proposed.PeriodCount < existing.StartPeriod - 1);
        var consecutiveCount = classEntries.Count(existing =>
            existing.StartPeriod + existing.PeriodCount == proposed.StartPeriod ||
            proposed.StartPeriod + proposed.PeriodCount == existing.StartPeriod);
        return teacherEntries.Count * settings.TeacherSameDayWeight +
               classEntries.Count * settings.ClassSameDayWeight +
               gapCount * settings.ClassGapWeight +
               consecutiveCount * settings.ConsecutiveClassWeight +
               earlyPenalty + latePenalty;
    }

    private static bool WeeksOverlap(ScheduleEntry first, ScheduleEntry second)
    {
        var start = Math.Max(first.StartWeek, second.StartWeek);
        var end = Math.Min(first.EndWeek, second.EndWeek);
        if (start > end) return false;

        return Enumerable.Range(start, end - start + 1).Any(week =>
            IncludesWeek(first.WeekPattern, week) && IncludesWeek(second.WeekPattern, week));
    }

    private static bool IncludesWeek(WeekPattern pattern, int week) =>
        pattern == WeekPattern.All ||
        pattern == WeekPattern.Odd && week % 2 == 1 ||
        pattern == WeekPattern.Even && week % 2 == 0;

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
