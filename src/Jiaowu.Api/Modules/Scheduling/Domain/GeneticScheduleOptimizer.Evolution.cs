using System.Numerics;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Domain;

internal sealed partial class GeneticScheduleOptimizer
{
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

    private sealed class GeneticIndividual(ScheduleEntry?[] genes)
    {
        public ScheduleEntry?[] Genes { get; } = genes;
        public (int MissingHours, int MissingDemands, long Penalty) Fitness { get; set; }
    }
}
