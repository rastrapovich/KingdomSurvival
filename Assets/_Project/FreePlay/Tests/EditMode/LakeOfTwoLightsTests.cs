using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.FreePlay;
using KingdomSurvival.WorldMapVisual;
using NUnit.Framework;

// «Озеро двух огней» (черновик первого региона, 06.12.2026): карта автора и
// сюжет на данных «Исследования места». Проверяется то, что ломается при
// правке: связность берегов, мосты, неизменная география при любом seed,
// второй выход 15 → 16 и согласованность флагов/сведений между местами.
public sealed class LakeOfTwoLightsTests
{
    private static readonly string[] Sheets =
        { "01", "02", "03", "04", "05", "06", "07", "08", "09", "10", "11", "12", "13", "14", "15", "16", "17", "18" };

    [OneTimeSetUp]
    public void LoadCatalog() => ExplorationDatabaseAsset.ApplyToCatalog();

    [OneTimeTearDown]
    public void ResetCatalog() => ExplorationCatalog.SetOverrides(null, null);

    private static AuthoredWorldMapData Data => WorldMapVisualRuntime.LoadAuthoredMap().Data;

    private static AuthoredAnchor Anchor(AuthoredWorldMapData data, string sheet) =>
        data.Anchors.Find(a => a.Id == "lake2-" + sheet);

    [Test]
    public void Map_IsLakeOfTwoLights_WithFiveSettlementsAndAllAnchors()
    {
        AuthoredWorldMapData data = Data;
        Assert.AreEqual("Озеро двух огней", data.Name);
        CollectionAssert.IsSubsetOf(new[] { "Берестовый Усть", "Жерново", "Головань", "Солёные Дворы", "Льняное" },
            data.Villages.Select(v => v.Name).ToList());
        foreach (string sheet in Sheets)
            Assert.IsNotNull(Anchor(data, sheet), "Якорь точки листа " + sheet);
    }

    [Test]
    public void Map_HasNoErrors_AndEveryAnchorIsReachableFromStart()
    {
        AuthoredWorldMapData data = Data;
        AuthoredWorldMapLayout layout = AuthoredWorldMapLayout.Compute(data);
        List<AuthoredWorldMapValidation.Problem> errors = AuthoredWorldMapValidation.Check(data, null, layout).Where(p => p.IsError).ToList();
        Assert.IsEmpty(errors, string.Join("\n", errors.Select(e => e.Text)));

        WorldMapHexGrid g = data.Grid;
        double[] hours = AuthoredWorldMapTravel.HoursFromStart(data, layout);
        foreach (string sheet in Sheets)
        {
            AuthoredAnchor anchor = Anchor(data, sheet);
            int cell = g.IndexOf(g.CellAtPixel(anchor.At.X, anchor.At.Y));
            Assert.IsFalse(double.IsInfinity(hours[cell]), "От лагеря не дойти до точки " + sheet + " («" + anchor.Name + "»)");
        }
    }

    [Test]
    public void Map_BridgesStandAtUpperAndLowerCrossings()
    {
        AuthoredWorldMapData data = Data;
        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 1);
        WorldMapHexGrid g = data.Grid;
        foreach (string sheet in new[] { "09", "10" })
        {
            AuthoredAnchor anchor = Anchor(data, sheet);
            float ax = g.PixelToPercentX(anchor.At.X), ay = g.PixelToPercentY(anchor.At.Y);
            bool near = map.BridgeSpans.Any(p => g.DistanceHexes(ax, ay, p.XPercent, p.YPercent) <= 6.0);
            Assert.IsTrue(near, "У точки " + sheet + " нет переправы через реку");
        }
    }

    [Test]
    public void Map_GeographyIsTheSameForAnySeed()
    {
        AuthoredWorldMapData data = Data;
        GeneratedWorldMap a = AuthoredWorldMapBuilder.Build(data, 1);
        GeneratedWorldMap b = AuthoredWorldMapBuilder.Build(data, 987654);
        Assert.AreEqual(a.TerrainCells, b.TerrainCells);
        Assert.AreEqual(a.StartXPercent, b.StartXPercent);
        Assert.AreEqual(a.StartYPercent, b.StartYPercent);
        CollectionAssert.AreEqual(a.Roads.SelectMany(r => r.Cells).ToList(), b.Roads.SelectMany(r => r.Cells).ToList());
        CollectionAssert.AreEqual(a.BridgeSpans.Select(p => (p.XPercent, p.YPercent)).ToList(), b.BridgeSpans.Select(p => (p.XPercent, p.YPercent)).ToList());
        CollectionAssert.AreEqual(a.Villages.Select(v => v.Cell).ToList(), b.Villages.Select(v => v.Cell).ToList());
        CollectionAssert.AreEqual(a.Anchors.Select(v => v.Cell).ToList(), b.Anchors.Select(v => v.Cell).ToList());
    }

    [Test]
    public void SecondFire_SecondaryExitLandsAtRockMouth()
    {
        AuthoredWorldMapData data = Data;
        AuthoredPlace fire = data.Places.Find(p => p.ExplorationKindId == "lake2.second_fire");
        AuthoredPlace mouth = data.Places.Find(p => p.ExplorationKindId == "lake2.rock_mouth");
        Assert.IsNotNull(fire);
        Assert.IsNotNull(mouth);
        Assert.IsTrue(AuthoredWorldMapPlaces.TrySecondaryExitCell(data, fire, out WorldMapHexCell exit), "У вида «Второй огонь» задан второй выход");
        WorldMapHexCell target = data.Grid.CellAtPixel(mouth.At.X, mouth.At.Y);
        Assert.LessOrEqual(exit.DistanceTo(target), 1, "Второй выход 15 ведёт к Устью в скале (16)");
    }

    [Test]
    public void Story_EveryLakePlaceHasItsKind_AndConditionsAreReachable()
    {
        AuthoredWorldMapData data = Data;
        foreach (AuthoredPlace place in data.Places.Where(p => p.ExplorationKindId.StartsWith("lake2.")))
            Assert.IsNotNull(ExplorationCatalog.FindScheme(place.ExplorationKindId), "Нет вида " + place.ExplorationKindId);

        List<ExplorationSituationDefinition> rows = ExplorationCatalog.Situations.Where(r => r.Id.StartsWith("lake2.")).ToList();
        Assert.Greater(rows.Count, 30);
        HashSet<string> given = new HashSet<string>();
        foreach (ExplorationSituationDefinition row in rows)
        {
            given.Add(row.EffectParam);
            given.Add(row.SuccessResult?.EffectParam ?? string.Empty);
            given.Add(row.FailureResult?.EffectParam ?? string.Empty);
            foreach (ExplorationTextVariant v in row.ResultVariants)
                given.Add(v.EffectParam);
        }
        foreach (ExplorationSituationDefinition row in rows)
        {
            IEnumerable<NarrativeCondition> conditions = row.RevealWhen.Conditions
                .Concat(row.ResultVariants.SelectMany(v => v.When.Conditions));
            foreach (NarrativeCondition c in conditions)
                if (c.Type == NarrativeConditionType.FlagSet || c.Type == NarrativeConditionType.KnowledgeKnown)
                    Assert.IsTrue(given.Contains(c.StringParam), row.Id + ": условие на «" + c.StringParam + "», которое ничто не выдаёт");
            if (!string.IsNullOrEmpty(row.ParentId))
                Assert.IsTrue(rows.Any(r => r.Id == row.ParentId), row.Id + ": нет карточки-родителя " + row.ParentId);
        }
        Assert.IsTrue(rows.Any(r => r.OpensSecondaryExit), "Короткий ход 15 открывает второй выход");
    }

    // Мирный исход для одиночного героя: без проверок, серебра и спутников.
    [Test]
    public void Story_LoneHeroPeacefulRoute_FromUlyanaToTheSecondFireAndBack()
    {
        GameState state = new CampaignSetup { WorldSeed = 11 }.CreateCampaign(null, null, WorldMapVisualRuntime.BuildFreePlayMap(11));
        if (state.Narrative == null)
            state.Narrative = new NarrativeStateData();

        LocationData At(string kind)
        {
            LocationData location = state.Locations.FirstOrDefault(l => l.ExplorationKindId == kind);
            Assert.IsNotNull(location, "Место вида " + kind + " есть в новой партии");
            location.IsVisibleOnMap = true;
            location.IsDiscovered = true;
            return location;
        }

        void Visit(string kind, params string[] rows)
        {
            LocationData location = At(kind);
            if (!state.HasActiveExpedition)
                Assert.IsTrue(state.TryStartExpedition(location.Id, new List<string>(), out string message), message);
            state.ActiveExpedition.LocationId = location.Id;
            state.ActiveExpedition.Phase = CommanderState.AtLocation;
            ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme(kind);
            Assert.IsTrue(ExplorationService.Enter(state, scheme, out string reason), kind + ": " + reason);
            foreach (string key in rows)
            {
                ExplorationStageDefinition stage = ExplorationService.StageOfRow(state, scheme, kind + "." + key);
                Assert.IsNotNull(stage, kind + "." + key + " в партии");
                Assert.IsTrue(ExplorationService.IsStageVisible(state, scheme, stage), kind + "." + key + " видна");
                Assert.IsTrue(ExplorationService.Explore(state, stage.Id, out _, out reason), key + ": " + reason);
                Assert.IsTrue(ExplorationService.Attempt(state, stage.Id, out _, out reason), key + ": " + reason);
                Assert.IsNotNull(ExplorationService.CompletePending(state), key);
            }
            ExplorationService.Exit(state);
        }

        Visit("lake2.pier", "ulyana", "promise");
        Assert.IsTrue(state.Narrative.HasFlag(FreePlayLakeStory.Flags.Asked));
        Assert.IsNotNull(FreePlayLakeStory.BuildGoal(state));
        Visit("lake2.second_fire", "gate", "one_run");
        Assert.IsTrue(state.Narrative.HasFlag(FreePlayLakeStory.Flags.OneRun));
        Visit("lake2.first_run", "after");
        Visit("lake2.pier", "return", "first_cargo");
        Assert.AreEqual(JournalGoalState.Completed, FreePlayLakeStory.BuildGoal(state).State);
    }

    [Test]
    public void Goal_FollowsTheStory()
    {
        GameState state = new GameState();
        state.Narrative = new NarrativeStateData();
        Assert.IsNull(FreePlayLakeStory.BuildGoal(state));
        state.Narrative.SetFlag(FreePlayLakeStory.Flags.Asked);
        Assert.AreEqual(JournalGoalState.Active, FreePlayLakeStory.BuildGoal(state).State);
        state.Narrative.SetFlag(FreePlayLakeStory.Flags.OneRun);
        StringAssert.Contains("Ульяне", FreePlayLakeStory.BuildGoal(state).CurrentStep);
        state.Narrative.SetFlag(FreePlayLakeStory.Flags.Returned);
        Assert.AreEqual(JournalGoalState.Completed, FreePlayLakeStory.BuildGoal(state).State);
    }
}
