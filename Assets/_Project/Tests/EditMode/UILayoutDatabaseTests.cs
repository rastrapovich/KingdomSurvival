using System.Collections.Generic;
using KingdomSurvival.UILayout;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class UILayoutDatabaseTests
{
    [TestCase(PortraitSize.XS, 100, 140)]
    [TestCase(PortraitSize.S, 150, 210)]
    [TestCase(PortraitSize.M, 200, 280)]
    [TestCase(PortraitSize.ML, 250, 350)]
    [TestCase(PortraitSize.L, 300, 420)]
    [TestCase(PortraitSize.XL, 400, 560)]
    public void Portrait_Size_Table_Uses_Canonical_Five_By_Seven_Presets(
        PortraitSize size,
        int expectedWidth,
        int expectedHeight)
    {
        PortraitSizeDefinition definition = PortraitSizeTable.Get(size);

        Assert.AreEqual(size, definition.Size);
        Assert.AreEqual(expectedWidth, definition.Width);
        Assert.AreEqual(expectedHeight, definition.Height);
        Assert.AreEqual(
            definition.Width * PortraitSizeTable.AspectHeight,
            definition.Height * PortraitSizeTable.AspectWidth);
    }

    [Test]
    public void Portrait_Size_Enum_Preserves_Legacy_Serialized_Values()
    {
        Assert.AreEqual(0, (int)PortraitSize.XS);
        Assert.AreEqual(1, (int)PortraitSize.S);
        Assert.AreEqual(2, (int)PortraitSize.M);
        Assert.AreEqual(3, (int)PortraitSize.L);
        Assert.AreEqual(4, (int)PortraitSize.XL);
        Assert.AreEqual(5, (int)PortraitSize.ML);
    }

    [Test]
    public void Portrait_Size_Table_Uses_Logical_Display_Order()
    {
        Assert.AreEqual(PortraitSize.XS, PortraitSizeTable.All[0].Size);
        Assert.AreEqual(PortraitSize.S, PortraitSizeTable.All[1].Size);
        Assert.AreEqual(PortraitSize.M, PortraitSizeTable.All[2].Size);
        Assert.AreEqual(PortraitSize.ML, PortraitSizeTable.All[3].Size);
        Assert.AreEqual(PortraitSize.L, PortraitSizeTable.All[4].Size);
        Assert.AreEqual(PortraitSize.XL, PortraitSizeTable.All[5].Size);
    }

    [Test]
    public void Portrait_Element_Rejects_Free_Resize_And_Preserves_Framing_When_Preset_Changes()
    {
        UILayoutElementDefinition element = new UILayoutElementDefinition();
        Rect legacyRect = new Rect(272.86887f, 195.0693f, 441.35843f, 237.2761f);
        Vector2 legacyCenter = legacyRect.center;
        element.SetRect(legacyRect);
        element.SetImageScale(1.35f);
        element.SetImageOffset(new Vector2(27f, -43f));

        element.SetKind(UILayoutElementKind.Portrait);

        Assert.AreEqual(PortraitSize.ML, element.PortraitSize);
        Assert.AreEqual(legacyCenter.x, element.Rect.center.x, 0.001f);
        Assert.AreEqual(legacyCenter.y, element.Rect.center.y, 0.001f);
        Assert.AreEqual(250f, element.Rect.width, 0.001f);
        Assert.AreEqual(350f, element.Rect.height, 0.001f);
        Assert.IsFalse(element.SupportsFreeResize);

        element.SetRect(new Rect(17f, 29f, 777f, 888f));
        Assert.AreEqual(17f, element.Rect.x, 0.001f);
        Assert.AreEqual(29f, element.Rect.y, 0.001f);
        Assert.AreEqual(250f, element.Rect.width, 0.001f);
        Assert.AreEqual(350f, element.Rect.height, 0.001f);

        Vector2 centerBeforePresetChange = element.Rect.center;
        element.SetPortraitSize(PortraitSize.XL);

        Assert.AreEqual(centerBeforePresetChange.x, element.Rect.center.x, 0.001f);
        Assert.AreEqual(centerBeforePresetChange.y, element.Rect.center.y, 0.001f);
        Assert.AreEqual(400f, element.Rect.width, 0.001f);
        Assert.AreEqual(560f, element.Rect.height, 0.001f);
        Assert.AreEqual(1.35f, element.ImageScale, 0.001f);
        Assert.AreEqual(new Vector2(27f, -43f), element.ImageOffset);
    }

    [Test]
    public void Database_Loads_Default_And_Has_Narrative_Screen()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        Assert.IsNotNull(database);
        Assert.IsNotNull(database.FindScreen("narrative-dialogue"));
    }

    // Раньше портрет диалога был жёстко зафиксирован на пресете L. Правило
    // ослаблено по решению автора: допустим любой канонический пресет
    // (XS/S/M/ML/L/XL) — важно только то, что это действительно Portrait с
    // размером из PortraitSizeTable (5:7), а не свободный Rect и не
    // рассинхронизированные width/height.
    // Бриф 30.11.2026: экран «Исследование места» зарегистрирован в
    // конструкторе, его элементы есть в Prototype_Main.uxml.
    [Test]
    public void LocationExploration_Screen_IsRegistered_AndTargetsExistInUxml()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        UILayoutScreenDefinition screen = database.FindScreen(UILayoutExplorationArt.ScreenId);
        Assert.IsNotNull(screen, "Экран «Исследование места» есть в UI Конструкторе.");
        Assert.IsTrue(screen.AutoApply);
        Assert.AreEqual("text-exploration-screen", screen.RootName);
        foreach (string id in new[] { "art-column", UILayoutExplorationArt.ArtElementId, UILayoutExplorationArt.NodeElementId, UILayoutExplorationArt.RouteElementId })
            Assert.IsNotNull(screen.FindElement(id), id);
        string uxml = System.IO.File.ReadAllText("Assets/_Project/UI/Prototype/Prototype_Main.uxml");
        foreach (UILayoutElementDefinition element in screen.Elements)
            StringAssert.Contains("name=\"" + element.TargetName + "\"", uxml, element.Id);
        Assert.IsNotNull(Resources.Load<VisualTreeAsset>("Templates/ExplorationStageNode"), "Шаблон кружка этапа.");
        Assert.IsNull(screen.FindElement("panel"), "Правая панель — общее окно диалога (экран «Диалог»).");
    }

    [Test]
    public void ExplorationArt_Fit_KeepsVisiblePointsInsideFrame()
    {
        Vector2 frame = new Vector2(800f, 1000f);
        List<Vector2> points = new List<Vector2> { new Vector2(0.05f, 0.9f), new Vector2(0.95f, 0.1f) };
        Rect rect = UILayoutExplorationArt.Fit(frame, 1.5f, UILayoutImageMode.Cover, 1f, Vector2.zero, points, 56f);
        foreach (Vector2 point in points)
        {
            Vector2 p = UILayoutExplorationArt.PointIn(rect, point);
            Assert.IsTrue(p.x >= 0f && p.x <= frame.x && p.y >= 0f && p.y <= frame.y, "Точка " + point + " в рамке: " + p);
        }
        Assert.AreEqual(1.5f, rect.width / rect.height, 0.001f, "Пропорция рисунка не искажается.");
    }

    [Test]
    public void Narrative_Portrait_UsesCanonicalPreset_And_Is_Always_Applied()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        UILayoutElementDefinition portrait = database
            .FindScreen(UILayoutDatabaseAsset.NarrativeDialogueScreenId)
            .FindElement("portrait");

        Assert.IsNotNull(portrait);
        Assert.AreEqual(UILayoutElementKind.Portrait, portrait.Kind);
        Assert.IsTrue(PortraitSizeTable.IsDefined(portrait.PortraitSize));

        PortraitSizeDefinition definition = PortraitSizeTable.Get(portrait.PortraitSize);
        Assert.AreEqual(definition.Width, portrait.Rect.width, 0.001f);
        Assert.AreEqual(definition.Height, portrait.Rect.height, 0.001f);
        Assert.IsTrue(UILayoutScreenBinder.ShouldApplyRect(portrait));
        Assert.IsTrue(UILayoutScreenBinder.ShouldApplyBackground(portrait));
    }

    [Test]
    public void Generic_Image_Keeps_Its_Free_Rect_And_Does_Not_Inherit_Portrait_Rules()
    {
        UILayoutElementDefinition image = new UILayoutElementDefinition();
        image.SetKind(UILayoutElementKind.Image);
        image.SetRect(new Rect(11f, 22f, 350f, 500f));

        Assert.IsTrue(image.SupportsFreeResize);
        Assert.AreEqual(350f, image.Rect.width, 0.001f);
        Assert.AreEqual(500f, image.Rect.height, 0.001f);
        Assert.IsFalse(UILayoutScreenBinder.ShouldApplyRect(image));
        Assert.IsFalse(UILayoutScreenBinder.ShouldApplyBackground(image));
    }

    [Test]
    public void Database_Default_Layout_Has_No_Validation_Issues()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        Assert.IsNotNull(database);
        List<string> issues = new List<string>();
        database.CollectValidationIssues(issues);
        Assert.That(issues, Is.Empty);
    }

    [Test]
    public void Narrative_Text_Rect_Is_Converted_From_ScreenSpace_To_PanelLocalSpace()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        UILayoutScreenDefinition screen = database.FindScreen("narrative-dialogue");
        UILayoutElementDefinition panel = screen.FindElement("panel");
        UILayoutElementDefinition text = screen.FindElement("text");

        Rect local;
        bool success = UILayoutRuntimeApplier.TryGetLocalReferenceRect(screen, text, out local);

        Assert.IsTrue(success);
        Assert.AreEqual("panel", text.ParentId);
        Assert.AreEqual(text.Rect.x - panel.Rect.x, local.x, 0.001f);
        Assert.AreEqual(text.Rect.y - panel.Rect.y, local.y, 0.001f);
        Assert.AreEqual(text.Rect.width, local.width, 0.001f);
        Assert.AreEqual(text.Rect.height, local.height, 0.001f);
    }

    /// <summary>
    /// Тест намеренно не фиксирует конкретные значения затемнения, кегля и
    /// выравнивания: это подогнанные в `UI Конструкторе` величины, и дизайнер
    /// меняет их без изменения кода. Проверяется контракт слоя — что значения
    /// доходят до рантайма пригодными к применению.
    /// </summary>
    [Test]
    public void Narrative_Default_Layout_Exposes_Dimming_And_Text_Presentation()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        UILayoutScreenDefinition screen = database.FindScreen("narrative-dialogue");
        UILayoutElementDefinition speaker = screen.FindElement("speaker");
        UILayoutElementDefinition choices = screen.FindElement("choices");

        Assert.IsNotNull(speaker);
        Assert.IsNotNull(choices);

        // Диалог перекрывает игру, поэтому затемнение обязано быть заметным.
        Assert.IsTrue(screen.UsesDimming);
        Assert.Greater(screen.DimmingOpacity, 0f);
        Assert.LessOrEqual(screen.DimmingOpacity, 1f);

        // Имя говорящего должно читаться заметнее строки вариантов ответа.
        Assert.Greater(speaker.FontSize, 0);
        Assert.Greater(choices.FontSize, 0);
        Assert.Greater(speaker.FontSize, choices.FontSize);

        // speaker — одиночная надпись (Kind=Text), поэтому обязана быть текстовой.
        // choices — контейнер под динамически создаваемые кнопки ответа
        // (Kind=Container, UI-M04), но по-прежнему несёт текстовые свойства
        // (шрифт/цвет/выравнивание), которые ApplyTextStyle применяет к каждой
        // кнопке независимо от Kind — поэтому IsTextual для него не проверяем.
        Assert.IsTrue(speaker.IsTextual);

        // Выравнивание любого сочетания разрешается в конкретный якорь.
        Assert.IsTrue(System.Enum.IsDefined(
            typeof(TextAnchor),
            UILayoutRuntimeApplier.ResolveTextAnchor(
                speaker.HorizontalAlignment,
                speaker.VerticalAlignment)));
        Assert.IsTrue(System.Enum.IsDefined(
            typeof(TextAnchor),
            UILayoutRuntimeApplier.ResolveTextAnchor(
                choices.HorizontalAlignment,
                choices.VerticalAlignment)));
    }

    /// <summary>
    /// Экраны, добавленные в `UI Конструктор`, должны быть привязываемыми:
    /// у каждого элемента есть имя для поиска в дереве UI.
    /// </summary>
    [Test]
    public void Every_Screen_Element_Has_Binding_Target()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        Assert.IsNotNull(database);

        foreach (UILayoutScreenDefinition screen in database.Screens)
        {
            Assert.IsNotEmpty(screen.Id, "Экран без идентификатора.");
            foreach (UILayoutElementDefinition element in screen.Elements)
            {
                Assert.IsNotEmpty(
                    element.TargetName,
                    screen.Id + "/" + element.Id + ": не задано имя для привязки.");
            }
        }
    }

    /// <summary>
    /// UI-M04 (ProjectDocs/UI_ARCHITECTURE.md §9): постоянная структура
    /// диалога переехала в Prototype_Main.uxml, поэтому экран теперь
    /// применяется общим UILayoutScreenBinder наравне с остальными —
    /// собственного кода построения дерева (EnsureNarrativeDialogueUi и
    /// т.п.) больше нет.
    /// </summary>
    [Test]
    public void Narrative_Screen_Is_AutoApplied_By_Generic_Binder()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        UILayoutScreenDefinition screen = database.FindScreen(
            UILayoutDatabaseAsset.NarrativeDialogueScreenId);

        Assert.IsNotNull(screen);
        Assert.IsTrue(screen.AutoApply);
        Assert.AreEqual("narrative-dialogue-overlay", screen.RootName);
    }

    /// <summary>
    /// У обычных элементов конструктор не должен вмешиваться в USS, пока
    /// дизайнер не включил legacy override-флаги. Portrait имеет отдельный
    /// явный контракт применения и проверяется отдельным тестом выше.
    /// Исключение — диалог: его геометрия намеренно задаётся конструктором
    /// (флаги включены 24.09.2026, см. NarrativeDialogueScreenLayoutTests).
    /// </summary>
    [Test]
    public void Default_Database_Does_Not_Enable_Legacy_Override_Flags()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        Assert.IsNotNull(database);

        foreach (UILayoutScreenDefinition screen in database.Screens)
        {
            if (screen.Id == UILayoutDatabaseAsset.NarrativeDialogueScreenId)
                continue;

            foreach (UILayoutElementDefinition element in screen.Elements)
            {
                Assert.IsFalse(
                    element.OverrideRect || element.OverrideBackground || element.OverrideText,
                    screen.Id + "/" + element.Id + ": включено переопределение вёрстки.");
            }
        }
    }

    [Test]
    public void Text_Alignment_Resolver_Covers_Center_And_Right()
    {
        Assert.AreEqual(
            TextAnchor.MiddleCenter,
            UILayoutRuntimeApplier.ResolveTextAnchor(
                UILayoutTextHorizontalAlignment.Center,
                UILayoutTextVerticalAlignment.Middle));
        Assert.AreEqual(
            TextAnchor.LowerRight,
            UILayoutRuntimeApplier.ResolveTextAnchor(
                UILayoutTextHorizontalAlignment.Right,
                UILayoutTextVerticalAlignment.Bottom));
    }

    /// <summary>
    /// Regression: точный Rect из UI Конструктора должен иметь приоритет над
    /// legacy min/max из USS. Именно `.narrative-dialogue-portrait` раньше
    /// оставлял `min-height: 360px`, поэтому runtime-рамка 253x131 физически
    /// становилась примерно 253x360 и кадрировала портрет иначе, чем preview.
    /// </summary>
    [Test]
    public void ApplyRect_Clears_Legacy_MinMax_Size_Constraints()
    {
        VisualElement target = new VisualElement();
        target.style.minWidth = 500f;
        target.style.minHeight = 360f;
        target.style.maxWidth = 430f;
        target.style.maxHeight = 900f;

        UILayoutElementDefinition definition = new UILayoutElementDefinition();
        definition.SetRect(new Rect(10f, 20f, 253.5f, 131.3f));

        UILayoutRuntimeApplier.ApplyRect(
            target,
            definition,
            new Vector2(1920f, 1080f),
            new Vector2(1920f, 1080f));

        Assert.That(target.style.width.value.value, Is.EqualTo(253.5f).Within(0.001f));
        Assert.That(target.style.height.value.value, Is.EqualTo(131.3f).Within(0.001f));
        Assert.That(target.style.minWidth.value.value, Is.EqualTo(0f).Within(0.001f));
        Assert.That(target.style.minHeight.value.value, Is.EqualTo(0f).Within(0.001f));
        Assert.AreEqual(StyleKeyword.None, target.style.maxWidth.keyword);
        Assert.AreEqual(StyleKeyword.None, target.style.maxHeight.keyword);
    }

    [Test]
    public void DynamicImage_IllustrationMode_CanFitOrFillPortraitFrame()
    {
        Texture2D texture = new Texture2D(200, 100);
        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 200, 100), new Vector2(0.5f, 0.5f));
        try
        {
            VisualElement frame = new VisualElement();
            UILayoutElementDefinition definition = new UILayoutElementDefinition();
            definition.SetRect(new Rect(0f, 0f, 100f, 200f));
            Vector2 resolution = new Vector2(1920f, 1080f);

            UILayoutRuntimeApplier.ApplyDynamicImage(frame, sprite, definition,
                resolution, resolution, imageModeOverride: UILayoutImageMode.Contain);
            VisualElement image = frame.ElementAt(0);
            Assert.That(image.style.width.value.value, Is.EqualTo(100f).Within(0.001f));
            Assert.That(image.style.height.value.value, Is.EqualTo(50f).Within(0.001f));

            UILayoutRuntimeApplier.ApplyDynamicImage(frame, sprite, definition,
                resolution, resolution, imageModeOverride: UILayoutImageMode.Cover);
            Assert.That(image.style.width.value.value, Is.EqualTo(400f).Within(0.001f));
            Assert.That(image.style.height.value.value, Is.EqualTo(200f).Within(0.001f));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(sprite);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void Dialogue_IllustrationCoverFillsTheFrameAtSmallScaleAndLargeOffset()
    {
        Vector2 frame = new Vector2(250f, 350f);
        Vector2 sourceSize = new Vector2(800f, 500f);
        Vector2 offset = new Vector2(20f, -70f);
        Rect covered = UILayoutRuntimeApplier.ResolveImageRect(sourceSize, frame,
            UILayoutImageMode.Cover, 0.73f, offset, keepFrameCovered: true);
        Assert.That(covered, Is.EqualTo(new Rect(-135f, 0f, 560f, 350f)));

        Rect contained = UILayoutRuntimeApplier.ResolveImageRect(sourceSize, frame,
            UILayoutImageMode.Contain, 0.73f, offset, keepFrameCovered: true);
        Assert.That(contained.height, Is.LessThan(frame.y));

        Rect originalCrop = new Rect(-170f, -15f, 600f, 375f);
        Assert.That(UILayoutRuntimeApplier.AdjustCoverCrop(originalCrop, frame, 1f, Vector2.zero),
            Is.EqualTo(originalCrop));
    }

    // Канон §13.2 v1.72: панель экипировки героя и девять её ячеек.
    private static readonly string[] HeroEquipmentSlotIds =
    {
        "helmet", "cloak", "amulet", "torso", "main-hand", "off-hand", "ring-1", "ring-2", "boots"
    };

    [Test]
    public void HeroEquipment_Panel_HasNineSquareSlots_WithSpritesAndStableIds()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        UILayoutScreenDefinition screen = database.FindScreen("hero-screen");
        UILayoutElementDefinition panel = screen.FindElement("hero-screen-equipment-panel");

        Assert.IsNotNull(panel);
        Assert.IsTrue(panel.IsEquipmentPanel);
        Assert.That(panel.Rect.width / panel.Rect.height, Is.EqualTo(1086f / 1448f).Within(0.001f), "Пропорция рисунка 3:4.");
        Assert.IsFalse(UILayoutScreenBinder.ShouldApplyRect(panel), "Панель ставит экран героя, не общий байндер.");
        foreach (string id in HeroEquipmentSlotIds)
        {
            UILayoutElementDefinition slot = screen.FindElement("hero-screen-equipment-" + id);
            Assert.IsNotNull(slot, id);
            Assert.IsTrue(slot.IsEquipmentSlot, id);
            Assert.AreEqual(panel.Id, slot.ParentId, id);
            Assert.IsTrue(slot.KeepSquare, id);
            Assert.AreEqual(slot.Rect.width, slot.Rect.height, 0.001f, id);
            Assert.IsFalse(UILayoutScreenBinder.ShouldApplyRect(slot), id);
            Rect normalized = UILayoutEquipmentPanel.Normalized(panel, slot);
            Assert.That(normalized.xMin, Is.GreaterThanOrEqualTo(0f), id);
            Assert.That(normalized.yMin, Is.GreaterThanOrEqualTo(0f), id);
            Assert.That(normalized.xMax, Is.LessThanOrEqualTo(1f), id);
            Assert.That(normalized.yMax, Is.LessThanOrEqualTo(1f), id);
        }
    }

    [Test]
    public void HeroEquipment_InitialLayout_MatchesSlotLayoutJson()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        UILayoutScreenDefinition screen = database.FindScreen("hero-screen");
        UILayoutElementDefinition panel = screen.FindElement("hero-screen-equipment-panel");
        UILayoutElementDefinition helmet = screen.FindElement("hero-screen-equipment-helmet");

        // Центр шлема в JSON — (543, 113) при ячейке 144 на рисунке 1086 × 1448.
        Rect normalized = UILayoutEquipmentPanel.Normalized(panel, helmet);
        Assert.That(normalized.center.x * 1086f, Is.EqualTo(543f).Within(0.5f));
        Assert.That(normalized.center.y * 1448f, Is.EqualTo(113f).Within(0.5f));
        Assert.That(normalized.width * 1086f, Is.EqualTo(144f).Within(0.5f));
    }

    [Test]
    public void HeroEquipment_Fit_KeepsAspect_AndCentersWithMargins()
    {
        float aspect = 1086f / 1448f;
        Rect tall = UILayoutEquipmentPanel.Fit(new Vector2(600f, 1000f), aspect);
        Assert.That(tall.width, Is.EqualTo(600f).Within(0.01f));
        Assert.That(tall.height, Is.EqualTo(600f / aspect).Within(0.01f));
        Assert.That(tall.y, Is.EqualTo((1000f - tall.height) * 0.5f).Within(0.01f), "Поля сверху и снизу учтены смещением.");

        Rect wide = UILayoutEquipmentPanel.Fit(new Vector2(900f, 600f), aspect);
        Assert.That(wide.height, Is.EqualTo(600f).Within(0.01f));
        Assert.That(wide.x, Is.EqualTo((900f - wide.width) * 0.5f).Within(0.01f));

        // Ячейка в долях панели — одно и то же место при любом размере контейнера.
        VisualElement slot = new VisualElement();
        UILayoutEquipmentPanel.ApplySlot(slot, new Rect(0.25f, 0.5f, 0.1f, 0.075f));
        Assert.AreEqual(LengthUnit.Percent, slot.style.left.value.unit);
        Assert.That(slot.style.left.value.value, Is.EqualTo(25f).Within(0.001f));
        Assert.That(slot.style.top.value.value, Is.EqualTo(50f).Within(0.001f));
    }

    [Test]
    public void HeroEquipment_SlotSquare_FollowsWidth()
    {
        UILayoutDatabaseAsset database = Resources.Load<UILayoutDatabaseAsset>(UILayoutDatabaseAsset.ResourcesPath);
        UILayoutElementDefinition slot = database.FindScreen("hero-screen").FindElement("hero-screen-equipment-amulet");
        Rect before = slot.Rect;
        try
        {
            slot.SetRect(new Rect(before.x, before.y, 90f, 40f));
            Assert.AreEqual(90f, slot.Rect.height, 0.001f, "Квадратная ячейка: высота следует за шириной.");
        }
        finally
        {
            slot.SetRect(before);
        }
    }
}
