using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.SimulationKernel.Catalog;

namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public sealed class GetHeadToHeadHandler
{
    private const int LatestStageMeetingCount = 10;
    private const int DefaultOpponentTake = 10;
    private const int MaxOpponentTake = 20;
    private const string FoldFunctionName = "mss_head_to_head_fold";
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
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        SqliteConnection connection = (SqliteConnection)context.Database.GetDbConnection();
        using SqliteTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable, deferred: true);
        await context.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);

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
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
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

    public async Task<GetHeadToHeadOpponentsResponse> HandleOpponentsAsync(
        Guid saveId,
        int athleteId,
        string? query,
        int? take,
        CancellationToken cancellationToken = default)
    {
        int boundedTake = ValidateOpponentLookup(saveId, athleteId, take);
        string trimmed = query?.Trim() ?? string.Empty;
        using SaveDbContext context = _store.OpenDbContext(saveId);
        await _store.EnsureMigratedAsync(saveId, cancellationToken).ConfigureAwait(false);

        var subject = await context.SaveAthletes
            .AsNoTracking()
            .Where(e => e.Id == athleteId)
            .Select(e => new { e.Id, e.Name })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (subject is null)
        {
            throw new AthleteHeadToHeadNotFoundException($"Athlete {athleteId} does not exist in save '{saveId:D}'.");
        }

        HeadToHeadAthlete subjectAthlete = new(subject.Id, subject.Name);
        string foldedQuery = FoldName(trimmed);
        if (trimmed.Length == 0 || foldedQuery.Length == 0)
        {
            return new GetHeadToHeadOpponentsResponse(saveId, athleteId, subjectAthlete, []);
        }

        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        SqliteConnection connection = (SqliteConnection)context.Database.GetDbConnection();
        connection.CreateFunction<string?, string?>(
            FoldFunctionName,
            static value => value is null ? null : FoldName(value),
            isDeterministic: true);
        const string candidateSql = """
            SELECT "Id" AS "Id", "Name" AS "Name", "SportingColor" AS "SportingColor"
            FROM "SaveAthletes"
            WHERE "Id" <> {0} AND instr(mss_head_to_head_fold("Name"), {1}) > 0
            ORDER BY CASE WHEN mss_head_to_head_fold("Name") = {1} THEN 0 ELSE 1 END,
                     "Name" COLLATE BINARY,
                     "Id"
            LIMIT {2}
            """;
        List<CandidateRow> rows = await context.Database
            .SqlQueryRaw<CandidateRow>(candidateSql, athleteId, foldedQuery, boundedTake)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        Dictionary<int, CareerInfo> careers = await LoadCareersAsync(context, rows.Select(row => row.Id), cancellationToken).ConfigureAwait(false);
        List<HeadToHeadOpponent> results = new(rows.Count);
        foreach (var row in rows)
        {
            careers.TryGetValue(row.Id, out CareerInfo? career);
            results.Add(new HeadToHeadOpponent(
                row.Id,
                row.Name,
                ColorName(row.SportingColor),
                career?.IsActive ?? false,
                career?.CurrentLeagueName));
        }

        return new GetHeadToHeadOpponentsResponse(saveId, athleteId, subjectAthlete, results);
    }

    private static int ValidateOpponentLookup(Guid saveId, int athleteId, int? take)
    {
        if (saveId == Guid.Empty)
        {
            throw new ArgumentException("Save id must not be empty.", nameof(saveId));
        }

        if (athleteId <= 0)
        {
            throw new ArgumentException("Athlete id must be positive.", nameof(athleteId));
        }

        int boundedTake = take ?? DefaultOpponentTake;
        if (boundedTake is <= 0 or > MaxOpponentTake)
        {
            throw new ArgumentException($"take must be 1..{MaxOpponentTake}.", nameof(take));
        }

        return boundedTake;
    }

    private static async Task<Dictionary<int, CareerInfo>> LoadCareersAsync(
        SaveDbContext context,
        IEnumerable<int> athleteIds,
        CancellationToken cancellationToken)
    {
        List<int> ids = athleteIds.ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await context.AthleteCareers
            .AsNoTracking()
            .Where(e => ids.Contains(e.SaveAthleteId))
            .Select(e => new { e.SaveAthleteId, e.IsActive, e.CurrentLeagueName })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        Dictionary<int, CareerInfo> careers = new(rows.Count);
        foreach (var row in rows)
        {
            careers[row.SaveAthleteId] = new CareerInfo(row.IsActive, row.CurrentLeagueName);
        }

        List<int> missingIds = ids.Where(id => !careers.ContainsKey(id)).ToList();
        if (missingIds.Count == 0)
        {
            return careers;
        }

        int? latestSeasonId = await context.Seasons
            .AsNoTracking()
            .OrderByDescending(e => e.SeasonNumber)
            .Select(e => (int?)e.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!latestSeasonId.HasValue)
        {
            return careers;
        }

        var memberships = await (
                from membership in context.SeasonMemberships.AsNoTracking()
                join league in context.Leagues.AsNoTracking()
                    on membership.LeagueId equals (int?)league.Id into leagues
                from league in leagues.DefaultIfEmpty()
                where membership.SeasonId == latestSeasonId.Value
                    && missingIds.Contains(membership.SaveAthleteId)
                select new
                {
                    membership.SaveAthleteId,
                    IsActive = membership.LeagueId != null,
                    CurrentLeagueName = league == null ? null : league.Name,
                })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var row in memberships)
        {
            careers[row.SaveAthleteId] = new CareerInfo(row.IsActive, row.CurrentLeagueName);
        }

        return careers;
    }

    private static string FoldName(string value)
    {
        string decomposed = value.Normalize(NormalizationForm.FormD);
        StringBuilder builder = new(decomposed.Length);
        foreach (char character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string ColorName(int color) =>
        Enum.IsDefined(typeof(SportingColor), color)
            ? ((SportingColor)color).ToString()
            : $"Color{color}";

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

    private sealed record CareerInfo(bool IsActive, string? CurrentLeagueName);

    private sealed class CandidateRow
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public int SportingColor { get; set; }
    }
}
