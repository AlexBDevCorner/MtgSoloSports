using Microsoft.EntityFrameworkCore;
using MtgSoloSports.Persistence.Saves;

namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public sealed class GetHeadToHeadHandler
{
    private const int LatestStageMeetingCount = 10;
    private readonly SaveStore _store;

    public GetHeadToHeadHandler(SaveStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public async Task<GetHeadToHeadResponse> HandleAsync(
        Guid saveId,
        int athleteId,
        int opponentId,
        CancellationToken cancellationToken = default)
    {
        if (saveId == Guid.Empty)
        {
            throw new ArgumentException("Save id must not be empty.", nameof(saveId));
        }

        if (athleteId <= 0)
        {
            throw new ArgumentException("Athlete id must be positive.", nameof(athleteId));
        }

        if (opponentId <= 0)
        {
            throw new ArgumentException("Opponent id must be positive.", nameof(opponentId));
        }

        if (athleteId == opponentId)
        {
            throw new ArgumentException("An athlete cannot be compared with themselves.", nameof(opponentId));
        }

        using SaveDbContext context = _store.OpenDbContext(saveId);
        await _store.EnsureMigratedAsync(saveId, cancellationToken).ConfigureAwait(false);

        Dictionary<int, string> names = await LoadNamesAsync(context, athleteId, opponentId, cancellationToken).ConfigureAwait(false);
        if (!names.TryGetValue(athleteId, out string? athleteName))
        {
            throw new AthleteHeadToHeadNotFoundException($"Athlete {athleteId} does not exist in save '{saveId:D}'.");
        }

        if (!names.TryGetValue(opponentId, out string? opponentName))
        {
            throw new AthleteHeadToHeadNotFoundException($"Opponent {opponentId} does not exist in save '{saveId:D}'.");
        }

        HeadToHeadTotals stage = await LoadStageTotalsAsync(context, athleteId, opponentId, cancellationToken).ConfigureAwait(false);
        HeadToHeadTotals season = await LoadSeasonTotalsAsync(context, athleteId, opponentId, cancellationToken).ConfigureAwait(false);
        List<HeadToHeadStageMeeting> latest = await LoadLatestStageMeetingsAsync(context, athleteId, opponentId, cancellationToken).ConfigureAwait(false);
        return new GetHeadToHeadResponse(
            saveId,
            athleteId,
            opponentId,
            new HeadToHeadAthlete(athleteId, athleteName),
            new HeadToHeadAthlete(opponentId, opponentName),
            stage,
            season,
            latest);
    }

    internal static async Task<Dictionary<int, string>> LoadNamesAsync(
        SaveDbContext context,
        int athleteId,
        int opponentId,
        CancellationToken cancellationToken)
    {
        var rows = await context.SaveAthletes
            .AsNoTracking()
            .Where(e => e.Id == athleteId || e.Id == opponentId)
            .Select(e => new { e.Id, e.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        Dictionary<int, string> names = new(rows.Count);
        foreach (var row in rows)
        {
            names[row.Id] = row.Name;
        }

        return names;
    }

    internal static async Task<HeadToHeadTotals> LoadStageTotalsAsync(
        SaveDbContext context,
        int athleteId,
        int opponentId,
        CancellationToken cancellationToken)
    {
        var joined = from mine in context.StageStandings.AsNoTracking()
                     join theirs in context.StageStandings.AsNoTracking()
                         on new { mine.SeasonId, mine.LeagueId, mine.StageNumber }
                         equals new { theirs.SeasonId, theirs.LeagueId, theirs.StageNumber }
                     where mine.SaveAthleteId == athleteId && theirs.SaveAthleteId == opponentId
                     select new { MineRank = mine.StageRank, TheirRank = theirs.StageRank };
        var totals = await joined
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Meetings = group.Count(),
                AthleteFinishedAhead = group.Sum(row => row.MineRank < row.TheirRank ? 1 : 0),
                OpponentFinishedAhead = group.Sum(row => row.MineRank > row.TheirRank ? 1 : 0),
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return totals is null
            ? new HeadToHeadTotals(0, 0, 0)
            : new HeadToHeadTotals(totals.Meetings, totals.AthleteFinishedAhead, totals.OpponentFinishedAhead);
    }

    internal static async Task<HeadToHeadTotals> LoadSeasonTotalsAsync(
        SaveDbContext context,
        int athleteId,
        int opponentId,
        CancellationToken cancellationToken)
    {
        var joined = from mine in context.SeasonStandings.AsNoTracking()
                     join theirs in context.SeasonStandings.AsNoTracking()
                         on new { mine.SeasonId, mine.LeagueId }
                         equals new { theirs.SeasonId, theirs.LeagueId }
                     join season in context.Seasons.AsNoTracking() on mine.SeasonId equals season.Id
                     where mine.SaveAthleteId == athleteId
                         && theirs.SaveAthleteId == opponentId
                         && season.IsComplete
                     select new { MineRank = mine.SeasonRank, TheirRank = theirs.SeasonRank };
        var totals = await joined
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Meetings = group.Count(),
                AthleteFinishedAhead = group.Sum(row => row.MineRank < row.TheirRank ? 1 : 0),
                OpponentFinishedAhead = group.Sum(row => row.MineRank > row.TheirRank ? 1 : 0),
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return totals is null
            ? new HeadToHeadTotals(0, 0, 0)
            : new HeadToHeadTotals(totals.Meetings, totals.AthleteFinishedAhead, totals.OpponentFinishedAhead);
    }

    internal static Task<List<HeadToHeadStageMeeting>> LoadLatestStageMeetingsAsync(
        SaveDbContext context,
        int athleteId,
        int opponentId,
        CancellationToken cancellationToken)
    {
        return (from mine in context.StageStandings.AsNoTracking()
                join theirs in context.StageStandings.AsNoTracking()
                    on new { mine.SeasonId, mine.LeagueId, mine.StageNumber }
                    equals new { theirs.SeasonId, theirs.LeagueId, theirs.StageNumber }
                join season in context.Seasons.AsNoTracking() on mine.SeasonId equals season.Id
                join league in context.Leagues.AsNoTracking() on mine.LeagueId equals league.Id
                where mine.SaveAthleteId == athleteId && theirs.SaveAthleteId == opponentId
                orderby season.SeasonNumber descending, mine.StageNumber descending, mine.LeagueId descending
                select new HeadToHeadStageMeeting(
                    season.SeasonNumber,
                    mine.LeagueId,
                    league.Name,
                    mine.StageNumber,
                    mine.StageRank,
                    theirs.StageRank))
            .Take(LatestStageMeetingCount)
            .ToListAsync(cancellationToken);
    }
}
