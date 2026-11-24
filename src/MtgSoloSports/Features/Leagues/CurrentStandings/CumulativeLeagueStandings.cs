using Microsoft.EntityFrameworkCore;
using MtgSoloSports.Features.Simulation.AdvanceRound;
using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.Shared;
using MtgSoloSports.SimulationKernel.Random;
using MtgSoloSports.SimulationKernel.Rules;
using MtgSoloSports.SimulationKernel.Seasons;

namespace MtgSoloSports.Features.Leagues.CurrentStandings;

internal static class CumulativeLeagueStandings
{
    internal static async Task<IReadOnlyList<SeasonRankedAthlete>> RankAsync(
        SaveDbContext context, LeagueEntity league, List<List<SeasonStageEntry>> stages,
        RulesV1 rules, CancellationToken cancellationToken)
    {
        try
        {
            int stageNumber = stages.Count;
            // Anchor provisional full ties to an immutable checkpoint for this league.
            // The same table can then be reconstructed after other rounds or seasons run.
            var checkpoint = await context.Rounds
                .Where(r => r.SeasonId == league.SeasonId && r.LeagueId == league.Id &&
                    r.StageNumber == stageNumber && r.RoundNumber == rules.RoundsPerStage)
                .Select(r => new { r.RngAfterState, r.RngAfterStream })
                .SingleAsync(cancellationToken).ConfigureAwait(false);
            Pcg32V1 fork = Pcg32V1.Restore(unchecked((ulong)checkpoint.RngAfterState), unchecked((ulong)checkpoint.RngAfterStream));
            return SeasonCalculator.Rank(SeasonCalculator.Accumulate(stages, rules), fork, rules);
        }
        catch (InvalidOperationException ex)
        {
            throw new SaveCorruptionException(
                $"League '{league.Name}' has corrupt stage standings: {ex.Message}",
                ex);
        }
    }

    internal static async Task<Dictionary<int, int>> LoadPenultimateRanksAsync(
        SaveDbContext context, LeagueEntity league, Dictionary<int, string> names, CancellationToken cancellationToken)
    {
        RulesV1 rules = await AdvanceRoundHandler.LoadRulesAsync(context, cancellationToken).ConfigureAwait(false);
        List<StageStandingEntity> rows = await context.StageStandings.AsNoTracking()
            .Where(r => r.SeasonId == league.SeasonId && r.LeagueId == league.Id && r.StageNumber < rules.StagesPerSeason)
            .OrderBy(r => r.StageNumber).ThenBy(r => r.StageRank)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        List<List<SeasonStageEntry>> stages = GetCurrentStandingsHandler.GroupProvisional(rows, league, names);
        if (stages.Count != rules.StagesPerSeason - 1)
        {
            throw new SaveCorruptionException($"League '{league.Name}' is missing completed stages for its final table.");
        }

        return (await RankAsync(context, league, stages, rules, cancellationToken).ConfigureAwait(false))
            .ToDictionary(r => r.AthleteId, r => r.SeasonRank);
    }
}
