using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KingdomSurvival.BattleSandbox;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.DialogueDatabase;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

// Бриф и правки 30.11.2026: текстовое исследование места. Путь игрока по
// Старой шахте через обычный вход: экран, три ветви, отвалы через прежнюю
// сцену в правой панели, предупреждение у штольни, отход, победа, забой,
// выход и повторный визит; «Полигон исследования» — список мест из базы,
// лагерь в произвольном порядке, сброс без записи в обычные сохранения.
public sealed class TextExplorationPlayModeTests
{
    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [SetUp]
    public void SetUp()
    {
        CampaignSession.Reset();
        PlayModeSaveIsolation.Begin();
    }

    [TearDown]
    public void TearDown()
    {
        CampaignSession.Reset();
        ExplorationDatabaseAsset.ApplyToCatalog();
        PlayModeSaveIsolation.End();
    }

    private static void EnablePointsForTest(System.Func<ExplorationSituationDefinition, bool> matches)
    {
        ExplorationDatabaseAsset asset = ExplorationDatabaseAsset.Load();
        var rows = asset.situations.Select(row =>
        {
            if (row == null || !matches(row))
                return row;
            ExplorationSituationDefinition enabled = JsonUtility.FromJson<ExplorationSituationDefinition>(JsonUtility.ToJson(row));
            enabled.Enabled = true;
            return enabled;
        });
        ExplorationCatalog.SetOverrides(asset.schemes, rows);
    }

    private static object Invoke(object target, string method, params object[] args)
    {
        MethodInfo info = target.GetType().GetMethod(method, AnyInstance);
        Assert.IsNotNull(info, "Нет метода " + method);
        return info.Invoke(target, args);
    }

    private static object Field(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, AnyInstance);
        Assert.IsNotNull(field, "Нет поля " + name);
        return field.GetValue(target);
    }

    private static object Member(object target, string name)
    {
        PropertyInfo property = target.GetType().GetProperty(name, AnyInstance);
        return property != null ? property.GetValue(target) : Field(target, name);
    }

    private static IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++)
            yield return null;
    }

    private static IEnumerator Until(System.Func<bool> condition, float seconds = 20f)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (!condition() && Time.realtimeSinceStartup < deadline)
            yield return null;
    }

    private static bool DialogueActive(MonoBehaviour main) => (bool)Member(main, "IsNarrativeDialogueActive");

    private static IEnumerator Choose(MonoBehaviour main, string choiceId = null)
    {
        object session = Field(main, "narrativeDialogueSession");
        for (int i = 0; i < 20 && DialogueActive(main); i++)
        {
            object view = Invoke(session, "BuildView");
            IList choices = (IList)Member(view, "AvailableChoices");
            object choice = choiceId != null ? choices.Cast<object>().FirstOrDefault(c => (string)Member(c, "ChoiceId") == choiceId) : null;
            if (choice == null && choices.Count == 1)
                choice = choices[0];
            Assert.IsNotNull(choice, "Нет ответа " + choiceId);
            string id = (string)Member(choice, "ChoiceId");
            Invoke(main, "OnNarrativeDialogueChoiceSelected", id, (string)Member(choice, "Text"), Member(choice, "Kind"));
            yield return null;
            if (id == choiceId)
                break;
        }
    }

    private static double Hours(GameState state)
    {
        ContinuousClockSnapshot clock = ContinuousSimulationSystem.GetClock(state);
        return clock.Day * 24.0 + clock.HourOfDay;
    }

    // Полоса «Исследовано» — доля партии (точки пула у каждой партии свои).
    private static string Percent(GameState state, string schemeId) =>
        Mathf.RoundToInt(ExplorationService.Progress(state, ExplorationCatalog.FindScheme(schemeId)) * 100f) + "%";

    private static MonoBehaviour Main() => Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
        .First(b => b.GetType().Name == "PrototypeUIController");

    private static IEnumerator Load(string scene)
    {
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
            "Assets/_Project/Scenes/" + scene + ".unity", new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(scene);
#endif
        for (int i = 0; i < 600 && SceneManager.GetActiveScene().name != scene; i++)
            yield return null;
        yield return Frames(20);
    }

    // Бой со схемы: дождаться хоста, затем отойти или победить.
    private static IEnumerator FinishBattle(MonoBehaviour main, bool victory, string expectedUndergroundEnemy = null,
        SandboxArenaTheme? expectedTheme = null, SandboxArenaForm? expectedForm = null,
        ExplorationSituationDefinition expectedRow = null)
    {
        yield return Until(() => Field(main, "textBattle") != null, 20f);
        object controller = Field(main, "textBattle");
        Assert.IsNotNull(controller, "Бой схватки начался на генерируемой арене.");
        SandboxBattle battle = null;
        yield return Until(() => (battle = (SandboxBattle)Field(controller, "battle")) != null && battle.Phase == SandboxBattlePhase.InProgress, 20f);
        Assert.IsNotNull(battle, expectedRow?.Id);
        Assert.AreEqual(SandboxBattlePhase.InProgress, battle.Phase, expectedRow?.Id);
        if (expectedRow != null)
        {
            Assert.AreEqual(SandboxArenaThemes.IsUnderground(expectedTheme.Value), battle.IsUndergroundDark, expectedRow.Id);
            CollectionAssert.AreEquivalent(
                expectedRow.Enemies.SelectMany(enemy => Enumerable.Repeat(enemy.UnitTypeId, enemy.CountMin)),
                battle.Units.Where(unit => unit.Team == SandboxTeam.Enemy).Select(unit => unit.TypeId), expectedRow.Id);
        }
        if (expectedUndergroundEnemy != null)
        {
            Assert.IsTrue(battle.IsUndergroundDark, CampaignSession.PendingBattle?.SourceId);
            SandboxUnitState[] enemies = battle.Units.Where(unit => unit.Team == SandboxTeam.Enemy).ToArray();
            Assert.IsNotEmpty(enemies);
            Assert.That(enemies.Select(unit => unit.TypeId), Has.All.EqualTo(expectedUndergroundEnemy));
        }
        if (expectedTheme.HasValue)
            Assert.AreEqual(expectedTheme.Value, battle.ArenaReport.Theme);
        if (expectedForm.HasValue)
            Assert.AreEqual(expectedForm.Value, battle.ArenaReport.Form);
        if (!victory)
        {
            Invoke(controller, "RetreatFromCampaignBattle");
        }
        else
        {
            foreach (SandboxUnitState unit in battle.Units.Where(u => u.Team == SandboxTeam.Enemy))
                typeof(SandboxUnitState).GetProperty("HitPoints").SetValue(unit, 0);
            typeof(SandboxBattle).GetProperty("Phase").SetValue(battle, SandboxBattlePhase.PlayerVictory);
            Invoke(controller, "ReturnToCampaign");
        }
        yield return Until(() => Field(main, "textBattle") == null && !(bool)Field(main, "textBattleHosting"), 20f);
        yield return Frames(5);
    }


    // Открыть путь к точке: исследовать предыдущие (без сцен) и обновить экран.
    private static void OpenPathTo(MonoBehaviour main, GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        for (ExplorationStageDefinition parent = ExplorationService.ParentOf(state, scheme, stage);
             parent != null && !ExplorationService.IsEntry(scheme, parent);
             parent = ExplorationService.ParentOf(state, scheme, parent))
            ExplorationService.FindRecord(state, scheme, parent.Id).Explored = true;
        Invoke(main, "RefreshTextExploration");
    }

    private static string StageTitle(VisualElement root) => root.Q<Label>("text-exploration-stage-title")?.text;

    [UnityTest, Timeout(600000)]
    public IEnumerator LairCards_OpenEveryBattleFromTheSameCard()
    {
        yield return Load("ExplorationSandbox");
        MonoBehaviour main = Main();
        VisualElement ui = main.GetComponent<UIDocument>().rootVisualElement;
        for (int number = 1; number <= 72; number++)
        {
            string id = "lair-" + number.ToString("D2");
            ExplorationSituationDefinition row = ExplorationCatalog.FindSituation(id);
            Assert.IsNotNull(row, id);
            Assert.IsTrue(SandboxArenaThemes.TryParse(row.ArenaTheme, out SandboxArenaTheme theme), id);
            bool underground = SandboxArenaThemes.IsUnderground(theme);
            SandboxArenaForm form = SandboxArenaForm.Open;
            if (underground)
                Assert.IsTrue(SandboxArenaForms.TryParse(row.ArenaForm, out form), id);

            Invoke(main, "StartExplorationPointTest", id);
            yield return null;
            GameState state = CampaignSession.Current;
            ExplorationSchemeDefinition scheme = ExplorationService.ActiveScheme(state);
            Assert.IsNotNull(scheme, id);
            ExplorationStageDefinition root = ExplorationService.StageOfRow(state, scheme, id);
            Assert.IsNotNull(root, id);
            Invoke(main, "OnTextExploreClicked", root.Id);
            yield return Frames(2);
            Assert.IsNotNull(ui.Q<Button>("exploration-battle"), id);
            Assert.IsNotNull(ui.Q<Button>("exploration-skip"), id);
            Assert.IsNull(Field(main, "textBattle"), id);

            double before = Hours(state);
            Invoke(main, "OnTextSkipClicked", root.Id);
            yield return Frames(2);
            Assert.AreEqual(row.BattleBypassMinutes / 60.0, Hours(state) - before, 0.001, id);
            Assert.AreEqual(row.SkipText, ui.Q<Label>("text-exploration-result")?.text, id);
            Assert.IsNull(ui.Q<Button>("exploration-skip"), id);
            Assert.IsNotNull(ui.Q<Button>("exploration-battle"), id);
            Assert.IsNull(Field(main, "textBattle"), id);

            Invoke(main, "OnTextBattleClicked", root.Id);
            yield return Until(() => Field(main, "textBattle") != null, 20f);
            object host = Field(main, "textBattle");
            Assert.IsNotNull(host, id);
            SandboxBattle battle = null;
            yield return Until(() => (battle = (SandboxBattle)Field(host, "battle")) != null &&
                battle.Phase == SandboxBattlePhase.InProgress, 20f);
            Assert.IsNotNull(battle, id);
            Assert.AreEqual(SandboxBattlePhase.InProgress, battle.Phase, id);
            Assert.AreEqual(theme, battle.ArenaReport.Theme, id);
            Assert.AreEqual(form, battle.ArenaReport.Form, id);
            Assert.AreEqual(underground, battle.IsUndergroundDark, id);
            var actual = battle.Units.Where(unit => unit.Team == SandboxTeam.Enemy).ToList();
            CollectionAssert.AreEquivalent(row.Enemies.Select(enemy => enemy.UnitTypeId),
                actual.Select(enemy => enemy.TypeId).Distinct(), id);
            foreach (ExplorationEnemyEntry expected in row.Enemies)
                Assert.That(actual.Count(enemy => enemy.TypeId == expected.UnitTypeId),
                    Is.InRange(expected.CountMin, expected.CountMax), id);
            if (actual.Any(enemy => enemy.TypeId == "gnezdovaya_matka"))
                Assert.That(battle.Objects.Count(obj => obj.Kind == SandboxObjectKind.Egg), Is.InRange(2, 3), id);

            yield return FinishBattle(main, true);
            Assert.AreEqual(root.Id, state.LocalExploration.TextSelectedStageId, id);
            Assert.AreEqual(row.VictoryText, ui.Q<Label>("text-exploration-result")?.text, id);
            Assert.IsNull(ui.Q<Button>("exploration-battle"), id);
        }
    }

    [UnityTest, Timeout(600000)]
    public IEnumerator PointPreview_LaunchesSelectedCombatEncountersOnTheirOwnArenas() =>
        CheckSelectedCombatEncounters(null);

    [UnityTest]
    public IEnumerator PointPreview_TheCampByTheCrossingUsesTheForestArena() =>
        CheckSelectedCombatEncounters("combat-093");

    private static IEnumerator CheckSelectedCombatEncounters(string onlyRowId)
    {
        yield return Load("ExplorationSandbox");
        MonoBehaviour main = Main();
        DialogueDatabaseAsset database = Resources.Load<DialogueDatabaseAsset>(DialogueDatabaseAsset.ResourcesPath);
        ExplorationSituationDefinition[] roots = ExplorationCatalog.Situations
            .Where(row => row.Id.StartsWith("combat-", System.StringComparison.Ordinal) && string.IsNullOrEmpty(row.ParentId) &&
                (onlyRowId == null || row.Id == onlyRowId))
            .ToArray();
        Assert.IsNotEmpty(roots);
        int expectedBattles = ExplorationCatalog.Situations.Count(row => ExplorationService.IsBattle(row) &&
            row.Id.StartsWith("combat-", System.StringComparison.Ordinal) &&
            (onlyRowId == null || row.ParentId == onlyRowId));
        int started = 0;
        foreach (ExplorationSituationDefinition row in roots)
        {
            IEnumerable<string> ids = new[] { row.DialogueBattleId }.Concat(row.AlternateDialogueBattleIds);
            DialogueDefinitionData dialogue = database.FindDialogue(row.DialogueId);
            foreach (string battleId in ids)
            {
                ExplorationSituationDefinition expectedRow = ExplorationCatalog.FindSituation(battleId);
                Assert.IsNotNull(expectedRow, battleId);
                Assert.AreEqual(row.LocationId, expectedRow.LocationId, battleId);
                if (row.LocationId == ExplorationPools.Mine)
                    Assert.AreEqual(PlaceArena.Mine, expectedRow.ArenaTheme, battleId);
                if ((row.LocationId == ExplorationPools.Bivouac && string.CompareOrdinal(row.Id, "combat-010") <= 0) ||
                    row.Id == "combat-093")
                    Assert.AreEqual("forest_edge", expectedRow.ArenaTheme, battleId);
                string choiceId = dialogue.Nodes.Single(node => node.Id == dialogue.StartNodeId).Choices
                    .First(choice => choice.SuccessEffects.Any(effect =>
                        effect.Type == NarrativeEffectType.SetExplorationFlag && effect.StringParam == battleId)).ChoiceId;

                Invoke(main, "StartExplorationPointTest", row.Id);
                yield return null;
                GameState state = CampaignSession.Current;
                ExplorationSchemeDefinition scheme = ExplorationService.ActiveScheme(state);
                Assert.AreEqual("test.single_point", scheme?.Id, row.Id);
                ExplorationStageDefinition root = ExplorationService.StageOfRow(state, scheme, row.Id);
                ExplorationStageDefinition battleStage = ExplorationService.StageOfRow(state, scheme, battleId);
                Assert.IsNotNull(root, row.Id);
                Assert.IsNotNull(battleStage, battleId);
                Assert.IsFalse(ExplorationService.IsStageVisible(state, scheme, battleStage), battleId);
                Invoke(main, "OnTextExploreClicked", root.Id);
                yield return null;
                Invoke(main, "OnTextAttemptClicked", root.Id);
                Assert.IsTrue(DialogueActive(main), row.Id);
                yield return Choose(main, choiceId);
                Assert.IsFalse(DialogueActive(main), choiceId);
                yield return ConfirmCombatAfterResult(main, state, scheme, root, battleStage);
                yield return FinishSelectedCombatBattle(main, expectedRow);
                Assert.IsTrue(ExplorationService.IsStageCompleted(state, scheme, battleStage), battleId);
                started++;

                if (battleId == "combat-092.battle.alt")
                {
                    ExplorationSituationDefinition remaining = ExplorationCatalog.FindSituation("combat-092.remaining");
                    ExplorationStageDefinition next = ExplorationService.StageOfRow(state, scheme, remaining.Id);
                    Assert.IsTrue(ExplorationService.IsStageVisible(state, scheme, next), remaining.Id);
                    Invoke(main, "OnTextNodeClicked", next.Id);
                    Invoke(main, "OnTextExploreClicked", next.Id);
                    yield return null;
                    Invoke(main, "OnTextBattleClicked", next.Id);
                    yield return FinishSelectedCombatBattle(main, remaining);
                    Assert.IsTrue(ExplorationService.IsStageCompleted(state, scheme, next), remaining.Id);
                    started++;
                }
            }
        }
        Assert.AreEqual(expectedBattles, started);
    }

    private static IEnumerator FinishSelectedCombatBattle(MonoBehaviour main, ExplorationSituationDefinition row)
    {
        Assert.IsTrue(SandboxArenaThemes.TryParse(row.ArenaTheme, out SandboxArenaTheme theme), row.Id);
        SandboxArenaForm? form = null;
        if (!string.IsNullOrEmpty(row.ArenaForm))
        {
            Assert.IsTrue(SandboxArenaForms.TryParse(row.ArenaForm, out SandboxArenaForm parsed), row.Id);
            form = parsed;
        }
        yield return FinishBattle(main, true, expectedTheme: theme, expectedForm: form, expectedRow: row);
    }

    private static IEnumerator ConfirmCombatAfterResult(MonoBehaviour main, GameState state,
        ExplorationSchemeDefinition scheme, ExplorationStageDefinition root, ExplorationStageDefinition battle)
    {
        yield return Frames(3);
        string rowId = ExplorationService.RowAt(state, scheme, root).Id;
        Assert.AreEqual(root.Id, state.LocalExploration.TextSelectedStageId, rowId);
        Assert.AreEqual(battle.Id, ExplorationService.ReadyBattleAfterAction(state, scheme, root)?.Id, rowId);
        Assert.IsNull(CampaignSession.PendingBattle, rowId);
        Assert.IsNull(Field(main, "textBattle"), rowId);
        Assert.IsEmpty(state.LocalExploration.TextBattleStageId, rowId);
        VisualElement ui = main.GetComponent<UIDocument>().rootVisualElement;
        Label result = ui.Q<Label>("text-exploration-result");
        Assert.IsNotNull(result, rowId);
        Assert.IsNotEmpty(result.text, rowId);
        Assert.AreEqual(ExplorationService.StageResultText(state, scheme, root), result.text, rowId);
        Assert.IsNotNull(ui.Q<Button>("exploration-node-" + root.Id), rowId);
        Assert.IsNull(ui.Q<Button>("exploration-node-" + battle.Id), rowId);
        Button confirm = ui.Q<Button>("exploration-battle");
        Assert.IsNotNull(confirm, rowId);
        Assert.IsTrue(confirm.enabledInHierarchy, rowId);
        StringAssert.StartsWith("К бою", confirm.text, rowId);
        using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
        {
            submit.target = confirm;
            confirm.SendEvent(submit);
        }
    }

    [UnityTest]
    public IEnumerator PointPreview_FailedDialogueCheckKeepsItsOutcomeBeforeBattle()
    {
        yield return Load("ExplorationSandbox");
        MonoBehaviour main = Main();
        const string rowId = "combat-033";
        const string choiceId = "combat-033.choice.2";
        Invoke(main, "StartExplorationPointTest", rowId);
        yield return null;
        GameState state = CampaignSession.Current;
        ExplorationSchemeDefinition scheme = ExplorationService.ActiveScheme(state);
        ExplorationStageDefinition root = ExplorationService.StageOfRow(state, scheme, rowId);
        ExplorationSituationDefinition row = ExplorationCatalog.FindSituation(rowId);
        ExplorationStageDefinition battle = ExplorationService.StageOfRow(state, scheme, row.DialogueBattleId);
        DialogueDatabaseAsset database = Resources.Load<DialogueDatabaseAsset>(DialogueDatabaseAsset.ResourcesPath);
        DialogueDefinitionData dialogue = database.FindDialogue(row.DialogueId);
        DialogueChoiceData choice = dialogue.Nodes.Single(node => node.Id == dialogue.StartNodeId).Choices.Single(c => c.ChoiceId == choiceId);
        SetWorldSeedForCheck(state, choice.Check, false);

        Invoke(main, "OnTextExploreClicked", root.Id);
        yield return null;
        Invoke(main, "OnTextAttemptClicked", root.Id);
        yield return Choose(main, choiceId);
        Assert.IsTrue(DialogueActive(main), choiceId);
        yield return Choose(main);
        Assert.IsFalse(DialogueActive(main), choiceId);
        Assert.AreEqual(dialogue.Nodes.Single(node => node.Id == choice.FailureNodeId).Text,
            ExplorationService.StageResultText(state, scheme, root));
        yield return ConfirmCombatAfterResult(main, state, scheme, root, battle);
        yield return FinishSelectedCombatBattle(main, ExplorationCatalog.FindSituation(row.DialogueBattleId));
    }

    [UnityTest]
    public IEnumerator WorldMap_CartsAndRevisedMineEncountersStartBattleFromTheirOwnCard()
    {
        var scenes = new[]
        {
            (rowId: "combat-051", choiceId: "combat-051.choice.3", kind: "local.old_mine"),
            (rowId: "combat-012", choiceId: "combat-012.choice.2", kind: "place.combat.road"),
            (rowId: "combat-054", choiceId: "combat-054.choice.3", kind: "local.old_mine"),
            (rowId: "combat-056", choiceId: "combat-056.choice.3", kind: "local.old_mine"),
            (rowId: "combat-058", choiceId: "combat-058.choice.3", kind: "local.old_mine"),
            (rowId: "combat-059", choiceId: "combat-059.choice.3", kind: "local.old_mine"),
            (rowId: "combat-060", choiceId: "combat-060.choice.2", kind: "local.old_mine"),
            (rowId: "combat-003", choiceId: "combat-003.choice.2", kind: "place.bivouac"),
        };
        foreach (var scene in scenes)
        {
            CampaignSession.Reset();
            yield return Load("Prototype_Main");
            MonoBehaviour main = Main();
            Invoke(main, "StartNewGameFromMenu");
            yield return Frames(10);
            EnablePointsForTest(row => row.Id == scene.rowId || row.Id.StartsWith(scene.rowId + ".", System.StringComparison.Ordinal));
            GameState state = CampaignSession.Current;
            TestPeople.AdmitAll(state);
            LocationData location = state.Locations.FirstOrDefault(candidate =>
                ExplorationCatalog.ForWorldLocation(state, candidate.Id)?.Id == scene.kind);
            if (location == null)
            {
                // Вида нет на авторской карте (точки ставит автор) — им становится брошенный двор.
                location = state.Locations.First(candidate => ExplorationCatalog.ForWorldLocation(state, candidate.Id)?.Id == "place.yard");
                location.ExplorationKindId = scene.kind;
            }
            location.IsVisibleOnMap = true;
            location.IsDiscovered = true;
            Assert.IsTrue(state.TryStartExpedition(location.Id, new List<string>(), out string reason), reason);
            state.ActiveExpedition.Phase = CommanderState.AtLocation;
            state.ActiveExpedition.CurrentMapXPercent = location.MapXPercent;
            state.ActiveExpedition.CurrentMapYPercent = location.MapYPercent;
            ExplorationSchemeDefinition scheme = ExplorationCatalog.ForWorldLocation(state, location.Id);
            ExplorationStageDefinition root = null;
            for (int seed = 0; seed < 100 && root == null; seed++)
            {
                state.WorldSeed = seed;
                state.LocalExploration.Locations.Clear();
                Assert.IsTrue(ExplorationService.Enter(state, scheme, out reason), reason);
                root = ExplorationService.StageOfRow(state, scheme, scene.rowId);
                ExplorationService.Exit(state);
            }
            Assert.IsNotNull(root, scene.rowId);
            Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", location.Id));
            yield return Frames(3);
            ExplorationSituationDefinition row = ExplorationCatalog.FindSituation(scene.rowId);
            ExplorationStageDefinition battle = ExplorationService.StageOfRow(state, scheme, row.DialogueBattleId);
            Assert.IsNotNull(battle, row.Id);
            Assert.AreEqual(root.Id, ExplorationService.ParentOf(state, scheme, battle)?.Id, row.Id);
            if (row.Id == "combat-059")
                LocalExplorationService.Find(state, ExplorationService.PlaceKey(state, scheme)).ExplorationRecords
                    .RemoveAll(record => record.StageId == battle.Id);
            OpenPathTo(main, state, scheme, root);
            Invoke(main, "OnTextNodeClicked", root.Id);
            Invoke(main, "OnTextExploreClicked", root.Id);
            yield return null;
            Invoke(main, "OnTextAttemptClicked", root.Id);
            yield return Choose(main, scene.choiceId);
            yield return ConfirmCombatAfterResult(main, state, scheme, root, battle);
            var expected = ExplorationCatalog.FindSituation(row.DialogueBattleId);
            yield return FinishSelectedCombatBattle(main, expected);

            var ui = main.GetComponent<UIDocument>().rootVisualElement;
            Assert.AreEqual(root.Id, state.LocalExploration.TextSelectedStageId);
            Assert.AreEqual(row.Title, StageTitle(ui));
            Assert.AreEqual(expected.VictoryText, ui.Q<Label>("text-exploration-battle-result")?.text);
            Assert.IsNull(ui.Q<Button>("exploration-node-" + battle.Id));
            Assert.IsNull(ui.Q<Button>("exploration-battle"));
        }
    }

    [UnityTest]
    public IEnumerator WorldMap_TheNewCombatPlacesAreReachableAndOpenTheirPools()
    {
        yield return Load("Prototype_Main");
        MonoBehaviour main = Main();
        Invoke(main, "StartNewGameFromMenu");
        yield return Frames(10);
        GameState state = CampaignSession.Current;
        var places = new[]
        {
            (kind: "place.bivouac", pool: "pool.bivouac", name: "Лесные промыслы"),
            (kind: "place.yard", pool: "pool.yard", name: "Пустой хутор"),
        };
        // 05.12.2026: девять раздельных боевых видов — каждый со своим пулом,
        // доступен автору карты; старые смешанные виды ведут к ближайшим новым.
        foreach (string id in new[] { "road", "toll", "ford", "swamp", "empty_village", "fields", "crafts", "tower", "watchyard" })
        {
            ExplorationSchemeDefinition kind = ExplorationCatalog.FindScheme("place.combat." + id);
            Assert.IsNotNull(kind, id);
            Assert.IsFalse(kind.SandboxOnly, id);
            CollectionAssert.AreEqual(new[] { "pool.combat." + id }, kind.SharedPoolIds, id);
            Assert.IsNotEmpty(ExplorationCatalog.SituationsInPool("pool.combat." + id), id);
            Assert.AreEqual("place-" + id.Replace('_', '-'), kind.MapArtKind, id);
        }
        Assert.AreEqual("place.combat.ford", ExplorationCatalog.CurrentSchemeId("place.combat.water"));
        Assert.AreEqual("place.combat.watchyard", ExplorationCatalog.CurrentSchemeId("place.combat.outpost"));
        foreach (var place in places)
        {
            LocationData location = state.Locations.Single(candidate => candidate.Name == place.name);
            ExplorationSchemeDefinition scheme = ExplorationCatalog.ForWorldLocation(state, location.Id);
            Assert.AreEqual(place.kind, scheme?.Id, location.Name);
            CollectionAssert.Contains(scheme.SharedPoolIds, place.pool, location.Name);
            Assert.That(WorldMapNavigation.FindHeroPath(WorldMapNavigation.CapitalXPercent, WorldMapNavigation.CapitalYPercent,
                location.MapXPercent, location.MapYPercent).Count, Is.GreaterThanOrEqualTo(2), location.Name);
        }
    }

    [UnityTest]
    public IEnumerator PointPreview_LaunchesAllAuthoredUndergroundBattlesWithTheirEnemies()
    {
        const string pointKey = "KingdomSurvival.ExplorationTestRow";
        string saveDirectory = CampaignSaveStore.DirectoryOverride;
        PlayerPrefs.SetString(pointKey, "underground-047");
        yield return Load("ExplorationSandbox");
        Assert.IsFalse(PlayerPrefs.HasKey(pointKey));
        Assert.AreEqual(saveDirectory, CampaignSaveStore.DirectoryOverride);
        MonoBehaviour main = Main();
        VisualElement ui = main.GetComponent<UIDocument>().rootVisualElement;
        var battles = new[]
        {
            (preview: "underground-047", root: "underground-047", battle: "underground-047.battle", enemy: "lynx"),
            (preview: "underground-050", root: "underground-050", battle: "underground-050.battle", enemy: "nitnik"),
            (preview: "underground-051", root: "underground-051", battle: "underground-051.battle", enemy: "forest_beast"),
            (preview: "underground-046", root: "underground-046", battle: "mine.lair", enemy: "forest_beast"),
            (preview: "underground-046.cave", root: "underground-046", battle: "underground-046.cave", enemy: "wolf"),
            (preview: "underground-053", root: "underground-053", battle: "underground-053.battle", enemy: "podkopen"),
            (preview: "underground-058", root: "underground-058", battle: "underground-058.battle", enemy: "lynx"),
            (preview: "underground-060", root: "underground-060", battle: "underground-060.battle", enemy: "tinny_polzun"),
            (preview: "underground-150", root: "underground-150", battle: "underground-150.battle", enemy: "forest_beast"),
        };
        foreach (var encounter in battles)
        {
            if (encounter.root != "underground-047")
            {
                Invoke(main, "StartExplorationPointTest", encounter.preview);
                yield return Frames(3);
            }
            GameState state = CampaignSession.Current;
            ExplorationSchemeDefinition scheme = ExplorationService.ActiveScheme(state);
            Assert.AreEqual("test.single_point", scheme?.Id, encounter.preview);
            ExplorationStageDefinition root = ExplorationService.StageOfRow(state, scheme, encounter.root);
            ExplorationStageDefinition battle = ExplorationService.StageOfRow(state, scheme, encounter.battle);
            Assert.IsNotNull(root, encounter.root);
            Assert.IsNotNull(battle, encounter.battle);
            Assert.AreEqual(root.Id, state.LocalExploration.TextSelectedStageId, encounter.preview);
            Assert.IsFalse(ExplorationService.IsStageVisible(state, scheme, battle), encounter.battle);
            if (encounter.root == "underground-046")
            {
                string otherPlaceBattle = encounter.battle == "mine.lair" ? "underground-046.cave" : "mine.lair";
                Assert.IsNull(ExplorationService.StageOfRow(state, scheme, otherPlaceBattle));
            }

            ExplorationSituationDefinition row = ExplorationService.RowAt(state, scheme, root);
            if (ExplorationService.UsesCheck(row))
                SetWorldSeedForCheck(state, scheme, row, root, false);
            if (encounter.root == "underground-058")
                Assert.IsNotNull(ItemService.FindReachable(state, "item.new_2"), "Вещь для полки выдаётся тестовой партии.");
            Assert.IsNotNull(ui.Q<Button>("exploration-explore"), encounter.root);
            Invoke(main, "OnTextExploreClicked", root.Id);
            yield return Frames(2);
            Invoke(main, "OnTextAttemptClicked", root.Id);
            if (encounter.root == "underground-047")
            {
                yield return Frames(2);
                Button approach = ui.Q("narrative-dialogue-choices").Query<Button>().ToList()
                    .Single(button => button.text == "Подойти к зверю с оружием");
                using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = approach;
                    approach.SendEvent(submit);
                }
                Assert.IsFalse(DialogueActive(main), "Подход с оружием должен завершить диалог одним нажатием.");
                Assert.AreEqual(encounter.battle, row.DialogueBattleId);
            }
            yield return Frames(3);
            if (encounter.root == "underground-058")
                Assert.IsNull(ItemService.FindReachable(state, "item.new_2"), "Верёвка расходуется перед схваткой.");

            if (!string.IsNullOrEmpty(row.FailureBattleId) || !string.IsNullOrEmpty(row.DialogueBattleId))
                yield return ConfirmCombatAfterResult(main, state, scheme, root, battle);
            else
            {
                Assert.IsNull(CampaignSession.PendingBattle, encounter.battle);
                Assert.IsTrue(ExplorationService.IsStageVisible(state, scheme, battle), encounter.battle);
                Invoke(main, "OnTextNodeClicked", battle.Id);
                Invoke(main, "OnTextExploreClicked", battle.Id);
                yield return Frames(2);
                Assert.IsNotNull(ui.Q<Button>("exploration-battle"), encounter.battle);
                Invoke(main, "OnTextBattleClicked", battle.Id);
            }
            bool isTrappedLynx = encounter.root == "underground-047";
            yield return FinishBattle(main, true, encounter.enemy, isTrappedLynx ? SandboxArenaTheme.Cave : null,
                isTrappedLynx ? SandboxArenaForm.Niche : null);
            Assert.IsTrue(ExplorationService.IsStageCompleted(state, scheme, battle), encounter.battle);
        }
    }

    [UnityTest]
    public IEnumerator PointPreview_KeepsTheSafePathsPastTheLynxAndTheNest()
    {
        yield return Load("ExplorationSandbox");
        MonoBehaviour main = Main();
        foreach (var route in new[]
                 {
                     (rowId: "underground-047", choice: "underground.047.b1"),
                     (rowId: "underground-047", choice: "underground.047.b2"),
                     (rowId: "underground-051", choice: string.Empty),
                 })
        {
            string rowId = route.rowId;
            Invoke(main, "StartExplorationPointTest", rowId);
            yield return Frames(3);
            GameState state = CampaignSession.Current;
            ExplorationSchemeDefinition scheme = ExplorationService.ActiveScheme(state);
            ExplorationStageDefinition root = ExplorationService.StageOfRow(state, scheme, rowId);
            ExplorationSituationDefinition row = ExplorationService.RowAt(state, scheme, root);
            if (ExplorationService.UsesCheck(row))
            {
                CommanderData hero = state.GetSelectedCommander();
                hero.HeroProfile.SetQuality(row.CheckQuality, HeroProfileData.MaxQualityValue);
                CharacterProgressionService.SetCompetencyRank(state, hero.Id, row.CheckCompetencyId, CharacterProgression.MaxCompetencyRank);
                SetWorldSeedForCheck(state, scheme, row, root, true);
            }
            Invoke(main, "OnTextExploreClicked", root.Id);
            yield return Frames(2);
            Invoke(main, "OnTextAttemptClicked", root.Id);
            if (!string.IsNullOrEmpty(row.DialogueId))
            {
                yield return Choose(main, route.choice);
                yield return Choose(main);
            }
            yield return Frames(3);
            Assert.IsNull(CampaignSession.PendingBattle, rowId);
            Assert.IsFalse(ExplorationService.IsStageVisible(state, scheme, ExplorationService.StageOfRow(state, scheme, rowId + ".battle")), rowId);
            Assert.IsTrue(ExplorationService.IsStageVisible(state, scheme, ExplorationService.StageOfRow(state, scheme, rowId + ".safe")), rowId);
        }
    }

    private static void SetWorldSeedForCheck(GameState state, ExplorationSchemeDefinition scheme,
        ExplorationSituationDefinition row, ExplorationStageDefinition stage, bool success)
    {
        SetWorldSeedForCheck(state, ExplorationService.CheckSpec(state, scheme, row, stage), success);
    }

    private static void SetWorldSeedForCheck(GameState state, NarrativeCheckSpec spec, bool success)
    {
        int bonus = NarrativeCheckResolver.ComputeBreakdown(spec, ExplorationService.Context(state)).Bonus;
        for (int seed = 0; seed < 1000; seed++)
        {
            NarrativeDeterministicRandom.RollTwoDice(seed, spec.CheckId, 1, out int first, out int second);
            if ((first + second + bonus >= spec.Difficulty) == success)
            {
                state.WorldSeed = seed;
                return;
            }
        }
        Assert.Fail("Не нашли seed для заданного исхода проверки: " + spec.CheckId);
    }

    [UnityTest]
    public IEnumerator WaterCave_HasAnOrdinaryMapMarkerAndAWorkingSecondExit()
    {
        yield return Load("Prototype_Main");
        MonoBehaviour main = Main();
        Invoke(main, "StartNewGameFromMenu");
        yield return Frames(10);
        string[] cavePoints = { "underground-097", "underground-101", "underground-107" };
        EnablePointsForTest(row => cavePoints.Contains(row.Id));
        GameState campaign = CampaignSession.Current;
        TestPeople.AdmitAll(campaign);
        LocationData cave = campaign.FindLocation("gen-cave-1");
        Assert.AreEqual("place.cave", cave.ExplorationKindId);
        Assert.AreEqual("cave", cave.PlaceKind);
        StringAssert.StartsWith("Пещера", cave.Name);
        Assert.IsTrue(campaign.TryStartExpedition(cave.Id, new List<string>(), out string reason), reason);
        campaign.ActiveExpedition.Phase = CommanderState.AtLocation;
        campaign.ActiveExpedition.CurrentMapXPercent = cave.MapXPercent;
        campaign.ActiveExpedition.CurrentMapYPercent = cave.MapYPercent;

        Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", cave.Id));
        yield return Frames(5);
        ExplorationSchemeDefinition scheme = ExplorationService.ActiveScheme(campaign);
        Assert.AreEqual(cave.Name, ExplorationService.PlaceName(campaign, scheme));
        foreach (string id in cavePoints)
        {
            ExplorationStageDefinition stage = ExplorationService.StageOfRow(campaign, scheme, id);
            Assert.IsNotNull(stage, id);
            Assert.IsTrue(ExplorationService.IsStageVisible(campaign, scheme, stage), id);
            Invoke(main, "OnTextNodeClicked", stage.Id);
            Invoke(main, "OnTextExploreClicked", stage.Id);
            yield return Frames(2);
            Invoke(main, "OnTextAttemptClicked", stage.Id);
            yield return Frames(2);
            Assert.IsTrue(ExplorationService.IsStageCompleted(campaign, scheme, stage), id);
        }

        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        Assert.IsNotNull(root.Q<Button>("text-exploration-secondary-exit"));
        ExplorationStageDefinition exit = ExplorationService.StageOfRow(campaign, scheme, "underground-107");
        Invoke(main, "OnTextSecondaryExitClicked", exit.Id);
        yield return Frames(5);
        Assert.IsFalse(ExplorationService.IsActive(campaign));
        Assert.IsTrue(campaign.FindLocation(campaign.ActiveExpedition.LocationId).IsWaypoint);
        Assert.AreNotEqual(cave.MapXPercent, campaign.ActiveExpedition.CurrentMapXPercent);
    }

    [UnityTest]
    public IEnumerator Mine_TextScreen_FullRoute()
    {
        yield return Load("Prototype_Main");
        MonoBehaviour main = Main();
        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        Invoke(main, "StartNewGameFromMenu");
        yield return Frames(10);
        // Проверка маршрута на данных модуля содержания (база автора может
        // быть в работе): «Шахта» — общий вид со своим пулом и схваткой.
        ExplorationCatalog.SetOverrides(null, null);
        GameState campaign = CampaignSession.Current;
        TestPeople.AdmitAll(campaign);
        campaign.ArmySupply = 30;
        LocationData mine = campaign.FindLocation("mine");
        Assert.IsNotNull(mine, "Шахта есть на карте.");
        mine.IsVisibleOnMap = true;
        mine.IsDiscovered = true;
        Assert.IsTrue(campaign.TryStartExpedition("mine", new List<string> { "garrick", "torvin" }, out string message, "ostafiy"), message);
        campaign.ActiveExpedition.Phase = CommanderState.AtLocation;
        yield return null;

        // Обычный вход: виден вход и точки рядом с ним, всё остальное скрыто.
        Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", "mine"));
        yield return Frames(5);
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "Открылся экран исследования.");
        ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme("local.old_mine");
        int visible = ExplorationService.VisibleStages(campaign, scheme).Count;
        int picked = scheme.Stages.Count(s => ExplorationService.RowAt(campaign, scheme, s) != null);
        Assert.That(picked, Is.InRange(scheme.PoolPointsMin, scheme.PoolPointsMax), "Число точек — по виду места.");
        Assert.AreEqual(visible, root.Query<Button>(className: "exploration-node").ToList().Count, "На рисунке — только видимые точки.");
        Assert.Less(visible, picked + 1, "Кроме первых, точки скрыты.");

        // Схватка из строки: «Исследовать» (риск) → бой на арене → отход.
        ExplorationStageDefinition lair = ExplorationService.StageOfRow(campaign, scheme, "mine.pool.lair");
        Assert.IsNotNull(lair, "Логово — обязательная точка шахты.");
        OpenPathTo(main, campaign, scheme, lair);
        Invoke(main, "OnTextNodeClicked", lair.Id);
        Invoke(main, "OnTextExploreClicked", lair.Id);
        yield return Frames(3);
        StringAssert.Contains("звери", root.Q<Label>("text-exploration-risk").text, "Риск виден до решения.");
        Assert.IsNotNull(root.Q<Button>("exploration-battle"));
        Invoke(main, "OnTextBattleClicked", lair.Id);
        yield return Until(() => Field(main, "textBattle") != null, 20f);
        Assert.IsNotNull(root.Q("text-battle-host"), "Арена — поверх экрана исследования.");
        SandboxBattle battle = (SandboxBattle)Field(Field(main, "textBattle"), "battle");
        Assert.AreEqual(SandboxArenaTheme.Mine, battle.ArenaReport.Theme, "Поле — арена шахты.");
        Assert.IsTrue(battle.IsUndergroundDark, "Под землёй темно.");
        yield return FinishBattle(main, false);
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "После отхода — снова схема.");
        StringAssert.Contains("Звери остались", root.Q<Label>("text-exploration-result").text);
        Assert.IsTrue(ExplorationService.IsBattleAvailable(campaign, scheme, lair), "Туда можно вернуться.");

        // Выйти и вернуться: прогресс на месте; победа закрывает схватку.
        string partial = Percent(campaign, scheme.Id);
        Invoke(main, "OnTextToEntryClicked");
        yield return Frames(2);
        Invoke(main, "OnTextExitClicked");
        yield return Frames(3);
        Assert.IsFalse(ExplorationService.IsActive(campaign));
        Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", "mine"));
        yield return Frames(5);
        Assert.AreEqual(partial, root.Q<Label>("text-exploration-progress-value").text, "Частичный результат сохранён.");
        Invoke(main, "OnTextNodeClicked", lair.Id);
        Invoke(main, "OnTextBattleClicked", lair.Id);
        yield return FinishBattle(main, true);
        Assert.IsTrue(ExplorationService.IsStageCompleted(campaign, scheme, lair));
        Assert.IsFalse(ExplorationService.IsBattleAvailable(campaign, scheme, lair));
        StringAssert.Contains("очищена", root.Q<Label>("text-exploration-result").text);
        ExplorationDatabaseAsset.ApplyToCatalog();
    }

    // Отображаемое состояние схемы: те же правила, что у RefreshTextNodes.
    private static Dictionary<string, ExplorationStageStatus> SchemeSnapshot(GameState state, ExplorationSchemeDefinition scheme) =>
        ExplorationService.VisibleStages(state, scheme).ToDictionary(s => s.Id, s => ExplorationService.StageStatus(state, scheme, s));

    // Новые пути: точка появилась или закрытая стала «?»/доступной.
    private static List<string> OpenedBetween(ExplorationSchemeDefinition scheme,
        Dictionary<string, ExplorationStageStatus> before, Dictionary<string, ExplorationStageStatus> after) =>
        after.Where(entry => (entry.Value == ExplorationStageStatus.Unknown || entry.Value == ExplorationStageStatus.Available) &&
                             !ExplorationService.IsEntry(scheme, scheme.FindStage(entry.Key)) &&
                             (!before.TryGetValue(entry.Key, out ExplorationStageStatus old) || old == ExplorationStageStatus.Locked))
            .Select(entry => entry.Key).ToList();

    // Бриф 05.12.2026: эффект открытия точек. Акцент получает ровно новая
    // точка и ровно один раз за результат; первый показ, перерисовка, выбор,
    // повторный вход и закрытие экрана вспышек не дают, слой не ловит клики.
    [UnityTest]
    public IEnumerator RevealFx_PlaysOnceOnlyForNewlyOpenedPoints()
    {
        yield return Load("ExplorationSandbox");
        MonoBehaviour main = Main();
        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        EnablePointsForTest(row => row.InPool(ExplorationPools.Camp));
        main.GetType().GetField("sandboxSelectedSchemeId", AnyInstance).SetValue(main, "local.abandoned_camp");
        Invoke(main, "OnSandboxExploreClicked");
        yield return Frames(10);
        GameState campaign = CampaignSession.Current;
        ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme("local.abandoned_camp");
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"));
        int Started() => (int)Field(main, "textRevealStartedTotal");
        List<string> LastIds() => ((List<string>)Field(main, "textRevealLastIds")).ToList();
        // Вход: блик от входа только к его прямым продолжениям.
        List<string> EntryChildren() => ExplorationService.VisibleStages(campaign, scheme)
            .Where(s => !ExplorationService.IsEntry(scheme, s) && ExplorationService.IsEntry(scheme,
                ExplorationService.MapStage(campaign, scheme, ExplorationService.ParentOf(campaign, scheme, s))))
            .Select(s => s.Id).ToList();
        List<string> firstRing = EntryChildren();
        Assert.IsNotEmpty(firstRing, "У входа есть видимые продолжения.");
        Assert.AreEqual(firstRing.Count, Started(), "Вход — по акценту на каждое продолжение входа.");
        CollectionAssert.AreEquivalent(firstRing, LastIds());

        VisualElement layer = root.Q("text-exploration-reveal-fx");
        Assert.IsNotNull(layer, "Декоративный слой есть.");
        Assert.AreEqual(PickingMode.Ignore, layer.pickingMode, "Слой пропускает клики.");
        Assert.AreSame(root.Q("text-exploration-art"), layer.parent, "Слой — в рисунке, в координатах точек.");

        bool sawReveal = false;
        HashSet<string> tried = new HashSet<string>();
        for (int step = 0; step < 24; step++)
        {
            ExplorationStageDefinition next = ExplorationService.VisibleStages(campaign, scheme)
                .FirstOrDefault(s => ExplorationService.StageStatus(campaign, scheme, s) == ExplorationStageStatus.Unknown);
            bool attempt = false;
            if (next == null)
            {
                next = ExplorationService.VisibleStages(campaign, scheme).FirstOrDefault(s =>
                    !tried.Contains(s.Id) && ExplorationService.CanAttempt(campaign, scheme, s) &&
                    string.IsNullOrEmpty(ExplorationService.RowAt(campaign, scheme, s).DialogueId) &&
                    string.IsNullOrEmpty(ExplorationService.ActionBlockedReason(campaign, ExplorationService.RowAt(campaign, scheme, s))));
                attempt = true;
            }
            if (next == null)
                break;
            tried.Add(next.Id);
            Dictionary<string, ExplorationStageStatus> before = SchemeSnapshot(campaign, scheme);
            int startedBefore = Started();
            Invoke(main, "OnTextNodeClicked", next.Id);
            Assert.AreEqual(startedBefore, Started(), "Выбор точки — без вспышки.");
            Invoke(main, attempt ? "OnTextAttemptClicked" : "OnTextExploreClicked", next.Id);
            yield return Frames(3);
            List<string> expected = OpenedBetween(scheme, before, SchemeSnapshot(campaign, scheme));
            CollectionAssert.DoesNotContain(expected, next.Id, "Осмотренная точка меняет состояние обычным образом.");
            if (expected.Count == 0)
            {
                Assert.AreEqual(startedBefore, Started(), "Новых путей нет — новых вспышек нет: " + next.Id);
                continue;
            }
            sawReveal = true;
            Assert.AreEqual(startedBefore + expected.Count, Started(), next.Id);
            CollectionAssert.AreEquivalent(expected, LastIds(), "Акцент — ровно у новых точек: " + next.Id);

            // Повторный показ и перерисовка — без нового всплеска.
            int afterResult = Started();
            Invoke(main, "RefreshTextExploration");
            Invoke(main, "LayoutTextArt");
            yield return Frames(2);
            Invoke(main, "RefreshTextExploration");
            Assert.AreEqual(afterResult, Started(), "Повторное обновление не вспыхивает.");
        }
        Assert.IsTrue(sawReveal, "Хотя бы одно действие в лагере открыло новый путь.");

        // Затухание закончилось: состояние точки и масштаб знака сняты.
        yield return Until(() => ((IList)Field(main, "textRevealAccents")).Count == 0, 5f);
        Assert.AreEqual(0, ((IList)Field(main, "textRevealAccents")).Count);
        Assert.AreEqual(0, root.Query<Button>(className: "exploration-node--reveal").ToList().Count);

        // Выход и повторный вход: акцент только у продолжений входа.
        int total = Started();
        Invoke(main, "OnTextExitClicked");
        yield return Frames(3);
        Assert.AreEqual(0, ((IList)Field(main, "textRevealAccents")).Count, "После выхода очередь пуста.");
        Invoke(main, "OnSandboxExploreClicked");
        yield return Frames(5);
        Invoke(main, "RefreshTextExploration");
        yield return Frames(2);
        List<string> ring = EntryChildren();
        Assert.AreEqual(total + ring.Count, Started(), "Повторный вход — только блик от входа.");
        CollectionAssert.AreEquivalent(ring, LastIds());

        // Как после загрузки: экран открывается заново без входа — без вспышек.
        total = Started();
        Invoke(main, "CloseTextExplorationScreen");
        yield return Frames(5);
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "Экран снова открыт.");
        Invoke(main, "RefreshTextExploration");
        yield return Frames(2);
        Assert.AreEqual(total, Started(), "Повторное открытие без входа — без вспышек.");
    }

    [UnityTest]
    public IEnumerator Sandbox_ListsPlaces_CampExplored_ResetIsClean()
    {
        string saveDirectory = CampaignSaveStore.DirectoryOverride;
        yield return Load("ExplorationSandbox");
        MonoBehaviour main = Main();
        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        yield return Frames(5);
        Assert.AreEqual(DisplayStyle.Flex, root.Q("exploration-sandbox-screen").resolvedStyle.display, "Полигон показывает список мест.");
        Assert.IsNotNull(root.Q("exploration-sandbox-row-local.old_mine"));
        Assert.IsNotNull(root.Q("exploration-sandbox-row-local.abandoned_camp"));
        Assert.AreEqual(saveDirectory, CampaignSaveStore.DirectoryOverride, "Полигон сохраняет изоляцию тестовых сохранений.");

        EnablePointsForTest(row => row.InPool(ExplorationPools.Camp));
        main.GetType().GetField("sandboxSelectedSchemeId", AnyInstance).SetValue(main, "local.abandoned_camp");
        Invoke(main, "OnSandboxExploreClicked");
        yield return Frames(10);
        GameState campaign = CampaignSession.Current;
        ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme("local.abandoned_camp");
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "Лагерь открыт тем же экраном.");
        for (int step = 0; step < 3; step++)
        {
            ExplorationStageDefinition next = ExplorationService.VisibleStages(campaign, scheme)
                .FirstOrDefault(s => ExplorationService.StageStatus(campaign, scheme, s) == ExplorationStageStatus.Unknown);
            if (next == null)
                break;
            Invoke(main, "OnTextNodeClicked", next.Id);
            Invoke(main, "OnTextExploreClicked", next.Id);
            yield return Frames(2);
            ExplorationSituationDefinition row = ExplorationService.RowAt(campaign, scheme, next);
            Assert.AreEqual(row.Title, StageTitle(root), "После «Исследовать» точка подписана.");
            if (string.IsNullOrEmpty(row.DialogueId))
            {
                Invoke(main, "OnTextAttemptClicked", next.Id);
                yield return Frames(3);
            }
        }
        string explored = Percent(campaign, scheme.Id);
        Assert.AreNotEqual("0%", explored);

        Invoke(main, "OnTextExitClicked");
        yield return Frames(3);
        Assert.AreEqual(DisplayStyle.Flex, root.Q("exploration-sandbox-screen").resolvedStyle.display);
        Invoke(main, "OnSandboxExploreClicked");
        yield return Frames(5);
        Assert.AreEqual(explored, root.Q<Label>("text-exploration-progress-value").text, "Результаты на месте.");
        Invoke(main, "OnTextExitClicked");
        yield return Frames(3);

        Invoke(main, "OnSandboxResetClicked");
        yield return Frames(10);
        Invoke(main, "OnSandboxExploreClicked");
        yield return Frames(5);
        Assert.AreNotSame(campaign, CampaignSession.Current);
        Assert.AreEqual("0%", root.Q<Label>("text-exploration-progress-value").text, "После сброса место чистое.");
    }
}
