using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.DialogueDatabase;
using KingdomSurvival.FreePlay;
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

    [SetUp]
    public void SetUp()
    {
        FreePlayContent.Register();
        ExplorationCatalog.SetOverrides(null, null);
        ExplorationPools.SetOverrides(null);
        LocalLocationCatalog.SetOverrides(null);
        dialogues = Resources.Load<DialogueDatabaseAsset>(DialogueDatabaseAsset.ResourcesPath);
    }

    [TearDown]
    public void TearDown()
    {
        LocalLocationDatabaseAsset.ApplyToCatalog();
        ExplorationDatabaseAsset.ApplyToCatalog();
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
        state.Narrative.SetFlag(FreePlayMineStory.Flags.Known);
        FreePlayContent.RefreshWithReports(state);
        Assert.IsTrue(state.TryStartExpedition(FreePlayMineStory.LocationId, new List<string> { "garrick", "torvin" }, out string message, "ostafiy"), message);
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
    public void Schemes_AreValid_WithExistingDialoguesAndEncounter()
    {
        CollectionAssert.IsEmpty(ExplorationValidator.Validate(Mine, ExplorationCatalog.Situations, id => dialogues.FindDialogue(id) != null));
        CollectionAssert.IsEmpty(ExplorationValidator.Validate(Camp, ExplorationCatalog.Situations, id => dialogues.FindDialogue(id) != null));
        CollectionAssert.IsEmpty(ExplorationValidator.ValidateSituations(ExplorationCatalog.Situations, id => dialogues.FindDialogue(id) != null));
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
    public void Mine_IsPlaceKind_AssignedToMapPlace_CampOnlyInSandbox()
    {
        GameState state = NewFreePlay();
        Assert.AreEqual(FreePlayMineExploration.SchemeId, ExplorationCatalog.ForWorldLocation(state, FreePlayMineStory.LocationId)?.Id);
        Assert.IsTrue(ExplorationCatalog.Schemes.Any(s => s.Id == FreePlayCampExploration.SchemeId && s.SandboxOnly));
        Assert.IsNull(ExplorationCatalog.ForWorldLocation(state, FreePlayCaveStory.LocationId), "Стучащая пещера — прежний маршрут.");
        Assert.IsTrue(ExplorationCatalog.SituationsInPool(ExplorationPools.Cave).Count >= 8, "Пул пещер наполнен.");
    }

    [Test]
    public void Mine_OnlyEntryAndItsNeighboursVisible_NewPointsAreUnknown()
    {
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, Mine, out string reason), reason);
        List<ExplorationStageDefinition> picked = Picked(state, Mine);
        Assert.That(picked.Count, Is.InRange(FreePlayMineExploration.PointsMin, FreePlayMineExploration.PointsMax), "16–20 точек.");
        foreach (string row in new[] { FreePlayMineExploration.DumpsRowId, FreePlayMineExploration.MarkRowId, FreePlayMineExploration.SignsRowId,
                     FreePlayMineExploration.LairRowId, FreePlayMineExploration.FaceRowId })
            StageOf(state, Mine, row);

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

    [Test]
    public void Mine_Dumps_ThroughExistingScene_OnceAndSurvivesReload()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, Mine, out _);
        ExplorationStageDefinition dumps = StageOf(state, Mine, FreePlayMineExploration.DumpsRowId);
        OpenPathTo(state, Mine, dumps);
        Assert.IsTrue(ExplorationService.Explore(state, dumps.Id, out ExplorationActionPlan reveal, out string reason), reason);
        Assert.IsTrue(reveal.RevealOnly, "Сцена начинается только по выбору игрока.");
        Assert.IsTrue(ExplorationService.Attempt(state, dumps.Id, out ExplorationActionPlan plan, out reason), reason);
        Assert.AreEqual(FreePlayMineLocal.DumpsDialogueId, plan.DialogueId);
        Assert.IsNull(ExplorationService.OnDialogueCompleted(state, FreePlayMineLocal.MarkDialogueId), "Чужая сцена итог не даёт.");
        state.Narrative.SetFlag(FreePlayMineStory.Flags.Entered);
        state.Narrative.SetFlag(FreePlayMineStory.Flags.IronDumps);
        ExplorationOutcome outcome = ExplorationService.OnDialogueCompleted(state, FreePlayMineLocal.DumpsDialogueId);
        Assert.IsNotNull(outcome);
        StringAssert.Contains("железа", outcome.ResultText);
        Assert.AreEqual(ExplorationStageStatus.Completed, ExplorationService.StageStatus(state, Mine, dumps));
        float progress = ExplorationService.Progress(state, Mine);
        Assert.Greater(progress, 0f);

        GameState loaded = Reload(state);
        loaded.LocalExploration.TextLocationId = Mine.Id;
        Assert.AreEqual(progress, ExplorationService.Progress(loaded, Mine), 0.001f);
        StringAssert.Contains("железа", ExplorationService.StageResultText(loaded, Mine, dumps));
    }

    [Test]
    public void Mine_Lair_AfterSigns_RetreatKeepsFaceHidden_VictoryOpensFace()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, Mine, out _);
        ExplorationStageDefinition signs = StageOf(state, Mine, FreePlayMineExploration.SignsRowId);
        ExplorationStageDefinition lair = StageOf(state, Mine, FreePlayMineExploration.LairRowId);
        ExplorationStageDefinition face = StageOf(state, Mine, FreePlayMineExploration.FaceRowId);
        Assert.AreEqual(signs.Id, ExplorationService.ParentOf(state, Mine, lair).Id, "Логово — после следов.");
        Assert.AreEqual(lair.Id, ExplorationService.ParentOf(state, Mine, face).Id, "Забой — за логовом.");
        OpenPathTo(state, Mine, signs);
        Assert.IsFalse(ExplorationService.IsStageVisible(state, Mine, lair));
        ExplorationService.FindRecord(state, Mine, signs.Id).Explored = true;
        Assert.AreEqual(ExplorationStageStatus.Unknown, ExplorationService.StageStatus(state, Mine, lair), "Бой не раскрыт заранее.");
        Assert.IsFalse(ExplorationService.IsBattleAvailable(state, Mine, lair));

        Assert.IsTrue(ExplorationService.Explore(state, lair.Id, out ExplorationActionPlan plan, out string why), why);
        Assert.IsTrue(plan.RevealOnly, "«Исследовать» у схватки — только предупреждение.");
        Assert.IsTrue(ExplorationService.IsBattleAvailable(state, Mine, lair));
        Assert.IsTrue(ExplorationService.BeginBattle(state, lair.Id, out LocalLocationDefinition location, out LocalEncounterDefinition encounter, out _, out string reason), reason);
        Assert.AreEqual(FreePlayMineLocal.LairEncounterId, encounter.Id);
        Assert.IsTrue(ExplorationService.HasPending(state));
        ExplorationService.ApplyBattleOutcome(state, new CampaignBattleResult { BattleId = "x.1", Outcome = CampaignBattleOutcome.Retreat });
        Assert.IsFalse(ExplorationService.IsStageVisible(state, Mine, face), "Отход не открывает забой.");
        Assert.IsTrue(ExplorationService.IsBattleAvailable(state, Mine, lair), "Схватку можно повторить.");
        StringAssert.Contains("Звери остались", ExplorationService.StageResultText(state, Mine, lair));

        ExplorationService.BeginBattle(state, lair.Id, out _, out _, out _, out _);
        state.Narrative.SetFlag(FreePlayMineStory.Flags.LairCleared);
        LocalExplorationService.GetOrCreate(state, location.Id).ResolvedEncounterIds.Add(encounter.Id);
        ExplorationOutcome victory = ExplorationService.ApplyBattleOutcome(state, new CampaignBattleResult { BattleId = "x.2", Outcome = CampaignBattleOutcome.Victory });
        Assert.IsTrue(victory.StageCompletedNow);
        Assert.IsFalse(ExplorationService.IsBattleAvailable(state, Mine, lair), "Второй схватки нет.");
        Assert.AreEqual(ExplorationStageStatus.Unknown, ExplorationService.StageStatus(state, Mine, face), "Забой появился как «?».");
    }

    [Test]
    public void Mine_OldSave_WithIronAndClearedLair_IsCountedWithoutRepeats()
    {
        GameState state = AtMine(NewFreePlay());
        state.Narrative.SetFlag(FreePlayMineStory.Flags.Entered);
        state.Narrative.SetFlag(FreePlayMineStory.Flags.IronDumps);
        state.Narrative.SetFlag(FreePlayMineStory.Flags.LairCleared);
        LocalExplorationService.GetOrCreate(state, FreePlayMineLocal.LocalLocationId).DoneInteractionIds.Add(FreePlayMineLocal.SignsObjectId);
        GameState loaded = Reload(state);
        Assert.IsTrue(ExplorationService.Enter(loaded, Mine, out string reason), reason);
        ExplorationStageDefinition dumps = StageOf(loaded, Mine, FreePlayMineExploration.DumpsRowId);
        ExplorationStageDefinition lair = StageOf(loaded, Mine, FreePlayMineExploration.LairRowId);
        ExplorationStageDefinition face = StageOf(loaded, Mine, FreePlayMineExploration.FaceRowId);
        Assert.AreEqual(ExplorationStageStatus.Completed, ExplorationService.StageStatus(loaded, Mine, dumps));
        Assert.AreEqual(ExplorationStageStatus.Completed, ExplorationService.StageStatus(loaded, Mine, lair));
        Assert.IsFalse(ExplorationService.Explore(loaded, dumps.Id, out _, out _), "Железо второй раз не ищут.");
        Assert.IsFalse(ExplorationService.IsBattleAvailable(loaded, Mine, lair), "Бой не повторяется.");
        Assert.AreEqual(ExplorationStageStatus.Unknown, ExplorationService.StageStatus(loaded, Mine, face), "Забой можно исследовать.");
        StringAssert.Contains("железа", ExplorationService.StageResultText(loaded, Mine, dumps));
    }

    [Test]
    public void Mine_LoadInsideScene_DropsPending_PointStaysUnknown()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, Mine, out _);
        ExplorationStageDefinition dumps = StageOf(state, Mine, FreePlayMineExploration.DumpsRowId);
        OpenPathTo(state, Mine, dumps);
        ExplorationService.Explore(state, dumps.Id, out _, out _);
        ExplorationService.Attempt(state, dumps.Id, out _, out _);
        GameState loaded = Reload(state);
        ExplorationService.NormalizeAfterLoad(loaded);
        Assert.IsTrue(ExplorationService.IsActive(loaded));
        Assert.IsFalse(ExplorationService.HasPending(loaded), "Прерванная сцена не засчитана.");
        Assert.IsTrue(ExplorationService.CanAttempt(loaded, Mine, dumps), "Точка открыта, действие можно начать снова.");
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
            new ExplorationSituationDefinition { Id = "b", Title = "Бой", LocationId = "p", Kind = ExplorationActionKind.Battle, EncounterId = "e", PlaceCountMax = 3 }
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
        StringAssert.Contains("схватка без столкновения", all);
    }
}
