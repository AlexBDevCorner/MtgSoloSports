using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MtgSoloSports.Features.Athletes.GetHeadToHead;
using MtgSoloSports.Features.Simulation.CompleteStage;
using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.Tests.Features.Universe;
using Shouldly;
using Xunit;

namespace MtgSoloSports.Tests.Features.Athletes;

public sealed class AthleteHeadToHeadTests
{
    [Fact]
    public async Task HeadToHead_CountsMatchStandings_AndSwapMirrorsTotalsAndMeetings()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-h2h-pair-");
        try
        {
            (int firstId, int secondId) = await FirstSharedPairAsync(store, saveId, seasonNumber: 1);
            GetHeadToHeadHandler handler = new(store);
            GetHeadToHeadResponse forward = await handler.HandleAsync(saveId, firstId, secondId);
            List<StageMeetingRow> expectedStages = await LoadSharedStagesAsync(store, saveId, firstId, secondId);
            List<SeasonMeetingRow> expectedSeasons = await LoadSharedSeasonsAsync(store, saveId, firstId, secondId);
            expectedStages.Count.ShouldBeGreaterThan(10);
            AssertForwardMatches(forward, expectedStages, expectedSeasons);
            await AssertNamesAsync(store, saveId, forward, firstId, secondId);

            GetHeadToHeadResponse reverse = await handler.HandleAsync(saveId, secondId, firstId);
            await AssertNamesAsync(store, saveId, reverse, secondId, firstId);
            AssertMirrored(reverse, forward);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task HeadToHead_UnfinishedSeasonStagesCount_WithoutAddingSeasonMeeting()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1PlusCupsAsync("mtgsolosports-h2h-unfinished-");
        try
        {
            (int leagueId, int firstId, int secondId) = await FirstSharedUnfinishedPairAsync(store, saveId);
            GetHeadToHeadHandler handler = new(store);
            GetHeadToHeadResponse before = await handler.HandleAsync(saveId, firstId, secondId);

            CompleteStageResponse completed = await new CompleteStageHandler(store).HandleAsync(saveId, leagueId);
            completed.SeasonNumber.ShouldBe(2);
            completed.StageNumber.ShouldBe(1);

            GetHeadToHeadResponse after = await handler.HandleAsync(saveId, firstId, secondId);
            after.Stage.Meetings.ShouldBe(before.Stage.Meetings + 1);
            after.Stage.Meetings.ShouldBe(after.Stage.AthleteFinishedAhead + after.Stage.OpponentFinishedAhead);
            after.Season.ShouldBe(before.Season);
            after.LatestStageMeetings[0].SeasonNumber.ShouldBe(2);
            after.LatestStageMeetings[0].StageNumber.ShouldBe(1);
            after.LatestStageMeetings[0].LeagueId.ShouldBe(leagueId);
            after.LatestStageMeetings[0].AthleteRank.ShouldBeGreaterThan(0);
            after.LatestStageMeetings[0].OpponentRank.ShouldBeGreaterThan(0);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task HeadToHead_SameSeasonDifferentLeagues_IsNoMeeting()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-h2h-nomeet-");
        try
        {
            (int firstId, int secondId) = await DifferentLeaguePairAsync(store, saveId);
            GetHeadToHeadResponse response = await new GetHeadToHeadHandler(store).HandleAsync(saveId, firstId, secondId);

            response.Stage.ShouldBe(new HeadToHeadTotals(0, 0, 0));
            response.Season.ShouldBe(new HeadToHeadTotals(0, 0, 0));
            response.LatestStageMeetings.ShouldBeEmpty();
            response.Athlete.AthleteId.ShouldBe(firstId);
            response.Opponent.AthleteId.ShouldBe(secondId);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task HeadToHead_QueryCountStaysConstant_ForShortAndLongSharedHistory()
    {
        var (shortStore, shortRoot) = TestSaveStores.CreateStore("mtgsolosports-h2h-short-");
        try
        {
            SaveStore.CreationRecord created = await shortStore.CreateAsync(
                "Head To Head Short", 4242UL, 777UL, UniverseTestCatalog.Build());
            Guid shortSaveId = created.Detail.SaveId;
            int shortLeagueId = await FirstLeagueIdAsync(shortStore, shortSaveId);
            await new CompleteStageHandler(shortStore).HandleAsync(shortSaveId, shortLeagueId);
            (int shortFirst, int shortSecond) = await FirstLeagueStagePairAsync(shortStore, shortSaveId, shortLeagueId);

            RecordingSaveCommandInterceptor shortRecorder = new();
            SaveStore shortRecordingStore = CreateRecordingStore(shortRoot, shortRecorder);
            GetHeadToHeadHandler shortHandler = new(shortRecordingStore);
            GetHeadToHeadResponse shortResponse = await shortHandler.HandleAsync(shortSaveId, shortFirst, shortSecond);
            shortResponse.Stage.Meetings.ShouldBe(1);
            shortRecorder.Commands.Clear();
            _ = await shortHandler.HandleAsync(shortSaveId, shortFirst, shortSecond);
            List<string> shortCommands = [.. shortRecorder.Commands];

            var (longStore, longRoot, longSaveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-h2h-long-");
            try
            {
                (int longFirst, int longSecond) = await FirstSharedPairAsync(longStore, longSaveId, seasonNumber: 1);
                RecordingSaveCommandInterceptor longRecorder = new();
                SaveStore longRecordingStore = CreateRecordingStore(longRoot, longRecorder);
                GetHeadToHeadHandler longHandler = new(longRecordingStore);
                GetHeadToHeadResponse longResponse = await longHandler.HandleAsync(longSaveId, longFirst, longSecond);
                longResponse.Stage.Meetings.ShouldBeGreaterThan(10);
                longRecorder.Commands.Clear();
                _ = await longHandler.HandleAsync(longSaveId, longFirst, longSecond);
                List<string> longCommands = [.. longRecorder.Commands];

                shortCommands.Count.ShouldBeGreaterThan(0);
                longCommands.Count.ShouldBe(shortCommands.Count);
                shortCommands.Concat(longCommands).ShouldAllBe(command =>
                    !command.Contains("Rounds", StringComparison.Ordinal)
                    && !command.Contains("PayloadJson", StringComparison.Ordinal));
            }
            finally
            {
                TestSaveStores.DeleteRoot(longRoot);
            }
        }
        finally
        {
            TestSaveStores.DeleteRoot(shortRoot);
        }
    }

    [Fact]
    public async Task HeadToHead_OpponentLookup_ReturnsBoundedNamesWithoutHistoricalReads()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-h2h-lookup-");
        try
        {
            (int athleteId, int opponentId) = await FirstSharedPairAsync(store, saveId, seasonNumber: 1);
            string athleteName = await AthleteNameAsync(store, saveId, athleteId);
            string opponentName = await AthleteNameAsync(store, saveId, opponentId);
            RecordingSaveCommandInterceptor recorder = new();
            SaveStore recordingStore = CreateRecordingStore(root, recorder);
            await recordingStore.EnsureMigratedAsync(saveId);
            recorder.Commands.Clear();
            GetHeadToHeadHandler handler = new(recordingStore);

            GetHeadToHeadOpponentsResponse response = await handler.HandleOpponentsAsync(saveId, athleteId, opponentName, 10);

            response.Athlete.ShouldBe(new HeadToHeadAthlete(athleteId, athleteName));
            response.Results.ShouldContain(row => row.AthleteId == opponentId && row.Name == opponentName);
            response.Results.ShouldAllBe(row => row.AthleteId != athleteId);
            response.Results.Count.ShouldBeLessThanOrEqualTo(10);
            response.Results[0].AthleteId.ShouldBe(opponentId);
            response.Results.Skip(1).ShouldBe(
                response.Results.Skip(1).OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.AthleteId));
            recorder.Commands.ShouldNotBeEmpty();
            recorder.Commands.Count.ShouldBeLessThanOrEqualTo(3);
            foreach (string command in recorder.Commands)
            {
                command.ShouldNotContain("StageStandings");
                command.ShouldNotContain("SeasonStandings");
                command.ShouldNotContain("Honours");
                command.ShouldNotContain("Rounds");
                command.ShouldNotContain("AthleteSeasonSummaries");
                command.ShouldNotContain("ColorCup");
                command.ShouldNotContain("TypeCup");
                command.ShouldNotContain("ChaosCup");
            }

            GetHeadToHeadOpponentsResponse empty = await handler.HandleOpponentsAsync(saveId, athleteId, "   ", 10);
            empty.Athlete.ShouldBe(new HeadToHeadAthlete(athleteId, athleteName));
            empty.Results.ShouldBeEmpty();
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task HeadToHead_OpponentLookup_FindsExactMatchBeforeLimit()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-h2h-exact-");
        try
        {
            (int subjectId, int targetId) = await FirstSharedPairAsync(store, saveId, seasonNumber: 1);
            string targetName = await AthleteNameAsync(store, saveId, targetId);
            using (SaveDbContext context = store.OpenDbContext(saveId))
            {
                List<SaveAthleteEntity> others = await context.SaveAthletes
                    .Where(e => e.Id != subjectId && e.Id != targetId)
                    .OrderBy(e => e.Id)
                    .Take(10)
                    .ToListAsync();
                for (int i = 0; i < others.Count; i++)
                {
                    others[i].Name = $"0-{i:D2} {targetName}";
                }

                await context.SaveChangesAsync();
            }

            GetHeadToHeadOpponentsResponse response = await new GetHeadToHeadHandler(store)
                .HandleOpponentsAsync(saveId, subjectId, targetName, 10);

            response.Results.Count.ShouldBe(10);
            response.Results[0].AthleteId.ShouldBe(targetId);
            response.Results[0].Name.ShouldBe(targetName);
            response.Results.Skip(1).ShouldAllBe(row => row.Name.EndsWith(targetName, StringComparison.Ordinal));
            response.Results.Skip(1).ShouldBe(
                response.Results.Skip(1).OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.AthleteId));
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task HeadToHead_OpponentLookup_FallsBackToLatestMemberships_WhenCareersMissing()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-h2h-nocareer-");
        try
        {
            MembershipFixture fixture = await DeleteCareersAndLoadLatestMembershipFixtureAsync(store, saveId);
            RecordingSaveCommandInterceptor recorder = new();
            SaveStore recordingStore = CreateRecordingStore(root, recorder);
            await recordingStore.EnsureMigratedAsync(saveId);
            recorder.Commands.Clear();
            GetHeadToHeadHandler handler = new(recordingStore);

            GetHeadToHeadOpponentsResponse activeResponse = await handler.HandleOpponentsAsync(
                saveId, fixture.SubjectId, fixture.ActiveName, 10);
            activeResponse.Results.ShouldContain(row =>
                row.AthleteId == fixture.ActiveAthleteId
                && row.IsActive
                && row.CurrentLeagueName == fixture.ActiveLeagueName);
            recorder.Commands.ShouldNotBeEmpty();
            recorder.Commands.Count.ShouldBeLessThanOrEqualTo(5);
            recorder.Commands.ShouldContain(command => command.Contains("SeasonMemberships", StringComparison.Ordinal));
            foreach (string command in recorder.Commands)
            {
                command.ShouldNotContain("StageStandings");
                command.ShouldNotContain("SeasonStandings");
                command.ShouldNotContain("Rounds");
            }

            GetHeadToHeadOpponentsResponse poolResponse = await handler.HandleOpponentsAsync(
                saveId, fixture.SubjectId, fixture.PoolName, 10);
            poolResponse.Results.ShouldContain(row =>
                row.AthleteId == fixture.PoolAthleteId
                && !row.IsActive
                && row.CurrentLeagueName == null);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    private static async Task<MembershipFixture> DeleteCareersAndLoadLatestMembershipFixtureAsync(
        SaveStore store,
        Guid saveId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        int seasonId = await context.Seasons
            .AsNoTracking()
            .Where(e => e.SeasonNumber == 1)
            .Select(e => e.Id)
            .SingleAsync().ConfigureAwait(false);
        var active = await context.SeasonMemberships
            .AsNoTracking()
            .Where(e => e.SeasonId == seasonId && e.LeagueId != null)
            .OrderBy(e => e.SaveAthleteId)
            .Select(e => new { e.SaveAthleteId, LeagueId = e.LeagueId!.Value })
            .FirstAsync().ConfigureAwait(false);
        string activeLeagueName = await context.Leagues
            .AsNoTracking()
            .Where(e => e.Id == active.LeagueId)
            .Select(e => e.Name)
            .SingleAsync().ConfigureAwait(false);
        int poolAthleteId = await context.SeasonMemberships
            .AsNoTracking()
            .Where(e => e.SeasonId == seasonId && e.LeagueId == null)
            .OrderBy(e => e.SaveAthleteId)
            .Select(e => e.SaveAthleteId)
            .FirstAsync().ConfigureAwait(false);
        string activeName = await AthleteNameAsync(store, saveId, active.SaveAthleteId).ConfigureAwait(false);
        string poolName = await AthleteNameAsync(store, saveId, poolAthleteId).ConfigureAwait(false);
        int subjectId = await context.SaveAthletes
            .AsNoTracking()
            .Where(e => e.Id != active.SaveAthleteId && e.Id != poolAthleteId)
            .OrderBy(e => e.Id)
            .Select(e => e.Id)
            .FirstAsync().ConfigureAwait(false);

        await context.AthleteCareers.ExecuteDeleteAsync().ConfigureAwait(false);
        return new MembershipFixture(
            subjectId,
            active.SaveAthleteId,
            activeName,
            activeLeagueName,
            poolAthleteId,
            poolName);
    }

    [Fact]
    public async Task HeadToHead_Endpoint_ReturnsValidationAndNotFoundStatuses()
    {
        var (factory, root) = CreateFactory();
        try
        {
            Guid saveId = await SharedSaveTemplates.SeedSeason1CompleteAsync(Path.Combine(root, "saves"));
            using HttpClient client = factory.CreateClient();

            using HttpResponseMessage ok = await client.GetAsync($"/api/saves/{saveId:D}/athletes/1/head-to-head/2");
            ok.StatusCode.ShouldBe(HttpStatusCode.OK);
            HeadToHeadPayload? payload = await ok.Content.ReadFromJsonAsync<HeadToHeadPayload>();
            payload.ShouldNotBeNull();
            payload!.Stage.Meetings.ShouldBe(payload.Stage.AthleteFinishedAhead + payload.Stage.OpponentFinishedAhead);
            payload.Season.Meetings.ShouldBe(payload.Season.AthleteFinishedAhead + payload.Season.OpponentFinishedAhead);

            using HttpResponseMessage lookup = await client.GetAsync(
                $"/api/saves/{saveId:D}/athletes/1/head-to-head/opponents?q={Uri.EscapeDataString(payload.Opponent.Name)}&take=10");
            lookup.StatusCode.ShouldBe(HttpStatusCode.OK);
            OpponentsPayload? opponents = await lookup.Content.ReadFromJsonAsync<OpponentsPayload>();
            opponents.ShouldNotBeNull();
            opponents!.Athlete.AthleteId.ShouldBe(1);
            opponents.Results.ShouldContain(row => row.AthleteId == 2 && row.Name == payload.Opponent.Name);
            opponents.Results.ShouldAllBe(row => row.AthleteId != 1);

            using HttpResponseMessage same = await client.GetAsync($"/api/saves/{saveId:D}/athletes/1/head-to-head/1");
            same.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await same.Content.ReadAsStringAsync()).ShouldContain("cannot be compared");

            (string Url, HttpStatusCode Status)[] cases =
            [
                ($"/api/saves/{saveId:D}/athletes/0/head-to-head/2", HttpStatusCode.BadRequest),
                ($"/api/saves/{saveId:D}/athletes/-1/head-to-head/2", HttpStatusCode.BadRequest),
                ($"/api/saves/{saveId:D}/athletes/1/head-to-head/0", HttpStatusCode.BadRequest),
                ($"/api/saves/{saveId:D}/athletes/1/head-to-head/-2", HttpStatusCode.BadRequest),
                ($"/api/saves/{Guid.NewGuid():D}/athletes/1/head-to-head/2", HttpStatusCode.NotFound),
                ($"/api/saves/{saveId:D}/athletes/999999/head-to-head/1", HttpStatusCode.NotFound),
                ($"/api/saves/{saveId:D}/athletes/1/head-to-head/999999", HttpStatusCode.NotFound),
                ($"/api/saves/{saveId:D}/athletes/0/head-to-head/opponents", HttpStatusCode.BadRequest),
                ($"/api/saves/{saveId:D}/athletes/1/head-to-head/opponents?take=0", HttpStatusCode.BadRequest),
                ($"/api/saves/{Guid.NewGuid():D}/athletes/1/head-to-head/opponents", HttpStatusCode.NotFound),
                ($"/api/saves/{saveId:D}/athletes/999999/head-to-head/opponents", HttpStatusCode.NotFound),
            ];
            foreach ((string url, HttpStatusCode expected) in cases)
            {
                using HttpResponseMessage response = await client.GetAsync(url);
                response.StatusCode.ShouldBe(expected, url);
            }
        }
        finally
        {
            factory.Dispose();
            TestSaveStores.DeleteRoot(root);
        }
    }

    private static async Task AssertNamesAsync(
        SaveStore store,
        Guid saveId,
        GetHeadToHeadResponse response,
        int athleteId,
        int opponentId)
    {
        response.Athlete.ShouldBe(new HeadToHeadAthlete(
            athleteId,
            await AthleteNameAsync(store, saveId, athleteId).ConfigureAwait(false)));
        response.Opponent.ShouldBe(new HeadToHeadAthlete(
            opponentId,
            await AthleteNameAsync(store, saveId, opponentId).ConfigureAwait(false)));
    }

    private static void AssertForwardMatches(
        GetHeadToHeadResponse forward,
        List<StageMeetingRow> expectedStages,
        List<SeasonMeetingRow> expectedSeasons)
    {
        forward.Stage.Meetings.ShouldBe(expectedStages.Count);
        forward.Stage.AthleteFinishedAhead.ShouldBe(expectedStages.Count(row => row.AthleteRank < row.OpponentRank));
        forward.Stage.OpponentFinishedAhead.ShouldBe(expectedStages.Count(row => row.AthleteRank > row.OpponentRank));
        forward.Stage.Meetings.ShouldBe(forward.Stage.AthleteFinishedAhead + forward.Stage.OpponentFinishedAhead);
        forward.Season.Meetings.ShouldBe(expectedSeasons.Count);
        forward.Season.AthleteFinishedAhead.ShouldBe(expectedSeasons.Count(row => row.AthleteRank < row.OpponentRank));
        forward.Season.OpponentFinishedAhead.ShouldBe(expectedSeasons.Count(row => row.AthleteRank > row.OpponentRank));
        forward.Season.Meetings.ShouldBe(forward.Season.AthleteFinishedAhead + forward.Season.OpponentFinishedAhead);

        List<StageMeetingRow> expectedLatest = expectedStages
            .OrderByDescending(row => row.SeasonNumber)
            .ThenByDescending(row => row.StageNumber)
            .ThenByDescending(row => row.LeagueId)
            .Take(10)
            .ToList();
        forward.LatestStageMeetings.Count.ShouldBe(10);
        for (int i = 0; i < expectedLatest.Count; i++)
        {
            HeadToHeadStageMeeting actual = forward.LatestStageMeetings[i];
            StageMeetingRow expected = expectedLatest[i];
            actual.SeasonNumber.ShouldBe(expected.SeasonNumber);
            actual.LeagueId.ShouldBe(expected.LeagueId);
            actual.LeagueName.ShouldBe(expected.LeagueName);
            actual.StageNumber.ShouldBe(expected.StageNumber);
            actual.AthleteRank.ShouldBe(expected.AthleteRank);
            actual.OpponentRank.ShouldBe(expected.OpponentRank);
        }
    }

    private static void AssertMirrored(GetHeadToHeadResponse reverse, GetHeadToHeadResponse forward)
    {
        reverse.Stage.ShouldBe(new HeadToHeadTotals(
            forward.Stage.Meetings,
            forward.Stage.OpponentFinishedAhead,
            forward.Stage.AthleteFinishedAhead));
        reverse.Season.ShouldBe(new HeadToHeadTotals(
            forward.Season.Meetings,
            forward.Season.OpponentFinishedAhead,
            forward.Season.AthleteFinishedAhead));
        reverse.LatestStageMeetings.Count.ShouldBe(forward.LatestStageMeetings.Count);
        for (int i = 0; i < forward.LatestStageMeetings.Count; i++)
        {
            HeadToHeadStageMeeting original = forward.LatestStageMeetings[i];
            HeadToHeadStageMeeting mirrored = reverse.LatestStageMeetings[i];
            mirrored.SeasonNumber.ShouldBe(original.SeasonNumber);
            mirrored.LeagueId.ShouldBe(original.LeagueId);
            mirrored.LeagueName.ShouldBe(original.LeagueName);
            mirrored.StageNumber.ShouldBe(original.StageNumber);
            mirrored.AthleteRank.ShouldBe(original.OpponentRank);
            mirrored.OpponentRank.ShouldBe(original.AthleteRank);
        }
    }

    private static async Task<(int AthleteId, int OpponentId)> FirstSharedPairAsync(
        SaveStore store,
        Guid saveId,
        int seasonNumber)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        int seasonId = await context.Seasons
            .AsNoTracking()
            .Where(e => e.SeasonNumber == seasonNumber)
            .Select(e => e.Id)
            .SingleAsync().ConfigureAwait(false);
        List<StageGroup> rows = await context.StageStandings
            .AsNoTracking()
            .Where(e => e.SeasonId == seasonId && e.StageNumber == 1)
            .OrderBy(e => e.LeagueId)
            .ThenBy(e => e.SaveAthleteId)
            .Select(e => new StageGroup(e.LeagueId, e.SaveAthleteId))
            .ToListAsync().ConfigureAwait(false);
        int leagueId = rows[0].LeagueId;
        List<int> athletes = rows.Where(row => row.LeagueId == leagueId).Select(row => row.SaveAthleteId).Take(2).ToList();
        return (athletes[0], athletes[1]);
    }

    private static async Task<(int LeagueId, int AthleteId, int OpponentId)> FirstSharedUnfinishedPairAsync(
        SaveStore store,
        Guid saveId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        int seasonId = await context.Seasons
            .AsNoTracking()
            .Where(e => e.SeasonNumber == 2 && !e.IsComplete)
            .Select(e => e.Id)
            .SingleAsync().ConfigureAwait(false);
        List<StageGroup> rows = await context.SeasonMemberships
            .AsNoTracking()
            .Where(e => e.SeasonId == seasonId && e.LeagueId != null)
            .OrderBy(e => e.LeagueId)
            .ThenBy(e => e.SaveAthleteId)
            .Select(e => new StageGroup(e.LeagueId!.Value, e.SaveAthleteId))
            .ToListAsync().ConfigureAwait(false);
        IGrouping<int, StageGroup> group = rows.GroupBy(row => row.LeagueId).First(g => g.Count() >= 2);
        List<int> athletes = group.Select(row => row.SaveAthleteId).Take(2).ToList();
        return (group.Key, athletes[0], athletes[1]);
    }

    private static async Task<(int AthleteId, int OpponentId)> DifferentLeaguePairAsync(SaveStore store, Guid saveId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        int seasonId = await context.Seasons
            .AsNoTracking()
            .Where(s => s.SeasonNumber == 1)
            .Select(s => s.Id)
            .SingleAsync().ConfigureAwait(false);
        List<StageGroup> rows = await context.StageStandings
            .AsNoTracking()
            .Where(e => e.SeasonId == seasonId && e.StageNumber == 1)
            .OrderBy(e => e.LeagueId)
            .ThenBy(e => e.SaveAthleteId)
            .Select(e => new StageGroup(e.LeagueId, e.SaveAthleteId))
            .ToListAsync().ConfigureAwait(false);
        int firstLeague = rows[0].LeagueId;
        StageGroup other = rows.First(row => row.LeagueId != firstLeague);
        return (rows[0].SaveAthleteId, other.SaveAthleteId);
    }

    private static async Task<int> FirstLeagueIdAsync(SaveStore store, Guid saveId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        return await context.Leagues
            .AsNoTracking()
            .OrderBy(e => e.Id)
            .Select(e => e.Id)
            .FirstAsync().ConfigureAwait(false);
    }

    private static async Task<(int AthleteId, int OpponentId)> FirstLeagueStagePairAsync(
        SaveStore store,
        Guid saveId,
        int leagueId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        List<int> athletes = await context.StageStandings
            .AsNoTracking()
            .Where(e => e.LeagueId == leagueId && e.StageNumber == 1)
            .OrderBy(e => e.SaveAthleteId)
            .Select(e => e.SaveAthleteId)
            .Take(2)
            .ToListAsync().ConfigureAwait(false);
        return (athletes[0], athletes[1]);
    }

    private static async Task<List<StageMeetingRow>> LoadSharedStagesAsync(
        SaveStore store,
        Guid saveId,
        int athleteId,
        int opponentId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        List<StageStandingEntity> mine = await context.StageStandings
            .AsNoTracking()
            .Where(e => e.SaveAthleteId == athleteId)
            .ToListAsync().ConfigureAwait(false);
        List<StageStandingEntity> theirs = await context.StageStandings
            .AsNoTracking()
            .Where(e => e.SaveAthleteId == opponentId)
            .ToListAsync().ConfigureAwait(false);
        Dictionary<(int SeasonId, int LeagueId, int StageNumber), int> opponentRanks = theirs
            .ToDictionary(e => (e.SeasonId, e.LeagueId, e.StageNumber), e => e.StageRank);
        Dictionary<int, int> seasonNumbers = await context.Seasons
            .AsNoTracking()
            .ToDictionaryAsync(e => e.Id, e => e.SeasonNumber).ConfigureAwait(false);
        Dictionary<int, string> leagues = await context.Leagues
            .AsNoTracking()
            .ToDictionaryAsync(e => e.Id, e => e.Name).ConfigureAwait(false);
        List<StageMeetingRow> rows = [];
        foreach (StageStandingEntity row in mine)
        {
            if (opponentRanks.TryGetValue((row.SeasonId, row.LeagueId, row.StageNumber), out int opponentRank))
            {
                rows.Add(new StageMeetingRow(
                    seasonNumbers[row.SeasonId],
                    row.LeagueId,
                    leagues[row.LeagueId],
                    row.StageNumber,
                    row.StageRank,
                    opponentRank));
            }
        }

        return rows;
    }

    private static async Task<List<SeasonMeetingRow>> LoadSharedSeasonsAsync(
        SaveStore store,
        Guid saveId,
        int athleteId,
        int opponentId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        List<SeasonStandingEntity> mine = await context.SeasonStandings
            .AsNoTracking()
            .Where(e => e.SaveAthleteId == athleteId)
            .ToListAsync().ConfigureAwait(false);
        List<SeasonStandingEntity> theirs = await context.SeasonStandings
            .AsNoTracking()
            .Where(e => e.SaveAthleteId == opponentId)
            .ToListAsync().ConfigureAwait(false);
        Dictionary<(int SeasonId, int LeagueId), int> opponentRanks = theirs
            .ToDictionary(e => (e.SeasonId, e.LeagueId), e => e.SeasonRank);
        List<SeasonMeetingRow> rows = [];
        foreach (SeasonStandingEntity row in mine)
        {
            if (opponentRanks.TryGetValue((row.SeasonId, row.LeagueId), out int opponentRank))
            {
                rows.Add(new SeasonMeetingRow(row.SeasonRank, opponentRank));
            }
        }

        return rows;
    }

    private static async Task<string> AthleteNameAsync(SaveStore store, Guid saveId, int athleteId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        return await context.SaveAthletes
            .AsNoTracking()
            .Where(e => e.Id == athleteId)
            .Select(e => e.Name)
            .SingleAsync().ConfigureAwait(false);
    }

    private static SaveStore CreateRecordingStore(string root, RecordingSaveCommandInterceptor recorder)
    {
        IOptions<SaveStorageOptions> options = Options.Create(new SaveStorageOptions { SavesRoot = root });
        TestHostEnvironment environment = new(root);
        SaveDbContextFactory factory = new(recorder);
        return new SaveStore(options, environment, factory, TimeProvider.System, NullLogger<SaveStore>.Instance);
    }

    private static (WebApplicationFactory<Program> Factory, string Root) CreateFactory()
    {
        string root = Path.Combine(Path.GetTempPath(), "mtgsolosports-h2h-api-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Configure<SaveStorageOptions>(o => o.SavesRoot = Path.Combine(root, "saves"));
                services.Configure<MtgSoloSports.Persistence.Catalog.CatalogStorageOptions>(o => o.CatalogPath = Path.Combine(root, "catalog.db"));
            }));
        return (factory, root);
    }

    private sealed record MembershipFixture(
        int SubjectId,
        int ActiveAthleteId,
        string ActiveName,
        string ActiveLeagueName,
        int PoolAthleteId,
        string PoolName);

    private sealed record StageGroup(int LeagueId, int SaveAthleteId);

    private sealed record StageMeetingRow(
        int SeasonNumber,
        int LeagueId,
        string LeagueName,
        int StageNumber,
        int AthleteRank,
        int OpponentRank);

    private sealed record SeasonMeetingRow(int AthleteRank, int OpponentRank);

    private sealed record HeadToHeadPayload(
        Guid SaveId,
        int AthleteId,
        int OpponentId,
        HeadToHeadAthletePayload Athlete,
        HeadToHeadAthletePayload Opponent,
        HeadToHeadTotalsPayload Stage,
        HeadToHeadTotalsPayload Season,
        IReadOnlyList<HeadToHeadStageMeetingPayload> LatestStageMeetings);

    private sealed record HeadToHeadAthletePayload(int AthleteId, string Name);

    private sealed record HeadToHeadTotalsPayload(
        int Meetings,
        int AthleteFinishedAhead,
        int OpponentFinishedAhead);

    private sealed record HeadToHeadStageMeetingPayload(
        int SeasonNumber,
        int LeagueId,
        string LeagueName,
        int StageNumber,
        int AthleteRank,
        int OpponentRank);

    private sealed record OpponentsPayload(
        Guid SaveId,
        int AthleteId,
        HeadToHeadAthletePayload Athlete,
        IReadOnlyList<OpponentPayload> Results);

    private sealed record OpponentPayload(
        int AthleteId,
        string Name,
        string SportingColorName,
        bool IsActive,
        string? CurrentLeagueName);

    private sealed class RecordingSaveCommandInterceptor : SaveSqliteConnectionInterceptor, IDbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        InterceptionResult<DbCommand> IDbCommandInterceptor.CommandCreating(CommandCorrelatedEventData eventData, InterceptionResult<DbCommand> result) => result;

        DbCommand IDbCommandInterceptor.CommandCreated(CommandEndEventData eventData, DbCommand result) => result;

        DbCommand IDbCommandInterceptor.CommandInitialized(CommandEndEventData eventData, DbCommand result) => result;

        void IDbCommandInterceptor.CommandCanceled(DbCommand command, CommandEndEventData eventData)
        {
        }

        Task IDbCommandInterceptor.CommandCanceledAsync(DbCommand command, CommandEndEventData eventData, CancellationToken cancellationToken) => Task.CompletedTask;

        void IDbCommandInterceptor.CommandFailed(DbCommand command, CommandErrorEventData eventData)
        {
        }

        Task IDbCommandInterceptor.CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken) => Task.CompletedTask;

        InterceptionResult IDbCommandInterceptor.DataReaderClosing(DbCommand command, DataReaderClosingEventData eventData, InterceptionResult result) => result;

        ValueTask<InterceptionResult> IDbCommandInterceptor.DataReaderClosingAsync(DbCommand command, DataReaderClosingEventData eventData, InterceptionResult result) => ValueTask.FromResult(result);

        InterceptionResult IDbCommandInterceptor.DataReaderDisposing(DbCommand command, DataReaderDisposingEventData eventData, InterceptionResult result) => result;

        int IDbCommandInterceptor.NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result) => result;

        ValueTask<int> IDbCommandInterceptor.NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken) => ValueTask.FromResult(result);

        InterceptionResult<int> IDbCommandInterceptor.NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            Record(command);
            return result;
        }

        ValueTask<InterceptionResult<int>> IDbCommandInterceptor.NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        DbDataReader IDbCommandInterceptor.ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result) => result;

        ValueTask<DbDataReader> IDbCommandInterceptor.ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken) => ValueTask.FromResult(result);

        InterceptionResult<DbDataReader> IDbCommandInterceptor.ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Record(command);
            return result;
        }

        ValueTask<InterceptionResult<DbDataReader>> IDbCommandInterceptor.ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        object? IDbCommandInterceptor.ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result) => result;

        ValueTask<object?> IDbCommandInterceptor.ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken) => ValueTask.FromResult(result);

        InterceptionResult<object> IDbCommandInterceptor.ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
        {
            Record(command);
            return result;
        }

        ValueTask<InterceptionResult<object>> IDbCommandInterceptor.ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        private void Record(DbCommand command) => Commands.Add(command.CommandText);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public TestHostEnvironment(string contentRoot)
        {
            ContentRootPath = contentRoot;
        }

        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "MtgSoloSports.Tests";

        public string ContentRootPath { get; set; }

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
