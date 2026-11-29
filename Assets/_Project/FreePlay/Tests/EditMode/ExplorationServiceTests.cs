using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.DialogueDatabase;
using KingdomSurvival.FreePlay;
using NUnit.Framework;
using UnityEngine;

// Бриф 30.11.2026: текстовое исследование места. Старая шахта — прежние
// сцены, флаги и записи; пример «Брошенный лагерь» — пять независимых
// точек, пустой осмотр, два «серебренника» ровно один раз, вариант из пула
// и раскрытие скрытой точки; совместимость со старыми партиями.
public sealed class ExplorationServiceTests
{
    private DialogueDatabaseAsset dialogues;

    [SetUp]
    public void SetUp()
    {
        FreePlayContent.Register();
        // Каталог — значения модуля содержания (база может быть правлена автором).
        ExplorationCatalog.SetOverrides(null, null);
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

    private static ExplorationOutcome Do(GameState state, string stageId, string actionId = FreePlayCampExploration.SearchActionId)
    {
        Assert.IsTrue(ExplorationService.BeginAction(state, stageId, actionId, out ExplorationActionPlan plan, out string reason), reason);
        Assert.IsTrue(string.IsNullOrEmpty(plan.DialogueId), "У примера лагеря нет сцены.");
        return ExplorationService.CompletePending(state);
    }

    [Test]
    public void Schemes_AreValid_WithExistingDialoguesAndEncounter()
    {
        CollectionAssert.IsEmpty(ExplorationValidator.Validate(Mine, ExplorationCatalog.Situations, id => dialogues.FindDialogue(id) != null));
        CollectionAssert.IsEmpty(ExplorationValidator.Validate(Camp, ExplorationCatalog.Situations, id => dialogues.FindDialogue(id) != null));
    }

    [Test]
    public void AssetDatabase_SchemesAndSituations_AreValid()
    {
        ExplorationDatabaseAsset asset = Resources.Load<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.ResourcesPath);
        Assert.IsNotNull(asset, "База исследования создана.");
        LocalLocationDatabaseAsset.ApplyToCatalog();
        foreach (ExplorationSchemeDefinition scheme in asset.schemes)
            CollectionAssert.IsEmpty(ExplorationValidator.Validate(scheme, asset.situations, id => dialogues.FindDialogue(id) != null), scheme.Id);
    }

    [Test]
    public void Mine_IsTextScheme_ForWorldLocation_AndCampOnlyInSandbox()
    {
        GameState state = NewFreePlay();
        Assert.AreEqual(FreePlayMineExploration.SchemeId, ExplorationCatalog.ForWorldLocation(state, FreePlayMineStory.LocationId)?.Id);
        Assert.IsTrue(ExplorationCatalog.Schemes.Any(s => s.Id == FreePlayCampExploration.SchemeId && s.SandboxOnly));
        Assert.IsNull(ExplorationCatalog.ForWorldLocation(state, FreePlayCaveStory.LocationId), "Стучащая пещера — прежний маршрут.");
    }

    [Test]
    public void Mine_Entry_ThreeBranchesVisible_FaceHidden_ProgressZero()
    {
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, Mine, out string reason), reason);
        Assert.IsTrue(ExplorationService.IsInsidePlace(state));
        Assert.AreEqual(FreePlayMineExploration.EntryStageId, state.LocalExploration.TextSelectedStageId);
        CollectionAssert.AreEquivalent(
            new[] { FreePlayMineExploration.EntryStageId, FreePlayMineExploration.DumpsStageId, FreePlayMineExploration.MarkStageId, FreePlayMineExploration.ShaftStageId },
            ExplorationService.VisibleStages(state, Mine).Select(s => s.Id));
        Assert.AreEqual(0f, ExplorationService.Progress(state, Mine));
        // Выбор точки времени и прогресса не меняет.
        double before = ContinuousSimulationSystem.GetClock(state).HourOfDay;
        Assert.IsTrue(ExplorationService.Select(state, FreePlayMineExploration.ShaftStageId));
        Assert.AreEqual(before, ContinuousSimulationSystem.GetClock(state).HourOfDay);
        Assert.AreEqual(0f, ExplorationService.Progress(state, Mine));
        Assert.IsFalse(ExplorationService.Select(state, FreePlayMineExploration.FaceStageId), "Скрытый забой не выбирается.");
    }

    [Test]
    public void Mine_Dumps_CompletesOnce_ThroughExistingScene()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, Mine, out _);
        Assert.IsTrue(ExplorationService.BeginAction(state, FreePlayMineExploration.DumpsStageId, FreePlayMineExploration.DumpsActionId,
            out ExplorationActionPlan plan, out string reason), reason);
        Assert.AreEqual(FreePlayMineLocal.DumpsDialogueId, plan.DialogueId);
        Assert.AreEqual(15, plan.Minutes, "Цена осмотра — из настроек места.");
        Assert.IsNull(ExplorationService.OnDialogueCompleted(state, FreePlayMineLocal.MarkDialogueId), "Чужая сцена итог не даёт.");

        // Сцена отработала: её эффекты — флаги прежней истории.
        state.Narrative.SetFlag(FreePlayMineStory.Flags.Entered);
        state.Narrative.SetFlag(FreePlayMineStory.Flags.IronDumps);
        ExplorationOutcome outcome = ExplorationService.OnDialogueCompleted(state, FreePlayMineLocal.DumpsDialogueId);
        Assert.IsNotNull(outcome);
        Assert.IsTrue(outcome.StageCompletedNow);
        StringAssert.Contains("железа", outcome.ResultText);
        Assert.AreEqual(0.25f, ExplorationService.Progress(state, Mine), 0.001f);
        ExplorationStageDefinition dumps = Mine.FindStage(FreePlayMineExploration.DumpsStageId);
        Assert.IsFalse(ExplorationService.IsActionAvailable(state, Mine, dumps, dumps.FindAction(FreePlayMineExploration.DumpsActionId), out _));
        Assert.IsNull(ExplorationService.OnDialogueCompleted(state, FreePlayMineLocal.DumpsDialogueId), "Повторное закрытие сцены этап не продвигает.");

        GameState loaded = Reload(state);
        Assert.AreEqual(0.25f, ExplorationService.Progress(loaded, Mine), 0.001f, "Прогресс пережил загрузку.");
        StringAssert.Contains("железа", ExplorationService.StageResultText(loaded, Mine, dumps));
    }

    [Test]
    public void Mine_Mark_FirstInspectionCounts_ReadingStaysAvailable()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, Mine, out _);
        ExplorationStageDefinition mark = Mine.FindStage(FreePlayMineExploration.MarkStageId);
        ExplorationActionDefinition inspect = mark.FindAction(FreePlayMineExploration.MarkActionId);
        Assert.IsTrue(ExplorationService.BeginAction(state, mark.Id, inspect.Id, out _, out _));
        ExplorationOutcome first = ExplorationService.OnDialogueCompleted(state, FreePlayMineLocal.MarkDialogueId);
        Assert.IsTrue(first.StageCompletedNow, "Первый состоявшийся осмотр засчитан.");
        StringAssert.Contains("два угла", first.ResultText);
        Assert.IsTrue(ExplorationService.IsActionAvailable(state, Mine, mark, inspect, out _), "Чтение клейма остаётся доступным.");
        float progress = ExplorationService.Progress(state, Mine);

        Assert.IsTrue(ExplorationService.BeginAction(state, mark.Id, inspect.Id, out _, out _));
        state.Narrative.SetFlag(FreePlayMineStory.Flags.Mark);
        ExplorationOutcome second = ExplorationService.OnDialogueCompleted(state, FreePlayMineLocal.MarkDialogueId);
        Assert.IsFalse(second.StageCompletedNow, "Повтор вклада не даёт.");
        Assert.AreEqual(progress, ExplorationService.Progress(state, Mine));
        Assert.IsFalse(ExplorationService.IsActionAvailable(state, Mine, mark, inspect, out _), "Клеймо прочитано — действие уходит.");
    }

    [Test]
    public void Mine_Battle_RetreatKeepsFaceHidden_VictoryOpensFace()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, Mine, out _);
        ExplorationStageDefinition shaft = Mine.FindStage(FreePlayMineExploration.ShaftStageId);
        ExplorationActionDefinition enter = shaft.FindAction(FreePlayMineExploration.EnterShaftActionId);
        Assert.IsTrue(ExplorationService.IsActionAvailable(state, Mine, shaft, enter, out string why), why);

        Assert.IsTrue(ExplorationService.BeginBattle(state, shaft.Id, enter.Id, out LocalLocationDefinition location,
            out LocalEncounterDefinition encounter, out int minutes, out string reason), reason);
        Assert.AreEqual(FreePlayMineLocal.LairEncounterId, encounter.Id);
        Assert.AreEqual(15, minutes);
        Assert.IsTrue(ExplorationService.HasPending(state), "Пока идёт бой, другие действия закрыты.");
        ExplorationOutcome retreat = ExplorationService.ApplyBattleOutcome(state,
            new CampaignBattleResult { BattleId = "x.1", Outcome = CampaignBattleOutcome.Retreat });
        Assert.IsFalse(retreat.StageCompletedNow);
        Assert.AreEqual(ExplorationStageStatus.Hidden, ExplorationService.StageStatus(state, Mine, Mine.FindStage(FreePlayMineExploration.FaceStageId)));
        Assert.IsTrue(ExplorationService.IsActionAvailable(state, Mine, shaft, enter, out _), "После отхода схватку можно повторить.");

        ExplorationService.BeginBattle(state, shaft.Id, enter.Id, out _, out _, out _, out _);
        // Победа применена к месту (LocalExplorationService.ApplyBattle + история шахты).
        state.Narrative.SetFlag(FreePlayMineStory.Flags.LairCleared);
        LocalExplorationService.GetOrCreate(state, location.Id).ResolvedEncounterIds.Add(encounter.Id);
        ExplorationOutcome victory = ExplorationService.ApplyBattleOutcome(state,
            new CampaignBattleResult { BattleId = "x.2", Outcome = CampaignBattleOutcome.Victory });
        Assert.IsNotNull(victory);
        Assert.AreNotEqual(ExplorationStageStatus.Hidden, ExplorationService.StageStatus(state, Mine, Mine.FindStage(FreePlayMineExploration.FaceStageId)));
        Assert.IsFalse(ExplorationService.IsActionAvailable(state, Mine, shaft, enter, out _), "Вторая схватка исключена.");
        Assert.AreEqual(ExplorationStageStatus.Completed, ExplorationService.StageStatus(state, Mine, shaft));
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

        ExplorationStageDefinition dumps = Mine.FindStage(FreePlayMineExploration.DumpsStageId);
        ExplorationStageDefinition shaft = Mine.FindStage(FreePlayMineExploration.ShaftStageId);
        Assert.AreEqual(ExplorationStageStatus.Completed, ExplorationService.StageStatus(loaded, Mine, dumps));
        Assert.AreEqual(ExplorationStageStatus.Completed, ExplorationService.StageStatus(loaded, Mine, shaft));
        Assert.IsFalse(ExplorationService.IsActionAvailable(loaded, Mine, dumps, dumps.FindAction(FreePlayMineExploration.DumpsActionId), out _), "Железо второй раз не ищут.");
        Assert.IsFalse(ExplorationService.IsActionAvailable(loaded, Mine, shaft, shaft.FindAction(FreePlayMineExploration.EnterShaftActionId), out _), "Бой не повторяется.");
        Assert.AreEqual(ExplorationStageStatus.Available, ExplorationService.StageStatus(loaded, Mine, Mine.FindStage(FreePlayMineExploration.FaceStageId)), "Забой можно осмотреть.");
        StringAssert.Contains("железа", ExplorationService.StageResultText(loaded, Mine, dumps));
        Assert.AreEqual(0.5f, ExplorationService.Progress(loaded, Mine), 0.001f, "Оставшиеся этапы можно завершить.");
    }

    [Test]
    public void Mine_LoadInsideScene_DropsPendingAndBattleHost()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationService.Enter(state, Mine, out _);
        ExplorationService.BeginAction(state, FreePlayMineExploration.DumpsStageId, FreePlayMineExploration.DumpsActionId, out _, out _);
        GameState loaded = Reload(state);
        ExplorationService.NormalizeAfterLoad(loaded);
        Assert.IsTrue(ExplorationService.IsActive(loaded));
        Assert.IsFalse(ExplorationService.HasPending(loaded), "Прерванная сцена не засчитана — её можно начать снова.");
        Assert.AreEqual(0f, ExplorationService.Progress(loaded, Mine));
    }

    [Test]
    public void Camp_FivePointsIndependent_EmptySilverPoolAndReveal()
    {
        GameState state = AtMine(NewFreePlay());
        Assert.IsTrue(ExplorationService.Enter(state, Camp, out string reason, true), reason);
        List<ExplorationStageDefinition> visible = ExplorationService.VisibleStages(state, Camp);
        Assert.AreEqual(6, visible.Count, "Вход и пять точек.");
        foreach (ExplorationStageDefinition stage in visible.Where(s => s.Id != Camp.EntryStageId))
            Assert.AreEqual(ExplorationStageStatus.Available, ExplorationService.StageStatus(state, Camp, stage), stage.Id);

        // Произвольный порядок: сначала край, потом кострище.
        ExplorationOutcome edge = Do(state, FreePlayCampExploration.EdgeStageId);
        Assert.IsTrue(edge.Reports.Any(r => r.Contains("Борозда")), "Открылась новая точка.");
        Assert.IsTrue(ExplorationService.IsStageVisible(state, Camp, Camp.FindStage(FreePlayCampExploration.TrailStageId)));

        ExplorationOutcome fire = Do(state, FreePlayCampExploration.FireStageId);
        StringAssert.Contains("Вы ничего не нашли", fire.ResultText);
        Assert.AreEqual(15, fire.Minutes);
        Assert.IsTrue(fire.StageCompletedNow, "Пустой осмотр — вклад в прогресс.");

        int gold = state.ArmyGold;
        ExplorationOutcome silver = Do(state, FreePlayCampExploration.AwningStageId);
        Assert.AreEqual(gold + 2, state.ArmyGold, "Ровно два.");
        CollectionAssert.Contains(silver.Reports, "+2 зол.");
        ExplorationStageDefinition awning = Camp.FindStage(FreePlayCampExploration.AwningStageId);
        Assert.IsFalse(ExplorationService.BeginAction(state, awning.Id, FreePlayCampExploration.SearchActionId, out _, out _), "Повторного осмотра нет.");

        GameState loaded = Reload(state);
        Assert.AreEqual(gold + 2, loaded.ArmyGold, "Баланс сохранился.");
        loaded.LocalExploration.TextLocationId = Camp.Id;
        Assert.IsFalse(ExplorationService.BeginAction(loaded, awning.Id, FreePlayCampExploration.SearchActionId, out _, out _), "После загрузки повторного начисления нет.");
        StringAssert.Contains("две монеты", ExplorationService.StageResultText(loaded, Camp, awning));
        Assert.AreEqual(3f / 6f, ExplorationService.Progress(loaded, Camp), 0.001f);
    }

    [Test]
    public void Camp_PoolChoice_IsDeterministic_AndFixedOnceChosen()
    {
        GameState a = AtMine(NewFreePlay(7));
        GameState b = AtMine(NewFreePlay(7));
        ExplorationService.Enter(a, Camp, out _, true);
        ExplorationService.Enter(b, Camp, out _, true);
        ExplorationStageDefinition bales = Camp.FindStage(FreePlayCampExploration.BalesStageId);
        ExplorationActionDefinition search = bales.FindAction(FreePlayCampExploration.SearchActionId);
        ExplorationSituationDefinition pickedA = ExplorationService.ResolveSituation(a, Camp, bales, search, true);
        ExplorationSituationDefinition pickedB = ExplorationService.ResolveSituation(b, Camp, bales, search, true);
        Assert.IsNotNull(pickedA);
        Assert.AreEqual(pickedA.Id, pickedB.Id, "Один seed — один вариант.");
        StringAssert.StartsWith("camp.bales.", pickedA.Id);

        // Соседняя точка выбор не меняет; выбранный ID сохранён.
        Do(a, FreePlayCampExploration.FireStageId);
        Assert.AreEqual(pickedA.Id, ExplorationService.FindRecord(a, Camp.Id, bales.Id, search.Id).SituationId);
        ExplorationOutcome outcome = Do(a, bales.Id);
        Assert.AreEqual(pickedA.Id, outcome.SituationId);
    }

    [Test]
    public void Pool_WithoutCandidates_GivesAuthorSafeResult()
    {
        GameState state = AtMine(NewFreePlay());
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Id = "test.empty_pool";
        ExplorationCatalog.RegisterDefault(scheme, new List<ExplorationSituationDefinition>());
        ExplorationService.Enter(state, scheme, out _, true);
        ExplorationOutcome outcome = Do(state, FreePlayCampExploration.BalesStageId);
        Assert.AreEqual(scheme.EmptyResultText, outcome.ResultText);
        Assert.IsTrue(outcome.StageCompletedNow);
    }

    [Test]
    public void Validator_ReportsBrokenData()
    {
        ExplorationSchemeDefinition scheme = FreePlayCampExploration.CreateScheme();
        scheme.Stages.Add(new ExplorationStageDefinition { Id = "lost", LinkedFrom = new List<string>() });
        scheme.Stages.Add(new ExplorationStageDefinition { Id = "secret", HiddenAtStart = true, LinkedFrom = new List<string> { scheme.EntryStageId } });
        scheme.Stages.Add(new ExplorationStageDefinition { Id = "lost" });
        List<ExplorationSituationDefinition> rows = FreePlayCampExploration.CreateSituations();
        rows.Add(new ExplorationSituationDefinition { Id = "camp.fire.empty", LocationId = scheme.Id });
        rows.Add(new ExplorationSituationDefinition { Id = "money", LocationId = scheme.Id, Effect = ExplorationEffectKind.Money, Weight = -1 });
        rows.Add(new ExplorationSituationDefinition { Id = "talk", LocationId = scheme.Id, DialogueId = "no_such_dialogue" });
        List<string> errors = ExplorationValidator.Validate(scheme, rows, id => false);
        string all = string.Join("\n", errors);
        StringAssert.Contains("недостижим", all);
        StringAssert.Contains("скрытая точка без условия", all);
        StringAssert.Contains("дубль ID этапа", all);
        StringAssert.Contains("дубль ID", all);
        StringAssert.Contains("денежный эффект без суммы", all);
        StringAssert.Contains("отрицательный вес", all);
        StringAssert.Contains("нет диалога", all);

        scheme.EntryStageId = string.Empty;
        StringAssert.Contains("не задан вход", string.Join("\n", ExplorationValidator.Validate(scheme, rows)));
    }
}
