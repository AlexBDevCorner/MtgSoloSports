using Microsoft.EntityFrameworkCore;
using MtgSoloSports.Persistence.Saves;

namespace MtgSoloSports.Features.History.ListSeasons;

/// <summary>
/// Endpoint -&gt; Handler direct call (no mediator). Lists seasons for history
/// navigation from normalized tables only. Never selects
/// <c>Rounds.PayloadJson</c> and never decompresses round payloads; the query
/// projects only season/league/stage identity plus counts.
/// Read-only: no lock, no RNG access, no mutation.
/// </summary>
public sealed class ListHistorySeasonsHandler
{
    private readonly SaveStore _store;

    public ListHistorySeasonsHandler(SaveStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public async Task<ListHistorySeasonsResponse> HandleAsync(Guid saveId, CancellationToken cancellationToken = default)
    {
        if (saveId == Guid.Empty)
        {
            throw new ArgumentException("Save id must not be empty.", nameof(saveId));
        }

        using SaveDbContext context = _store.OpenDbContext(saveId);
        List<SeasonEntity> seasons = await context.Seasons
            .AsNoTracking()
            .OrderBy(e => e.SeasonNumber)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        Dictionary<int, int> leaguesBySeason = await context.Leagues
            .GroupBy(e => e.SeasonId)
            .Select(g => new { SeasonId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(e => e.SeasonId, e => e.Count, cancellationToken)
            .ConfigureAwait(false);
        Dictionary<int, int> completedStagesBySeason = await context.Stages
            .Where(e => e.IsComplete)
            .GroupBy(e => e.SeasonId)
            .Select(g => new { SeasonId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(e => e.SeasonId, e => e.Count, cancellationToken)
            .ConfigureAwait(false);
        Dictionary<int, int> roundsBySeason = await context.Rounds
            .GroupBy(e => e.SeasonId)
            .Select(g => new { SeasonId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(e => e.SeasonId, e => e.Count, cancellationToken)
            .ConfigureAwait(false);

        List<HistorySeasonSummary> summaries = new(seasons.Count);
        foreach (SeasonEntity season in seasons)
        {
            leaguesBySeason.TryGetValue(season.Id, out int competitions);
            completedStagesBySeason.TryGetValue(season.Id, out int completedStages);
            roundsBySeason.TryGetValue(season.Id, out int totalRounds);
            summaries.Add(new HistorySeasonSummary(
                season.SeasonNumber,
                season.HasSuperleague,
                season.IsComplete,
                competitions,
                completedStages,
                totalRounds));
        }

        return new ListHistorySeasonsResponse(saveId, summaries);
    }
}
