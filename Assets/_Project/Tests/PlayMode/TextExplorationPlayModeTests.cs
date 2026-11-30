using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KingdomSurvival.BattleSandbox;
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
        SceneManager.LoadScene(scene);
        for (int i = 0; i < 600 && SceneManager.GetActiveScene().name != scene; i++)
            yield return null;
        yield return Frames(20);
    }

    // Бой со схемы: дождаться хоста, затем отойти или победить.
    private static IEnumerator FinishBattle(MonoBehaviour main, bool victory)
    {
        yield return Until(() => Field(main, "localBattle") != null, 20f);
        object controller = Field(main, "localBattle");
        Assert.IsNotNull(controller, "Бой на поле шахты начался.");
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
        yield return Until(() => Field(main, "localBattle") == null && !(bool)Field(main, "textBattleHosting"), 20f);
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
    public IEnumerator OldMine_TextScreen_FullRoute()
    {
        yield return Load("Prototype_Main");
        MonoBehaviour main = Main();
        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        Invoke(main, "StartNewGameFromMenu");
        yield return Frames(10);
        GameState campaign = CampaignSession.Current;
        TestPeople.AdmitAll(campaign);
        campaign.ArmySupply = 30;
        campaign.Narrative.SetFlag("freeplay.mine.known");
        CampaignContent.Refresh(campaign);
        Assert.IsTrue(campaign.TryStartExpedition("mine", new List<string> { "garrick", "torvin" }, out string message, "ostafiy"), message);
        campaign.ActiveExpedition.Phase = CommanderState.AtLocation;
        yield return null;

        // Обычный вход: виден вход и точки рядом с ним, всё остальное скрыто.
        Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", "mine"));
        yield return Frames(5);
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "Открылся экран исследования.");
        Assert.IsFalse(LocalExplorationService.IsActive(campaign), "Локальная карта шахты не открывается.");
        ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme("local.old_mine");
        int visible = ExplorationService.VisibleStages(campaign, scheme).Count;
        int picked = scheme.Stages.Count(s => ExplorationService.RowAt(campaign, scheme, s) != null);
        Assert.That(picked, Is.InRange(16, 20), "16–20 точек у партии.");
        Assert.AreEqual(visible, root.Query<Button>(className: "exploration-node").ToList().Count, "На рисунке — только видимые точки.");
        Assert.Less(visible, picked + 1, "Кроме первых, точки скрыты.");
        Button entryNode = root.Q<Button>("exploration-node-entry");
        Assert.IsNotNull(entryNode);
        Assert.Less(entryNode.resolvedStyle.width, 40f, "Точки вдвое меньше прежних 56.");
        VisualElement art = root.Q("text-exploration-art");
        Texture background = art.resolvedStyle.backgroundImage.texture;
        if (background != null)
            Assert.AreEqual(background.width / (float)background.height, art.resolvedStyle.width / art.resolvedStyle.height, 0.02f,
                "Рисунок места не растянут: пропорции как у картинки.");

        // Справа — окно рассказчика без затемнения; рисунок слева от него.
        VisualElement overlay = root.Q("narrative-dialogue-overlay");
        Assert.AreEqual(DisplayStyle.Flex, overlay.resolvedStyle.display);
        Assert.AreEqual(0f, overlay.resolvedStyle.backgroundColor.a, 0.01f, "Рисунок места виден.");
        Assert.IsNotNull(root.Q("narrative-dialogue-choices").Q("text-exploration-exit-button"), "Выход — кнопка окна.");
        Assert.LessOrEqual(root.Q("text-exploration-art-column").worldBound.xMax, root.Q("narrative-dialogue-panel").worldBound.xMin + 1f);
        Assert.Greater(entryNode.worldBound.center.x, root.Q("text-exploration-art-column").worldBound.center.x, "Вход — ближе к окну диалога.");

        // Отвалы: «?» → «Исследовать» → прежняя сцена → описание, действие, итог.
        ExplorationStageDefinition dumps = ExplorationService.StageOfRow(campaign, scheme, "mine.dumps.search");
        OpenPathTo(main, campaign, scheme, dumps);
        double hours = Hours(campaign);
        Invoke(main, "OnTextNodeClicked", dumps.Id);
        yield return Frames(5);
        Assert.AreEqual(ExplorationService.UnknownTitle, StageTitle(root), "Новая точка не подписана.");
        Assert.AreEqual(hours, Hours(campaign), 1e-6, "Выбор бесплатен, часы мира стоят.");
        Button explore = root.Q<Button>("exploration-explore");
        Assert.IsNotNull(explore, "Кнопка «Исследовать».");
        StringAssert.StartsWith("Исследовать", explore.text);
        Invoke(main, "OnTextExploreClicked", dumps.Id);
        yield return Frames(3);
        Assert.IsFalse(DialogueActive(main), "«Исследовать» только открывает точку.");
        Assert.AreEqual("Отвалы", StageTitle(root));
        Assert.IsNotNull(root.Q<Button>("exploration-attempt"), "Выбор: действие точки.");
        Assert.IsNotNull(root.Q<Button>("exploration-skip"), "Выбор: пойти дальше.");
        Assert.IsNotNull(root.Q<Button>("text-exploration-to-entry"), "С точки — «Ко входу».");
        Assert.IsNull(root.Q("narrative-dialogue-choices").Q("text-exploration-exit-button"), "«Выйти» — только у входа.");
        Invoke(main, "OnTextAttemptClicked", dumps.Id);
        yield return Until(() => DialogueActive(main), 5f);
        Assert.IsNull(root.Q("narrative-dialogue-history").Q("text-exploration-panel-content"), "Окно занято сценой.");
        yield return Choose(main, "freeplay.mine.local.dumps.search");
        yield return Choose(main);
        yield return Until(() => !DialogueActive(main), 5f);
        yield return Frames(5);
        Assert.AreEqual(hours + 0.25, Hours(campaign), 1e-4, "Цена — ровно 15 минут.");
        Assert.AreEqual("Отвалы", StageTitle(root));
        StringAssert.Contains("Перебрать отвалы", root.Q<Label>("text-exploration-player").text, "Что сделал отряд.");
        Assert.IsNull(root.Q("narrative-dialogue-portrait").Q("__ui-layout-dynamic-image"), "Портрет сцены не остаётся в окне рассказчика.");
        Assert.IsNotNull(root.Q<Label>("text-exploration-result"), "Итог показан.");
        Assert.IsNull(root.Q("exploration-explore"), "Сделанное в кнопки не попадает.");
        Assert.AreEqual(Percent(campaign, scheme.Id), root.Q<Label>("text-exploration-progress-value").text);

        // Событие похода в том же окне не затирается экраном места.
        Assert.IsFalse((bool)Invoke(main, "HasBlockingModalWork"), "После сцены ничего не висит.");

        // Кольцо выбора крутится, центр стоит.
        VisualElement ring = root.Q<Button>("exploration-node-" + dumps.Id).Q("exploration-node-ring");
        yield return Frames(30);
        Assert.AreNotEqual(0f, ring.resolvedStyle.rotate.angle.value, "Кольцо выбранной точки вращается.");
        Assert.AreEqual(0f, root.Q<Button>("exploration-node-" + dumps.Id).Q("exploration-node-body").resolvedStyle.rotate.angle.value);

        // Логово: следы → «Исследовать» (предупреждение) → бой → отход.
        ExplorationStageDefinition signs = ExplorationService.StageOfRow(campaign, scheme, "mine.signs.listen");
        ExplorationStageDefinition lair = ExplorationService.StageOfRow(campaign, scheme, "mine.lair");
        ExplorationStageDefinition face = ExplorationService.StageOfRow(campaign, scheme, "mine.face.inspect");
        OpenPathTo(main, campaign, scheme, signs);
        ExplorationService.FindRecord(campaign, scheme, signs.Id).Explored = true;
        Invoke(main, "RefreshTextExploration");
        Invoke(main, "OnTextNodeClicked", lair.Id);
        Invoke(main, "OnTextExploreClicked", lair.Id);
        yield return Frames(3);
        StringAssert.Contains("звери", root.Q<Label>("text-exploration-risk").text, "Риск виден до решения.");
        Assert.IsNotNull(root.Q<Button>("exploration-battle"));
        Invoke(main, "OnTextBattleClicked", lair.Id);
        yield return Until(() => DialogueActive(main), 5f);
        yield return Choose(main, "freeplay.mine.local.lair.fight");
        yield return FinishBattle(main, false);
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "После отхода — снова схема.");
        Assert.IsNull(root.Q("exploration-node-" + face.Id), "Отход не открывает забой.");
        StringAssert.Contains("Звери остались", root.Q<Label>("text-exploration-result").text);

        // Ко входу, выйти и вернуться: схема и прогресс на месте.
        string partial = Percent(campaign, scheme.Id);
        Invoke(main, "OnTextToEntryClicked");
        yield return Frames(2);
        Assert.IsNotNull(root.Q("narrative-dialogue-choices").Q("text-exploration-exit-button"), "У входа — «Выйти».");
        Invoke(main, "OnTextExitClicked");
        yield return Frames(3);
        Assert.IsFalse(ExplorationService.IsActive(campaign));
        Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", "mine"));
        yield return Frames(5);
        Assert.AreEqual(partial, root.Q<Label>("text-exploration-progress-value").text, "Частичный результат сохранён.");

        // Победа: забой появляется «?», второй бой исключён.
        Invoke(main, "OnTextNodeClicked", lair.Id);
        Invoke(main, "OnTextBattleClicked", lair.Id);
        yield return Until(() => DialogueActive(main), 5f);
        yield return Choose(main, "freeplay.mine.local.lair.fight");
        yield return FinishBattle(main, true);
        Assert.IsTrue(campaign.Narrative.HasFlag("freeplay.mine.lair_cleared"));
        Assert.IsNotNull(root.Q("exploration-node-" + face.Id), "Забой открылся.");
        Assert.IsFalse(ExplorationService.IsBattleAvailable(campaign, scheme, lair));
        Invoke(main, "OnTextNodeClicked", face.Id);
        Invoke(main, "OnTextExploreClicked", face.Id);
        yield return Frames(2);
        Invoke(main, "OnTextAttemptClicked", face.Id);
        yield return Frames(5);
        StringAssert.Contains("сложенное аккуратно", root.Q<Label>("text-exploration-result").text);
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
            Invoke(main, "OnTextAttemptClicked", next.Id);
            yield return Frames(3);
            Assert.AreEqual(ExplorationService.RowAt(campaign, scheme, next).Title, StageTitle(root), "После «Исследовать» точка подписана.");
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
