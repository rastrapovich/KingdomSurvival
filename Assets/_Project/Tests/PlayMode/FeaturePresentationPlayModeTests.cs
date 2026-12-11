using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.DialogueDatabase;
using KingdomSurvival.UILayout;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

// 12Е-7: сработавшая особенность видна в настоящем окне диалога (кто,
// какая, что дала — сразу под итогом проверки) и в донесениях (строка
// «[ОСОБЕННОСТЬ]» одним нейтральным цветом).
public sealed class FeaturePresentationPlayModeTests
{
    private const string MainScene = "Prototype_Main";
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

    private static MonoBehaviour FindController()
    {
        MonoBehaviour controller = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
            .FirstOrDefault(behaviour => behaviour.GetType().Name == "PrototypeUIController");
        Assert.IsNotNull(controller);
        return controller;
    }

    private static object Invoke(object target, string method, params object[] arguments)
    {
        MethodInfo info = target.GetType().GetMethod(method, AnyInstance);
        Assert.IsNotNull(info, "Нет метода " + method);
        return info.Invoke(target, arguments);
    }

    private static object GetField(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, AnyInstance);
        Assert.IsNotNull(field, "Нет поля " + name);
        return field.GetValue(target);
    }

    private static IEnumerator StartFreePlay()
    {
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
            "Assets/_Project/Scenes/Prototype_Main.unity", new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(MainScene);
#endif
        for (int i = 0; i < 600 && SceneManager.GetActiveScene().name != MainScene; i++)
            yield return null;
        for (int i = 0; i < 20; i++)
            yield return null;
        Invoke(FindController(), "StartNewGameFromMenu");
        for (int i = 0; i < 10; i++)
            yield return null;
    }

    private static FeatureActivation Lead(GameState campaign)
    {
        string hero = campaign.GetSelectedCommander().Id;
        Assert.IsTrue(CharacterFeatureService.Grant(campaign, hero, FeatureIds.Lead, 1, FeatureSource.Story, null, out string message), message);
        FeatureActivation activation = new FeatureActivation
        {
            PersonId = hero,
            FeatureId = FeatureIds.Lead,
            Trigger = FeatureTrigger.CheckResolved,
            Text = "замеченное пригодится — следующее Расследование в этом разговоре +1."
        };
        FeatureDispatcher.Record(campaign, activation);
        return activation;
    }

    [UnityTest]
    public IEnumerator Dialogue_ShowsWhoWhichAndWhatFeatureGave()
    {
        yield return StartFreePlay();
        GameState campaign = CampaignSession.Current;
        FeatureActivation activation = Lead(campaign);

        MonoBehaviour main = FindController();
        Assert.IsTrue((bool)Invoke(main, "TryOpenNarrativeDialogueById", "road_warm_sheep_01"), "Диалог открылся.");
        object view = Invoke(GetField(main, "narrativeDialogueSession"), "BuildView");
        Invoke(main, "DisplayNarrativeView", view, null, new List<FeatureActivation> { activation }, null);
        yield return null;

        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        List<VisualElement> features = root.Query<VisualElement>(className: "narrative-dialogue-history-feature").ToList();
        Assert.AreEqual(1, features.Count, "Одна строка особенности.");
        string title = features[0].Q<Label>(className: "narrative-dialogue-history-feature-title").text;
        StringAssert.Contains("«Зацепка»", title);
        StringAssert.Contains(CharacterProgressionService.DisplayName(campaign, activation.PersonId), title);
        StringAssert.Contains("следующее Расследование", features[0].Q<Label>(className: "narrative-dialogue-history-feature-body").text);

        Invoke(main, "CloseNarrativeDialogue");
    }

    [UnityTest]
    public IEnumerator Exploration_FailedNestCheckLeavesOnlyTheRequiredBattle()
    {
        yield return StartFreePlay();
        GameState campaign = CampaignSession.Current;
        MonoBehaviour main = FindController();
        campaign.ArmySupply = 10;
        LocationData target = campaign.Locations.First(location => !location.IsWaypoint &&
            (location.IsVisibleOnMap || location.RevealedByFog));
        Assert.IsTrue(campaign.TryStartExpedition(target.Id, new List<string>(), out string reason), reason);
        campaign.ActiveExpedition.LocationId = target.Id;
        campaign.ActiveExpedition.Phase = CommanderState.AtLocation;
        campaign.ActiveExpedition.Route.Clear();

        ExplorationSchemeDefinition camp = ExplorationCatalog.FindScheme("local.abandoned_camp");
        List<string> originalRows = camp.ForcedRowIds;
        List<string> originalPools = camp.SharedPoolIds;
        camp.ForcedRowIds = new List<string> { "underground-051", "underground-051.battle", "cave.pool.coin" };
        camp.SharedPoolIds = new List<string> { ExplorationPools.Cave };
        try
        {
            Assert.IsTrue((bool)Invoke(main, "EnterTextExploration", camp, true));
            yield return null;
            ExplorationStageDefinition nest = ExplorationService.StageOfRow(campaign, camp, "underground-051");
            ExplorationStageDefinition next = ExplorationService.StageOfRow(campaign, camp, "cave.pool.coin");
            Assert.IsNotNull(nest);
            Assert.IsNotNull(next);
            ExplorationService.FindRecord(campaign, camp, nest.Id).ParentId = camp.EntryStageId;
            ExplorationService.FindRecord(campaign, camp, next.Id).ParentId = camp.EntryStageId;
            ExplorationSituationDefinition row = ExplorationService.RowAt(campaign, camp, nest);
            string checkId = ExplorationService.CheckSpec(campaign, camp, row, nest).CheckId;
            campaign.WorldSeed = Enumerable.Range(1, 2000).First(seed =>
            {
                NarrativeDeterministicRandom.RollD12Pair(seed, checkId, 1, 0, out int one, out int two);
                return one == 1 && two == 1;
            });

            Invoke(main, "OnTextNodeClicked", nest.Id);
            Invoke(main, "OnTextExploreClicked", nest.Id);
            VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
            Assert.IsTrue(root.Q<Button>("exploration-node-" + next.Id).enabledInHierarchy);
            Submit(root.Q<Button>("exploration-attempt"));
            Button confirmRoll = root.Q<Button>("d12-roll-confirm");
            Assert.IsNotNull(confirmRoll);
            Assert.AreEqual(Visibility.Hidden, confirmRoll.style.visibility.value);
            StringAssert.StartsWith("Шанс ", root.Q<Label>("d12-roll-chance").text);
            Assert.IsNotNull(root.Q("d12-roll-panel").Q("d12-roll-frame"));
            float deadline = Time.realtimeSinceStartup + 15f;
            while (confirmRoll.resolvedStyle.visibility != Visibility.Visible && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(Visibility.Visible, confirmRoll.resolvedStyle.visibility);
            Assert.AreEqual("Провал", root.Q<Label>("d12-roll-result").text);
            StringAssert.StartsWith("Натуральная 1", root.Q<Label>("d12-roll-natural").text);
            yield return RevisionScreensPlayModeTests.Capture(main, "d12-check-failure");
            Submit(confirmRoll);
            yield return null;

            StringAssert.Contains("провал", root.Q<Label>("text-exploration-check").text);
            Assert.IsFalse(root.Q<Button>("exploration-node-" + camp.EntryStageId).enabledInHierarchy);
            Assert.IsFalse(root.Q<Button>("exploration-node-" + next.Id).enabledInHierarchy);
            Assert.IsNull(root.Q<Button>("text-exploration-to-entry"));
            Button battle = root.Q("narrative-dialogue-choices").Children().OfType<Button>().Single();
            Assert.AreEqual("К бою", battle.text);
            yield return CaptureFindReward(main, "exploration-required-battle");

            Submit(battle);
            Assert.AreEqual("underground-051.battle", ExplorationService.PendingBattleRow(campaign)?.Id);
            deadline = Time.realtimeSinceStartup + 15f;
            while (GetField(main, "textBattle") == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(GetField(main, "textBattle"), "Обязательная схватка открылась в BattleSandbox.");
        }
        finally
        {
            camp.ForcedRowIds = originalRows;
            camp.SharedPoolIds = originalPools;
        }
    }

    [UnityTest]
    public IEnumerator Exploration_BalesShowActuallyGrantedRopeOnce()
    {
        yield return StartFreePlay();
        GameState campaign = CampaignSession.Current;
        MonoBehaviour main = FindController();
        campaign.ArmySupply = 10;
        LocationData target = campaign.Locations.First(location => !location.IsWaypoint &&
            (location.IsVisibleOnMap || location.RevealedByFog));
        Assert.IsTrue(campaign.TryStartExpedition(target.Id, new List<string>(), out string reason), reason);
        campaign.ActiveExpedition.LocationId = target.Id;
        campaign.ActiveExpedition.Phase = CommanderState.AtLocation;
        campaign.ActiveExpedition.Route.Clear();

        ExplorationSchemeDefinition camp = ExplorationCatalog.FindScheme("local.abandoned_camp");
        List<string> originalRows = camp.ForcedRowIds;
        camp.ForcedRowIds = new List<string> { "camp.bales.knots" };
        try
        {
            Assert.IsTrue((bool)Invoke(main, "EnterTextExploration", camp, true));
            yield return null;
            ExplorationStageDefinition bales = ExplorationService.StageOfRow(campaign, camp, "camp.bales.knots");
            Assert.IsNotNull(bales);
            Assert.IsTrue(ExplorationService.Select(campaign, bales.Id));
            Invoke(main, "OnTextExploreClicked", bales.Id);
            int before = campaign.Inventory.Items.Count(item => item.ItemId == "item.new_2");
            Invoke(main, "OnTextAttemptClicked", bales.Id);
            yield return null;

            VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
            VisualElement panel = root.Q("find-reward");
            Assert.IsNotNull(panel);
            Assert.AreEqual("×1", panel.Q<Label>(className: "find-reward-count").text);
            Assert.AreEqual(ItemCatalog.Find("item.new_2").Name, panel.Q<Label>(className: "find-reward-item-name").text);
            StringAssert.StartsWith("Узлы на тюках", root.Q<Label>("text-exploration-result").text);
            Assert.AreEqual(before + 1, campaign.Inventory.Items.Count(item => item.ItemId == "item.new_2"));
            Assert.That(Chronicle.Get(campaign).Entries.Any(entry => entry.Text.Contains(ItemCatalog.Find("item.new_2").Name)));
            yield return CaptureFindReward(main, "reward-v1-bales");

            Submit(root.Q<Button>("find-reward-continue"));
            yield return null;
            Assert.IsNull(root.Q("find-reward"));
            Invoke(main, "OnTextAttemptClicked", bales.Id);
            Assert.IsNull(root.Q("find-reward"));
            Assert.AreEqual(before + 1, campaign.Inventory.Items.Count(item => item.ItemId == "item.new_2"));
        }
        finally
        {
            camp.ForcedRowIds = originalRows;
        }
    }

    [UnityTest]
    public IEnumerator Dialogue_FirstAndFinalFindsHoldChoicesAndNeverGrantOnContinue()
    {
        yield return StartFreePlay();
        GameState campaign = CampaignSession.Current;
        MonoBehaviour main = FindController();
        DialogueDatabaseAsset database = ScriptableObject.CreateInstance<DialogueDatabaseAsset>();
        object originalDatabase = GetField(main, "narrativeDialogueDatabase");
        try
        {
            string[] itemIds = new[] { "item.new_2" }.Concat(ItemCatalog.Current.All
                .Where(item => !item.IsStory && !item.Unique && !item.IsSupplyResource && item.Id != "item.new_2")
                .Take(3).Select(item => item.Id)).ToArray();
            var reveal = itemIds.Concat(new[] { itemIds[0] }).Select((id, i) =>
                RewardEffect("item" + i, NarrativeEffectType.GrantInventoryItem, id)).ToList();
            reveal.Add(RewardEffect("gold", NarrativeEffectType.ChangeArmyGold, amount: 12));
            reveal.Add(RewardEffect("xp", NarrativeEffectType.GrantExperience, amount: 25));
            var line = DialogueTextBlockData.CreateLegacyMainLine(string.Join("\n", Enumerable.Repeat(
                "Под полом сохранилось всё, что успели спрятать до отъезда.", 8)));
            SetField(line, "onRevealEffects", reveal);
            var exit = new DialogueChoiceData();
            SetField(exit, "choiceId", "leave");
            SetField(exit, "text", "Поблагодарить");
            SetField(exit, "kind", DialogueChoiceKind.Exit);
            SetField(exit, "successEffects", new List<NarrativeEffect>
                { RewardEffect("final", NarrativeEffectType.ChangeArmyGold, amount: 7) });
            var check = new DialogueChoiceData();
            SetField(check, "choiceId", "check");
            SetField(check, "text", "Проверить подкладку");
            SetField(check, "kind", DialogueChoiceKind.ActiveDecisive);
            SetField(check, "check", new NarrativeCheckSpec
                { CheckId = "test.reward-v1.d12", Kind = NarrativeCheckKind.ActiveDecisive });
            SetField(check, "successNodeId", "checked");
            SetField(check, "failureNodeId", "checked");
            var checkEffects = new List<NarrativeEffect>
                { RewardEffect("checked", NarrativeEffectType.ChangeArmyGold, amount: 5) };
            SetField(check, "successEffects", checkEffects);
            SetField(check, "failureEffects", checkEffects);
            var node = new DialogueNodeData();
            SetField(node, "id", "start");
            SetField(node, "textBlocks", new List<DialogueTextBlockData> { line });
            SetField(node, "choices", new List<DialogueChoiceData> { check });
            var checkedNode = new DialogueNodeData();
            SetField(checkedNode, "id", "checked");
            SetField(checkedNode, "text", "В подкладке осталась ещё горсть монет.");
            SetField(checkedNode, "choices", new List<DialogueChoiceData> { exit });
            var scene = new DialogueDefinitionData();
            SetField(scene, "id", "test.reward-v1");
            SetField(scene, "startNodeId", "start");
            SetField(scene, "nodes", new List<DialogueNodeData> { node, checkedNode });
            SetField(database, "dialogues", new List<DialogueDefinitionData> { scene });
            SetField(main, "narrativeDialogueDatabase", database);

            int gold = campaign.ArmyGold;
            int items = campaign.Inventory.Items.Count;
            PersonProgressionData progression = CharacterProgressionService.Get(campaign, campaign.GetSelectedCommander().Id);
            int experience = progression.Experience;
            Assert.IsTrue((bool)Invoke(main, "TryOpenNarrativeDialogueById", scene.Id));
            yield return null;
            VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
            VisualElement panel = root.Q("find-reward");
            Assert.IsNotNull(panel);
            Assert.AreEqual(4, panel.Query<VisualElement>(className: "find-reward-cell").ToList().Count);
            Assert.AreEqual("×2", panel.Q<Label>(className: "find-reward-count").text);
            CollectionAssert.AreEqual(new[] { "Золото +12", "Опыт +25" },
                panel.Query<Label>(className: "find-reward-total-text").ToList().Select(label => label.text));
            Assert.AreEqual(gold + 12, campaign.ArmyGold);
            Assert.AreEqual(items + 5, campaign.Inventory.Items.Count);
            Assert.AreEqual(experience + 25, progression.Experience);
            Assert.That(root.Query<Label>(className: "reward-toast").ToList().All(label =>
                !label.text.Contains("Серебро +12") && !label.text.Contains("Опыт +25") && !label.text.StartsWith("Получено:")));
            yield return CaptureFindReward(main, "reward-v1-mixed");

            Submit(root.Q<Button>("find-reward-continue"));
            Assert.IsNull(root.Q("find-reward"));
            Assert.AreEqual(gold + 12, campaign.ArmyGold);
            Assert.AreEqual(items + 5, campaign.Inventory.Items.Count);
            Assert.AreEqual(experience + 25, progression.Experience);
            Submit(root.Q("narrative-dialogue-choices").Children().OfType<Button>().Single());
            Assert.AreEqual(gold + 17, campaign.ArmyGold, "Эффект применён перед анимацией.");
            Assert.IsNull(root.Q("find-reward"), "Панель ждёт окончания броска.");
            float deadline = Time.realtimeSinceStartup + 15f;
            Button confirmRoll = root.Q<Button>("d12-roll-confirm");
            Assert.IsNotNull(confirmRoll);
            while (confirmRoll.resolvedStyle.visibility != Visibility.Visible && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(Visibility.Visible, confirmRoll.resolvedStyle.visibility);
            StringAssert.Contains("против", root.Q<Label>("d12-roll-breakdown").text);
            yield return RevisionScreensPlayModeTests.Capture(main, "d12-check-dialogue");
            Submit(confirmRoll);
            panel = root.Q("find-reward");
            Assert.IsNotNull(panel, "Итог броска показан вместе с находкой.");
            Assert.AreEqual("Золото +5", panel.Q<Label>(className: "find-reward-total-text").text);
            Assert.IsNotNull(root.Q(className: "narrative-dialogue-history-check-result"));
            Submit(root.Q<Button>("find-reward-continue"));
            Submit(root.Q("narrative-dialogue-choices").Children().OfType<Button>().Single());
            panel = root.Q("find-reward");
            Assert.IsNotNull(panel);
            Assert.IsNull(panel.Q(className: "find-reward-grid"));
            Assert.AreEqual("Золото +7", panel.Q<Label>(className: "find-reward-total-text").text);
            Assert.AreEqual(gold + 24, campaign.ArmyGold);

            Submit(root.Q<Button>("find-reward-continue"));
            Assert.IsNull(root.Q("find-reward"));
            Assert.AreEqual(gold + 24, campaign.ArmyGold);
            Assert.IsTrue((bool)Invoke(main, "TryOpenNarrativeDialogueById", scene.Id));
            Assert.IsNull(root.Q("find-reward"));
            Assert.AreEqual(items + 5, campaign.Inventory.Items.Count);
            Invoke(main, "CloseNarrativeDialogue");
            yield return CheckNestedFind(main, campaign, database);
        }
        finally
        {
            SetField(main, "narrativeDialogueDatabase", originalDatabase);
            Object.Destroy(database);
        }
    }

    private static IEnumerator CheckNestedFind(MonoBehaviour main, GameState campaign, DialogueDatabaseAsset database)
    {
        var line = DialogueTextBlockData.CreateLegacyMainLine("Подойди, посмотри на эти тюки.");
        SetField(line, "onRevealEffects", new List<NarrativeEffect>
            { RewardEffect("nested.xp", NarrativeEffectType.GrantExperience, amount: 3) });
        var exit = new DialogueChoiceData();
        SetField(exit, "text", "Взять монеты и осмотреть тюки");
        SetField(exit, "kind", DialogueChoiceKind.Exit);
        SetField(exit, "successEffects", new List<NarrativeEffect>
            { RewardEffect("nested.gold", NarrativeEffectType.ChangeArmyGold, amount: 6) });
        var node = new DialogueNodeData();
        SetField(node, "id", "start");
        SetField(node, "textBlocks", new List<DialogueTextBlockData> { line });
        SetField(node, "choices", new List<DialogueChoiceData> { exit });
        var scene = new DialogueDefinitionData();
        SetField(scene, "id", "test.reward-v1.nested");
        SetField(scene, "startNodeId", "start");
        SetField(scene, "nodes", new List<DialogueNodeData> { node });
        SetField(database, "dialogues", new List<DialogueDefinitionData> { scene });

        campaign.ArmySupply = 10;
        LocationData target = campaign.Locations.First(location => !location.IsWaypoint &&
            (location.IsVisibleOnMap || location.RevealedByFog));
        Assert.IsTrue(campaign.TryStartExpedition(target.Id, new List<string>(), out string reason), reason);
        campaign.ActiveExpedition.LocationId = target.Id;
        campaign.ActiveExpedition.Phase = CommanderState.AtLocation;
        campaign.ActiveExpedition.Route.Clear();

        ExplorationSchemeDefinition camp = ExplorationCatalog.FindScheme("local.abandoned_camp");
        List<string> originalRows = camp.ForcedRowIds;
        ExplorationSituationDefinition row = ExplorationCatalog.FindSituation("camp.bales.knots");
        string originalDialogue = row.DialogueId;
        camp.ForcedRowIds = new List<string> { row.Id };
        row.DialogueId = scene.Id;
        try
        {
            Assert.IsTrue((bool)Invoke(main, "EnterTextExploration", camp, true));
            yield return null;
            ExplorationStageDefinition bales = ExplorationService.StageOfRow(campaign, camp, row.Id);
            Assert.IsNotNull(bales);
            Assert.IsTrue(ExplorationService.Select(campaign, bales.Id));
            Invoke(main, "OnTextExploreClicked", bales.Id);
            int before = campaign.Inventory.Items.Count(item => item.ItemId == row.EffectParam);
            int gold = campaign.ArmyGold;
            Invoke(main, "OnTextAttemptClicked", bales.Id);
            VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
            Assert.IsNull(root.Q("find-reward"), "Опыт первой реплики не открывает панель.");
            Submit(root.Q("narrative-dialogue-choices").Children().OfType<Button>().Single());
            VisualElement panel = root.Q("find-reward");
            Assert.IsNotNull(panel);
            Assert.AreEqual("Золото +6", panel.Q<Label>(className: "find-reward-total-text").text);
            Assert.AreEqual("×1", panel.Q<Label>(className: "find-reward-count").text);
            Assert.AreEqual(gold + 6, campaign.ArmyGold);
            Assert.AreEqual(before + 1, campaign.Inventory.Items.Count(item => item.ItemId == row.EffectParam));
            StringAssert.StartsWith("Узлы на тюках", root.Q<Label>("text-exploration-result").text);
            Submit(root.Q<Button>("find-reward-continue"));
            yield return null;
            Assert.IsNull(root.Q("find-reward"));
            Assert.AreEqual(before + 1, campaign.Inventory.Items.Count(item => item.ItemId == row.EffectParam));
        }
        finally
        {
            camp.ForcedRowIds = originalRows;
            row.DialogueId = originalDialogue;
        }
    }

    private static NarrativeEffect RewardEffect(string id, NarrativeEffectType type, string item = "", int amount = 0)
    {
        return new NarrativeEffect { EffectExecutionId = "test.reward-v1." + id, Type = type, StringParam = item, IntParam = amount };
    }

    private static void SetField(object target, string name, object value)
    {
        target.GetType().GetField(name, AnyInstance).SetValue(target, value);
    }

    private static void Submit(Button button)
    {
        Assert.IsNotNull(button);
        using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
        {
            submit.target = button;
            button.SendEvent(submit);
        }
    }

    private static IEnumerator CaptureFindReward(MonoBehaviour main, string name)
    {
        VisualElement frame = main.GetComponent<UIDocument>().rootVisualElement.Q("narrative-dialogue-portrait");
        float deadline = Time.realtimeSinceStartup + 8f;
        while (frame.style.translate.keyword != StyleKeyword.Null && Time.realtimeSinceStartup < deadline)
            yield return null;
        yield return RevisionScreensPlayModeTests.Capture(main, name);
    }

    [UnityTest]
    public IEnumerator Exploration_NarratorUsesDialogueLayoutForFrameImageAndName()
    {
        yield return StartFreePlay();
        MonoBehaviour main = FindController();
        GameState campaign = CampaignSession.Current;
        campaign.ArmySupply = 10;
        LocationData target = campaign.Locations.First(location => !location.IsWaypoint &&
            (location.IsVisibleOnMap || location.RevealedByFog));
        Assert.IsTrue(campaign.TryStartExpedition(target.Id, new List<string>(), out string reason), reason);
        ExpeditionData expedition = campaign.ActiveExpedition;
        expedition.LocationId = target.Id;
        expedition.Phase = CommanderState.AtLocation;
        expedition.Route.Clear();
        ExplorationSchemeDefinition camp = ExplorationCatalog.FindScheme("local.abandoned_camp");
        Assert.IsNotNull(camp);
        Assert.IsTrue((bool)Invoke(main, "EnterTextExploration", camp, true));
        yield return null;
        yield return null;
        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        Label entryTitle = root.Q<Label>("text-exploration-stage-title");
        Assert.IsNotNull(entryTitle);
        Assert.AreEqual("Край поляны", entryTitle.text);
        VisualElement frame = root.Q("narrative-dialogue-portrait");
        float animationDeadline = Time.realtimeSinceStartup + 8f;
        while (frame.style.translate.keyword != StyleKeyword.Null && Time.realtimeSinceStartup < animationDeadline)
            yield return null;
        Assert.AreEqual(StyleKeyword.Null, frame.style.translate.keyword, "Рамка закончила появление.");
        yield return RevisionScreensPlayModeTests.Capture(main, "narrator_camp_entry");

        ExplorationDatabaseAsset exploration = ExplorationDatabaseAsset.Load();
        Assert.IsNotNull(exploration);
        Sprite originalPortrait = exploration.narratorPortrait;
        Texture2D texture = new Texture2D(80, 40);
        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 80, 40), Vector2.one * 0.5f);
        ExplorationPictureEntry illustration = new ExplorationPictureEntry
        {
            SituationId = "test.narrator-picture",
            Picture = texture,
            Focus = new Vector2(0.8f, 0.4f),
            Zoom = 1.3f
        };
        try
        {
            exploration.narratorPortrait = sprite;
            Invoke(main, "ApplyExplorationNarrator", null, null, false);

            VisualElement screen = root.Q("screen");
            VisualElement overlay = root.Q("narrative-dialogue-overlay");
            VisualElement frameDecoration = overlay.Q("text-exploration-skin-portrait-frame");
            Label speaker = overlay.Q<Label>("narrative-dialogue-speaker");
            VisualElement image = frame.Children().Single(child => child.style.backgroundImage.value.sprite == sprite);
            Assert.AreEqual(DisplayStyle.Flex, overlay.resolvedStyle.display);
            Assert.IsNotNull(frameDecoration);
            Assert.AreEqual(DisplayStyle.Flex, frameDecoration.parent.resolvedStyle.display);
            Assert.AreEqual(PickingMode.Ignore, frameDecoration.pickingMode);
            Assert.That(frameDecoration.resolvedStyle.backgroundImage.texture != null ||
                frameDecoration.resolvedStyle.borderLeftWidth > 0f, "У рамки видна фаска или запасной контур.");

            UILayoutDatabaseAsset layout = UILayoutRuntimeApplier.LoadDefaultDatabase();
            UILayoutScreenDefinition dialogue = layout.FindScreen(UILayoutDatabaseAsset.NarrativeDialogueScreenId);
            Vector2 actual = screen.layout.size;
            Vector2 scale = new Vector2(actual.x / layout.ReferenceResolution.x, actual.y / layout.ReferenceResolution.y);
            UILayoutElementDefinition portrait = dialogue.FindElement("portrait");
            Vector2 framePosition = overlay.layout.position + frame.layout.position;
            Assert.AreEqual(portrait.Rect.width * scale.x, frame.style.width.value.value, 0.01f);
            Assert.AreEqual(portrait.Rect.height * scale.y, frame.style.height.value.value, 0.01f);
            // UI Toolkit округляет каждый край до физического пикселя.
            Assert.AreEqual(portrait.Rect.x * scale.x, framePosition.x, 2f);
            Assert.AreEqual(portrait.Rect.y * scale.y, framePosition.y, 2f);
            Assert.AreEqual(portrait.Rect.width * scale.x, frame.layout.width, 2f);
            Assert.AreEqual(portrait.Rect.height * scale.y, frame.layout.height, 2f);

            Rect expectedImage = UILayoutRuntimeApplier.ResolveImageRect(new Vector2(80f, 40f),
                UILayoutRuntimeApplier.ResolveImageFrameSize(portrait, layout.ReferenceResolution, actual),
                portrait.ImageMode, portrait.ImageScale,
                UILayoutRuntimeApplier.ResolveImageOffset(portrait, layout.ReferenceResolution, actual, Vector2.zero));
            Assert.AreEqual(expectedImage.x, image.style.left.value.value, 0.01f);
            Assert.AreEqual(expectedImage.width, image.style.width.value.value, 0.01f);

            UILayoutElementDefinition name = dialogue.FindElement("speaker");
            Assert.AreEqual(exploration.NarratorDisplayName, speaker.text);
            Assert.AreEqual(name.FontSize * Mathf.Min(scale.x, scale.y), speaker.style.fontSize.value.value, 0.01f);
            Assert.AreEqual(name.TextColor, speaker.style.color.value);
            Assert.AreEqual(name.FontStyle, speaker.style.unityFontStyleAndWeight.value);

            exploration.pictures.Add(illustration);
            Invoke(main, "ApplyExplorationNarrator", null, new ExplorationSituationDefinition { Id = illustration.SituationId }, false);
            VisualElement croppedImage = frame.Children().Single(child => child.style.backgroundImage.value.texture == texture);
            Vector2 sourceSize = new Vector2(80f, 40f);
            Rect expectedCrop = ExplorationPictureEntry.Crop(frame.layout.size, sourceSize, illustration.Focus, illustration.Zoom);
            expectedCrop = UILayoutExplorationArt.ApplyNarratorImageLayout(expectedCrop, sourceSize, frame.layout.size,
                portrait, layout.ReferenceResolution, actual);
            Assert.AreEqual(expectedCrop.x, croppedImage.style.left.value.value, 0.01f);
            Assert.AreEqual(expectedCrop.width, croppedImage.style.width.value.value, 0.01f);
            if (portrait.ImageMode == UILayoutImageMode.Cover)
            {
                float left = croppedImage.style.left.value.value;
                float top = croppedImage.style.top.value.value;
                Assert.That(left, Is.LessThanOrEqualTo(0f));
                Assert.That(top, Is.LessThanOrEqualTo(0f));
                Assert.That(left + croppedImage.style.width.value.value, Is.GreaterThanOrEqualTo(frame.layout.width - 0.01f));
                Assert.That(top + croppedImage.style.height.value.value, Is.GreaterThanOrEqualTo(frame.layout.height - 0.01f));
            }
#if UNITY_EDITOR
            Rect originalFrame = portrait.Rect;
            try
            {
                Rect movedFrame = originalFrame;
                movedFrame.x -= 100f;
                portrait.SetRect(movedFrame);
                layout.NotifyConstructorEdit();
                yield return null;
                yield return null;

                Assert.AreEqual(movedFrame.x * scale.x, overlay.layout.x + frame.layout.x, 2f);
                Assert.AreEqual(frame.layout.x, frameDecoration.parent.layout.x +
                    UILayoutExplorationArt.NarratorFrameOutset * overlay.layout.height /
                    UILayoutExplorationArt.DialogueSkinReferenceHeight, 2f);
            }
            finally
            {
                portrait.SetRect(originalFrame);
                layout.NotifyConstructorEdit();
            }
#endif
        }
        finally
        {
            exploration.narratorPortrait = originalPortrait;
            exploration.pictures.Remove(illustration);
            Object.Destroy(sprite);
            Object.Destroy(texture);
        }
    }

    [UnityTest]
    public IEnumerator Reports_FeatureLine_HasItsOwnNeutralColor()
    {
        yield return StartFreePlay();
        GameState campaign = CampaignSession.Current;
        FeatureActivation activation = Lead(campaign);

        MonoBehaviour main = FindController();
        Invoke(main, "AddReport", "[БОЙ] Победа.\n" + FeaturePresentation.Line(campaign, activation), null);
        for (int i = 0; i < 10; i++)
            yield return null;

        string text = ((Label)GetField(main, "reportHistoryLabel")).text;
        StringAssert.Contains("<color=#8FA5BE>" + FeaturePresentation.Tag, text);
        StringAssert.DoesNotContain("<color=#8FA5BE>[БОЙ]", text, "Обычная строка не окрашена.");
    }
}
