using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MtgSoloSports.Features.Cups.GetTypeCupSelection;
using MtgSoloSports.Features.Cups.GetTypeCupSelectionReport;
using MtgSoloSports.Features.Cups.SelectTypeCupTeams;
using MtgSoloSports.Features.Cups.TypeCupEligibility;
using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.SimulationKernel.FixedPoint;
using MtgSoloSports.Tests.Features.Universe;
using Shouldly;
using Xunit;

namespace MtgSoloSports.Tests.Features.Cups;

public sealed class TypeCupSelectionApiTests
{
    [Fact]
    public async Task Select_EvenSeason_IncludesPoolAndPoolOnlyType_WithoutCapping()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Pool", 1111UL, 2222UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;

            (List<int> activeIds, List<int> poolIds, int seasonTwoId) =
                await SetupActivePoolSeasonAsync(store, saveId);

            SelectTypeCupTeamsHandler handler = new(store);
            SelectTypeCupTeamsResponse preview = await handler.PreviewAsync(saveId, sourceSeasonNumber: 2);
            SelectTypeCupTeamsResponse response = await handler.HandleAsync(saveId, sourceSeasonNumber: 2);

            AssertPoolAllocation(response, poolIds, seasonTwoId);
            AssertSameRoster(preview, response);
            await AssertScoresAndRatingsAsync(response);
            await AssertNotCappedAsync(store, saveId, response, seasonTwoId);
            await AssertQueryMatchesAsync(store, saveId, response);

            await Should.ThrowAsync<SelectTypeCupTeamsConflictException>(
                () => handler.HandleAsync(saveId, sourceSeasonNumber: 2));
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Select_PreActivationSource_KeepsLeagueOnlyEligibility()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Pre Activation", 1111UL, 2222UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;

            (List<int> activeIds, List<int> poolIds, _) =
                await SetupActivePoolSeasonAsync(store, saveId);
            await SetPoolEligibilityFromAsync(store, saveId, 4);

            SelectTypeCupTeamsResponse response = await new SelectTypeCupTeamsHandler(store)
                .HandleAsync(saveId, sourceSeasonNumber: 2);

            response.TeamCount.ShouldBe(2);
            response.TotalSelected.ShouldBe(8);
            HashSet<int> selected = response.Teams.SelectMany(t => t.Members).Select(m => m.SaveAthleteId).ToHashSet();
            selected.ShouldBe(activeIds.ToHashSet());
            foreach (int id in poolIds)
            {
                selected.Contains(id).ShouldBeFalse();
            }
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Select_PoolAthleteJoinsMixedSquad_AndPoolOnlyTypeFieldsTeam()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Mixed", 3131UL, 4141UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;
            List<int> ids = await TakeAthletesAsync(store, saveId, 13);
            List<int> humanActives = ids[..3];
            List<int> wizardActives = ids[3..8];
            int poolHuman = ids[8];
            List<int> poolOnly = ids[9..13];
            await SetTypesAsync(store, saveId, humanActives, ["Human"]);
            await SetTypesAsync(store, saveId, wizardActives, ["Wizard"]);
            await SetTypesAsync(store, saveId, [poolHuman], ["Human"]);
            await SetTypesAsync(store, saveId, poolOnly, ["PoolOnly"]);
            await CreateEvenSeasonAsync(store, saveId, ids[..8], ids[8..13]);

            SelectTypeCupTeamsResponse response = await new SelectTypeCupTeamsHandler(store)
                .HandleAsync(saveId, sourceSeasonNumber: 2);

            response.TeamCount.ShouldBe(3);
            TypeCupTeamResult human = response.Teams.Single(t => string.Equals(t.CreatureType, "Human", StringComparison.Ordinal));
            human.Members.Select(m => m.SaveAthleteId).OrderBy(id => id)
                .ShouldBe(humanActives.Append(poolHuman).OrderBy(id => id));
            TypeCupTeamResult poolTeam = response.Teams.Single(t => string.Equals(t.CreatureType, "PoolOnly", StringComparison.Ordinal));
            poolTeam.Members.Select(m => m.SaveAthleteId).OrderBy(id => id).ShouldBe(poolOnly.OrderBy(id => id));

            HashSet<int> selected = response.Teams.SelectMany(t => t.Members).Select(m => m.SaveAthleteId).ToHashSet();
            selected.Count.ShouldBe(12);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Select_SameFourHumanWizards_FormsExactlyOneTeam()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Overlap", 3333UL, 4444UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;

            List<int> activeIds = await TakeAthletesAsync(store, saveId, 4);
            await SetTypesAsync(store, saveId, activeIds, ["Human", "Wizard"]);
            await CreateEvenSeasonAsync(store, saveId, activeIds, []);

            SelectTypeCupTeamsHandler handler = new(store);
            SelectTypeCupTeamsResponse response = await handler.HandleAsync(saveId, sourceSeasonNumber: 2);

            // The same four athletes are the only candidates for both types:
            // only one four-distinct-athlete team can participate.
            response.TeamCount.ShouldBe(1);
            response.TotalSelected.ShouldBe(4);
            response.Teams.Count.ShouldBe(1);
            response.Teams[0].Members.Count.ShouldBe(4);
            response.Teams[0].CreatureType.ShouldBe("Human");
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Preview_DoesNotPersist_AndDoesNotCap()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Preview", 5555UL, 6666UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;

            List<int> activeIds = await TakeAthletesAsync(store, saveId, 8);
            await SetTypesAsync(store, saveId, activeIds[..4], ["Elf"]);
            await SetTypesAsync(store, saveId, activeIds[4..8], ["Dwarf"]);
            int seasonTwoId = await CreateEvenSeasonAsync(store, saveId, activeIds, []);

            SelectTypeCupTeamsHandler handler = new(store);
            SelectTypeCupTeamsResponse preview = await handler.PreviewAsync(saveId, sourceSeasonNumber: 2);

            preview.TeamCount.ShouldBe(2);
            preview.TotalSelected.ShouldBe(8);

            using (SaveDbContext context = store.OpenDbContext(saveId))
            {
                bool any = await context.TypeCupSelections.AnyAsync(e => e.SourceSeasonId == seasonTwoId);
                any.ShouldBeFalse();
                List<SaveAthleteEntity> athletes = await context.SaveAthletes
                    .Where(e => activeIds.Contains(e.Id))
                    .ToListAsync();
                foreach (SaveAthleteEntity athlete in athletes)
                {
                    athlete.TypeCupNationality.ShouldBeNull();
                }
            }

            // Preview leaves no rows, so the real selection still runs.
            SelectTypeCupTeamsResponse selected = await handler.HandleAsync(saveId, sourceSeasonNumber: 2);
            selected.TotalSelected.ShouldBe(preview.TotalSelected);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Select_CappedAthlete_OnlyRepresentsNationality()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Capped", 7777UL, 8888UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;

            List<int> activeIds = await TakeAthletesAsync(store, saveId, 8);
            await SetTypesAsync(store, saveId, activeIds[..1], ["Human", "Wizard"]);
            await SetTypesAsync(store, saveId, activeIds[1..4], ["Human"]);
            await SetTypesAsync(store, saveId, activeIds[4..8], ["Wizard"]);
            await SetNationalityAsync(store, saveId, activeIds[0], "Human");
            await CreateEvenSeasonAsync(store, saveId, activeIds, []);

            SelectTypeCupTeamsHandler handler = new(store);
            SelectTypeCupTeamsResponse response = await handler.HandleAsync(saveId, sourceSeasonNumber: 2);

            response.TeamCount.ShouldBe(2);
            TypeCupTeamResult human = response.Teams.Single(t => string.Equals(t.CreatureType, "Human", StringComparison.Ordinal));
            TypeCupTeamResult wizard = response.Teams.Single(t => string.Equals(t.CreatureType, "Wizard", StringComparison.Ordinal));
            human.Members.Select(m => m.SaveAthleteId).Contains(activeIds[0]).ShouldBeTrue();
            wizard.Members.Select(m => m.SaveAthleteId).Contains(activeIds[0]).ShouldBeFalse();

            // Selection respects but never overwrites nationality.
            using (SaveDbContext context = store.OpenDbContext(saveId))
            {
                SaveAthleteEntity capped = await context.SaveAthletes.SingleAsync(e => e.Id == activeIds[0]);
                capped.TypeCupNationality.ShouldBe("Human");
            }
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Select_OddSeason_Conflicts()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Odd", 9999UL, 1010UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;
            await MarkSeasonCompleteAsync(store, saveId, 1);

            SelectTypeCupTeamsHandler handler = new(store);
            await Should.ThrowAsync<SelectTypeCupTeamsConflictException>(
                () => handler.HandleAsync(saveId, sourceSeasonNumber: 1));
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Select_BeforeSeasonComplete_Conflicts()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Early", 1112UL, 1314UL, UniverseTestCatalog.Build());
            SelectTypeCupTeamsHandler handler = new(store);
            await Should.ThrowAsync<SelectTypeCupTeamsConflictException>(
                () => handler.HandleAsync(created.Detail.SaveId, sourceSeasonNumber: 2));
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Get_BeforeSelected_ReturnsNotFound()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Missing", 1516UL, 1718UL, UniverseTestCatalog.Build());
            GetTypeCupSelectionHandler query = new(store);
            await Should.ThrowAsync<TypeCupSelectionNotFoundException>(
                () => query.HandleAsync(created.Detail.SaveId));
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Report_ExplainsWhyEachMemberRepresentsItsType()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Report", 2121UL, 2323UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;

            // 0: capped Human who also prints Wizard; 1..3: Human only;
            // 4: uncapped Human/Wizard needed by Wizard; 5..7: Wizard only;
            // 8: a fifth Human who misses out.
            List<int> ids = await TakeAthletesAsync(store, saveId, 9);
            await SetTypesAsync(store, saveId, ids[..1], ["Human", "Wizard"]);
            await SetTypesAsync(store, saveId, ids[1..4], ["Human"]);
            await SetTypesAsync(store, saveId, ids[4..5], ["Human", "Wizard"]);
            await SetTypesAsync(store, saveId, ids[5..8], ["Wizard"]);
            await SetTypesAsync(store, saveId, ids[8..9], ["Human"]);
            await SetNationalityAsync(store, saveId, ids[0], "Human");
            await CreateEvenSeasonAsync(store, saveId, ids, []);
            SelectTypeCupTeamsResponse selected = await new SelectTypeCupTeamsHandler(store).HandleAsync(saveId, sourceSeasonNumber: 2);

            GetTypeCupSelectionReportResponse report = await new GetTypeCupSelectionReportHandler(store).HandleAsync(saveId);

            report.SourceSeasonNumber.ShouldBe(2);
            report.HasFullRanking.ShouldBeTrue();
            report.CandidateCount.ShouldBe(9);
            report.MissedTeams.ShouldBeEmpty();
            report.Teams.Select(t => t.TeamName).ShouldBe(["Human", "Wizard"]);
            foreach (GetTypeCupSelectionReportResponse.Team team in report.Teams)
            {
                TypeCupTeamResult expected = selected.Teams.Single(t => string.Equals(t.CreatureType, team.TeamName, StringComparison.Ordinal));
                team.Ranking.Where(c => c.Selected).Select(c => c.AthleteId).OrderBy(id => id)
                    .ShouldBe(expected.Members.Select(m => m.SaveAthleteId).OrderBy(id => id));
                team.Ranking.Where(c => c.Selected).ShouldAllBe(c => string.Equals(c.AssignedTeam, team.TeamName, StringComparison.Ordinal) && c.Reason != null);
                team.Ranking.Where(c => !c.Selected).ShouldAllBe(c => c.Reason == null && c.SelectionRank == null);
            }

            AssertReasons(report, ids);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Report_ListsViableTypeThatCouldNotFieldATeam()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Missed", 2525UL, 2727UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;
            List<int> ids = await TakeAthletesAsync(store, saveId, 4);
            await SetTypesAsync(store, saveId, ids, ["Human", "Wizard"]);
            await CreateEvenSeasonAsync(store, saveId, ids, []);
            await new SelectTypeCupTeamsHandler(store).HandleAsync(saveId, sourceSeasonNumber: 2);

            GetTypeCupSelectionReportResponse report = await new GetTypeCupSelectionReportHandler(store).HandleAsync(saveId, sourceSeasonNumber: 2);

            report.Teams.Select(t => t.TeamName).ShouldBe(["Human"]);
            report.MissedTeams.Select(m => m.TeamName).ShouldBe(["Wizard"]);
            report.MissedTeams[0].CandidateCount.ShouldBe(4);
            report.Teams[0].Ranking.ShouldAllBe(c => c.Selected && c.Alternatives.Count == 1 && !c.Alternatives[0].FieldsTeam);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Report_AllocationWithoutStoredReport_ListsOnlyMembers()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Legacy", 2929UL, 3131UL, UniverseTestCatalog.Build());
            Guid saveId = created.Detail.SaveId;
            List<int> ids = await TakeAthletesAsync(store, saveId, 5);
            await SetTypesAsync(store, saveId, ids, ["Elf"]);
            await CreateEvenSeasonAsync(store, saveId, ids, []);
            await new SelectTypeCupTeamsHandler(store).HandleAsync(saveId, sourceSeasonNumber: 2);
            using (SaveDbContext context = store.OpenDbContext(saveId))
            {
                await context.CupSelectionReports.ExecuteDeleteAsync();
            }

            GetTypeCupSelectionReportResponse report = await new GetTypeCupSelectionReportHandler(store).HandleAsync(saveId);

            report.HasFullRanking.ShouldBeFalse();
            report.Teams.Count.ShouldBe(1);
            report.Teams[0].Ranking.Count.ShouldBe(4);
            report.Teams[0].Ranking.ShouldAllBe(c => c.Selected && c.Reason == null);
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Report_BeforeSelected_ReturnsNotFound()
    {
        var (store, root) = CreateStore();
        try
        {
            SaveStore.CreationRecord created = await store.CreateAsync("Type Cup Report Missing", 3333UL, 3535UL, UniverseTestCatalog.Build());
            await Should.ThrowAsync<TypeCupSelectionNotFoundException>(
                () => new GetTypeCupSelectionReportHandler(store).HandleAsync(created.Detail.SaveId));
        }
        finally
        {
            TestSaveStores.DeleteRoot(root);
        }
    }

    private static void AssertReasons(GetTypeCupSelectionReportResponse report, List<int> ids)
    {
        GetTypeCupSelectionReportResponse.Team human = report.Teams[0];
        GetTypeCupSelectionReportResponse.Team wizard = report.Teams[1];
        human.CandidateCount.ShouldBe(6);
        wizard.CandidateCount.ShouldBe(4);

        GetTypeCupSelectionReportResponse.Candidate capped = human.Ranking.Single(c => c.AthleteId == ids[0]);
        capped.Capped.ShouldBeTrue();
        capped.Reason.ShouldBe(GetTypeCupSelectionReportResponse.ReasonCapped);
        capped.Alternatives.ShouldBeEmpty();

        human.Ranking.Where(c => c.Selected && !c.Capped)
            .ShouldAllBe(c => string.Equals(c.Reason, GetTypeCupSelectionReportResponse.ReasonOnlyType, StringComparison.Ordinal));

        GetTypeCupSelectionReportResponse.Candidate swing = wizard.Ranking.Single(c => c.AthleteId == ids[4]);
        swing.Selected.ShouldBeTrue();
        swing.Alternatives.Select(a => a.TeamName).ShouldBe(["Human"]);
        swing.Alternatives[0].FieldsTeam.ShouldBeTrue();
        swing.Reason.ShouldBeOneOf(
            GetTypeCupSelectionReportResponse.ReasonBestRank,
            GetTypeCupSelectionReportResponse.ReasonBalanced);

        // The same athlete shows up in the Human ranking as playing for Wizard.
        GetTypeCupSelectionReportResponse.Candidate swingAsHuman = human.Ranking.Single(c => c.AthleteId == ids[4]);
        swingAsHuman.Selected.ShouldBeFalse();
        swingAsHuman.AssignedTeam.ShouldBe("Wizard");
        human.Ranking.Count(c => !c.Selected && c.AssignedTeam == null).ShouldBe(1);
    }

    private static async Task<(List<int> Active, List<int> Pool, int SeasonId)> SetupActivePoolSeasonAsync(
        SaveStore store, Guid saveId)
    {
        List<int> activeIds = await TakeAthletesAsync(store, saveId, 8).ConfigureAwait(false);
        await SetTypesAsync(store, saveId, activeIds[..4], ["Human"]).ConfigureAwait(false);
        await SetTypesAsync(store, saveId, activeIds[4..8], ["Wizard"]).ConfigureAwait(false);
        List<int> poolIds = await TakeAthletesAsync(store, saveId, 5, skip: 8).ConfigureAwait(false);
        await SetTypesAsync(store, saveId, poolIds[..1], ["Human"]).ConfigureAwait(false);
        await SetTypesAsync(store, saveId, poolIds[1..5], ["PoolOnly"]).ConfigureAwait(false);
        int seasonTwoId = await CreateEvenSeasonAsync(store, saveId, activeIds, poolIds).ConfigureAwait(false);
        return (activeIds, poolIds, seasonTwoId);
    }

    private static void AssertPoolAllocation(
        SelectTypeCupTeamsResponse response, List<int> poolIds, int seasonTwoId)
    {
        response.SourceSeasonNumber.ShouldBe(2);
        response.SourceSeasonId.ShouldBe(seasonTwoId);
        response.TeamCount.ShouldBe(3);
        response.TotalSelected.ShouldBe(12);
        response.Teams.Count.ShouldBe(3);

        HashSet<int> selected = response.Teams.SelectMany(t => t.Members).Select(m => m.SaveAthleteId).ToHashSet();
        selected.Count.ShouldBe(12);
        TypeCupTeamResult poolTeam = response.Teams.Single(t => string.Equals(t.CreatureType, "PoolOnly", StringComparison.Ordinal));
        poolTeam.Members.Select(m => m.SaveAthleteId).OrderBy(id => id).ShouldBe(poolIds[1..5].OrderBy(id => id));
    }

    private static void AssertSameRoster(SelectTypeCupTeamsResponse preview, SelectTypeCupTeamsResponse selected)
    {
        preview.SourceSeasonNumber.ShouldBe(selected.SourceSeasonNumber);
        preview.TeamCount.ShouldBe(selected.TeamCount);
        preview.TotalSelected.ShouldBe(selected.TotalSelected);
        preview.Teams.Select(t => t.CreatureType).ShouldBe(selected.Teams.Select(t => t.CreatureType).ToList());
        foreach (TypeCupTeamResult team in preview.Teams)
        {
            TypeCupTeamResult committed = selected.Teams.Single(t => string.Equals(t.CreatureType, team.CreatureType, StringComparison.Ordinal));
            team.Members.Select(m => (m.SaveAthleteId, m.SelectionRank)).OrderBy(m => m.SaveAthleteId)
                .ShouldBe(committed.Members.Select(m => (m.SaveAthleteId, m.SelectionRank)).OrderBy(m => m.SaveAthleteId));
        }
    }

    private static Task AssertScoresAndRatingsAsync(SelectTypeCupTeamsResponse response)
    {
        foreach (TypeCupTeamResult team in response.Teams)
        {
            team.Members.Count.ShouldBe(4);
            team.Members.Select(m => m.SelectionRank).OrderBy(r => r).ShouldBe([1, 2, 3, 4]);
            for (int i = 1; i < team.Members.Count; i++)
            {
                (team.Members[i].FinalRatingThousandths <= team.Members[i - 1].FinalRatingThousandths).ShouldBeTrue();
            }

            foreach (TypeCupTeamMember member in team.Members)
            {
                member.CreatureType.ShouldBe(team.CreatureType);
                member.TypeRank.ShouldBeGreaterThanOrEqualTo(1);
                member.BonusNormThousandths.ShouldBeInRange(0, 1000);
                member.PerformanceNormThousandths.ShouldBeInRange(0, 1000);
                member.FormNormThousandths.ShouldBeInRange(0, 1000);
                member.ChaosNormThousandths.ShouldBeInRange(0, 1000);
                member.PrestigeNormThousandths.ShouldBeInRange(0, 1000);
                member.ChaosRaw.ShouldBe(0);
                member.ChaosNormThousandths.ShouldBe(1000);
                int expected = SelectionScore.Combine(
                    member.BonusNormThousandths,
                    member.PerformanceNormThousandths,
                    member.FormNormThousandths,
                    member.ChaosNormThousandths,
                    member.PrestigeNormThousandths,
                    response.CupBonusWeightPermille,
                    response.CupPerformanceWeightPermille,
                    response.CupFormWeightPermille,
                    response.CupChaosWeightPermille,
                    response.CupPrestigeWeightPermille).Thousandths;
                member.FinalRatingThousandths.ShouldBe(expected);
            }
        }

        return Task.CompletedTask;
    }

    private static async Task AssertNotCappedAsync(
        SaveStore store, Guid saveId, SelectTypeCupTeamsResponse response, int seasonTwoId)
    {
        HashSet<int> selected = response.Teams.SelectMany(t => t.Members).Select(m => m.SaveAthleteId).ToHashSet();
        using SaveDbContext context = store.OpenDbContext(saveId);
        List<SaveAthleteEntity> selectedAthletes = await context.SaveAthletes
            .Where(e => selected.Contains(e.Id))
            .ToListAsync().ConfigureAwait(false);
        foreach (SaveAthleteEntity athlete in selectedAthletes)
        {
            athlete.TypeCupNationality.ShouldBeNull();
        }

        List<TypeCupSelectionEntity> rows = await context.TypeCupSelections
            .Where(e => e.SourceSeasonId == seasonTwoId)
            .ToListAsync().ConfigureAwait(false);
        rows.Count.ShouldBe(response.TotalSelected);
    }

    private static async Task AssertQueryMatchesAsync(
        SaveStore store,
        Guid saveId,
        SelectTypeCupTeamsResponse response)
    {
        GetTypeCupSelectionHandler query = new(store);
        GetTypeCupSelectionResponse summary = await query.HandleAsync(saveId).ConfigureAwait(false);
        summary.SourceSeasonNumber.ShouldBe(response.SourceSeasonNumber);
        summary.TotalSelected.ShouldBe(response.TotalSelected);
        summary.TeamCount.ShouldBe(response.TeamCount);
        foreach (GetTypeCupTeam team in summary.Teams)
        {
            TypeCupTeamResult expected = response.Teams.Single(t => string.Equals(t.CreatureType, team.CreatureType, StringComparison.Ordinal));
            team.Members.Count.ShouldBe(4);
            foreach (GetTypeCupMember member in team.Members)
            {
                TypeCupTeamMember match = expected.Members.Single(m => m.SaveAthleteId == member.SaveAthleteId);
                member.SelectionRank.ShouldBe(match.SelectionRank);
                member.FinalRatingThousandths.ShouldBe(match.FinalRatingThousandths);
                member.TypeRank.ShouldBe(match.TypeRank);
            }
        }

        GetTypeCupSelectionResponse again = await query.HandleAsync(saveId, sourceSeasonNumber: response.SourceSeasonNumber).ConfigureAwait(false);
        again.TotalSelected.ShouldBe(response.TotalSelected);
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
            .ToListAsync().ConfigureAwait(false);
    }

    private static async Task SetTypesAsync(SaveStore store, Guid saveId, List<int> ids, string[] types)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        List<SaveAthleteEntity> athletes = await context.SaveAthletes
            .Where(e => ids.Contains(e.Id))
            .ToListAsync().ConfigureAwait(false);
        athletes.Count.ShouldBe(ids.Count);
        string json = JsonSerializer.Serialize(types);
        foreach (SaveAthleteEntity athlete in athletes)
        {
            athlete.CreatureTypesJson = json;
        }

        await context.SaveChangesAsync().ConfigureAwait(false);
    }

    private static async Task SetNationalityAsync(SaveStore store, Guid saveId, int athleteId, string nationality)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        SaveAthleteEntity athlete = await context.SaveAthletes.SingleAsync(e => e.Id == athleteId).ConfigureAwait(false);
        athlete.TypeCupNationality = nationality;
        await context.SaveChangesAsync().ConfigureAwait(false);
    }

    private static async Task<int> CreateEvenSeasonAsync(
        SaveStore store, Guid saveId, List<int> activeIds, List<int> poolIds)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        SeasonEntity season = new() { SeasonNumber = 2, HasSuperleague = false, IsComplete = true };
        context.Seasons.Add(season);
        await context.SaveChangesAsync().ConfigureAwait(false);
        LeagueEntity league = new()
        {
            SeasonId = season.Id,
            SportingColor = 0,
            Kind = (int)LeagueKind.Feeder,
            Name = "White League",
        };
        context.Leagues.Add(league);
        await context.SaveChangesAsync().ConfigureAwait(false);
        AddMemberships(context, season.Id, league.Id, activeIds, poolIds);
        await context.SaveChangesAsync().ConfigureAwait(false);
        AddZeroStandings(context, season, league, activeIds);
        await context.SaveChangesAsync().ConfigureAwait(false);
        AddZeroFinalWindow(context, season, league, activeIds);
        await context.SaveChangesAsync().ConfigureAwait(false);
        return season.Id;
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
        SaveDbContext context, SeasonEntity season, LeagueEntity league, List<int> activeIds)
    {
        for (int i = 0; i < activeIds.Count; i++)
        {
            context.SeasonStandings.Add(new SeasonStandingEntity
            {
                SeasonId = season.Id,
                LeagueId = league.Id,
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
        SaveDbContext context, SeasonEntity season, LeagueEntity league, List<int> activeIds)
    {
        foreach (int id in activeIds)
        {
            for (int stage = 23; stage <= 32; stage++)
            {
                context.StageStandings.Add(new StageStandingEntity
                {
                    SeasonId = season.Id,
                    LeagueId = league.Id,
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

    private static async Task SetPoolEligibilityFromAsync(SaveStore store, Guid saveId, int effectiveFrom)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        TypeCupPoolEligibilityActivationEntity activation = await context.TypeCupPoolEligibilityActivations
            .SingleAsync(e => e.Id == TypeCupPoolEligibilityLifecycle.ActivationId)
            .ConfigureAwait(false);
        activation.EffectiveFromSeasonNumber = effectiveFrom;
        await context.SaveChangesAsync().ConfigureAwait(false);
        store.InvalidateMigrationVerified(saveId);
    }

    private static async Task MarkSeasonCompleteAsync(SaveStore store, Guid saveId, int seasonNumber)
    {
        using SaveDbContext context = store.OpenDbContext(saveId);
        SeasonEntity season = await context.Seasons.SingleAsync(e => e.SeasonNumber == seasonNumber).ConfigureAwait(false);
        season.IsComplete = true;
        await context.SaveChangesAsync().ConfigureAwait(false);
    }

    private static (SaveStore Store, string Root) CreateStore()
    {
        string root = Path.Combine(Path.GetTempPath(), "mtgsolosports-typecup-" + Guid.NewGuid().ToString("N"));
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
