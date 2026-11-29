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

// Бриф 30.11.2026: текстовое исследование места. Настоящий путь игрока по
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

        // Обычный вход: новый экран, вход снизу, три ветви, забой скрыт.
        Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", "mine"));
        yield return Frames(5);
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "Открылся экран исследования.");
        Assert.IsFalse(LocalExplorationService.IsActive(campaign), "Локальная карта шахты не открывается.");
        Assert.AreEqual(DisplayStyle.Flex, root.Q("text-exploration-screen").resolvedStyle.display);
        Assert.IsNotNull(root.Q("exploration-node-mine.entry"));
        Assert.IsNotNull(root.Q("exploration-node-mine.dumps"));
        Assert.IsNotNull(root.Q("exploration-node-mine.mark"));
        Assert.IsNotNull(root.Q("exploration-node-mine.shaft"));
        Assert.IsNull(root.Q("exploration-node-mine.face"), "Забой скрыт и не фокусируется.");
        Assert.Greater(root.Q("exploration-node-mine.entry").worldBound.center.y, root.Q("exploration-node-mine.shaft").worldBound.center.y, "Вход ниже ветвей.");

        // Выбор точки: панель меняется, время и прогресс стоят.
        double hours = Hours(campaign);
        Invoke(main, "OnTextNodeClicked", "mine.dumps");
        yield return Frames(30);
        Assert.AreEqual("Отвалы", root.Q<Label>("text-exploration-stage-title").text);
        Assert.AreEqual(hours, Hours(campaign), 1e-6, "Просмотр бесплатен, часы мира стоят.");
        Assert.AreEqual("0%", root.Q<Label>("text-exploration-progress-value").text);

        // Отвалы: прежняя сцена — в правой панели.
        Invoke(main, "OnTextActionClicked", "mine.dumps", "mine.dumps.search");
        yield return Until(() => DialogueActive(main), 5f);
        Assert.IsTrue(DialogueActive(main));
        Assert.AreEqual(DisplayStyle.Flex, root.Q("text-exploration-dialogue").resolvedStyle.display, "Реплики — справа.");
        Assert.AreEqual(DisplayStyle.None, root.Q("narrative-dialogue-overlay").resolvedStyle.display, "Отдельное окно диалога не открыто.");
        yield return Choose(main, "freeplay.mine.local.dumps.search");
        yield return Choose(main);
        yield return Until(() => !DialogueActive(main), 5f);
        yield return Frames(5);
        Assert.AreEqual(hours + 0.25, Hours(campaign), 1e-4, "Цена — ровно 15 минут.");
        Assert.AreEqual("25%", root.Q<Label>("text-exploration-progress-value").text);
        Assert.IsTrue(campaign.Narrative.HasFlag("freeplay.mine.entered"));

        // Предупреждение у штольни и переключение на крепь.
        Invoke(main, "OnTextNodeClicked", "mine.shaft");
        Invoke(main, "OnTextActionClicked", "mine.shaft", "mine.shaft.enter");
        yield return Frames(3);
        StringAssert.Contains("звери", root.Q<Label>("text-exploration-risk").text);
        Invoke(main, "OnTextNodeClicked", "mine.mark");
        yield return Frames(3);
        Assert.AreEqual("Старая крепь", root.Q<Label>("text-exploration-stage-title").text, "Безопасный осмотр остаётся доступным.");

        // Схватка: отход — забой скрыт, звери остаются.
        Invoke(main, "OnTextNodeClicked", "mine.shaft");
        Invoke(main, "OnTextActionClicked", "mine.shaft", "mine.shaft.enter");
        Invoke(main, "OnTextBattleConfirmed", "mine.shaft", "mine.shaft.enter");
        yield return Until(() => DialogueActive(main), 5f);
        yield return Choose(main, "freeplay.mine.local.lair.fight");
        yield return FinishBattle(main, false);
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "После отхода — снова схема.");
        Assert.IsFalse(campaign.Narrative.HasFlag("freeplay.mine.lair_cleared"));
        Assert.IsNull(root.Q("exploration-node-mine.face"), "Отход не открывает забой.");
        StringAssert.Contains("Звери остались", root.Q<Label>("text-exploration-result").text);

        // Выйти и вернуться: прогресс на месте.
        Invoke(main, "OnTextExitClicked");
        yield return Frames(3);
        Assert.IsFalse(ExplorationService.IsActive(campaign));
        Assert.AreEqual(CommanderState.AtLocation, campaign.ActiveExpedition.Phase, "Отряд у входа на карте.");
        Assert.IsTrue((bool)Invoke(main, "TryOpenLocationInteraction", "mine"));
        yield return Frames(5);
        Assert.AreEqual("25%", root.Q<Label>("text-exploration-progress-value").text, "Частичный результат сохранён.");

        // Победа: забой появляется, второй бой исключён.
        Invoke(main, "OnTextNodeClicked", "mine.shaft");
        Invoke(main, "OnTextActionClicked", "mine.shaft", "mine.shaft.enter");
        Invoke(main, "OnTextBattleConfirmed", "mine.shaft", "mine.shaft.enter");
        yield return Until(() => DialogueActive(main), 5f);
        yield return Choose(main, "freeplay.mine.local.lair.fight");
        yield return FinishBattle(main, true);
        Assert.IsTrue(campaign.Narrative.HasFlag("freeplay.mine.lair_cleared"));
        Assert.IsNotNull(root.Q("exploration-node-mine.face"), "Забой открылся.");
        ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme("local.old_mine");
        ExplorationStageDefinition shaft = scheme.FindStage("mine.shaft");
        Assert.IsFalse(ExplorationService.IsActionAvailable(campaign, scheme, shaft, shaft.FindAction("mine.shaft.enter"), out _));

        Invoke(main, "OnTextNodeClicked", "mine.face");
        Invoke(main, "OnTextActionClicked", "mine.face", "mine.face.inspect");
        yield return Frames(5);
        StringAssert.Contains("сложенное аккуратно", root.Q<Label>("text-exploration-result").text);
        Assert.AreEqual("75%", root.Q<Label>("text-exploration-progress-value").text);
    }

    [UnityTest]
    public IEnumerator Sandbox_ListsPlaces_CampInAnyOrder_ResetIsClean()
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
        Assert.IsTrue((bool)Member(main, "IsTextExplorationOpen"), "Лагерь открыт тем же экраном.");
        int gold = campaign.ArmyGold;
        foreach (string stage in new[] { "camp.tether", "camp.awning", "camp.fire" })
        {
            Invoke(main, "OnTextNodeClicked", stage);
            Invoke(main, "OnTextActionClicked", stage, "search");
            yield return Frames(3);
        }
        Assert.AreEqual(gold + 2, campaign.ArmyGold);
        StringAssert.Contains("Вы ничего не нашли", root.Q<Label>("text-exploration-result").text);

        // Выйти и войти снова: результаты на месте.
        Invoke(main, "OnTextExitClicked");
        yield return Frames(3);
        Assert.AreEqual(DisplayStyle.Flex, root.Q("exploration-sandbox-screen").resolvedStyle.display);
        Invoke(main, "OnSandboxExploreClicked");
        yield return Frames(5);
        Assert.AreEqual("50%", root.Q<Label>("text-exploration-progress-value").text);
        Invoke(main, "OnTextExitClicked");
        yield return Frames(3);

        // Сброс: чистая сессия.
        Invoke(main, "OnSandboxResetClicked");
        yield return Frames(10);
        Invoke(main, "OnSandboxExploreClicked");
        yield return Frames(5);
        Assert.AreNotSame(campaign, CampaignSession.Current);
        Assert.AreEqual("0%", root.Q<Label>("text-exploration-progress-value").text, "После сброса место чистое.");
    }
}
