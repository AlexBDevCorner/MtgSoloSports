using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MtgSoloSports.Features.Cups.SelectTypeCupTeams;
using MtgSoloSports.Features.Cups.TypeCupEligibility;
using MtgSoloSports.Features.Seasons.AdvanceToNextEvent;
using MtgSoloSports.Features.Seasons.SeasonLifecycle;
using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.SimulationKernel.Careers;
using MtgSoloSports.SimulationKernel.Cups;
using MtgSoloSports.SimulationKernel.FixedPoint;
using MtgSoloSports.SimulationKernel.Leagues;
using MtgSoloSports.SimulationKernel.Rules;
using MtgSoloSports.SimulationKernel.Scoring;
using MtgSoloSports.Tests.Features.Universe;
using Shouldly;
using Xunit;

#pragma warning disable MA0004 // Test methods must omit ConfigureAwait per xUnit1030; helpers stay plain for consistency.

namespace MtgSoloSports.Tests.Features.Cups;

/// <summary>
/// MSS-159: common-pool athletes become Type Cup candidates from a persisted,
/// forward-only source-season boundary. New saves include Pool from their first
/// Type Cup; initialized saves keep the currently started source season and
/// adopt the policy at the first subsequently started even season. Pool scores
/// zero league performance/form but keeps historical bonus, Chaos form and
/// career prestige, and the boundary survives retry, restart, export/import and
/// checkpoint restore. Concurrent selection converges on one allocation.
/// </summary>
public sealed class TypeCupPoolEligibilityTests
{
    [Fact]
    public async Task NewSave_IncludesPoolFromFirstTypeCup()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-pool-new-");
        try
        {
            TypeCupPoolEligibilityActivationEntity activation = await EnsureAsync(store, saveId);
            activation.EffectiveFromSeasonNumber.ShouldBe(1);
            activation.EligibilityVersion.ShouldBe(TypeCupPoolEligibilityLifecycle.EligibilityVersion);

            TypeCupPoolEligibilityLifecycle.IncludesPool(activation, 1).ShouldBeTrue();
            TypeCupPoolEligibilityLifecycle.IncludesPool(activation, 2).ShouldBeTrue();
            TypeCupPoolEligibilityLifecycle.IncludesPool(activation, 4).ShouldBeTrue();

            TypeCupPoolEligibilityActivationEntity second = await EnsureAsync(store, saveId);
            second.EffectiveFromSeasonNumber.ShouldBe(1);
            using SaveDbContext verify = store.OpenDbContext(saveId);
            (await verify.TypeCupPoolEligibilityActivations.CountAsync()).ShouldBe(1);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(18, 20)]
    [InlineData(19, 20)]
    [InlineData(20, 22)]
    [InlineData(21, 22)]
    [InlineData(22, 24)]
    public async Task InitializedSave_BackfillsToFirstEvenSeasonAfterCurrent(int currentSeason, int expected)
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-pool-boundary-");
        try
        {
            await RemoveActivationAsync(store, saveId, currentSeason);

            TypeCupPoolEligibilityActivationEntity activation = await EnsureAsync(store, saveId);
            activation.EffectiveFromSeasonNumber.ShouldBe(expected);
            TypeCupPoolEligibilityLifecycle.IncludesPool(activation, expected - 1).ShouldBeFalse();
            TypeCupPoolEligibilityLifecycle.IncludesPool(activation, expected).ShouldBeTrue();
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task PreparedUnstartedSuccessor_CountsAsFutureSeason()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-pool-pending-");
        try
        {
            using (SaveDbContext context = store.OpenDbContext(saveId))
            {
                context.Seasons.Add(new SeasonEntity { SeasonNumber = 20, HasSuperleague = true, IsComplete = false });
                await context.SaveChangesAsync();
            }

            // Current started season is 19; the prepared successor 20 is the
            // first future even source and must adopt the new policy.
            await RemoveActivationAsync(store, saveId, 19);

            TypeCupPoolEligibilityActivationEntity activation = await EnsureAsync(store, saveId);
            activation.EffectiveFromSeasonNumber.ShouldBe(20);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Boundary_SurvivesRestartRetryExportImportAndCheckpointRestore()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason1CompleteAsync("mtgsolosports-pool-roundtrip-");
        string importRoot = Path.Combine(Path.GetTempPath(), "mtgsolosports-pool-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(importRoot);
        try
        {
            await RemoveActivationAsync(store, saveId, 20);
            TypeCupPoolEligibilityActivationEntity before = await EnsureAsync(store, saveId);
            before.EffectiveFromSeasonNumber.ShouldBe(22);

            // Retry never moves the persisted boundary.
            (await EnsureAsync(store, saveId)).EffectiveFromSeasonNumber.ShouldBe(22);

            SaveStore.ExportRecord exported = await store.ExportAsync(saveId);
            SaveStore importStore = TestSaveStores.CreateStoreForRoot(importRoot);
            await importStore.ImportAsync(exported.ZipBytes, overwrite: false);
            (await EnsureAsync(importStore, saveId)).EffectiveFromSeasonNumber.ShouldBe(22);

            SaveStore.CheckpointRecord checkpoint = await store.CreateCheckpointAsync(saveId, "mss159-pool");
            using (SaveDbContext context = store.OpenDbContext(saveId))
            {
                TypeCupPoolEligibilityActivationEntity activation = await context.TypeCupPoolEligibilityActivations.SingleAsync();
                activation.EffectiveFromSeasonNumber = 9999;
                await context.SaveChangesAsync();
            }

            await store.RestoreCheckpointAsync(saveId, checkpoint.CheckpointId);
            TypeCupPoolEligibilityActivationEntity restored = await EnsureAsync(store, saveId);
            restored.EffectiveFromSeasonNumber.ShouldBe(22);
            restored.EligibilityVersion.ShouldBe(TypeCupPoolEligibilityLifecycle.EligibilityVersion);
        }
        finally
        {
            TestSaveStores.DeleteRoot(importRoot);
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task ConcurrentSelection_ConvergesOnOnePersistedAllocation()
    {
        var (store, root) = TestSaveStores.CreateStore("mtgsolosports-pool-concurrent-");
        try
        {
            Guid saveId = await CreatePoolFixtureAsync(store, "Type Cup Pool Concurrent", 5151UL, 6161UL);

            SelectTypeCupTeamsHandler first = new(store);
            SelectTypeCupTeamsHandler second = new(store);
            Task<SelectTypeCupTeamsResponse?> one = TrySelectAsync(first, saveId);
            Task<SelectTypeCupTeamsResponse?> two = TrySelectAsync(second, saveId);
            SelectTypeCupTeamsResponse?[] results = await Task.WhenAll(one, two);

            results.Count(r => r is not null).ShouldBe(1);
            SelectTypeCupTeamsResponse winner = results.Single(r => r is not null)!;
            winner.TotalSelected.ShouldBe(12);

            using SaveDbContext context = store.OpenDbContext(saveId);
            SeasonEntity source = await context.Seasons.AsNoTracking().SingleAsync(e => e.SeasonNumber == 2);
            List<TypeCupSelectionEntity> selections = await context.TypeCupSelections.AsNoTracking()
                .Where(e => e.SourceSeasonId == source.Id).ToListAsync();
            selections.Count.ShouldBe(12);
            selections.Select(e => e.SaveAthleteId).Distinct().Count().ShouldBe(12);
            (await context.CupSelectionReports.CountAsync(e => e.SourceSeasonId == source.Id)).ShouldBe(1);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task DirectAndLifecycleSelection_AgreeOnPoolRosterAndRng()
    {
        var (store, root, saveId) = await SharedSaveTemplates.ForkSeason2CompleteAsync("mtgsolosports-pool-lifecycle-");
        try
        {
            await SetActivationAsync(store, saveId, effectiveFrom: 2);
            await PostseasonTestSaves.DrainToActionAsync(store, saveId, SeasonLifecycleActions.SelectTypeCup);
            var (directStore, directRoot, directId) = await TestSaveStores.ForkAsync(store, saveId, "mtgsolosports-pool-direct-");
            try
            {
                (long rngState, long rngStream) = await ReadRngAsync(store, saveId);

                SelectTypeCupTeamsResponse direct = await new SelectTypeCupTeamsHandler(directStore)
                    .HandleAsync(directId, sourceSeasonNumber: 2);
                await new AdvanceToNextEventHandler(store).HandleAsync(saveId);

                using SaveDbContext directContext = directStore.OpenDbContext(directId);
                using SaveDbContext lifecycleContext = store.OpenDbContext(saveId);
                SeasonEntity directSeason = await directContext.Seasons.AsNoTracking().SingleAsync(e => e.SeasonNumber == 2);
                SeasonEntity lifecycleSeason = await lifecycleContext.Seasons.AsNoTracking().SingleAsync(e => e.SeasonNumber == 2);
                List<TypeCupSelectionEntity> directRows = await directContext.TypeCupSelections.AsNoTracking()
                    .Where(e => e.SourceSeasonId == directSeason.Id).OrderBy(e => e.Id).ToListAsync();
                List<TypeCupSelectionEntity> lifecycleRows = await lifecycleContext.TypeCupSelections.AsNoTracking()
                    .Where(e => e.SourceSeasonId == lifecycleSeason.Id).OrderBy(e => e.Id).ToListAsync();
                directRows.Count.ShouldBe(direct.TotalSelected);
                directRows.Count.ShouldBe(lifecycleRows.Count);
                directRows.Select(SelectionKey).ShouldBe(lifecycleRows.Select(SelectionKey).ToList());

                string directReport = await directContext.CupSelectionReports.AsNoTracking()
                    .Where(e => e.SourceSeasonId == directSeason.Id).Select(e => e.PayloadJson).SingleAsync();
                string lifecycleReport = await lifecycleContext.CupSelectionReports.AsNoTracking()
                    .Where(e => e.SourceSeasonId == lifecycleSeason.Id).Select(e => e.PayloadJson).SingleAsync();
                directReport.ShouldBe(lifecycleReport);

                (long directState, long directStream) = await ReadRngAsync(directStore, directId);
                (long lifecycleState, long lifecycleStream) = await ReadRngAsync(store, saveId);
                directState.ShouldBe(lifecycleState);
                directStream.ShouldBe(lifecycleStream);
                directState.ShouldBe(rngState);
                directStream.ShouldBe(rngStream);
            }
            finally
            {
                TestSaveStores.DeleteRoot(directRoot);
            }
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    private static (int, string, int, int, int, int, int, int, int, int, int, int, int, int, int, int, int) SelectionKey(TypeCupSelectionEntity row) => (
        row.SourceSeasonId, row.CreatureType, row.SaveAthleteId, row.SelectionRank, row.TypeRank,
        row.FinalRatingThousandths, row.BonusNormThousandths, row.PerformanceNormThousandths,
        row.FormNormThousandths, row.ChaosNormThousandths, row.PrestigeNormThousandths,
        row.BonusRawThousandths, row.PerformanceRawThousandths, row.FormRaw, row.ChaosRaw,
        row.PrestigeRaw, row.RulesVersion);

    [Fact]
    public void PoolCandidate_KeepsHistoricalBonusChaosAndPrestige_ButZeroLeaguePerformanceAndForm()
    {
        RulesV1 rules = RulesV1.CreateDefault();
        var pool = new SaveAthleteEntity
        {
            Id = 7,
            Name = "Pool Veteran",
            CreatureTypesJson = JsonSerializer.Serialize(new[] { "Human" }),
        };
        var inputs = new SelectTypeCupTeamsHandler.SelectionInputs(
            [pool],
            new Dictionary<int, int> { [3] = 3, [4] = 4 },
            [
                new StageStandingEntity
                {
                    SeasonId = 3,
                    SaveAthleteId = 7,
                    StageNumber = 32,
                    ChampionshipPointsThousandths = 999,
                    EarnedBonusThousandths = 5000,
                },
            ],
            new Dictionary<int, int>(),
            4,
            4,
            new Dictionary<int, int>(),
            new Dictionary<int, int>(),
            new Dictionary<int, string>());
        var career = new Dictionary<int, CareerPerformanceScorer.AthleteCareerScore>
        {
            [7] = new(123, 0, 123, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1),
        };
        var chaos = new Dictionary<int, int> { [7] = 30 };

        TypeCupAllocation.CandidateRaw candidate = SelectTypeCupTeamsHandler
            .BuildCandidates(inputs, rules, career, chaos)
            .Single();

        int expectedBonus = BonusCalculator.EffectiveBonus(
            [new BonusContribution(3, 32, Bonus.FromThousandths(5000))],
            currentSeason: 5,
            currentStage: 1,
            rules).Thousandths;
        candidate.BonusRawThousandths.ShouldBe(expectedBonus);
        candidate.BonusRawThousandths.ShouldBeGreaterThan(0);
        candidate.PerformanceRawThousandths.ShouldBe(0);
        candidate.FormRaw.ShouldBe(0);
        candidate.ChaosRaw.ShouldBe(30);
        candidate.PrestigeRaw.ShouldBe(123);
    }

    [Fact]
    public void ActiveLeagueCandidateMissingStanding_StillFailsFast()
    {
        RulesV1 rules = RulesV1.CreateDefault();
        Should.Throw<InvalidOperationException>(() => CupSelectionMetrics.Build(
            unadjustedPerformanceThousandths: null,
            athleteStages: [],
            sourceSeasonNumber: 4,
            level: LeagueLevel.Feeder1,
            rules));
    }

    private static async Task SetActivationAsync(SaveStore store, Guid saveId, int effectiveFrom)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        List<TypeCupPoolEligibilityActivationEntity> rows = await context.TypeCupPoolEligibilityActivations.ToListAsync();
        context.TypeCupPoolEligibilityActivations.RemoveRange(rows);
        context.TypeCupPoolEligibilityActivations.Add(new TypeCupPoolEligibilityActivationEntity
        {
            Id = TypeCupPoolEligibilityLifecycle.ActivationId,
            EffectiveFromSeasonNumber = effectiveFrom,
            EligibilityVersion = TypeCupPoolEligibilityLifecycle.EligibilityVersion,
        });
        await context.SaveChangesAsync();
        store.InvalidateMigrationVerified(saveId);
    }

    private static async Task<(long State, long Stream)> ReadRngAsync(SaveStore store, Guid saveId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        RngStateEntity rng = await context.RngStates.AsNoTracking().SingleAsync(e => e.Id == 1);
        return (rng.State, rng.Stream);
    }

    private static async Task<TypeCupPoolEligibilityActivationEntity> EnsureAsync(SaveStore store, Guid saveId)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        return await TypeCupPoolEligibilityLifecycle.EnsureActivationAsync(context, CancellationToken.None);
    }

    private static async Task RemoveActivationAsync(SaveStore store, Guid saveId, int currentSeason)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        List<TypeCupPoolEligibilityActivationEntity> rows = await context.TypeCupPoolEligibilityActivations.ToListAsync();
        context.TypeCupPoolEligibilityActivations.RemoveRange(rows);
        SaveMetadataEntity metadata = await context.SaveMetadata.SingleAsync(e => e.Id == 1);
        metadata.CurrentSeason = currentSeason;
        await context.SaveChangesAsync();
        store.InvalidateMigrationVerified(saveId);
    }

    private static async Task<SelectTypeCupTeamsResponse?> TrySelectAsync(
        SelectTypeCupTeamsHandler handler, Guid saveId)
    {
        try
        {
            return await handler.HandleAsync(saveId, sourceSeasonNumber: 2);
        }
        catch (SelectTypeCupTeamsConflictException)
        {
            return null;
        }
    }

    private static async Task<Guid> CreatePoolFixtureAsync(
        SaveStore store, string name, ulong seed, ulong stream)
    {
        SaveStore.CreationRecord created = await store.CreateAsync(
            name, seed, stream, UniverseTestCatalog.Build());
        Guid saveId = created.Detail.SaveId;
        List<int> activeIds = await TakeAthletesAsync(store, saveId, 8);
        List<int> poolIds = await TakeAthletesAsync(store, saveId, 5, skip: 8);
        await SetTypesAsync(store, saveId, activeIds[..3], ["Human"]);
        await SetTypesAsync(store, saveId, activeIds[3..8], ["Wizard"]);
        await SetTypesAsync(store, saveId, poolIds[..1], ["Human"]);
        await SetTypesAsync(store, saveId, poolIds[1..5], ["PoolOnly"]);
        await CreateEvenSeasonAsync(store, saveId, activeIds, poolIds);
        return saveId;
    }

    private static async Task<List<int>> TakeAthletesAsync(SaveStore store, Guid saveId, int count, int skip = 0)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        return await context.SaveAthletes
            .AsNoTracking()
            .OrderBy(e => e.Id)
            .Skip(skip)
            .Take(count)
            .Select(e => e.Id)
            .ToListAsync();
    }

    private static async Task SetTypesAsync(SaveStore store, Guid saveId, List<int> ids, string[] types)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        List<SaveAthleteEntity> athletes = await context.SaveAthletes
            .Where(e => ids.Contains(e.Id))
            .ToListAsync();
        athletes.Count.ShouldBe(ids.Count);
        string json = JsonSerializer.Serialize(types);
        foreach (SaveAthleteEntity athlete in athletes)
        {
            athlete.CreatureTypesJson = json;
        }

        await context.SaveChangesAsync();
    }

    private static async Task CreateEvenSeasonAsync(
        SaveStore store, Guid saveId, List<int> activeIds, List<int> poolIds)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        var season = new SeasonEntity { SeasonNumber = 2, HasSuperleague = false, IsComplete = true };
        context.Seasons.Add(season);
        await context.SaveChangesAsync();
        var league = new LeagueEntity
        {
            SeasonId = season.Id,
            SportingColor = 0,
            Kind = (int)LeagueKind.Feeder,
            Name = "White League",
        };
        context.Leagues.Add(league);
        await context.SaveChangesAsync();
        AddMemberships(context, season.Id, league.Id, activeIds, poolIds);
        await context.SaveChangesAsync();
        AddZeroStandings(context, season.Id, league.Id, activeIds);
        await context.SaveChangesAsync();
        AddZeroFinalWindow(context, season.Id, league.Id, activeIds);
        await context.SaveChangesAsync();
    }

    private static void AddMemberships(
        SaveDbContext context, int seasonId, int leagueId, List<int> activeIds, List<int> poolIds)
    {
        foreach (int id in activeIds)
        {
            context.SeasonMemberships.Add(new SeasonMembershipEntity
            {
                SeasonId = seasonId,
                LeagueId = leagueId,
                SaveAthleteId = id,
                SportingColor = 0,
                DrawIndex = 0,
            });
        }

        foreach (int id in poolIds)
        {
            context.SeasonMemberships.Add(new SeasonMembershipEntity
            {
                SeasonId = seasonId,
                LeagueId = null,
                SaveAthleteId = id,
                SportingColor = 0,
                DrawIndex = 0,
            });
        }
    }

    private static void AddZeroStandings(
        SaveDbContext context, int seasonId, int leagueId, List<int> activeIds)
    {
        for (int i = 0; i < activeIds.Count; i++)
        {
            context.SeasonStandings.Add(new SeasonStandingEntity
            {
                SeasonId = seasonId,
                LeagueId = leagueId,
                SaveAthleteId = activeIds[i],
                SeasonRank = i + 1,
                TotalChampionshipPointsThousandths = 0,
                TotalStageScoreThousandths = 0,
                TotalBaseScoreThousandths = 0,
                StageWins = 0,
                RoundWins = 0,
                StagePlaceCountsJson = "[]",
                RoundPlaceCountsJson = "[]",
                IsChampion = i == 0,
            });
        }
    }

    private static void AddZeroFinalWindow(
        SaveDbContext context, int seasonId, int leagueId, List<int> activeIds)
    {
        foreach (int id in activeIds)
        {
            for (int stage = 23; stage <= 32; stage++)
            {
                context.StageStandings.Add(new StageStandingEntity
                {
                    SeasonId = seasonId,
                    LeagueId = leagueId,
                    StageId = stage,
                    StageNumber = stage,
                    SaveAthleteId = id,
                    StageRank = 10,
                    StageScoreThousandths = 0,
                    BaseScoreThousandths = 0,
                    ChampionshipPointsThousandths = 0,
                    RoundWins = 0,
                    RoundPlaceCountsJson = "[]",
                    EarnedBonusThousandths = 0,
                });
            }
        }
    }
}
