using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MtgSoloSports.Features.Athletes.GetProfile;
using MtgSoloSports.Features.Athletes.Projections;
using MtgSoloSports.Features.Simulation.CompleteStage;
using MtgSoloSports.Features.Simulation.CompleteStageForAllLeagues;
using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.Tests.Features.Universe;
using Shouldly;
using Xunit;

namespace MtgSoloSports.Tests.Features.Diagnostics;

/// <summary>
/// Proves the batched projection refresh writes rows consistent with the
/// normalized standings: career totals match the sums of the athlete's stage
/// standings and the profile query serves them without payload scans.
/// </summary>
public sealed class ProjectionBatchEquivalenceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SecondSeasonStage_MatchesFullRebuild(bool missingHistoricalSummary)
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1PlusCupsAsync("mtgsolosports-projection-oracle-");
        try
        {
            using SaveDbContext context = store.OpenDbContext(saveId);
            int currentSeason = await context.Seasons.Where(e => e.SeasonNumber == 2).Select(e => e.Id).SingleAsync();
            var athlete = await context.SeasonMemberships
                .Where(e => e.SeasonId == currentSeason && e.LeagueId != null
                    && context.AthleteSeasonSummaries.Any(s => s.SaveAthleteId == e.SaveAthleteId
                        && s.SeasonId != currentSeason && s.WasActive))
                .OrderBy(e => e.SaveAthleteId)
                .Select(e => new { e.SaveAthleteId, LeagueId = e.LeagueId!.Value })
                .FirstAsync();
            if (missingHistoricalSummary)
            {
                (await context.AthleteSeasonSummaries
                    .Where(e => e.SaveAthleteId == athlete.SaveAthleteId && e.SeasonId != currentSeason)
                    .ExecuteDeleteAsync()).ShouldBe(1);
            }

            await new CompleteStageHandler(store).HandleAsync(saveId, athlete.LeagueId);

            string refreshed = await ReadProjectionAsync(context, athlete.SaveAthleteId);
            (await context.AthleteSeasonSummaries.CountAsync(e => e.SaveAthleteId == athlete.SaveAthleteId)).ShouldBe(2);
            var rules = RulesSnapshotCodec.Decode(await context.RulesSnapshots.Select(e => e.RulesJson).SingleAsync());
            await AthleteProjectionUpdater.RebuildAthleteAsync(context, athlete.SaveAthleteId, rules, CancellationToken.None);
            await context.SaveChangesAsync();
            (await ReadProjectionAsync(context, athlete.SaveAthleteId)).ShouldBe(refreshed);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    private static async Task<string> ReadProjectionAsync(SaveDbContext context, int athleteId)
    {
        AthleteCareerEntity career = await context.AthleteCareers.AsNoTracking()
            .SingleAsync(e => e.SaveAthleteId == athleteId).ConfigureAwait(false);
        List<AthleteSeasonSummaryEntity> seasons = await context.AthleteSeasonSummaries.AsNoTracking()
            .Where(e => e.SaveAthleteId == athleteId)
            .OrderBy(e => e.SeasonNumber)
            .ToListAsync().ConfigureAwait(false);
        return JsonSerializer.Serialize(new { career, seasons });
    }

    [Fact]
    public async Task BatchedRefresh_CareerMatchesStageSums()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync(
                "Batch Equivalence", 4242UL, 8484UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;

            CompleteStageForAllLeaguesHandler bulk = new(store);
            await bulk.HandleAsync(saveId);
            await bulk.HandleAsync(saveId);

            GetAthleteProfileHandler profiles = new(store);
            using SaveDbContext context = store.OpenDbContext(saveId);
            List<int> athleteIds = await context.SeasonMemberships
                .AsNoTracking()
                .Where(e => e.LeagueId != null)
                .Select(e => e.SaveAthleteId)
                .Distinct()
                .Take(8)
                .ToListAsync();

            foreach (int athleteId in athleteIds)
            {
                GetAthleteProfileResponse profile = await profiles.HandleAsync(saveId, athleteId);
                List<StageStandingEntity> rows = await context.StageStandings
                    .AsNoTracking()
                    .Where(e => e.SaveAthleteId == athleteId)
                    .ToListAsync();
                int expectedRoundWins = rows.Sum(e => e.RoundWins);
                int expectedEarned = rows.Sum(e => e.EarnedBonusThousandths);
                profile.Career.RoundWins.ShouldBe(expectedRoundWins);
                profile.Career.LifetimeEarnedBonusThousandths.ShouldBe(expectedEarned);
                profile.Career.SeasonsActive.ShouldBeGreaterThan(0);
            }
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    private static (SaveStore Store, string Root) CreateStore()
    {
        string root = Path.Combine(Path.GetTempPath(), "mtgsolosports-batch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        IOptions<SaveStorageOptions> options = Options.Create(new SaveStorageOptions { SavesRoot = root });
        TestHostEnvironment environment = new(root);
        SaveSqliteConnectionInterceptor interceptor = new();
        SaveDbContextFactory factory = new(interceptor);
        SaveStore store = new(options, environment, factory, TimeProvider.System, NullLogger<SaveStore>.Instance);
        return (store, root);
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
