using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.Shared;
using MtgSoloSports.SimulationKernel.Leagues;
using static MtgSoloSports.Features.Records.ScoreRecordCalculator;

namespace MtgSoloSports.Features.Records;

/// <summary>
/// Refreshes derived leaders from committed, append-only round tables. League rounds
/// advance an ID cursor in bounded batches. Cups and the qualifier rebuild only an
/// edition with new rounds, so team totals can still combine the four legs correctly.
/// The caller commits the leaders and cursors together in one SQLite transaction.
/// </summary>
internal static class RoundRecordProjection
{
    private const int LeagueBatchSize = 256;

    public static async Task<Dictionary<string, ScoringRecordResult>> RefreshAsync(
        SaveDbContext context,
        ScoreRecordLoader.BaseMaps maps,
        Dictionary<int, string> names,
        CancellationToken cancellationToken)
    {
        var saved = await context.RoundRecordProjections
            .ToDictionaryAsync(e => new ValueTuple<string, int>(e.Competition, e.Partition), cancellationToken)
            .ConfigureAwait(false);
        Dictionary<string, ScoringRecordResult> leaders = new(StringComparer.Ordinal);
        await RefreshLeagueAsync(context, maps, names, saved.GetValueOrDefault(("league", 0)), leaders, cancellationToken).ConfigureAwait(false);
        await RefreshCupEditionsAsync(context, maps, names, saved, leaders, cancellationToken).ConfigureAwait(false);
        return leaders;
    }

    private static async Task RefreshCupEditionsAsync(
        SaveDbContext context,
        ScoreRecordLoader.BaseMaps maps,
        Dictionary<int, string> names,
        Dictionary<(string Competition, int Partition), RoundRecordProjectionEntity> saved,
        Dictionary<string, ScoringRecordResult> leaders,
        CancellationToken cancellationToken)
    {
        await RefreshEditionsAsync("colour-individual", context.ColorCupIndividualRounds
            .GroupBy(e => e.SourceSeasonNumber)
            .Select(g => new Edition(g.Key, g.Max(e => e.Id))), async season =>
            [BuildCupIndividualRound(names, await ScoreRecordLoader.LoadColourIndividualRoundsAsync(context, season, cancellationToken).ConfigureAwait(false))])
            .ConfigureAwait(false);

        await RefreshEditionsAsync("qualifier", context.QualifierRounds
            .Where(e => e.QualifierBoundary == (int)QualifierBoundary.Superleague)
            .GroupBy(e => e.FromSeasonId)
            .Select(g => new Edition(g.Key, g.Max(e => e.Id))), async season =>
            [BuildQualifierRound(names, await ScoreRecordLoader.LoadQualifierRoundsAsync(context, maps.SeasonNumbers, season, cancellationToken).ConfigureAwait(false))])
            .ConfigureAwait(false);

        await RefreshEditionsAsync("colour-team", context.ColorCupTeamRounds
            .GroupBy(e => e.SourceSeasonNumber)
            .Select(g => new Edition(g.Key, g.Max(e => e.Id))), async season =>
            {
                var (legs, totals) = await ScoreRecordLoader.LoadColourTeamRoundsAsync(context, maps.AthleteColors, season, cancellationToken).ConfigureAwait(false);
                return BuildTeamRecords(ScoreRecordKey.ColourCupTeamLegRoundBest, ScoreRecordKey.ColourCupTeamRoundBest, "Colour Cup team", names, legs, totals);
            }).ConfigureAwait(false);

        await RefreshEditionsAsync("type-team", context.TypeCupTeamRounds
            .GroupBy(e => e.SourceSeasonId)
            .Select(g => new Edition(g.Key, g.Max(e => e.Id))), async season =>
            {
                var teams = await ScoreRecordLoader.LoadTypeTeamMapAsync(context, season, cancellationToken).ConfigureAwait(false);
                var (legs, totals) = await ScoreRecordLoader.LoadTypeTeamRoundsAsync(context, teams, season, cancellationToken).ConfigureAwait(false);
                return BuildTeamRecords(ScoreRecordKey.TypeCupTeamLegRoundBest, ScoreRecordKey.TypeCupTeamRoundBest, "Type Cup team", names, legs, totals);
            }).ConfigureAwait(false);

        async Task RefreshEditionsAsync(
            string competition,
            IQueryable<Edition> editions,
            Func<int, Task<ScoringRecordResult[]>> calculate)
        {
            foreach (Edition edition in await editions.ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                RoundRecordProjectionEntity? prior = saved.GetValueOrDefault((competition, edition.Partition));
                ScoringRecordResult[] records;
                if (prior?.LastRoundId == edition.LastRoundId)
                {
                    records = Read(prior);
                }
                else
                {
                    records = await calculate(edition.Partition).ConfigureAwait(false);
                    Write(context, prior, competition, edition.Partition, edition.LastRoundId, records);
                }

                foreach (ScoringRecordResult record in records)
                {
                    Merge(leaders, record, names);
                }
            }
        }
    }

    private static ScoringRecordResult[] BuildTeamRecords(
        string legKey,
        string teamKey,
        string competition,
        Dictionary<int, string> names,
        List<TeamLegRoundOccurrence> legs,
        List<TeamRoundOccurrence> totals) =>
        [BuildTeamLegRound(legKey, competition, names, legs), BuildTeamRound(teamKey, names, totals)];

    private static async Task RefreshLeagueAsync(
        SaveDbContext context,
        ScoreRecordLoader.BaseMaps maps,
        Dictionary<int, string> names,
        RoundRecordProjectionEntity? prior,
        Dictionary<string, ScoringRecordResult> leaders,
        CancellationToken cancellationToken)
    {
        foreach (ScoringRecordResult record in Read(prior))
        {
            leaders.Add(record.RecordKey, record);
        }

        int previousId = prior?.LastRoundId ?? 0;
        int lastId = previousId;
        while (true)
        {
            var (cursor, occurrences) = await ScoreRecordLoader.LoadLeagueRoundBatchAsync(
                context, maps.SeasonNumbers, maps.Leagues, lastId, LeagueBatchSize, cancellationToken).ConfigureAwait(false);
            if (cursor == lastId)
            {
                break;
            }

            foreach (var scope in occurrences.GroupBy(o => o.LeagueScope, StringComparer.Ordinal))
            {
                Merge(leaders, BuildLeagueRound(scope.Key, names, scope.ToList()), names);
            }

            lastId = cursor;
        }

        if (lastId != previousId)
        {
            Write(context, prior, "league", 0, lastId, leaders.Values);
        }
    }

    private static void Merge(
        Dictionary<string, ScoringRecordResult> leaders,
        ScoringRecordResult candidate,
        Dictionary<int, string> names)
    {
        if (candidate.Holders.Count == 0)
        {
            return;
        }

        if (!leaders.TryGetValue(candidate.RecordKey, out ScoringRecordResult? previous) || candidate.Value > previous.Value)
        {
            leaders[candidate.RecordKey] = candidate;
        }
        else if (candidate.Value == previous.Value)
        {
            var holders = previous.Holders.Concat(candidate.Holders)
                .OrderBy(h => h.SeasonNumber)
                .ThenBy(h => h.StageNumber ?? h.GroupNumber)
                .ThenBy(h => h.RoundNumber)
                .DistinctBy(h => (h.SaveAthleteId, h.SaveAthleteId is null ? h.TeamKey : string.Empty))
                .OrderBy(h => h.SaveAthleteId is int id ? AthleteDisplayName(names, id) : h.TeamKey, StringComparer.Ordinal)
                .ThenBy(h => h.SaveAthleteId)
                .ToList();
            leaders[candidate.RecordKey] = previous with { Holders = holders };
        }
    }

    private static ScoringRecordResult[] Read(RoundRecordProjectionEntity? projection)
    {
        if (projection is null)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<ScoringRecordResult[]>(projection.LeadersJson)
                ?? throw new SaveCorruptionException("Round record projection is empty.");
        }
        catch (JsonException ex)
        {
            throw new SaveCorruptionException("Round record projection is corrupt.", ex);
        }
    }

    private static void Write(
        SaveDbContext context,
        RoundRecordProjectionEntity? projection,
        string competition,
        int partition,
        int cursor,
        IEnumerable<ScoringRecordResult> leaders)
    {
        string json = JsonSerializer.Serialize(leaders);
        if (projection is null)
        {
            context.RoundRecordProjections.Add(new RoundRecordProjectionEntity
            {
                Competition = competition,
                Partition = partition,
                LastRoundId = cursor,
                LeadersJson = json,
            });
        }
        else
        {
            projection.LastRoundId = cursor;
            projection.LeadersJson = json;
        }
    }

    private sealed record Edition(int Partition, int LastRoundId);
}
