using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.DialogueDatabase;
using KingdomSurvival.FreePlay;
using KingdomSurvival.ItemDatabase;
using NUnit.Framework;
using UnityEngine;

// Текстовое исследование (правки пользователя 30.11.2026): виды мест без
// своих веток — точки из общих пулов и случайная схема у каждой партии;
// видны вход и точки за исследованными, новая точка — «?» до
// «Исследовать»; прежние дела Старой шахты — обязательные строки пула шахт
// у места карты «mine»; находки вещей, отмеченных галочкой пула.
public sealed class ExplorationServiceTests
{
    private DialogueDatabaseAsset dialogues;
    private ItemCatalogData previousItems;

    [SetUp]
    public void SetUp()
    {
        FreePlayContent.Register();
        ExplorationCatalog.SetOverrides(null, null);
        ExplorationPools.SetOverrides(null);
        LocalLocationCatalog.SetOverrides(null);
        previousItems = ItemCatalog.Current;
        dialogues = Resources.Load<DialogueDatabaseAsset>(DialogueDatabaseAsset.ResourcesPath);
    }

    [TearDown]
    public void TearDown()
    {
        LocalLocationDatabaseAsset.ApplyToCatalog();
        ExplorationDatabaseAsset.ApplyToCatalog();
        ItemCatalog.Current = previousItems;
    }

    private static GameState NewFreePlay(int seed = 20261130)
    {
        GameState state = new CampaignSetup { WorldSeed = seed }.CreateCampaign();
        TestPeople.AdmitAll(state);
        if (state.Narrative == null)
            state.Narrative = new NarrativeStateData();
        state.ArmySupply = 30;
        return state;
    }

    private static ExplorationSchemeDefinition Camp => ExplorationCatalog.FindScheme(FreePlayCampExploration.SchemeId);

    private static GameState Reload(GameState state) =>
        CampaignSaveService.RestoreCampaign(JsonUtility.FromJson<CampaignSaveData>(JsonUtility.ToJson(CampaignSaveService.ExportCampaign(state))));

    private static ExplorationStageDefinition StageOf(GameState state, ExplorationSchemeDefinition scheme, string rowId)
    {
        ExplorationStageDefinition stage = ExplorationService.StageOfRow(state, scheme, rowId);
        Assert.IsNotNull(stage, "Точка «" + rowId + "» есть в партии.");
        return stage;
    }

    private static List<ExplorationStageDefinition> Picked(GameState state, ExplorationSchemeDefinition scheme) =>
        scheme.Stages.Where(stage => ExplorationService.RowAt(state, scheme, stage) != null).ToList();

    private static List<string> Signature(GameState state, ExplorationSchemeDefinition scheme) =>
        Picked(state, scheme).Select(stage =>
        {
            (float x, float y) = ExplorationService.Position(state, scheme, stage);
            return ExplorationService.RowAt(state, scheme, stage).Id + "@" + x.ToString("0.000") + "," + y.ToString("0.000");
        }).ToList();

    // Сделать точку видимой: исследовать цепочку от входа (без сцен).
    private static void OpenPathTo(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        for (ExplorationStageDefinition parent = ExplorationService.ParentOf(state, scheme, stage);
             parent != null && !ExplorationService.IsEntry(scheme, parent);
             parent = ExplorationService.ParentOf(state, scheme, parent))
            ExplorationService.FindRecord(state, scheme, parent.Id).Explored = true;
    }

    private static ExplorationOutcome Explore(GameState state, ExplorationStageDefinition stage)
    {
        // «Исследовать» только открывает точку; действие — по выбору игрока.
        Assert.IsTrue(ExplorationService.Explore(state, stage.Id, out ExplorationActionPlan reveal, out string reason), reason);
        Assert.IsTrue(reveal.RevealOnly, "Сначала — только описание и выбор.");
        Assert.IsTrue(ExplorationService.CanAttempt(state, ExplorationService.ActiveScheme(state), stage));
        Assert.IsTrue(ExplorationService.Attempt(state, stage.Id, out ExplorationActionPlan plan, out reason), reason);
        Assert.IsTrue(string.IsNullOrEmpty(plan.DialogueId), "Точка без сцены.");
        return ExplorationService.CompletePending(state);
    }

    [Test]
    public void AssetDatabase_SchemesAndSituations_AreValid()
    {
        ExplorationDatabaseAsset asset = Resources.Load<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.ResourcesPath);
        Assert.IsNotNull(asset, "База исследования создана.");
        LocalLocationDatabaseAsset.ApplyToCatalog();
        foreach (ExplorationSchemeDefinition scheme in asset.schemes)
            CollectionAssert.IsEmpty(ExplorationValidator.Validate(scheme, asset.situations, id => dialogues.FindDialogue(id) != null), scheme.Id);
        foreach ((string id, string _) in ExplorationPools.Known)
            Assert.IsTrue(asset.pools.Exists(pool => pool.Id == id), "Пул " + id + " есть в базе.");
    }

    [Test]
    public void UndergroundScenesAndFixedPools_ArePresentInTheAuthorDatabases()
    {
        ExplorationDatabaseAsset asset = Resources.Load<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.ResourcesPath);
        foreach (string id in new[] { "076", "078", "079" })
        {
            ExplorationSituationDefinition row = asset.situations.Single(candidate => candidate.Id == "underground-" + id);
            Assert.AreEqual(1, row.AllPools().Count);
            Assert.IsTrue(row.Required);
            Assert.AreEqual(ExplorationPools.Cave, row.LocationId);
            CollectionAssert.AreEqual(new[] { id == "076" ? "gen-cave-3" : "gen-cave-1" }, row.PlaceIds);
        }
        foreach (string retired in new[] { "place.underground.trader", "place.underground.water", "place.combat.woods", "place.combat.water", "place.combat.outpost" })
            Assert.IsFalse(asset.schemes.Exists(scheme => scheme.Id == retired), retired);
        foreach (string retired in new[] { "pool.underground.trader", "pool.underground.water", "pool.combat.woods", "pool.combat.water", "pool.combat.outpost" })
            Assert.IsFalse(asset.pools.Exists(pool => pool.Id == retired), retired);
        Assert.IsTrue(asset.situations.All(row => row.Weight == 1));
        Assert.IsFalse(asset.situations.Single(row => row.Id == "underground-029.detour").Enabled);

        List<string> issues = new List<string>();
        foreach (ExplorationSituationDefinition row in asset.situations.Where(row =>
                     row.Id.StartsWith("underground-", System.StringComparison.Ordinal)))
        {
            if (ExplorationService.IsBattle(row))
            {
                ExplorationSituationDefinition parent = asset.situations.Single(candidate => candidate.Id == row.ParentId);
                Assert.IsTrue(row.AllPools().All(parent.InPool), row.Id);
            }
            foreach (NarrativeCondition condition in row.RevealWhen.Conditions)
                Assert.IsTrue(System.Enum.IsDefined(typeof(NarrativeConditionType), condition.Type), row.Id);
            if (string.IsNullOrEmpty(row.DialogueId))
                continue;
            dialogues.CollectValidationIssuesForDialogue(row.DialogueId, issues);
            foreach (DialogueNodeData node in dialogues.FindDialogue(row.DialogueId).Nodes)
                foreach (DialogueChoiceData choice in node.Choices)
                    foreach (NarrativeCondition condition in choice.Conditions.Conditions)
                        Assert.IsTrue(System.Enum.IsDefined(typeof(NarrativeConditionType), condition.Type), row.DialogueId);
        }
        CollectionAssert.IsEmpty(issues);
    }

    private void CheckCombatDialogueOutcome(GameState state, ExplorationSchemeDefinition scheme,
        ExplorationSituationDefinition row, string choiceId, NarrativeCheckForcedOutcome forcedOutcome, bool expectBattle)
    {
        state.LocalExploration = new LocalExplorationStateData();
        state.Narrative = new NarrativeStateData();
        state.ArmyGold = 30;
        state.ArmySupply = 30;
        foreach (string itemId in new[] { "item.new_2", "item.underground.salt" })
            if (ItemService.FindReachable(state, itemId) == null)
                ItemService.GrantOnce(state, choiceId + forcedOutcome + itemId, itemId, state.SelectedCommanderId);

        Assert.IsTrue(ExplorationService.Enter(state, scheme, out string reason, true), reason);
        ExplorationStageDefinition root = StageOf(state, scheme, row.Id);
        Assert.IsTrue(ExplorationService.Explore(state, root.Id, out _, out reason), reason);
        Assert.IsTrue(ExplorationService.Attempt(state, root.Id, out ExplorationActionPlan plan, out reason), reason);
        var session = new NarrativeDialogueRuntimeSession();
        Assert.IsTrue(session.Start(dialogues, plan.DialogueId, ExplorationService.Context(state).Hero, state.Narrative,
            out NarrativeDialogueView view, out reason, worldSeedValue: state.WorldSeed, gameState: state), reason);
        Assert.IsTrue(view.AvailableChoices.Any(choice => choice.ChoiceId == choiceId), choiceId);
        NarrativeDialogueSelectionResult result = forcedOutcome == NarrativeCheckForcedOutcome.None
            ? session.SelectChoice(choiceId)
            : session.SelectChoicePreview(choiceId, forcedOutcome);
        Assert.IsTrue(result.DialogueEnded || result.View != null, choiceId);
        if (!result.DialogueEnded)
            Assert.IsTrue(session.SelectChoice(result.View.AvailableChoices.Single().ChoiceId).DialogueEnded, choiceId);

        ExplorationOutcome outcome = ExplorationService.OnDialogueCompleted(state, row.DialogueId);
        Assert.IsNotNull(outcome, choiceId);
        if (!expectBattle)
        {
            Assert.IsEmpty(outcome.ReadyBattleStageId, choiceId);
            Assert.IsNull(ExplorationService.ReadyBattleAfterAction(state, scheme, root), choiceId);
            return;
        }
        Assert.AreEqual(StageOf(state, scheme, row.DialogueBattleId).Id, outcome.ReadyBattleStageId, choiceId);
        Assert.AreEqual(outcome.ReadyBattleStageId, ExplorationService.ReadyBattleAfterAction(state, scheme, root)?.Id, choiceId);
        Assert.IsNotEmpty(outcome.ResultText, choiceId);
        Assert.AreNotEqual(row.ResultText, outcome.ResultText, choiceId);
        Assert.IsNull(ExplorationService.BuildBattleRequest(state), choiceId);
        Assert.IsTrue(ExplorationService.BeginBattle(state, outcome.ReadyBattleStageId, out _, out reason), reason);
        Assert.AreEqual(row.DialogueBattleId, ExplorationService.BuildBattleRequest(state).SourceId, choiceId);
    }

    [Test]
    public void CrossingTheRootsOnlyOpensTheFarLedgeOnSuccess()
    {
        ExplorationDatabaseAsset.ApplyToCatalog();
        ExplorationSituationDefinition ledge = ExplorationCatalog.FindSituation("underground-029.shelf");
        Assert.AreEqual(ExplorationParentOutcome.Succeeded, ledge.ParentOutcome);
        Assert.AreEqual("underground-029", ledge.ParentId);
        Assert.IsFalse(ExplorationCatalog.FindSituation("underground-029.detour").Enabled);
    }

    [Test]
    public void LocalVisitArtworkFillsTheLocationAndEncounterFrames()
    {
        const string prefix = "BattlefieldDatabase/";
        const string events = prefix + "ExplorationEvents/";
        const string backgrounds = prefix + "ExplorationLocations/";
        if (Resources.Load<Texture2D>(events + "combat-060") == null)
            Assert.Ignore("Локальный пакет иллюстраций хранится отдельно от репозитория.");

        ExplorationDatabaseAsset.ApplyToCatalog();
        ExplorationDatabaseAsset asset = ExplorationDatabaseAsset.Load();
        foreach (string id in new[]
        {
            "underground-021", "underground-029", "combat-003", "combat-054", "combat-055",
            "combat-056", "combat-057", "combat-058", "combat-059", "combat-060"
        })
        {
            Texture2D texture = Resources.Load<Texture2D>(events + id);
            Assert.IsNotNull(texture, id);
            Assert.AreEqual(1060, texture.width, id);
            Assert.AreEqual(1484, texture.height, id);
            Assert.AreSame(texture, asset.NarratorPictureFor(id)?.Picture, id);
            string dialogueId = ExplorationCatalog.FindSituation(id)?.DialogueId;
            if (!string.IsNullOrEmpty(dialogueId))
                Assert.AreSame(texture, dialogues.FindDialogue(dialogueId)?.SceneIllustration?.texture, dialogueId);
        }

        foreach (var location in new[]
        {
            (kind: "place.cave", file: "cave"), (kind: "place.combat.road", file: "road"),
            (kind: "place.combat.toll", file: "road"), (kind: "place.combat.ford", file: "river"),
            (kind: "place.combat.swamp", file: "river"), (kind: "place.combat.empty_village", file: "yard"),
            (kind: "place.combat.fields", file: "fields"), (kind: "place.combat.crafts", file: "fields"),
            (kind: "place.combat.tower", file: "outpost"), (kind: "place.combat.watchyard", file: "outpost"),
            (kind: "place.yard", file: "yard"),
        })
        {
            Texture2D texture = Resources.Load<Texture2D>(backgrounds + location.file);
            Assert.IsNotNull(texture, location.kind);
            Assert.AreEqual(1536, texture.width, location.kind);
            Assert.AreEqual(1024, texture.height, location.kind);
            Assert.AreSame(texture, asset.BackgroundFor(ExplorationCatalog.FindScheme(location.kind), location.kind), location.kind);
        }
    }

    // Разброс денег: сумма × коэффициент из [от; до], бросок на партию; без
    // разброса — ровно сумма.
    [Test]
    public void Money_Spread_StaysInRange_AndIsStablePerParty()
    {
        ExplorationSituationDefinition row = new ExplorationSituationDefinition
        {
            Id = "test.silver", Effect = ExplorationEffectKind.Money, Amount = 10, AmountFactorMin = 0.5f, AmountFactorMax = 1.5f
        };
        HashSet<int> seen = new HashSet<int>();
        for (int seed = 1; seed <= 60; seed++)
        {
            GameState state = new GameState { WorldSeed = seed };
            int amount = ExplorationService.RolledAmount(state, "key", row);
            Assert.That(amount, Is.InRange(5, 15));
            Assert.AreEqual(amount, ExplorationService.RolledAmount(state, "key", row), "Повторный расчёт не перебрасывает.");
            seen.Add(amount);
        }
        Assert.Greater(seen.Count, 3, "Суммы действительно разные.");
        Assert.AreEqual(10, ExplorationService.RolledAmount(new GameState { WorldSeed = 5 }, "key",
            new ExplorationSituationDefinition { Effect = ExplorationEffectKind.Money, Amount = 10 }), "Без разброса — ровно сумма.");
        Assert.AreEqual(10, ExplorationService.RolledAmount(new GameState { WorldSeed = 5 }, "key",
            new ExplorationSituationDefinition { Effect = ExplorationEffectKind.Money, Amount = 10, AmountFactorMin = 0f, AmountFactorMax = 0f }),
            "Нули в старых данных — как коэффициент 1.");
        StringAssert.Contains("коэффициент денег «от» больше «до»", string.Join("\n", ExplorationValidator.ValidateSituations(
            new List<ExplorationSituationDefinition> { new ExplorationSituationDefinition { Id = "x", Title = "X", LocationId = "p",
                Effect = ExplorationEffectKind.Money, Amount = 5, AmountFactorMin = 2f, AmountFactorMax = 1f } })));
    }

    [Test]
    public void FailedCheck_RequiresBattleAfterReloadAndLetsThePartyMoveAfterRetreat()
    {
        ExplorationDatabaseAsset.ApplyToCatalog();
        GameState state = NewFreePlay();
        LocationData target = state.Locations.First(location => !location.IsWaypoint);
        target.IsVisibleOnMap = true;
        Assert.IsTrue(state.TryStartExpedition(target.Id, new List<string>(), out string reason), reason);
        state.ActiveExpedition.LocationId = target.Id;
        state.ActiveExpedition.Phase = CommanderState.AtLocation;
        state.ActiveExpedition.Route.Clear();

        ExplorationSchemeDefinition camp = Camp;
        List<string> originalRows = camp.ForcedRowIds;
        List<string> originalPools = camp.SharedPoolIds;
        camp.ForcedRowIds = new List<string> { "underground-051", "underground-051.battle", "cave.pool.coin" };
        camp.SharedPoolIds = new List<string> { ExplorationPools.Cave };
        try
        {
            Assert.IsTrue(ExplorationService.Enter(state, camp, out reason, true), reason);
            ExplorationStageDefinition nest = StageOf(state, camp, "underground-051");
            ExplorationStageDefinition next = StageOf(state, camp, "cave.pool.coin");
            ExplorationService.FindRecord(state, camp, nest.Id).ParentId = camp.EntryStageId;
            ExplorationService.FindRecord(state, camp, next.Id).ParentId = camp.EntryStageId;
            string checkId = ExplorationService.CheckSpec(state, camp, ExplorationService.RowAt(state, camp, nest), nest).CheckId;
            state.WorldSeed = Enumerable.Range(1, 2000).First(seed =>
            {
                NarrativeDeterministicRandom.RollD12Pair(seed, checkId, 1, 0, out int one, out int two);
                return one == 1 && two == 1;
            });
            Assert.IsTrue(ExplorationService.Select(state, next.Id));
            Assert.IsNull(ExplorationService.RequiredBattleAfterFailedCheck(state));

            ExplorationOutcome outcome = Explore(state, nest);
            Assert.IsTrue(outcome.CheckFailed);
            Assert.IsNotEmpty(outcome.ReadyBattleStageId);
            Assert.IsFalse(ExplorationService.Select(state, next.Id));
            Assert.IsFalse(ExplorationService.Explore(state, next.Id, out _, out _));
            ExplorationService.Exit(state);
            Assert.IsTrue(ExplorationService.IsActive(state));

            // Старая партия могла сохранить выбор входа после провала.
            state.LocalExploration.TextSelectedStageId = camp.EntryStageId;
            GameState restored = Reload(state);
            ExplorationService.NormalizeAfterLoad(restored, true);
            Assert.AreEqual(nest.Id, restored.LocalExploration.TextSelectedStageId);
            Assert.AreEqual(outcome.ReadyBattleStageId, ExplorationService.RequiredBattleAfterFailedCheck(restored)?.Id);
            Assert.IsFalse(ExplorationService.Select(restored, camp.EntryStageId));

            Assert.IsTrue(ExplorationService.BeginBattle(restored, outcome.ReadyBattleStageId, out _, out reason), reason);
            ExplorationService.CancelBattle(restored);
            Assert.AreEqual(outcome.ReadyBattleStageId, ExplorationService.RequiredBattleAfterFailedCheck(restored)?.Id);
            Assert.IsTrue(ExplorationService.BeginBattle(restored, outcome.ReadyBattleStageId, out _, out reason), reason);
            ExplorationService.ApplyBattleOutcome(restored, new CampaignBattleResult { Outcome = CampaignBattleOutcome.Retreat });
            Assert.IsNull(ExplorationService.RequiredBattleAfterFailedCheck(restored));
            Assert.IsTrue(ExplorationService.Select(restored, camp.EntryStageId));
        }
        finally
        {
            camp.ForcedRowIds = originalRows;
            camp.SharedPoolIds = originalPools;
        }
    }

    [Test]
    public void FindReward_UsesActualPoolGrantsAndIgnoresAlreadyAppliedKeys()
    {
        const string pool = "pool.test.find-reward";
        const string rope = "test.rope";
        GameState state = NewFreePlay();
        LocationData target = state.Locations.First(location => !location.IsWaypoint);
        target.IsVisibleOnMap = true;
        Assert.IsTrue(state.TryStartExpedition(target.Id, new List<string>(), out string reason), reason);
        state.ActiveExpedition.LocationId = target.Id;
        state.ActiveExpedition.Phase = CommanderState.AtLocation;
        state.ActiveExpedition.Route.Clear();
        ItemCatalog.Current = new ItemCatalogData(new[]
        {
            new ItemDefinition { Id = rope, Name = "Верёвка", Uses = 4, ExplorationPools = new[] { pool } }
        });
        var row = new ExplorationSituationDefinition
        {
            Id = "test.reward.pool", Title = "Тюки", LocationId = pool, Effect = ExplorationEffectKind.RandomItem,
            EffectParam = pool, ItemCountMin = 3, ItemCountMax = 3
        };
        var scheme = new ExplorationSchemeDefinition
        {
            Id = "test.reward.place", SandboxOnly = true, ForcedRowIds = new List<string> { row.Id }
        };
        ExplorationCatalog.SetOverrides(new[] { scheme }, new[] { row });
        Assert.IsTrue(ExplorationService.Enter(state, scheme, out reason, true), reason);
        ExplorationStageDefinition stage = StageOf(state, scheme, row.Id);
        string key = ExplorationService.EffectKey(state, scheme, row, stage);
        Assert.IsNotNull(ItemService.GrantOnce(state, key, rope, state.GetSelectedCommander().Id));

        ExplorationOutcome outcome = Explore(state, stage);
        Assert.IsTrue(outcome.Reward.HasFind);
        Assert.AreEqual(2, outcome.Reward.Items.Single().Count);
        Assert.AreEqual(rope, outcome.Reward.Items.Single().Id);
        Assert.AreEqual(3, state.Inventory.Items.Count(item => item.ItemId == rope));
        Assert.IsNull(ExplorationService.CompletePending(state));
    }

    [Test]
    public void FindReward_GroupsEquivalentCopiesAndKeepsVariantsAndUniqueItemsSeparate()
    {
        ItemCatalog.Current = new ItemCatalogData(new[]
        {
            new ItemDefinition { Id = "torch", Uses = 3 },
            new ItemDefinition { Id = "relic", Unique = true }
        });
        var reward = new FindReward();
        reward.AddItem("torch.1", new ItemInstanceData { ItemId = "torch", UsesLeft = 3 });
        reward.AddItem("relic.1", new ItemInstanceData { ItemId = "relic" });
        reward.AddItem("torch.2", new ItemInstanceData { ItemId = "torch", UsesLeft = 2 });
        reward.AddItem("relic.2", new ItemInstanceData { ItemId = "relic" });
        reward.AddItem("torch.3", new ItemInstanceData { ItemId = "torch", UsesLeft = 3 });
        CollectionAssert.AreEqual(new[] { "torch", "relic", "torch", "relic" }, reward.Items.Select(item => item.Id));
        CollectionAssert.AreEqual(new[] { 2, 1, 1, 1 }, reward.Items.Select(item => item.Count));
    }

    [Test]
    public void FindReward_IgnoresNarrativeItemsAndMoneySpentAndCountsActualPositiveDelta()
    {
        GameState state = NewFreePlay();
        state.ArmyGold = 2;
        NarrativeEvaluationContext context = ExplorationService.Context(state);
        var reward = new FindReward();
        new NarrativeEffect { Type = NarrativeEffectType.GrantItem, StringParam = "flag.item", EffectExecutionId = "tag" }.Apply(context, reward);
        new NarrativeEffect { Type = NarrativeEffectType.ChangeArmyGold, IntParam = -5, EffectExecutionId = "spend" }.Apply(context, reward);
        Assert.AreEqual(0, state.ArmyGold);
        Assert.IsFalse(reward.HasFind);

        var grant = new NarrativeEffect { Type = NarrativeEffectType.ChangeArmyGold, IntParam = 12, EffectExecutionId = "up" };
        grant.Apply(context, reward);
        Assert.AreEqual(12, reward.Gold);
        Assert.AreEqual(12, state.ArmyGold);
        var replay = new FindReward();
        grant.Apply(context, replay);
        Assert.IsFalse(replay.HasFind);
    }

    // Место «Вид места: Пещера» на авторской карте: точка глобальной карты
    // с названием из пула вида и исследованием этого вида; несколько мест
    // одного вида — каждое своё.
    [Test]
    public void MapPlaces_OfPlaceKind_GetPoolNames_AndOpenTheirKind()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 30);
        AuthoredPoint At(int column, int row)
        {
            data.Grid.CellCenter(new WorldMapHexCell(column, row), out double x, out double y);
            return new AuthoredPoint(x, y);
        }
        data.Places.Add(new AuthoredPlace { At = At(10, 6), ExplorationKindId = "place.cave" });
        data.Places.Add(new AuthoredPlace { At = At(30, 20), ExplorationKindId = "place.cave" });
        data.Places.Add(new AuthoredPlace { At = At(20, 12), ExplorationKindId = "place.cave", Name = "Медвежий грот" });
        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 5);
        GameState state = new CampaignSetup { WorldSeed = 5, MapHexesAcross = map.HexesAcross }.CreateCampaign(generatedMap: map);

        List<LocationData> caves = state.Locations.FindAll(location => location.ExplorationKindId == "place.cave");
        Assert.AreEqual(3, caves.Count, "Каждое место вида — своя точка карты.");
        ExplorationSchemeDefinition cave = ExplorationCatalog.FindScheme("place.cave");
        Assert.IsTrue(caves.Exists(location => location.Name == "Медвежий грот"), "Название автора сохраняется.");
        foreach (LocationData location in caves)
        {
            Assert.AreEqual("cave", location.PlaceKind, "Знак карты — пещера.");
            if (location.Name != "Медвежий грот")
                CollectionAssert.Contains(cave.NamePool, location.Name, "Без своего названия — из пула вида.");
            Assert.AreSame(cave, ExplorationCatalog.ForWorldLocation(state, location.Id), "Вход открывает исследование вида.");
        }
    }

    // 07.12.2026: шахты на авторской карте — и «Старая шахта» Базы карты,
    // поставленная несколько раз, и «Вид места: Шахта» — каждая отдельное
    // место со своим ID, своим набором точек из пула «Шахты» и своей меткой.
    [Test]
    public void RepeatedMines_AreSeparatePlaces_WithOwnExploration()
    {
        ExplorationDatabaseAsset.ApplyToCatalog();
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 30);
        AuthoredPoint At(int column, int row)
        {
            data.Grid.CellCenter(new WorldMapHexCell(column, row), out double x, out double y);
            return new AuthoredPoint(x, y);
        }
        data.Places.Add(new AuthoredPlace { At = At(10, 6), LocationId = "mine" });
        data.Places.Add(new AuthoredPlace { At = At(30, 20), LocationId = "mine" });
        data.Places.Add(new AuthoredPlace { At = At(20, 12), LocationId = "mine" });
        data.Places.Add(new AuthoredPlace { At = At(40, 8), ExplorationKindId = FreePlayPlaceKinds.MineKindId });
        Assert.AreEqual("mine №2", AuthoredWorldMapPlaces.DisplayName(data, 1), "В редакторе у каждой шахты свой номер.");
        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 5);
        GameState state = new CampaignSetup { WorldSeed = 5, MapHexesAcross = map.HexesAcross }.CreateCampaign(generatedMap: map);

        ExplorationSchemeDefinition mine = ExplorationCatalog.FindScheme(FreePlayPlaceKinds.MineKindId);
        Assert.IsNotNull(mine, "Вид «Шахта» есть.");
        List<LocationData> mines = state.Locations.FindAll(location => location.PlaceKind == "mine");
        Assert.AreEqual(4, mines.Count, "Каждая поставленная шахта — своя точка карты.");
        Assert.AreEqual(4, mines.Select(location => location.Id).Distinct().Count(), "ID мест разные.");
        Assert.AreEqual(4, mines.Select(location => ExplorationService.PlaceKeyAt(state, mine, location.Id)).Distinct().Count(),
            "Состояние исследования у каждой своё.");
        foreach (LocationData location in mines)
        {
            Assert.AreSame(mine, ExplorationCatalog.ForWorldLocation(state, location.Id), location.Id + ": вход открывает исследование шахты.");
            Assert.IsNotEmpty(ExplorationService.Candidates(state, mine, location.Id), location.Id + ": пул шахт не пуст.");
        }

        // Метка — у обнаруженного места.
        List<LocationData> visible = mines;
        foreach (LocationData location in visible)
        {
            location.IsDiscovered = true;
            location.IsVisibleOnMap = true;
        }
        foreach (LocationData location in visible)
            Assert.IsTrue(WorldMapMarkerService.IsUnexplored(state, location), location.Id + ": до входа — «?».");
        LocalExplorationService.GetOrCreate(state, ExplorationService.PlaceKeyAt(state, mine, visible[0].Id)).Visited = true;
        Assert.IsFalse(WorldMapMarkerService.IsUnexplored(state, visible[0]), "После входа «?» гаснет.");
        Assert.IsTrue(WorldMapMarkerService.IsUnexplored(state, visible[1]), "Соседняя шахта остаётся неисследованной.");
    }

    [Test]
    public void Validator_ReportsBrokenData()
    {
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.SharedPoolIds.Clear();
        List<ExplorationSituationDefinition> rows = new List<ExplorationSituationDefinition>
        {
            new ExplorationSituationDefinition { Id = "a", Title = "Деньги", LocationId = "pool.x", Effect = ExplorationEffectKind.Money, Weight = -1 },
            new ExplorationSituationDefinition { Id = "a", Title = "Сцена", LocationId = "pool.x", DialogueId = "no_such_dialogue" },
            new ExplorationSituationDefinition { Id = "b", Title = "После", LocationId = "pool.x", ParentId = "nope" },
            new ExplorationSituationDefinition { Id = "c", Title = "Бой", LocationId = "pool.x", Kind = ExplorationActionKind.Battle }
        };
        StringAssert.Contains("не подключён ни один пул", string.Join("\n", ExplorationValidator.Validate(scheme, rows)));
        string all = string.Join("\n", ExplorationValidator.ValidateSituations(rows, id => false));
        StringAssert.Contains("повторяется ID", all);
        StringAssert.Contains("деньги без суммы", all);
        StringAssert.Contains("отрицательный вес", all);
        StringAssert.Contains("нет сцены", all);
        StringAssert.Contains("идёт за неизвестной строкой", all);
        StringAssert.Contains("схватка без противников", all);
    }
}
