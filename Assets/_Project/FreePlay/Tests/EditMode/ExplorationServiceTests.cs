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

    private static GameState AtMine(GameState state)
    {
        LocationData mine = state.FindLocation(FreePlayMineExploration.MapPlaceId);
        Assert.IsNotNull(mine, "Шахта есть на карте.");
        mine.IsVisibleOnMap = true;
        mine.IsDiscovered = true;
        Assert.IsTrue(state.TryStartExpedition(FreePlayMineExploration.MapPlaceId, new List<string> { "garrick", "torvin" }, out string message, "ostafiy"), message);
        state.ActiveExpedition.Phase = CommanderState.AtLocation;
        return state;
    }

    private static ExplorationSchemeDefinition Mine => ExplorationCatalog.FindScheme(FreePlayMineExploration.SchemeId);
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
    public void Schemes_AreValid_WithExistingDialogues()
    {
        CollectionAssert.IsEmpty(ExplorationValidator.Validate(Mine, ExplorationCatalog.Situations, id => dialogues.FindDialogue(id) != null));
        CollectionAssert.IsEmpty(ExplorationValidator.Validate(Camp, ExplorationCatalog.Situations, id => dialogues.FindDialogue(id) != null));
        CollectionAssert.IsEmpty(ExplorationValidator.ValidateSituations(ExplorationCatalog.Situations, id => dialogues.FindDialogue(id) != null));
    }

    [TestCase(FreePlayMineExploration.SchemeId, PlaceArena.Mine)]
    [TestCase("place.cave", PlaceArena.Cave)]
    [TestCase("place.burrow", PlaceArena.Lair)]
    public void AuthoredUndergroundKinds_KeepTheirArenaTheme(string schemeId, string expectedTheme)
    {
        ExplorationDatabaseAsset.ApplyToCatalog();
        ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme(schemeId);
        Assert.IsNotNull(scheme);
        Assert.AreEqual(expectedTheme, PlaceArena.ResolveTheme(string.Empty, scheme, 0));
    }

    [Test]
    public void LairCardsKeepBypassRetreatAndClearingSeparate()
    {
        ExplorationDatabaseAsset asset = ExplorationDatabaseAsset.Load();
        ItemDatabaseRuntime.Apply(ItemDatabaseRuntime.Load());
        GameState state = AtMine(NewFreePlay());
        for (int number = 1; number <= 72; number++)
        {
            string id = "lair-" + number.ToString("D2");
            ExplorationSituationDefinition row = asset.situations.Single(candidate => candidate.Id == id);
            List<ExplorationSituationDefinition> branch = asset.situations.FindAll(candidate =>
                candidate.Id == id || candidate.Id.StartsWith(id + ".", System.StringComparison.Ordinal));
            var scheme = new ExplorationSchemeDefinition
            {
                Id = "test." + id, SandboxOnly = true, SharedPoolIds = new List<string> { row.LocationId },
                PoolPointsMin = branch.Count, PoolPointsMax = branch.Count,
                ForcedRowIds = branch.Select(candidate => candidate.Id).ToList(),
            };
            ExplorationCatalog.SetOverrides(asset.schemes.Concat(new[] { scheme }), asset.situations);
            Assert.IsTrue(ExplorationService.Enter(state, scheme, out string reason, true), id + " " + reason);
            ExplorationStageDefinition root = StageOf(state, scheme, id);
            Assert.IsFalse(ExplorationService.CanBypassBattle(state, scheme, root), id);
            Assert.IsTrue(ExplorationService.Explore(state, root.Id, out _, out reason), id + " " + reason);
            Assert.IsTrue(ExplorationService.IsBattleAvailable(state, scheme, root), id);
            var following = branch.Skip(1).Select(part => StageOf(state, scheme, part.Id)).ToList();
            Assert.IsTrue(following.All(point => !ExplorationService.IsStageVisible(state, scheme, point)), id);

            ExplorationOutcome bypass = ExplorationService.Skip(state, root.Id);
            Assert.IsNotNull(bypass, id);
            Assert.AreEqual(row.BattleBypassMinutes, bypass.Minutes, id);
            Assert.AreEqual(row.SkipText, bypass.ResultText, id);
            Assert.IsFalse(bypass.StageCompletedNow, id);
            Assert.IsNull(ExplorationService.Skip(state, root.Id), id);
            Assert.IsNull(ExplorationService.BuildBattleRequest(state), id);
            Assert.IsTrue(following.All(point => !ExplorationService.IsStageVisible(state, scheme, point)), id);

            Assert.IsTrue(ExplorationService.BeginBattle(state, root.Id, out _, out reason), id + " " + reason);
            CampaignBattleRequest first = ExplorationService.BuildBattleRequest(state);
            Assert.AreEqual(id, first.SourceId);
            Assert.AreEqual(row.ArenaTheme, first.ArenaTheme, id);
            Assert.IsTrue(first.AllowRetreat, id);
            foreach (ExplorationEnemyEntry enemy in row.Enemies)
                Assert.That(first.Enemies.Count(unit => unit.UnitTypeId == enemy.UnitTypeId),
                    Is.InRange(enemy.CountMin, enemy.CountMax), id + " " + enemy.UnitTypeId);
            Assert.AreEqual(row.RetreatText, ExplorationService.ApplyBattleOutcome(state, new CampaignBattleResult
            {
                Outcome = CampaignBattleOutcome.Retreat,
                Enemies = first.Enemies.Select(enemy => new CampaignBattleEnemyRecord
                    { InstanceId = enemy.InstanceId, HitPoints = 1 }).ToList(),
            }).ResultText, id);
            Assert.IsTrue(following.All(point => !ExplorationService.IsStageVisible(state, scheme, point)), id);
            ExplorationService.Exit(state);
            Assert.IsTrue(ExplorationService.Enter(state, scheme, out reason, true), id + " " + reason);
            Assert.IsFalse(ExplorationService.CanBypassBattle(state, scheme, root), id);

            Assert.IsTrue(ExplorationService.BeginBattle(state, root.Id, out _, out reason), id + " " + reason);
            CampaignBattleRequest second = ExplorationService.BuildBattleRequest(state);
            CollectionAssert.AreEqual(first.Enemies.Select(enemy => enemy.InstanceId), second.Enemies.Select(enemy => enemy.InstanceId), id);
            Assert.IsTrue(second.Enemies.All(enemy => enemy.CurrentHitPoints == 1), id);
            Assert.AreEqual(first.Seed, second.Seed, id);
            ExplorationOutcome victory = ExplorationService.ApplyBattleOutcome(state, new CampaignBattleResult
                { Outcome = CampaignBattleOutcome.Victory });
            Assert.IsTrue(victory.StageCompletedNow, id);
            Assert.AreEqual(row.VictoryText, victory.ResultText, id);
            Assert.IsFalse(ExplorationService.IsBattleAvailable(state, scheme, root), id);

            foreach (ExplorationStageDefinition point in following)
            {
                ExplorationStageDefinition parent = ExplorationService.ParentOf(state, scheme, point);
                Assert.IsTrue(ExplorationService.IsStageCompleted(state, scheme, parent), id);
                Assert.IsTrue(ExplorationService.IsStageVisible(state, scheme, point), id);
                ExplorationSituationDefinition part = ExplorationService.RowAt(state, scheme, point);
                ExplorationOutcome outcome = Explore(state, point);
                Assert.IsTrue(outcome.StageCompletedNow, part.Id);
                Assert.AreEqual(part.ResultText, outcome.ResultText, part.Id);
                if (part.Effect == ExplorationEffectKind.Item)
                    Assert.IsNotEmpty(outcome.ItemName, part.Id);
                if (part.Effect == ExplorationEffectKind.Money)
                    Assert.AreEqual(part.Amount, outcome.GoldFound, part.Id);
                Assert.IsFalse(ExplorationService.CanAttempt(state, scheme, point), part.Id);
            }
            ExplorationService.Exit(state);
        }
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

    [Test]
    public void SelectedCombatDialogues_RespectPeacefulChoicesAndBothCheckOutcomes()
    {
        ExplorationDatabaseAsset.ApplyToCatalog();
        ItemCatalog.Current = Resources.Load<ItemDatabaseAsset>(ItemDatabaseAsset.ResourcesPath).ToCatalog();
        GameState state = AtMine(NewFreePlay());
        var scheme = new ExplorationSchemeDefinition
        {
            Id = "test.combat-choices",
            SandboxOnly = true
        };
        ExplorationCatalog.RegisterDefault(scheme);
        ExplorationSituationDefinition[] roots = ExplorationCatalog.Situations
            .Where(row => row.Id.StartsWith("combat-", System.StringComparison.Ordinal) && string.IsNullOrEmpty(row.ParentId))
            .ToArray();
        Assert.IsNotEmpty(roots);
        int checks = 0;
        var issues = new List<string>();
        foreach (ExplorationSituationDefinition row in roots)
        {
            dialogues.CollectValidationIssuesForDialogue(row.DialogueId, issues);
            scheme.SharedPoolIds = new List<string> { row.LocationId };
            scheme.ForcedRowIds = new List<string> { row.Id, row.DialogueBattleId };
            scheme.ForcedRowIds.AddRange(row.AlternateDialogueBattleIds);
            foreach (string battleId in scheme.ForcedRowIds.Skip(1))
                Assert.IsTrue(ExplorationCatalog.FindSituation(battleId).InPool(row.LocationId), battleId);

            DialogueDefinitionData dialogue = dialogues.FindDialogue(row.DialogueId);
            foreach (DialogueChoiceData choice in dialogue.Nodes.Single(node => node.Id == dialogue.StartNodeId).Choices)
            {
                if (choice.IsExit)
                    continue;
                CheckCombatDialogueOutcome(state, scheme, row, choice.ChoiceId,
                    choice.IsActiveCheck ? NarrativeCheckForcedOutcome.ForceSuccess : NarrativeCheckForcedOutcome.None, false);
                if (!choice.IsActiveCheck)
                    continue;
                CheckCombatDialogueOutcome(state, scheme, row, choice.ChoiceId, NarrativeCheckForcedOutcome.ForceFailure, true);
                checks++;
            }
        }
        Assert.AreEqual(7, checks);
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
    public void RopeIsSpentOnceAndAChangedBranchWaitsForReturn()
    {
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.rope-return";
        scheme.SharedPoolIds = new List<string> { "pool.rope-return" };
        scheme.ForcedRowIds = new List<string> { "test.rope", "test.return" };
        ExplorationCatalog.RegisterDefault(scheme, new[]
        {
            new ExplorationSituationDefinition
            {
                Id = "test.rope", Title = "Крюк", LocationId = "pool.rope-return",
                RequiredItemId = ItemCatalog.RopeWithHooks, SpendRequiredItem = true
            },
            new ExplorationSituationDefinition
            {
                Id = "test.return", Title = "Дальний уступ", LocationId = "pool.rope-return",
                ParentId = "test.rope", ParentOutcome = ExplorationParentOutcome.Completed, AfterReturn = true
            }
        });
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, scheme, out string reason, true), reason);
        ExplorationStageDefinition rope = StageOf(state, scheme, "test.rope");
        ExplorationStageDefinition next = StageOf(state, scheme, "test.return");
        Assert.IsTrue(ExplorationService.Explore(state, rope.Id, out _, out reason), reason);
        Assert.IsFalse(ExplorationService.Attempt(state, rope.Id, out _, out _));
        string hero = state.GetSelectedCommander().Id;
        ItemService.GrantOnce(state, "fixture.rope.1", ItemCatalog.RopeWithHooks, hero);
        ItemService.GrantOnce(state, "fixture.rope.2", ItemCatalog.RopeWithHooks, hero);
        Assert.IsTrue(ExplorationService.Attempt(state, rope.Id, out _, out reason), reason);
        Assert.IsNotNull(ExplorationService.CompletePending(state));
        Assert.IsNull(ExplorationService.CompletePending(state));
        Assert.AreEqual(1, ItemService.OwnedBy(state, hero).Count(item => item.ItemId == ItemCatalog.RopeWithHooks));
        Assert.IsFalse(ExplorationService.IsStageVisible(state, scheme, next));

        state = Reload(state);
        Assert.IsFalse(ExplorationService.IsStageVisible(state, scheme, next), "Загрузка внутри не считается новым визитом.");
        ExplorationService.Exit(state);
        Assert.IsTrue(ExplorationService.Enter(state, scheme, out reason, true), reason);
        Assert.IsTrue(ExplorationService.IsStageVisible(state, scheme, next));
        Assert.AreEqual(1, ItemService.OwnedBy(state, hero).Count(item => item.ItemId == ItemCatalog.RopeWithHooks));
    }

    [Test]
    public void NestFailureQueuesItsBattleAndOnlyVictoryOpensTheDeepBranch()
    {
        ExplorationDatabaseAsset asset = Resources.Load<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.ResourcesPath);
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.nest";
        scheme.SharedPoolIds = new List<string> { "pool.mine" };
        scheme.ForcedRowIds = new List<string> { "underground-051", "underground-051.battle", "underground-051.after", "underground-051.safe" };
        List<ExplorationSituationDefinition> rows = asset.situations.FindAll(row => scheme.ForcedRowIds.Contains(row.Id))
            .Select(row => JsonUtility.FromJson<ExplorationSituationDefinition>(JsonUtility.ToJson(row))).ToList();
        ExplorationSituationDefinition testRow = rows.Single(row => row.Id == "underground-051");
        testRow.CheckCompetencyId = string.Empty;
        testRow.CheckDifficulty = NarrativeDifficulty.Legendary;
        ExplorationCatalog.SetOverrides(new[] { scheme }, rows);
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, scheme, out string reason, true), reason);
        ExplorationStageDefinition nest = StageOf(state, scheme, testRow.Id);
        ExplorationStageDefinition deeper = StageOf(state, scheme, "underground-051.after");
        ExplorationOutcome outcome = Explore(state, nest);
        Assert.IsTrue(outcome.CheckFailed);
        Assert.IsFalse(ExplorationService.IsStageVisible(state, scheme, StageOf(state, scheme, "underground-051.safe")));
        Assert.IsFalse(ExplorationService.IsStageVisible(state, scheme, deeper));
        Assert.AreEqual(StageOf(state, scheme, "underground-051.battle").Id, outcome.ReadyBattleStageId);
        Assert.IsFalse(scheme.Stages.Any(stage => stage.Id == outcome.ReadyBattleStageId));
        // Партия из прежней версии: для дочерней схватки не хватило слота.
        LocalExplorationService.Find(state, ExplorationService.PlaceKey(state, scheme)).ExplorationRecords
            .RemoveAll(record => record.StageId == outcome.ReadyBattleStageId);
        state = Reload(state);
        ExplorationService.NormalizeAfterLoad(state, true);
        ExplorationStageDefinition ready = ExplorationService.ReadyBattleAfterAction(state, scheme, nest);
        Assert.AreEqual(outcome.ReadyBattleStageId, ready?.Id);
        Assert.AreEqual(outcome.ResultText, ExplorationService.StageResultText(state, scheme, nest));
        Assert.IsNull(ExplorationService.BuildBattleRequest(state));
        Assert.IsTrue(ExplorationService.BeginBattle(state, ready.Id, out _, out reason), reason);
        CampaignBattleRequest battle = ExplorationService.BuildBattleRequest(state);
        Assert.AreEqual("forest_beast", battle.Enemies.Single().UnitTypeId);
        ExplorationService.ApplyBattleOutcome(state, new CampaignBattleResult { Outcome = CampaignBattleOutcome.Retreat });
        Assert.IsFalse(ExplorationService.IsStageVisible(state, scheme, deeper));
        Assert.IsTrue(ExplorationService.BeginBattle(state, ready.Id, out _, out reason), reason);
        ExplorationService.ApplyBattleOutcome(state, new CampaignBattleResult { Outcome = CampaignBattleOutcome.Victory });
        Assert.IsTrue(ExplorationService.IsStageVisible(state, scheme, deeper));
        Assert.IsNull(ExplorationService.ReadyBattleAfterAction(state, scheme, nest));
        Assert.AreEqual(nest.Id, state.LocalExploration.TextSelectedStageId);
        Assert.IsNotEmpty(ExplorationService.BattleStepResult(state, scheme, nest));
    }

    [Test]
    public void CartStillHasItsBattleWhenTheEncounterUsesTheLastMapSlot()
    {
        ExplorationDatabaseAsset asset = ExplorationDatabaseAsset.Load();
        ExplorationSituationDefinition cart = JsonUtility.FromJson<ExplorationSituationDefinition>(
            JsonUtility.ToJson(asset.situations.Single(row => row.Id == "combat-051")));
        ExplorationSituationDefinition battle = JsonUtility.FromJson<ExplorationSituationDefinition>(
            JsonUtility.ToJson(asset.situations.Single(row => row.Id == cart.DialogueBattleId)));
        cart.Enabled = true;
        battle.Enabled = true;
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.full-map";
        scheme.SharedPoolIds = new List<string> { cart.LocationId };
        scheme.PoolPointsMin = scheme.PoolPointsMax = 1;
        var rows = new List<ExplorationSituationDefinition>();
        string parentId = string.Empty;
        for (int i = 1; i < scheme.SlotCount; i++)
        {
            string id = "test.full-map." + i;
            rows.Add(new ExplorationSituationDefinition { Id = id, Title = id, LocationId = cart.LocationId,
                Required = i == 1, ParentId = parentId });
            parentId = id;
        }
        cart.ParentId = parentId;
        rows.Add(cart);
        rows.Add(battle);
        ExplorationCatalog.SetOverrides(new[] { scheme }, rows);
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, scheme, out string reason, true), reason);

        ExplorationStageDefinition cartStage = StageOf(state, scheme, cart.Id);
        Assert.AreEqual(scheme.Stages.Last().Id, cartStage.Id);
        ExplorationStageDefinition battleStage = StageOf(state, scheme, battle.Id);
        Assert.AreEqual(cartStage.Id, ExplorationService.ParentOf(state, scheme, battleStage)?.Id);
        Assert.IsFalse(scheme.Stages.Any(stage => stage.Id == battleStage.Id));
    }

    [Test]
    public void DisabledPointKeepsItsProgressAndHidesItsBranchAfterLoad()
    {
        var first = new ExplorationSituationDefinition
        {
            Id = "test.switch.first", Title = "Начало", LocationId = ExplorationPools.Mine,
            AtEntrance = true, Required = true, Enabled = false,
        };
        var next = new ExplorationSituationDefinition
        {
            Id = "test.switch.next", Title = "Продолжение", LocationId = ExplorationPools.Mine,
            ParentId = first.Id, ParentOutcome = ExplorationParentOutcome.Completed,
        };
        ExplorationCatalog.SetOverrides(null, new[] { first, next });
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, Mine, out string reason), reason);
        CollectionAssert.AreEqual(new[] { Mine.EntryStageId }, ExplorationService.VisibleStages(state, Mine).Select(stage => stage.Id));
        ExplorationService.Exit(state);

        first.Enabled = true;
        Assert.IsTrue(ExplorationService.Enter(state, Mine, out reason), reason);
        ExplorationStageDefinition firstStage = StageOf(state, Mine, first.Id);
        ExplorationStageDefinition nextStage = StageOf(state, Mine, next.Id);
        Assert.IsTrue(Explore(state, firstStage).StageCompletedNow);
        Assert.IsTrue(ExplorationService.IsStageVisible(state, Mine, nextStage));

        first.Enabled = false;
        state = Reload(state);
        ExplorationService.NormalizeAfterLoad(state);
        Assert.AreEqual(Mine.EntryStageId, state.LocalExploration.TextSelectedStageId);
        CollectionAssert.AreEqual(new[] { Mine.EntryStageId }, ExplorationService.VisibleStages(state, Mine).Select(stage => stage.Id));
        Assert.IsTrue(ExplorationService.FindRecord(state, Mine, firstStage.Id).Completed);

        first.Enabled = true;
        Assert.IsTrue(ExplorationService.IsStageCompleted(state, Mine, firstStage));
        Assert.IsTrue(ExplorationService.IsStageVisible(state, Mine, nextStage));
    }

    [Test]
    public void MergedCaveKeepsItsLegacySaveKeyAndVisitCount()
    {
        ExplorationDatabaseAsset.ApplyToCatalog();
        GameState state = AtMine(NewFreePlay());
        LocationData mine = state.FindLocation(FreePlayMineExploration.MapPlaceId);
        mine.ExplorationKindId = "place.underground.water";
        const string oldKind = "place.underground.water";
        string key = oldKind + "@" + mine.Id;
        state.LocalExploration.TextLocationId = oldKind;
        state.LocalExploration.TextPlaceId = mine.Id;
        LocalLocationStateData old = LocalExplorationService.GetOrCreate(state, key);
        old.ExplorationPoolGenerated = true;
        old.ExplorationVisits = 3;
        state = Reload(state);
        ExplorationService.NormalizeAfterLoad(state, true);
        ExplorationSchemeDefinition merged = ExplorationService.ActiveScheme(state);
        Assert.AreEqual("place.cave", merged?.Id);
        Assert.AreEqual(key, ExplorationService.PlaceKey(state, merged));
        Assert.AreEqual(3, LocalExplorationService.Find(state, key).ExplorationVisits);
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

    [Test]
    public void Mine_IsPlaceKind_AssignedToMapPlace_CampOnlyInSandbox()
    {
        GameState state = NewFreePlay();
        Assert.AreEqual(FreePlayMineExploration.SchemeId, ExplorationCatalog.ForWorldLocation(state, FreePlayMineExploration.MapPlaceId)?.Id);
        Assert.IsTrue(ExplorationCatalog.Schemes.Any(s => s.Id == FreePlayCampExploration.SchemeId && s.SandboxOnly));
        Assert.IsTrue(ExplorationCatalog.SituationsInPool(ExplorationPools.Cave).Count >= 8, "Пул пещер наполнен.");
    }

    [Test]
    public void Mine_OnlyEntryAndItsNeighboursVisible_NewPointsAreUnknown()
    {
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, Mine, out string reason), reason);
        List<ExplorationStageDefinition> picked = Picked(state, Mine);
        Assert.That(picked.Count, Is.InRange(FreePlayMineExploration.PointsMin, FreePlayMineExploration.PointsMax), "16–20 точек.");
        StageOf(state, Mine, "mine.pool.lair");

        List<ExplorationStageDefinition> visible = ExplorationService.VisibleStages(state, Mine);
        Assert.Less(visible.Count, picked.Count + 1, "Скрыто всё, кроме входа и первых точек.");
        foreach (ExplorationStageDefinition stage in visible.Where(s => !ExplorationService.IsEntry(Mine, s)))
        {
            Assert.AreEqual(Mine.EntryStageId, ExplorationService.ParentOf(state, Mine, stage).Id, "Видны только точки у входа.");
            Assert.AreEqual(ExplorationStageStatus.Unknown, ExplorationService.StageStatus(state, Mine, stage));
            Assert.AreEqual(ExplorationService.UnknownTitle, ExplorationService.StageTitle(state, Mine, stage), "Не подписана до исследования.");
        }
        (float entryX, float entryY) = ExplorationService.Position(state, Mine, Mine.EntryStage);
        Assert.Greater(entryX, 0.75f, "Вход — у правого края, ближе к окну диалога.");
        Assert.Greater(entryY, 0.75f);
        Assert.AreEqual(0f, ExplorationService.Progress(state, Mine));
    }

    [Test]
    public void Layout_IsRandomPerGame_StableAfterReload_NoOverlaps()
    {
        GameState a = AtMine(NewFreePlay(11));
        GameState b = AtMine(NewFreePlay(11));
        ExplorationService.Enter(a, Mine, out _);
        ExplorationService.Enter(b, Mine, out _);
        List<string> first = Signature(a, Mine);
        CollectionAssert.AreEqual(first, Signature(b, Mine), "Одно зерно — одна схема.");
        bool differs = false;
        foreach (int seed in new[] { 12, 13, 14 })
        {
            GameState other = AtMine(NewFreePlay(seed));
            ExplorationService.Enter(other, Mine, out _);
            differs |= !Signature(other, Mine).SequenceEqual(first);
        }
        Assert.IsTrue(differs, "Каждая новая партия получает свою схему.");
        GameState loaded = Reload(a);
        loaded.LocalExploration.TextLocationId = Mine.Id;
        CollectionAssert.AreEqual(first, Signature(loaded, Mine), "Схема пережила загрузку.");

        List<(float X, float Y)> points = Mine.Stages.Where(s => ExplorationService.IsPicked(a, Mine, s))
            .Select(s => ExplorationService.Position(a, Mine, s)).ToList();
        for (int i = 0; i < points.Count; i++)
        {
            Assert.That(points[i].X, Is.InRange(0.03f, 0.94f));
            Assert.That(points[i].Y, Is.InRange(0.06f, 0.94f));
            for (int j = i + 1; j < points.Count; j++)
                Assert.GreaterOrEqual(ExplorationLayout.Distance(1.5f, points[i].X, points[i].Y, points[j].X, points[j].Y), 0.06f, "Точки не налезают друг на друга.");
        }
    }

    [Test]
    public void Exploring_RevealsTitle_ThenChildren_AndCostsShownMinutes()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, Mine, out _);
        ExplorationStageDefinition target = Picked(state, Mine).First(stage =>
        {
            ExplorationSituationDefinition row = ExplorationService.RowAt(state, Mine, stage);
            return string.IsNullOrEmpty(row.DialogueId) && !ExplorationService.IsBattle(row) && row.RevealWhen.Conditions.Count == 0 &&
                   Mine.Stages.Any(child => ExplorationService.ParentOf(state, Mine, child) == stage && ExplorationService.IsPicked(state, Mine, child) &&
                                            ExplorationService.RowAt(state, Mine, child).RevealWhen.Conditions.Count == 0);
        });
        OpenPathTo(state, Mine, target);
        Assert.AreEqual(ExplorationStageStatus.Unknown, ExplorationService.StageStatus(state, Mine, target));
        ExplorationStageDefinition child = Mine.Stages.First(stage => ExplorationService.ParentOf(state, Mine, stage) == target &&
                                                                     ExplorationService.IsPicked(state, Mine, stage) &&
                                                                     ExplorationService.RowAt(state, Mine, stage).RevealWhen.Conditions.Count == 0);
        Assert.IsFalse(ExplorationService.IsStageVisible(state, Mine, child), "Следующая точка и путь к ней скрыты.");

        Assert.AreEqual(15, ExplorationService.DisplayedMinutes(state, Mine, target), "«Исследовать» — цена вида.");
        ExplorationOutcome outcome = Explore(state, target);
        Assert.AreEqual(0, outcome.Minutes, "Действие после «Исследовать» времени не добавляет.");
        Assert.IsTrue(outcome.StageCompletedNow);
        Assert.AreEqual(ExplorationService.RowAt(state, Mine, target).Title, ExplorationService.StageTitle(state, Mine, target));
        Assert.IsTrue(ExplorationService.HasActed(state, Mine, target), "Есть строка «что сделал отряд».");
        Assert.IsFalse(string.IsNullOrWhiteSpace(ExplorationService.StageResultText(state, Mine, target)));
        Assert.IsTrue(ExplorationService.IsStageVisible(state, Mine, child), "После исследования открылась следующая точка.");
        Assert.IsFalse(ExplorationService.Explore(state, target.Id, out _, out _), "Повторно не исследуется.");
    }

    // 03.12.2026: схватка — противники, поле и тексты в строке точки;
    // поле — генерируемая арена вида места, постоянная для точки.
    [Test]
    public void Mine_Lair_BattleFromRow_RetreatKeepsWounds_VictoryCompletes()
    {
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, Mine, out string reason), reason);
        ExplorationStageDefinition lair = StageOf(state, Mine, "mine.pool.lair");
        OpenPathTo(state, Mine, lair);
        Assert.IsTrue(ExplorationService.Explore(state, lair.Id, out ExplorationActionPlan reveal, out reason), reason);
        Assert.IsTrue(ExplorationService.IsBattleAvailable(state, Mine, lair), "Схватка доступна после исследования.");

        Assert.IsTrue(ExplorationService.BeginBattle(state, lair.Id, out int _, out reason), reason);
        CampaignBattleRequest request = ExplorationService.BuildBattleRequest(state);
        Assert.IsNotNull(request);
        Assert.AreEqual(CampaignBattleSourceKind.Local, request.SourceKind);
        Assert.AreEqual(PlaceArena.Mine, request.ArenaTheme, "Тема — из строки (шахта).");
        Assert.AreEqual("random", request.ArenaForm);
        Assert.That(request.Enemies.Count, Is.InRange(1, 2), "Звери — по строке: от 1 до 2.");
        Assert.IsTrue(request.Enemies.All(e => e.UnitTypeId == "forest_beast" && e.Count == 1 && !string.IsNullOrEmpty(e.InstanceId)));
        Assert.IsNotEmpty(request.Participants, "В бой идут присутствующие.");
        int seed = request.Seed;
        int count = request.Enemies.Count;

        // Отход: раны зверей остаются, точка не пройдена.
        CampaignBattleResult retreat = new CampaignBattleResult { BattleId = request.BattleId, Outcome = CampaignBattleOutcome.Retreat, SourceKind = CampaignBattleSourceKind.Local };
        foreach (CampaignBattleEnemy enemy in request.Enemies)
            retreat.Enemies.Add(new CampaignBattleEnemyRecord { UnitTypeId = enemy.UnitTypeId, InstanceId = enemy.InstanceId, HitPoints = 3 });
        ExplorationOutcome outcome = ExplorationService.ApplyBattleOutcome(state, retreat);
        Assert.IsNotNull(outcome);
        Assert.IsFalse(ExplorationService.IsStageCompleted(state, Mine, lair));
        Assert.IsTrue(ExplorationService.IsBattleAvailable(state, Mine, lair), "Туда можно вернуться.");

        GameState loaded = Reload(state);
        Assert.IsTrue(ExplorationService.BeginBattle(loaded, lair.Id, out _, out reason), reason);
        CampaignBattleRequest again = ExplorationService.BuildBattleRequest(loaded);
        Assert.AreEqual(seed, again.Seed, "Поле точки — то же.");
        Assert.AreEqual(count, again.Enemies.Count, "Те же звери.");
        Assert.IsTrue(again.Enemies.All(e => e.CurrentHitPoints == 3), "Раны сохранились.");
        Assert.AreNotEqual(request.BattleId, again.BattleId, "Новая попытка — новый бой.");

        // Победа: звери мертвы, точка пройдена, схватки больше нет.
        CampaignBattleResult won = new CampaignBattleResult { BattleId = again.BattleId, Outcome = CampaignBattleOutcome.Victory, SourceKind = CampaignBattleSourceKind.Local };
        foreach (CampaignBattleEnemy enemy in again.Enemies)
            won.Enemies.Add(new CampaignBattleEnemyRecord { UnitTypeId = enemy.UnitTypeId, InstanceId = enemy.InstanceId, Defeated = true });
        outcome = ExplorationService.ApplyBattleOutcome(loaded, won);
        Assert.IsTrue(outcome.StageCompletedNow);
        Assert.IsTrue(ExplorationService.IsStageCompleted(loaded, Mine, lair));
        Assert.IsFalse(ExplorationService.IsBattleAvailable(loaded, Mine, lair));
    }

    [Test]
    public void Camp_RowsFromPool_SilverOnce_TrailAfterEdge()
    {
        GameState state = null;
        ExplorationStageDefinition silver = null;
        foreach (int seed in Enumerable.Range(1, 60))
        {
            state = AtMine(NewFreePlay(seed));
            Assert.IsTrue(ExplorationService.Enter(state, Camp, out string reason, true), reason);
            silver = ExplorationService.StageOfRow(state, Camp, FreePlayCampExploration.SilverRowId);
            if (silver != null)
                break;
        }
        Assert.IsNotNull(silver, "Навес выпадает хотя бы в одной из партий.");
        Assert.That(Picked(state, Camp).Count, Is.InRange(FreePlayCampExploration.PointsMin, FreePlayCampExploration.PointsMax + 1));
        OpenPathTo(state, Camp, silver);
        int gold = state.ArmyGold;
        ExplorationOutcome outcome = Explore(state, silver);
        Assert.AreEqual(gold + 2, state.ArmyGold, "Ровно два.");
        CollectionAssert.Contains(outcome.Reports, "+2 зол.");
        GameState loaded = Reload(state);
        loaded.LocalExploration.TextLocationId = Camp.Id;
        Assert.IsFalse(ExplorationService.Explore(loaded, silver.Id, out _, out _), "После загрузки повторного начисления нет.");
        Assert.AreEqual(gold + 2, loaded.ArmyGold);

        foreach (ExplorationStageDefinition stage in Camp.Stages)
        {
            if (ExplorationService.RowAt(state, Camp, stage)?.Id == FreePlayCampExploration.TrailRowId)
                Assert.AreEqual(FreePlayCampExploration.EdgeRowId,
                    ExplorationService.RowAt(state, Camp, ExplorationService.ParentOf(state, Camp, stage)).Id, "Борозда — после края стоянки.");
        }
    }

    [Test]
    public void PoolItem_FoundOnce_FromItemsMarkedForPool()
    {
        ItemCatalogData previous = ItemCatalog.Current;
        try
        {
            List<ItemDefinition> items = ItemCatalog.DefaultDefinitions();
            items.Add(new ItemDefinition { Id = "item.test.pick", Name = "Тестовое кайло", Kind = ItemKind.Weapon, ExplorationPools = new[] { "pool.test" } });
            items.Add(new ItemDefinition { Id = "item.test.cup", Name = "Тестовая чаша", Kind = ItemKind.TradeGood, ExplorationPools = new[] { "pool.other" } });
            ItemCatalog.Current = new ItemCatalogData(items);

            ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
            scheme.Id = "test.item_pool";
            scheme.SharedPoolIds = new List<string> { "pool.test" };
            scheme.PoolPointsMin = 1;
            scheme.PoolPointsMax = 1;
            ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>
            {
                new ExplorationSituationDefinition
                {
                    Id = "test.find", Title = "Находка", LocationId = "pool.test", ActionLabel = "Поднять камень",
                    ResultText = "Под камнем — {item}.", Effect = ExplorationEffectKind.RandomItem
                }
            });
            GameState state = AtMine(NewFreePlay());
            ExplorationService.Enter(state, scheme, out _, true);
            ExplorationStageDefinition slot = Picked(state, scheme).Single();
            Assert.AreEqual(ExplorationStageStatus.Unknown, ExplorationService.StageStatus(state, scheme, slot), "Первая точка у входа видна как «?».");
            int before = ItemService.Get(state).Items.Count;
            ExplorationOutcome outcome = Explore(state, slot);
            Assert.AreEqual("Под камнем — Тестовое кайло.", outcome.ResultText, "Вещь — только из отмеченных для этого пула.");
            Assert.AreEqual(before + 1, ItemService.Get(state).Items.Count);
            CollectionAssert.Contains(outcome.Reports, "Находка: Тестовое кайло.");
        }
        finally
        {
            ItemCatalog.Current = previous;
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

    // Варианты итога равноценны основному: «ничего» (основной итог), вещь и
    // золото выпадают по весам, один раз на партию; вариант с условием, когда
    // оно выполнено, заменяет итог; пустой основной итог не участвует.
    [Test]
    public void Variants_AreEqualToMainResult_ByWeight()
    {
        ExplorationSituationDefinition row = new ExplorationSituationDefinition
        {
            Id = "test.cache", ResultText = "Пусто.",
            ResultVariants = new List<ExplorationTextVariant>
            {
                new ExplorationTextVariant { Text = "Вещь: {item}.", OwnEffect = true, Effect = ExplorationEffectKind.RandomItem },
                new ExplorationTextVariant { Text = "Серебро: {gold}.", OwnEffect = true, Effect = ExplorationEffectKind.Money, Amount = 5 }
            }
        };
        int main = 0, item = 0, money = 0;
        for (int seed = 1; seed <= 600; seed++)
        {
            GameState s = new GameState { WorldSeed = seed };
            ExplorationTextVariant picked = ExplorationService.PickVariant(s, "k", row);
            Assert.AreSame(picked, ExplorationService.PickVariant(s, "k", row), "Бросок не меняется.");
            if (picked == null) main++;
            else if (picked == row.ResultVariants[0]) item++;
            else money++;
        }
        foreach (int count in new[] { main, item, money })
            Assert.That(count, Is.InRange(150, 250), "Вес 1 у всех — поровну, около трети.");

        row.ResultWeight = 4;
        int mainHeavy = 0;
        for (int seed = 1; seed <= 600; seed++)
            if (ExplorationService.PickVariant(new GameState { WorldSeed = seed }, "k", row) == null)
                mainHeavy++;
        Assert.That(mainHeavy, Is.InRange(340, 460), "Вес основного 4 из 6 — около двух третей.");

        // Вариант с условием заменяет итог без розыгрыша; пустой основной итог не выпадает.
        GameState flagged = new GameState { WorldSeed = 3 };
        flagged.Narrative = new NarrativeStateData();
        flagged.Narrative.SetFlag("test.flag");
        ExplorationSituationDefinition story = new ExplorationSituationDefinition
        {
            Id = "test.story",
            ResultVariants = new List<ExplorationTextVariant>
            {
                new ExplorationTextVariant { Text = "С отметкой.", When = new NarrativeConditionGroup
                {
                    Conditions = new List<NarrativeCondition> { new NarrativeCondition { Type = NarrativeConditionType.FlagSet, StringParam = "test.flag" } }
                } },
                new ExplorationTextVariant { Text = "Без отметки." }
            }
        };
        Assert.AreSame(story.ResultVariants[0], ExplorationService.PickVariant(flagged, "k", story));
        for (int seed = 1; seed <= 50; seed++)
            Assert.AreSame(story.ResultVariants[1], ExplorationService.PickVariant(new GameState { WorldSeed = seed }, "k", story),
                "Основной итог пуст — выпадает только вариант без условия.");

        // В игре: только вариант «золото» — сумма, своё описание с {gold}.
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.variants";
        scheme.SharedPoolIds = new List<string> { "pool.variants" };
        scheme.PoolPointsMin = 1;
        scheme.PoolPointsMax = 1;
        ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>
        {
            new ExplorationSituationDefinition
            {
                Id = "test.purse", Title = "Кошель", LocationId = "pool.variants", ActionLabel = "Подобрать",
                ResultVariants = new List<ExplorationTextVariant>
                {
                    new ExplorationTextVariant { Text = "В кошеле {gold} зол.", OwnEffect = true, Effect = ExplorationEffectKind.Money, Amount = 7 }
                }
            }
        });
        CollectionAssert.IsEmpty(ExplorationValidator.ValidateSituations(ExplorationCatalog.SituationsInPool("pool.variants")));
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, scheme, out _, true);
        ExplorationStageDefinition slot = Picked(state, scheme).Single();
        int gold = state.ArmyGold;
        ExplorationOutcome outcome = Explore(state, slot);
        Assert.AreEqual(gold + 7, state.ArmyGold, "Последствие варианта, а не точки.");
        Assert.AreEqual("В кошеле 7 зол.", outcome.ResultText);

        string errors = string.Join("\n", ExplorationValidator.ValidateSituations(new List<ExplorationSituationDefinition>
        {
            new ExplorationSituationDefinition { Id = "y", Title = "Y", LocationId = "p", ResultVariants = new List<ExplorationTextVariant>
            {
                new ExplorationTextVariant { Text = "x", OwnEffect = true, Effect = ExplorationEffectKind.Money },
                new ExplorationTextVariant { Text = "{gold}" }
            } }
        }));
        StringAssert.Contains("вариант итога 1: деньги без суммы", errors);
        StringAssert.Contains("вариант итога 2: {gold} работает только", errors);
    }

    // Проверка героя: успех — итог 1 и последствие точки, провал — итог 2 и
    // своё последствие провала (здесь — потеря серебра).
    [Test]
    public void Check_Failure_HasOwnResultAndEffect()
    {
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.check_fail";
        scheme.SharedPoolIds = new List<string> { "pool.check_fail" };
        scheme.PoolPointsMin = 1;
        scheme.PoolPointsMax = 1;
        ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>
        {
            new ExplorationSituationDefinition
            {
                Id = "test.ledge", Title = "Уступ", LocationId = "pool.check_fail", ActionLabel = "Влезть на уступ",
                HasCheck = true, CheckQuality = HeroQuality.Dexterity, CheckDifficulty = 13,
                // Последствие точки (100) заменяется последствием успеха (+5).
                SuccessText = "Наверху — {gold} зол.", Effect = ExplorationEffectKind.Money, Amount = 100,
                SuccessResult = new ExplorationTextVariant { OwnEffect = true, Effect = ExplorationEffectKind.Money, Amount = 5 },
                FailureText = "Сорвались, кошель порвался: −{gold} зол.",
                FailureResult = new ExplorationTextVariant { OwnEffect = true, Effect = ExplorationEffectKind.Money, Amount = -3 }
            }
        });
        CollectionAssert.IsEmpty(ExplorationValidator.ValidateSituations(ExplorationCatalog.SituationsInPool("pool.check_fail")));
        bool sawSuccess = false, sawFailure = false;
        for (int seed = 1; seed <= 40 && !(sawSuccess && sawFailure); seed++)
        {
            GameState state = AtMine(NewFreePlay(seed));
            state.ArmyGold = 10;
            ExplorationService.Enter(state, scheme, out _, true);
            ExplorationOutcome outcome = Explore(state, Picked(state, scheme).Single());
            if (outcome.CheckFailed)
            {
                sawFailure = true;
                Assert.AreEqual(7, state.ArmyGold, "Провал — своё последствие.");
                Assert.AreEqual("Сорвались, кошель порвался: −3 зол.", outcome.ResultText);
            }
            else
            {
                sawSuccess = true;
                Assert.AreEqual(15, state.ArmyGold, "Успех — последствие точки.");
                Assert.AreEqual("Наверху — 5 зол.", outcome.ResultText);
            }
        }
        Assert.IsTrue(sawSuccess && sawFailure, "Встретились оба исхода.");
    }

    // Без описания итога: выданная вещь — «Нашлось: …», а не «ничего не нашли».
    [Test]
    public void EmptyText_WithFind_SaysFound()
    {
        ItemCatalogData previous = ItemCatalog.Current;
        try
        {
            List<ItemDefinition> items = ItemCatalog.DefaultDefinitions();
            items.Add(new ItemDefinition { Id = "item.test.hook", Name = "Тестовый крюк", Kind = ItemKind.TradeGood, ExplorationPools = new[] { "pool.notext" } });
            ItemCatalog.Current = new ItemCatalogData(items);
            ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
            scheme.Id = "test.notext";
            scheme.SharedPoolIds = new List<string> { "pool.notext" };
            scheme.PoolPointsMin = 1;
            scheme.PoolPointsMax = 1;
            ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>
            {
                new ExplorationSituationDefinition
                {
                    Id = "test.notext_row", Title = "Навес", LocationId = "pool.notext", ActionLabel = "Заглянуть",
                    Effect = ExplorationEffectKind.RandomItem
                }
            });
            GameState state = AtMine(NewFreePlay());
            ExplorationService.Enter(state, scheme, out _, true);
            ExplorationOutcome outcome = Explore(state, Picked(state, scheme).Single());
            Assert.AreEqual("Находка: Тестовый крюк.", outcome.ResultText);
            CollectionAssert.DoesNotContain(outcome.Reports, "Находка: Тестовый крюк.", "Надпись одна — без повтора в донесении.");
        }
        finally
        {
            ItemCatalog.Current = previous;
        }
    }

    // Повтор точки в месте: «3–3» — три отдельные точки, у каждой своя выдача;
    // схватка не повторяется.
    [Test]
    public void Row_RepeatsInPlace_EachCopyGrantsItsOwn()
    {
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.repeat";
        scheme.SharedPoolIds = new List<string> { "pool.repeat" };
        scheme.PoolPointsMin = 3;
        scheme.PoolPointsMax = 3;
        ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>
        {
            new ExplorationSituationDefinition
            {
                Id = "test.coins", Title = "Монетка", LocationId = "pool.repeat", ActionLabel = "Подобрать", ResultText = "Монетка.",
                Required = true, PlaceCountMin = 3, PlaceCountMax = 3, Effect = ExplorationEffectKind.Money, Amount = 2
            }
        });
        CollectionAssert.IsEmpty(ExplorationValidator.ValidateSituations(ExplorationCatalog.SituationsInPool("pool.repeat")));
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, scheme, out _, true);
        List<ExplorationStageDefinition> slots = Picked(state, scheme);
        Assert.AreEqual(3, slots.Count, "Три копии точки в месте.");
        int gold = state.ArmyGold;
        foreach (ExplorationStageDefinition slot in slots)
        {
            OpenPathTo(state, scheme, slot);
            Explore(state, slot);
        }
        Assert.AreEqual(gold + 6, state.ArmyGold, "Каждая копия даёт своё.");
        Assert.AreEqual(1f, ExplorationService.Progress(state, scheme), 0.001f);

        ExplorationSituationDefinition battle = new ExplorationSituationDefinition { Kind = ExplorationActionKind.Battle, PlaceCountMin = 2, PlaceCountMax = 4 };
        Assert.AreEqual(1, battle.PlaceMax, "Схватка не повторяется.");
        StringAssert.Contains("не повторяются", string.Join("\n", ExplorationValidator.ValidateSituations(new List<ExplorationSituationDefinition>
        {
            new ExplorationSituationDefinition { Id = "b", Title = "Бой", LocationId = "p", Kind = ExplorationActionKind.Battle, Enemies = new List<ExplorationEnemyEntry> { new ExplorationEnemyEntry { UnitTypeId = "wolf" } }, PlaceCountMax = 3 }
        })));
    }

    // Несколько вещей: у случайной вещи пула каждая штука выбирается отдельно,
    // выдача однократная (повтор не дублирует), {item} — перечень.
    [Test]
    public void PoolItem_Count_GrantsSeveralOnce()
    {
        ItemCatalogData previous = ItemCatalog.Current;
        try
        {
            List<ItemDefinition> items = ItemCatalog.DefaultDefinitions();
            items.Add(new ItemDefinition { Id = "item.test.pick", Name = "Тестовое кайло", Kind = ItemKind.Weapon, ExplorationPools = new[] { "pool.many" } });
            ItemCatalog.Current = new ItemCatalogData(items);

            ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
            scheme.Id = "test.item_many";
            scheme.SharedPoolIds = new List<string> { "pool.many" };
            scheme.PoolPointsMin = 1;
            scheme.PoolPointsMax = 1;
            ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>
            {
                new ExplorationSituationDefinition
                {
                    Id = "test.find_many", Title = "Тайник", LocationId = "pool.many", ActionLabel = "Разобрать тайник",
                    ResultText = "В тайнике — {item}.", Effect = ExplorationEffectKind.RandomItem, ItemCountMin = 3, ItemCountMax = 3
                }
            });
            GameState state = AtMine(NewFreePlay());
            ExplorationService.Enter(state, scheme, out _, true);
            ExplorationStageDefinition slot = Picked(state, scheme).Single();
            int before = ItemService.Get(state).Items.Count;
            ExplorationOutcome outcome = Explore(state, slot);
            Assert.AreEqual(before + 3, ItemService.Get(state).Items.Count, "Три штуки.");
            Assert.AreEqual("В тайнике — Тестовое кайло ×3.", outcome.ResultText);
            CollectionAssert.Contains(outcome.Reports, "Находка: Тестовое кайло ×3.");
            Assert.AreEqual(3, ExplorationService.RolledItemCount(state, "k",
                new ExplorationSituationDefinition { ItemCountMin = 3, ItemCountMax = 3 }));
            Assert.AreEqual(1, ExplorationService.RolledItemCount(state, "k",
                new ExplorationSituationDefinition { ItemCountMin = 0, ItemCountMax = 0 }), "Нули в старых данных — одна вещь.");
            Assert.That(ExplorationService.RolledItemCount(state, "k",
                new ExplorationSituationDefinition { ItemCountMin = 1, ItemCountMax = 4 }), Is.InRange(1, 4));
        }
        finally
        {
            ItemCatalog.Current = previous;
        }
    }

    // Проверка героя у точки: успех — вещь и итог, провал — свой итог без вещи;
    // строка проверки показывается, повтор не перебрасывает.
    [Test]
    public void Check_DecidesItem_OncePerPoint()
    {
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.check";
        scheme.SharedPoolIds = new List<string> { "pool.check" };
        scheme.PoolPointsMin = 1;
        scheme.PoolPointsMax = 1;
        ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>
        {
            new ExplorationSituationDefinition
            {
                Id = "test.rope", Title = "Верёвка на сосне", LocationId = "pool.check", ActionLabel = "Снять верёвку",
                ResultText = "Верёвка ваша.", FailureText = "Узел не поддался.",
                Effect = ExplorationEffectKind.Item, EffectParam = ItemCatalog.RopeWithHooks,
                HasCheck = true, CheckQuality = HeroQuality.Dexterity, CheckCompetencyId = NarrativeCompetencyIds.Craft, CheckDifficulty = 13
            }
        });
        CollectionAssert.IsEmpty(ExplorationValidator.ValidateSituations(ExplorationCatalog.SituationsInPool("pool.check")));
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, scheme, out _, true);
        ExplorationStageDefinition slot = Picked(state, scheme).Single();
        int before = ItemService.Get(state).Items.Count;
        // Сначала — описание и выбор: попробовать или пойти дальше.
        Assert.IsTrue(ExplorationService.Explore(state, slot.Id, out ExplorationActionPlan plan, out string why), why);
        Assert.IsTrue(plan.RevealOnly, "«Исследовать» только открывает точку.");
        Assert.AreEqual(before, ItemService.Get(state).Items.Count, "До решения проверки нет.");
        Assert.IsTrue(ExplorationService.CanAttempt(state, scheme, slot));
        Assert.AreEqual(ExplorationStageStatus.Available, ExplorationService.StageStatus(state, scheme, slot));
        Assert.That(ExplorationService.CheckChance(state, scheme, ExplorationService.RowAt(state, scheme, slot)), Is.InRange(0.0, 1.0));
        Assert.IsTrue(ExplorationService.Attempt(state, slot.Id, out _, out string reason), reason);
        ExplorationOutcome outcome = ExplorationService.CompletePending(state);
        StringAssert.StartsWith("Проверка: ", outcome.CheckText);
        StringAssert.Contains("против 13", outcome.CheckText);
        if (outcome.CheckFailed)
        {
            Assert.AreEqual("Узел не поддался.", outcome.ResultText);
            Assert.AreEqual(before, ItemService.Get(state).Items.Count, "Провал — без вещи.");
        }
        else
        {
            Assert.AreEqual("Верёвка ваша.", outcome.ResultText);
            Assert.AreEqual(before + 1, ItemService.Get(state).Items.Count, "Успех — вещь.");
        }
        Assert.AreEqual(outcome.CheckText, ExplorationService.FindRecord(state, scheme, slot.Id).CheckText, "Строка проверки сохранена.");
        Assert.IsFalse(ExplorationService.Explore(state, slot.Id, out _, out _), "Вторая попытка не даётся.");
        Assert.IsFalse(ExplorationService.Attempt(state, slot.Id, out _, out _));

        // «Пойти дальше»: без проверки и без вещи, но к точке можно вернуться.
        GameState other = AtMine(NewFreePlay(77));
        ExplorationService.Enter(other, scheme, out _, true);
        ExplorationStageDefinition point = Picked(other, scheme).Single();
        int items = ItemService.Get(other).Items.Count;
        ExplorationService.Explore(other, point.Id, out _, out _);
        Assert.IsNotNull(ExplorationService.Skip(other, point.Id));
        Assert.IsTrue(ExplorationService.FindRecord(other, scheme, point.Id).Skipped);
        Assert.AreEqual(items, ItemService.Get(other).Items.Count);
        Assert.IsTrue(string.IsNullOrEmpty(ExplorationService.FindRecord(other, scheme, point.Id).CheckText), "Без проверки.");
        Assert.AreEqual(ExplorationStageStatus.Available, ExplorationService.StageStatus(other, scheme, point), "Точка остаётся открытой.");
        Assert.AreEqual(0f, ExplorationService.Progress(other, scheme), "Мимо — не пройдено.");
        Assert.IsTrue(ExplorationService.Attempt(other, point.Id, out _, out string again), again);
        ExplorationOutcome later = ExplorationService.CompletePending(other);
        Assert.IsTrue(later.StageCompletedNow, "Вернулись и попробовали.");
        Assert.IsFalse(ExplorationService.FindRecord(other, scheme, point.Id).Skipped);
        StringAssert.StartsWith("Проверка: ", later.CheckText);
    }

    // Осмотр перед попыткой: сначала «Осмотреть узел» и его текст, затем
    // попытка с проверкой; итог успеха — свой текст; проверка одной точки.
    [Test]
    public void InspectThenAttempt_ForcedSinglePoint()
    {
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.inspect";
        scheme.SharedPoolIds = new List<string> { "pool.inspect" };
        scheme.ForcedRowIds = new List<string> { "test.knot" };
        ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>
        {
            new ExplorationSituationDefinition { Id = "test.other", Title = "Другая", LocationId = "pool.inspect" },
            new ExplorationSituationDefinition
            {
                Id = "test.knot", Title = "Верёвка", LocationId = "pool.inspect", InspectLabel = "Осмотреть узел", InspectText = "Узел двойной.",
                ActionLabel = "Снять верёвку", SuccessText = "Сняли.", FailureText = "Не поддался.",
                HasCheck = true, CheckQuality = HeroQuality.Dexterity, CheckDifficulty = 9
            }
        });
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, scheme, out _, true);
        List<ExplorationStageDefinition> points = Picked(state, scheme);
        Assert.AreEqual(1, points.Count, "Проверка одной точки — ровно она.");
        ExplorationStageDefinition point = points[0];
        Assert.AreEqual("test.knot", ExplorationService.RowAt(state, scheme, point).Id);
        ExplorationService.Explore(state, point.Id, out _, out _);
        Assert.IsTrue(ExplorationService.CanInspect(state, scheme, point));
        Assert.IsFalse(ExplorationService.Attempt(state, point.Id, out _, out _), "Сначала осмотр.");
        Assert.IsTrue(ExplorationService.Inspect(state, point.Id));
        Assert.IsFalse(ExplorationService.CanInspect(state, scheme, point));
        Assert.IsTrue(ExplorationService.Attempt(state, point.Id, out _, out string reason), reason);
        ExplorationOutcome outcome = ExplorationService.CompletePending(state);
        Assert.AreEqual(outcome.CheckFailed ? "Не поддался." : "Сняли.", outcome.ResultText);
    }

    // Одна точка — в нескольких пулах: её получают виды мест любого из них.
    [Test]
    public void Row_InSeveralPools_ReachesEachPlaceKind()
    {
        Assert.AreEqual(7, ExplorationPools.Known.Length, "Отдельный пул у каждого рода места.");
        ExplorationSituationDefinition shared = new ExplorationSituationDefinition
        {
            Id = "test.shared", Title = "Общая", LocationId = ExplorationPools.Cave, ExtraPoolIds = new List<string> { ExplorationPools.Burrow }
        };
        ExplorationCatalog.RegisterDefaultSituations(new[] { shared });
        Assert.IsTrue(shared.InPool(ExplorationPools.Cave) && shared.InPool(ExplorationPools.Burrow) && !shared.InPool(ExplorationPools.Mine));
        CollectionAssert.Contains(ExplorationCatalog.SituationsInPool(ExplorationPools.Burrow), shared);
        ExplorationSchemeDefinition burrow = FreePlayCampExploration.CreateScheme();
        burrow.SharedPoolIds = new List<string> { ExplorationPools.Burrow };
        GameState state = AtMine(NewFreePlay());
        CollectionAssert.Contains(ExplorationService.Candidates(state, burrow, ExplorationService.SandboxPlaceId), shared, "Норы получают общую точку.");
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
