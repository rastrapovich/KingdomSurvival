using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KingdomSurvival.BattlefieldDatabase;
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
        Invoke(main, "DisplayNarrativeView", view, null, new List<FeatureActivation> { activation });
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
