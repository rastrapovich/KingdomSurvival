using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KingdomSurvival.BattleSandbox;
using KingdomSurvival.BattlefieldDatabase;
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
        PlayModeSaveIsolation.End();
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
    private static IEnumerator FinishBattle(MonoBehaviour main, bool victory)
    {
        yield return Until(() => Field(main, "textBattle") != null, 20f);
        object controller = Field(main, "textBattle");
        Assert.IsNotNull(controller, "Бой схватки начался на генерируемой арене.");
        SandboxBattle battle = null;
        yield return Until(() => (battle = (SandboxBattle)Field(controller, "battle")) != null && battle.Phase == SandboxBattlePhase.InProgress, 20f);
        Assert.IsNotNull(battle);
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

    [UnityTest]
    public IEnumerator WaterCave_HasAnOrdinaryMapMarkerAndAWorkingSecondExit()
    {
        yield return Load("Prototype_Main");
        MonoBehaviour main = Main();
        Invoke(main, "StartNewGameFromMenu");
        yield return Frames(10);
        GameState campaign = CampaignSession.Current;
        TestPeople.AdmitAll(campaign);
        LocationData cave = campaign.Locations.Single(location => location.ExplorationKindId == "place.underground.water");
        Assert.AreEqual("cave", cave.PlaceKind);
        StringAssert.StartsWith("Пещера", cave.Name);
        Assert.IsTrue(campaign.TryStartExpedition(cave.Id, new List<string>(), out string reason), reason);
        campaign.ActiveExpedition.Phase = CommanderState.AtLocation;
        campaign.ActiveExpedition.CurrentMapXPercent = cave.MapXPercent;
        campaign.ActiveExpedition.CurrentMapYPercent = cave.MapYPercent;

        Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", cave.Id));
        yield return Frames(5);
        ExplorationSchemeDefinition scheme = ExplorationService.ActiveScheme(campaign);
        Assert.AreEqual("Затопленные ходы", ExplorationService.PlaceName(campaign, scheme));
        foreach (string id in new[] { "underground-097", "underground-101", "underground-107" })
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

    [UnityTest]
    public IEnumerator Sandbox_ListsPlaces_CampExplored_ResetIsClean()
    {
        yield return Load("ExplorationSandbox");
        MonoBehaviour main = Main();
        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        yield return Frames(5);
        Assert.AreEqual(DisplayStyle.Flex, root.Q("exploration-sandbox-screen").resolvedStyle.display, "Полигон показывает список мест.");
        Assert.IsNotNull(root.Q("exploration-sandbox-row-local.old_mine"));
        Assert.IsNotNull(root.Q("exploration-sandbox-row-local.abandoned_camp"));
        StringAssert.Contains("exploration-sandbox", CampaignSaveStore.DirectoryOverride, "Полигон пишет только во временную папку.");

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
