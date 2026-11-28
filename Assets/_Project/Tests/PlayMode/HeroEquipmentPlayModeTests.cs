using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

// Канон §13.2 v1.72: экипировка Командира на настоящей сцене. Девять
// ячеек поверх рисунка 3:4, стабильность при наведении, сведения по ПКМ,
// кликабельность при 1920×1080 и 1280×720, перетаскивание событиями
// указателя (из сумки в ячейку, в неподходящую ячейку, из ячейки в сумку),
// отмена мимо цели, карточка бойца с тремя ячейками и повторное применение
// раскладки. Снимки — при KS_SCREENSHOT_DIR.
public sealed class HeroEquipmentPlayModeTests
{
    private const string MainScene = "Prototype_Main";
    private const string MainScenePath = "Assets/_Project/Scenes/Prototype_Main.unity";
    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private const string TestRing = "test.playmode.ring";

    private static readonly string[] SlotIds =
        { "helmet", "main-hand", "off-hand", "boots", "cloak", "torso", "ring-1", "ring-2", "amulet" };

    private ItemCatalogData previousCatalog;

    [SetUp]
    public void SetUp()
    {
        CampaignSession.Reset();
        PlayModeSaveIsolation.Begin();
        previousCatalog = ItemCatalog.Current;
    }

    [TearDown]
    public void TearDown()
    {
        ItemCatalog.Current = previousCatalog;
        CampaignSession.Reset();
        PlayModeSaveIsolation.End();
    }

    private static object Invoke(object target, string method, params object[] args)
    {
        MethodInfo info = target.GetType().GetMethod(method, AnyInstance);
        Assert.IsNotNull(info, "Нет метода " + method);
        return info.Invoke(target, args);
    }

    private static IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++)
            yield return null;
    }

    private static IEnumerator Click(Button button)
    {
        using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
        {
            submit.target = button;
            button.SendEvent(submit);
        }
        yield return Frames(2);
    }

    // Настоящие события указателя через панель: цель выбирает поиск
    // элемента под курсором, как при работе мышью.
    private static void SendMouse(VisualElement root, EventType type, Vector2 position, int button = 0)
    {
        Event system = new Event { type = type, mousePosition = position, button = button, clickCount = 1 };
        EventBase evt;
        if (type == EventType.MouseDown)
            evt = PointerDownEvent.GetPooled(system);
        else if (type == EventType.MouseUp)
            evt = PointerUpEvent.GetPooled(system);
        else
            evt = PointerMoveEvent.GetPooled(system);
        using (evt)
            root.panel.visualTree.SendEvent(evt);
    }

    private static IEnumerator Drag(VisualElement root, Vector2 from, Vector2 to)
    {
        SendMouse(root, EventType.MouseDown, from);
        yield return Frames(1);
        Vector2 step = (to - from) / 4f;
        for (int i = 1; i <= 4; i++)
        {
            SendMouse(root, EventType.MouseDrag, from + step * i);
            yield return Frames(1);
        }
        SendMouse(root, EventType.MouseUp, to);
        yield return Frames(3);
    }

    private static VisualElement Slot(VisualElement root, string id) => root.Q("hero-screen-equipment-" + id);

    private static void AssertSlotsOnArt(VisualElement root, string label)
    {
        VisualElement panel = root.Q("hero-screen-equipment-panel");
        Rect art = panel.worldBound;
        Assert.Greater(art.width, 100f, label + ": панель видна.");
        Assert.That(art.width / art.height, Is.EqualTo(1086f / 1448f).Within(0.01f), label + ": рисунок сохраняет пропорцию.");
        foreach (string id in SlotIds)
        {
            VisualElement slot = Slot(root, id);
            Rect r = slot.worldBound;
            Assert.AreEqual(DisplayStyle.Flex, slot.resolvedStyle.display, label + ": " + id);
            Assert.Greater(r.width, 10f, label + ": " + id + " имеет ширину.");
            Assert.Greater(r.height, 10f, label + ": " + id + " имеет высоту.");
            Assert.That(art.Contains(r.center), label + ": " + id + " на рисунке.");
            VisualElement picked = root.panel.Pick(r.center);
            Assert.IsTrue(picked == slot || slot.Contains(picked), label + ": щелчок в центр попадает в " + id + " (попал в " + picked?.name + ").");
            Assert.IsNull(root.Q<Label>(slot.name + "-caption"), label + ": у " + id + " нет подписи.");
            Assert.IsTrue(string.IsNullOrEmpty(slot.tooltip), label + ": у " + id + " нет подсказки по наведению.");
        }
    }

    private static Dictionary<string, Rect> NormalizedSlots(VisualElement root)
    {
        Rect art = root.Q("hero-screen-equipment-panel").worldBound;
        return SlotIds.ToDictionary(id => id, id =>
        {
            Rect r = Slot(root, id).worldBound;
            return new Rect((r.x - art.x) / art.width, (r.y - art.y) / art.height, r.width / art.width, r.height / art.height);
        });
    }

    // Снимок в заданном разрешении: панель перерисовывается в текстуру
    // нужного размера, геометрия проверяется в нём же.
    private static IEnumerator AtResolution(MonoBehaviour main, int width, int height, string name, System.Action<VisualElement> check)
    {
        PanelSettings settings = main.GetComponent<UIDocument>().panelSettings;
        RenderTexture previous = settings.targetTexture;
        RenderTexture texture = new RenderTexture(width, height, 24);
        settings.targetTexture = texture;
        yield return Frames(5);
        check(main.GetComponent<UIDocument>().rootVisualElement);

        string directory = System.Environment.GetEnvironmentVariable("KS_SCREENSHOT_DIR");
        if (!string.IsNullOrEmpty(directory))
        {
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = texture;
            Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = active;
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, name + "_" + width + "x" + height + ".png"), image.EncodeToPNG());
            Object.Destroy(image);
        }
        settings.targetTexture = previous;
        texture.Release();
        Object.Destroy(texture);
        yield return Frames(3);
    }

    [UnityTest]
    public IEnumerator HeroGear_NineSlots_DragAndDrop_FighterThreeSlots()
    {
        // Минимальный экземпляр категории, которой пока нет в базе.
        List<ItemDefinition> definitions = ItemCatalog.Current.All.ToList();
        definitions.Add(new ItemDefinition { Id = TestRing, Name = "Медное кольцо", Kind = ItemKind.Ring, Modifier = new StatModifier { Defense = 1 } });
        ItemCatalog.Current = new ItemCatalogData(definitions);

#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(MainScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(MainScene);
#endif
        for (int i = 0; i < 600 && SceneManager.GetActiveScene().name != MainScene; i++)
            yield return null;
        yield return Frames(20);
        MonoBehaviour main = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
            .First(b => b.GetType().Name == "PrototypeUIController");
        Invoke(main, "StartNewGameFromMenu");
        yield return Frames(30);
        // Экран загрузки новой партии перекрывает интерфейс, пока строится карта.
        PropertyInfo loading = main.GetType().GetProperty("IsLoadingScreenOpen", AnyInstance);
        float loadingUntil = Time.realtimeSinceStartup + 120f;
        while (loading != null && (bool)loading.GetValue(main) && Time.realtimeSinceStartup < loadingUntil)
            yield return null;
        Assert.IsFalse(loading != null && (bool)loading.GetValue(main), "Экран загрузки закрылся.");
        yield return Frames(5);
        GameState campaign = CampaignSession.Current;
        VisualElement root = main.GetComponent<UIDocument>().rootVisualElement;
        string hero = campaign.GetSelectedCommander().Id;
        TestPeople.Admit(campaign, "garrick");
        ItemInstanceData axe = ItemService.GrantOnce(campaign, "test.pm.axe", ItemCatalog.Axe, hero);
        ItemInstanceData ring = ItemService.GrantOnce(campaign, "test.pm.ring", TestRing, hero);
        ItemInstanceData sword = ItemService.Equipped(campaign, hero, ItemSlot.Weapon);
        Assert.IsNotNull(sword, "Стартовый меч — в «Оружие 1».");
        int attack = CombatStatsAssembler.Compute(campaign, hero).Final.Attack;

        Invoke(main, "OpenHeroScreen");
        yield return Frames(4);
        yield return Click(root.Q<Button>("hero-screen-tab-gear"));
        yield return Frames(4);

        // Девять ячеек на рисунке; у Командира кукла бойца скрыта.
        Assert.AreEqual(DisplayStyle.None, root.Q("hero-screen-gear-doll-row").resolvedStyle.display, "Кукла из трёх ячеек скрыта.");
        AssertSlotsOnArt(root, "окно");
        Assert.IsTrue(Slot(root, "main-hand").ClassListContains("hero-equipment-slot--filled"), "Меч в первой руке.");
        Assert.IsTrue(Slot(root, "helmet").ClassListContains("hero-equipment-slot--empty"), "Шлем пуст — силуэт.");
        Dictionary<string, Rect> before = NormalizedSlots(root);

        VisualElement panel = root.Q("hero-screen-equipment-panel");
        VisualElement hint = root.Q("hero-screen-equipment-hint");
        VisualElement popup = root.Q("hero-screen-item-popup");
        Label popupName = root.Q<Label>("hero-screen-item-popup-name");
        Label popupText = root.Q<Label>("hero-screen-item-popup-text");
        Rect artBeforeHover = panel.worldBound;
        Dictionary<string, Rect> slotsBeforeHover = SlotIds.ToDictionary(id => id, id => Slot(root, id).worldBound);
        foreach (string id in SlotIds)
        {
            SendMouse(root, EventType.MouseMove, slotsBeforeHover[id].center);
            yield return Frames(3);
            Assert.AreEqual(artBeforeHover, panel.worldBound, id + ": наведение не сдвигает рисунок.");
            Assert.AreEqual(slotsBeforeHover[id], Slot(root, id).worldBound, id + ": наведение не сдвигает ячейку.");
            Assert.AreEqual(DisplayStyle.None, hint.resolvedStyle.display, id + ": под рисунком нет подсказки.");
            Assert.AreEqual(DisplayStyle.None, popup.resolvedStyle.display, id + ": окно сведений закрыто.");
        }

        Vector2 helmetCenter = slotsBeforeHover["helmet"].center;
        SendMouse(root, EventType.MouseDown, helmetCenter, button: 1);
        SendMouse(root, EventType.MouseUp, helmetCenter, button: 1);
        yield return Frames(3);
        Assert.AreEqual(DisplayStyle.Flex, popup.resolvedStyle.display, "ПКМ открывает сведения о пустой ячейке.");
        Assert.AreEqual("Шлем", popupName.text);
        StringAssert.Contains("Принимает", popupText.text);
        Assert.AreEqual(artBeforeHover, panel.worldBound, "Окно сведений не сдвигает рисунок.");
        yield return Click(root.Q<Button>("hero-screen-item-popup-close"));

        Vector2 swordCenter = slotsBeforeHover["main-hand"].center;
        SendMouse(root, EventType.MouseDown, swordCenter, button: 1);
        SendMouse(root, EventType.MouseUp, swordCenter, button: 1);
        yield return Frames(3);
        Assert.AreEqual(DisplayStyle.Flex, popup.resolvedStyle.display, "ПКМ открывает сведения о надетой вещи.");
        Assert.AreEqual(ItemCatalog.Find(sword.ItemId).Name, popupName.text);
        yield return Click(root.Q<Button>("hero-screen-item-popup-close"));

        foreach ((int width, int height) in new[] { (1920, 1080), (1280, 720) })
        {
            yield return AtResolution(main, width, height, "hero_gear_nine_slots", r =>
            {
                AssertSlotsOnArt(r, width + "×" + height);
                Dictionary<string, Rect> now = NormalizedSlots(r);
                foreach (string id in SlotIds)
                {
                    string slotAtResolution = id + " при " + width + "×" + height;
                    Assert.AreEqual(before[id].center.x, now[id].center.x, 0.01f, slotAtResolution + ": центр X.");
                    Assert.AreEqual(before[id].center.y, now[id].center.y, 0.01f, slotAtResolution + ": центр Y.");
                    Assert.AreEqual(before[id].width, now[id].width, 0.01f, slotAtResolution + ": ширина.");
                    Assert.AreEqual(before[id].height, now[id].height, 0.01f, slotAtResolution + ": высота.");
                }
            });
        }

        SendMouse(root, EventType.MouseDown, Slot(root, "helmet").worldBound.center);
        SendMouse(root, EventType.MouseUp, Slot(root, "helmet").worldBound.center);
        yield return Frames(3);
        Assert.IsTrue(Slot(root, "helmet").ClassListContains("hero-equipment-slot--selected"), "ЛКМ выбирает ячейку.");
        Assert.AreEqual(DisplayStyle.None, popup.resolvedStyle.display, "ЛКМ сохраняет окно сведений закрытым.");
        Assert.AreEqual(DisplayStyle.None, hint.resolvedStyle.display, "ЛКМ не показывает описание под рисунком.");

        // Перетаскивание топора из сумки во вторую руку.
        VisualElement axeCell = root.Q("hero-bag-cell-" + axe.InstanceId);
        Assert.IsNotNull(axeCell, "Топор в сумке.");
        yield return Drag(root, axeCell.worldBound.center, Slot(root, "off-hand").worldBound.center);
        Assert.AreEqual(ItemSlot.Weapon2, axe.Slot, "Топор — в «Оружие 2».");
        Assert.AreSame(sword, ItemService.Equipped(campaign, hero, ItemSlot.Weapon), "Меч остался в «Оружие 1».");
        Assert.AreEqual(attack, CombatStatsAssembler.Compute(campaign, hero).Final.Attack, "Вторая ячейка атаку не меняет.");
        Assert.IsTrue(Slot(root, "off-hand").ClassListContains("hero-equipment-slot--filled"));

        // Меч в шлем — отказ, всё на местах.
        yield return Drag(root, Slot(root, "main-hand").worldBound.center, Slot(root, "helmet").worldBound.center);
        Assert.AreEqual(ItemSlot.Weapon, sword.Slot, "Неподходящая ячейка отклонила меч.");
        Assert.IsNull(ItemService.Equipped(campaign, hero, ItemSlot.Helmet));

        // Кольцо — во вторую кольцевую ячейку, во время перетаскивания цель
        // подсвечена и подсказка называет действие.
        VisualElement ringCell = root.Q("hero-bag-cell-" + ring.InstanceId);
        Vector2 ringTo = Slot(root, "ring-2").worldBound.center;
        Rect artBeforeDrag = panel.worldBound;
        SendMouse(root, EventType.MouseDown, ringCell.worldBound.center);
        yield return Frames(1);
        SendMouse(root, EventType.MouseDrag, (ringCell.worldBound.center + ringTo) * 0.5f);
        yield return Frames(1);
        SendMouse(root, EventType.MouseDrag, ringTo);
        yield return Frames(2);
        Assert.IsTrue(Slot(root, "ring-2").ClassListContains("hero-equipment-slot--drop-ok"), "Подходящая цель подсвечена.");
        Assert.IsTrue(Slot(root, "helmet").ClassListContains("hero-equipment-slot--can-drop") == false, "Шлем кольцо не принимает.");
        Assert.AreEqual(artBeforeDrag, panel.worldBound, "Подсказка при перетаскивании не меняет размер рисунка.");
        StringAssert.Contains("Кольцо 2", root.Q<Label>("hero-screen-equipment-hint").text);
        yield return AtResolution(main, 1920, 1080, "hero_gear_drag_ring", _ => { });
        SendMouse(root, EventType.MouseUp, ringTo);
        yield return Frames(3);
        Assert.AreEqual(ItemSlot.Ring2, ring.Slot, "Кольцо — в «Кольцо 2».");
        Assert.IsNull(ItemService.Equipped(campaign, hero, ItemSlot.Ring1));

        // Из ячейки — обратно в сумку.
        yield return Drag(root, Slot(root, "ring-2").worldBound.center, root.Q("hero-screen-inventory").worldBound.center);
        Assert.AreEqual(ItemSlot.None, ring.Slot, "Кольцо снято в сумку.");
        Assert.AreEqual(hero, ring.OwnerPersonId);

        // Отпускание мимо — ничего не меняется, подсветки не остаётся.
        ringCell = root.Q("hero-bag-cell-" + ring.InstanceId);
        yield return Drag(root, ringCell.worldBound.center, root.Q("hero-screen-tab-gear").worldBound.center);
        Assert.AreEqual(ItemSlot.None, ring.Slot, "Мимо цели — вещь на месте.");
        Assert.IsNull(root.Q("hero-equipment-drag-ghost"), "Иконка перетаскивания убрана.");
        foreach (string id in SlotIds)
            Assert.IsFalse(Slot(root, id).ClassListContains("hero-equipment-slot--can-drop"), id + ": подсветка снята.");

        // Боец — три ячейки; Командир — снова девять, раскладка та же.
        Invoke(main, "ShowHeroPersonCard", "garrick");
        yield return Frames(4);
        Assert.AreEqual(DisplayStyle.None, root.Q("hero-screen-equipment-host").resolvedStyle.display, "У бойца нет девяти ячеек.");
        Assert.AreEqual(DisplayStyle.Flex, root.Q("hero-screen-gear-doll-row").resolvedStyle.display, "У бойца — его три ячейки.");
        Assert.AreEqual(DisplayStyle.Flex, root.Q("hero-screen-equipment-slot-3").resolvedStyle.display);
        yield return AtResolution(main, 1920, 1080, "hero_gear_fighter", _ => { });
        Invoke(main, "ShowHeroPersonCard", hero);
        yield return Frames(4);
        Dictionary<string, Rect> after = NormalizedSlots(root);
        foreach (string id in SlotIds)
            Assert.AreEqual(before[id].center.y, after[id].center.y, 0.01f, id + ": раскладка применена повторно.");

        // Закрытие экрана посреди перетаскивания — без изменений.
        ringCell = root.Q("hero-bag-cell-" + ring.InstanceId);
        SendMouse(root, EventType.MouseDown, ringCell.worldBound.center);
        SendMouse(root, EventType.MouseDrag, ringCell.worldBound.center + new Vector2(40f, 0f));
        yield return Frames(1);
        Invoke(main, "CloseHeroScreen");
        yield return Frames(2);
        Assert.IsNull(root.Q("hero-equipment-drag-ghost"), "Закрытие экрана отменило перетаскивание.");
        Assert.AreEqual(ItemSlot.None, ring.Slot);
    }
}
