using KingdomSurvival.UILayout;
using UnityEngine;
using UnityEngine.UIElements;

// Оформление общего окна диалога (набор «Старая шахта», 30.11.2026; с
// 01.12.2026 — для всех окон диалога, не только исследования места).
// Только декоративные слои вокруг уже работающих элементов общего окна
// диалога: матовый фон и фаска панели, тесьма у правой границы панели,
// рамка, вышитый уголок и тень врезки, вид имени. Картинки и поля нарезки —
// TextExploration.uss (класс темы .narrative-dialogue-overlay--skin, он у
// окна всегда); здесь — только создание слоёв один раз и их геометрия по
// живой раскладке. Позиции и размеры панели, врезки, имени и кнопок не
// меняются. Декор не ловит клики и фокус и живёт вне очищаемых контейнеров
// истории и кнопок.
public partial class PrototypeUIController
{
    private const string SkinOverlayClass = "narrative-dialogue-overlay--skin";
    private const string SkinClass = "text-exploration-skin";
    private const string SkinPanelFillName = "text-exploration-skin-panel-fill";
    private const string SkinPanelFrameName = "text-exploration-skin-panel-frame";
    private const string SkinRailName = "text-exploration-skin-rail";
    private const string SkinPortraitName = "text-exploration-skin-portrait";

    // Мерки выбранного макета (1677 × 938): по ним считается общий масштаб
    // декора относительно высоты окна.
    private const float SkinRailWidth = 33f;
    private const float SkinRailEdge = 5f;
    private const float SkinMotifAspect = 192f / 136f;
    private const float SkinEmbroideryWidth = 66f;
    private const float SkinEmbroideryHeight = 62f;
    private const float SkinEmbroideryInset = 8f;
    private const float SkinPortraitShadowBlur = 14f;   // размытие тени рамки, px макета
    private const float SkinPortraitShadowOffsetX = 6f; // сдвиг вправо
    private const float SkinPortraitShadowOffsetY = 9f; // сдвиг вниз

    private VisualElement skinPanelFill;
    private VisualElement skinPanelFrame;
    private VisualElement skinRail;
    private VisualElement skinRailMotifs;
    private VisualElement skinPortrait;
    private VisualElement skinEmbroidery;
    private VisualElement skinPortraitFrame;
    private VisualElement skinPortraitShadow;
    private VisualElement skinSpeakerHalo;
    private VisualElement skinUnknown;
    private bool skinUnknownShown;

    // Врезка неизвестного этапа («?»): показать ткань со знаком вопроса или
    // вернуть обычную картинку. Сцена разговора кладёт свой портрет — там выключено.
    private void SetExplorationUnknownPortrait(bool shown)
    {
        skinUnknownShown = shown;
        ApplyExplorationUnknownPortrait();
    }

    private void ApplyExplorationUnknownPortrait()
    {
        if (skinUnknown != null)
            skinUnknown.style.display = skinUnknownShown ? StyleKeyword.Null : DisplayStyle.None;
    }
    private const float SkinSpeakerHaloBlur = 22f; // мягкий край затемнения имени, px макета
    private bool skinLayoutScheduled;
    private int skinMotifCount = -1;
    private float skinMotifHeight = -1f;

    private static VisualElement SkinLayer(string name, string className)
    {
        VisualElement layer = new VisualElement { name = name, pickingMode = PickingMode.Ignore, focusable = false };
        layer.AddToClassList(SkinClass);
        layer.AddToClassList(className);
        return layer;
    }

    // Слои создаются один раз; повторный вход в исследование их не дублирует.
    private void EnsureExplorationSkin()
    {
        if (narrativeDialogueOverlay == null)
            return;
        narrativeDialogueOverlay.AddToClassList(SkinOverlayClass);
        VisualElement panel = narrativeDialogueOverlay.Q<VisualElement>("narrative-dialogue-panel");
        if (panel == null)
            return;

        if (skinPanelFill == null || skinPanelFill.parent != panel)
        {
            skinPanelFill?.RemoveFromHierarchy();
            skinPanelFrame?.RemoveFromHierarchy();
            skinPanelFill = SkinLayer(SkinPanelFillName, "text-exploration-skin-panel-fill");
            skinPanelFrame = SkinLayer(SkinPanelFrameName, "text-exploration-skin-panel-frame");
            // Под прокруткой истории и кнопками: история и выборы рисуются выше.
            panel.Insert(0, skinPanelFill);
            panel.Insert(1, skinPanelFrame);
            panel.RegisterCallback<GeometryChangedEvent>(_ => ScheduleExplorationSkinLayout());
        }

        if (skinRail == null || skinRail.parent != narrativeDialogueOverlay)
        {
            skinRail?.RemoveFromHierarchy();
            skinRail = SkinLayer(SkinRailName, "text-exploration-skin-rail");
            skinRailMotifs = SkinLayer("text-exploration-skin-rail-motifs", "text-exploration-skin-rail-motifs");
            skinRail.Add(skinRailMotifs);
            narrativeDialogueOverlay.Insert(narrativeDialogueOverlay.IndexOf(panel) + 1, skinRail);
            skinMotifCount = -1;
            narrativeDialogueOverlay.RegisterCallback<GeometryChangedEvent>(_ => ScheduleExplorationSkinLayout());
        }

        if (narrativePortrait != null && (skinPortrait == null || skinPortrait.parent != narrativeDialogueOverlay))
        {
            skinPortrait?.RemoveFromHierarchy();
            skinPortrait = SkinLayer(SkinPortraitName, "text-exploration-skin-portrait");
            // Картинка врезки → вышитый уголок → фаска (фаска сверху в зоне пересечения).
            skinEmbroidery = SkinLayer("text-exploration-skin-portrait-embroidery", "text-exploration-skin-portrait-embroidery");
            skinPortraitFrame = SkinLayer("text-exploration-skin-portrait-frame", "text-exploration-skin-portrait-frame");
            ApplyNarratorFrameTexture(skinPortraitFrame,
                Resources.Load<Texture2D>(UILayoutExplorationArt.NarratorFrameResource));
            // Неизвестный этап: ткань панели и знак вопроса вместо портрета (под уголком и фаской).
            skinUnknown = SkinLayer("text-exploration-skin-portrait-unknown", "text-exploration-skin-portrait-unknown");
            skinUnknown.Add(SkinLayer("text-exploration-skin-portrait-unknown-mark", "text-exploration-skin-portrait-unknown-mark"));
            skinPortrait.Add(skinUnknown);
            ApplyExplorationUnknownPortrait();
            skinPortrait.Add(skinEmbroidery);
            skinPortrait.Add(skinPortraitFrame);
            narrativeDialogueOverlay.Insert(narrativeDialogueOverlay.IndexOf(narrativePortrait) + 1, skinPortrait);
            narrativePortrait.RegisterCallback<GeometryChangedEvent>(_ => ScheduleExplorationSkinLayout());
        }

        // Тень рамки падает вниз-вправо на рисунок и панель: слой — перед
        // врезкой (под картинкой и рамкой), но после панели (над ней).
        if (narrativePortrait != null && (skinPortraitShadow == null || skinPortraitShadow.parent != narrativeDialogueOverlay))
        {
            skinPortraitShadow?.RemoveFromHierarchy();
            skinPortraitShadow = SkinLayer("text-exploration-skin-portrait-shadow", "text-exploration-skin-portrait-shadow");
            skinPortraitShadow.style.backgroundImage = new StyleBackground(SoftShadowTexture());
            skinPortraitShadow.style.unitySliceLeft = SoftShadowBlur;
            skinPortraitShadow.style.unitySliceTop = SoftShadowBlur;
            skinPortraitShadow.style.unitySliceRight = SoftShadowBlur;
            skinPortraitShadow.style.unitySliceBottom = SoftShadowBlur;
            narrativeDialogueOverlay.Insert(narrativeDialogueOverlay.IndexOf(narrativePortrait), skinPortraitShadow);
        }

        // Дымчатое затемнение за именем рассказчика (та же мягкая текстура).
        if (narrativeSpeakerLabel != null && (skinSpeakerHalo == null || skinSpeakerHalo.parent != narrativeDialogueOverlay))
        {
            skinSpeakerHalo?.RemoveFromHierarchy();
            skinSpeakerHalo = SkinLayer("text-exploration-skin-speaker-halo", "text-exploration-skin-speaker-halo");
            skinSpeakerHalo.style.backgroundImage = new StyleBackground(SoftShadowTexture());
            skinSpeakerHalo.style.unitySliceLeft = SoftShadowBlur;
            skinSpeakerHalo.style.unitySliceTop = SoftShadowBlur;
            skinSpeakerHalo.style.unitySliceRight = SoftShadowBlur;
            skinSpeakerHalo.style.unitySliceBottom = SoftShadowBlur;
            narrativeDialogueOverlay.Insert(narrativeDialogueOverlay.IndexOf(narrativeSpeakerLabel), skinSpeakerHalo);
            narrativeSpeakerLabel.RegisterCallback<GeometryChangedEvent>(_ => ScheduleExplorationSkinLayout());
        }

        ScheduleExplorationSkinLayout();
    }

    private const string LayoutBackgroundLayerName = "__ui-layout-background"; // UILayoutRuntimeApplier.BackgroundLayerName

    // Пересчёт — по изменению размеров, а не каждый кадр и не на каждую точку.
    private void ScheduleExplorationSkinLayout()
    {
        if (skinLayoutScheduled || narrativeDialogueOverlay == null)
            return;
        skinLayoutScheduled = true;
        narrativeDialogueOverlay.schedule.Execute(() =>
        {
            skinLayoutScheduled = false;
            LayoutExplorationSkin();
        });
    }

    private void LayoutExplorationSkin()
    {
        if (narrativeDialogueOverlay == null || !narrativeDialogueOverlay.ClassListContains(SkinOverlayClass))
            return;
        VisualElement panel = narrativeDialogueOverlay.Q<VisualElement>("narrative-dialogue-panel");
        Rect screen = narrativeDialogueOverlay.layout;
        if (panel == null || screen.width < 1f || screen.height < 1f)
            return;
        float scale = screen.height / UILayoutExplorationArt.DialogueSkinReferenceHeight;
        Rect panelRect = panel.layout;

        // Рисунок панели из UI Конструктора лежит между тканью и фаской.
        VisualElement background = panel.Q<VisualElement>(LayoutBackgroundLayerName);
        if (skinPanelFill != null && background?.parent == panel && panel.IndexOf(background) < panel.IndexOf(skinPanelFill))
            skinPanelFill.PlaceBehind(background);

        // Фаска — по видимой части панели (панель раскладки выходит за край экрана).
        if (skinPanelFrame != null)
        {
            skinPanelFrame.style.top = Mathf.Max(0f, -panelRect.y);
            skinPanelFrame.style.bottom = Mathf.Max(0f, panelRect.yMax - screen.height);
            skinPanelFrame.style.unitySliceScale = scale;
        }

        LayoutExplorationRail(panelRect, screen, scale);
        LayoutExplorationPortraitSkin(scale);
        LayoutExplorationSpeakerHalo(scale);
    }

    // Затемнение — по фактическому тексту имени и его выравниванию: сплошная
    // середина чуть уже строки, мягкий край выходит за буквы.
    private void LayoutExplorationSpeakerHalo(float scale)
    {
        if (skinSpeakerHalo == null || narrativeSpeakerLabel == null)
            return;
        if (!TryGetNarrativeSpeakerTextBounds(out Rect textBounds))
        {
            skinSpeakerHalo.style.display = DisplayStyle.None;
            return;
        }
        float blur = SkinSpeakerHaloBlur * scale;
        float coreInset = textBounds.height * 0.1f;
        skinSpeakerHalo.style.display = StyleKeyword.Null;
        skinSpeakerHalo.style.left = textBounds.x + coreInset - blur;
        skinSpeakerHalo.style.width = Mathf.Max(0f, textBounds.width - coreInset * 2f) + blur * 2f;
        skinSpeakerHalo.style.top = textBounds.y + coreInset - blur;
        skinSpeakerHalo.style.height = textBounds.height * 0.8f + blur * 2f;
        skinSpeakerHalo.style.unitySliceScale = blur / SoftShadowBlur;
    }

    private bool TryGetNarrativeSpeakerTextBounds(out Rect bounds)
    {
        bounds = default;
        if (narrativeSpeakerLabel == null || string.IsNullOrEmpty(narrativeSpeakerLabel.text) ||
            narrativeSpeakerLabel.resolvedStyle.display != DisplayStyle.Flex)
            return false;

        Rect label = narrativeSpeakerLabel.contentRect;
        label.position += narrativeSpeakerLabel.layout.position;
        if (!(label.width >= 1f && label.height >= 1f))
            return false;
        Vector2 measured = narrativeSpeakerLabel.MeasureTextSize(narrativeSpeakerLabel.text,
            label.width, VisualElement.MeasureMode.AtMost, 0f, VisualElement.MeasureMode.Undefined);
        Vector2 size = Vector2.Min(label.size, measured);
        TextAnchor anchor = narrativeSpeakerLabel.resolvedStyle.unityTextAlign;
        float x = anchor switch
        {
            TextAnchor.UpperRight or TextAnchor.MiddleRight or TextAnchor.LowerRight => label.xMax - size.x,
            TextAnchor.UpperCenter or TextAnchor.MiddleCenter or TextAnchor.LowerCenter => label.center.x - size.x * 0.5f,
            _ => label.x
        };
        float y = anchor switch
        {
            TextAnchor.LowerLeft or TextAnchor.LowerCenter or TextAnchor.LowerRight => label.yMax - size.y,
            TextAnchor.MiddleLeft or TextAnchor.MiddleCenter or TextAnchor.MiddleRight => label.center.y - size.y * 0.5f,
            _ => label.y
        };
        bounds = new Rect(new Vector2(x, y), size);
        return true;
    }

    // Тесьма — у правой границы панели, целиком в правом отступе до края окна.
    private void LayoutExplorationRail(Rect panelRect, Rect screen, float scale)
    {
        if (skinRail == null)
            return;
        float gap = screen.width - panelRect.xMax;
        float width = Mathf.Min(SkinRailWidth * scale, gap);
        if (width < 6f)
        {
            skinRail.style.display = DisplayStyle.None;
            return;
        }
        skinRail.style.display = StyleKeyword.Null;
        skinRail.style.left = panelRect.xMax;
        skinRail.style.top = 0f;
        skinRail.style.width = width;
        skinRail.style.height = screen.height;
        float railScale = width / SkinRailWidth;
        skinRail.style.unitySliceScale = railScale;

        // Сначала — сколько полных мотивов помещается, затем ряд по центру.
        float edge = SkinRailEdge * railScale;
        float motifHeight = width * SkinMotifAspect;
        int count = Mathf.Max(0, Mathf.FloorToInt((screen.height - 2f * edge) / motifHeight));
        if (count != skinMotifCount || Mathf.Abs(motifHeight - skinMotifHeight) > 0.01f)
        {
            skinRailMotifs.Clear();
            for (int i = 0; i < count; i++)
            {
                VisualElement motif = SkinLayer("text-exploration-skin-rail-motif", "text-exploration-skin-rail-motif");
                motif.style.width = width;
                motif.style.height = motifHeight;
                skinRailMotifs.Add(motif);
            }
            skinMotifCount = count;
            skinMotifHeight = motifHeight;
        }
        skinRailMotifs.style.top = (screen.height - count * motifHeight) * 0.5f;
    }

    // Рамка врезки повторяет живой прямоугольник рассказчика; скрыт он — скрыта и она.
    private void LayoutExplorationPortraitSkin(float scale)
    {
        if (skinPortrait == null || narrativePortrait == null)
            return;
        Rect frame = narrativePortrait.layout;
        bool visible = narrativePortrait.resolvedStyle.display == DisplayStyle.Flex && frame.width > 1f && frame.height > 1f;
        if (!visible)
        {
            skinPortrait.style.display = DisplayStyle.None;
            if (skinPortraitShadow != null)
                skinPortraitShadow.style.display = DisplayStyle.None;
            return;
        }
        // У PNG рамки по внешнему краю прозрачная кромка, а угол скруглён:
        // рамка выносится на кромку, чтобы её край лёг ровно по краю картинки,
        // а углы картинки скругляет USS (иначе они торчат из-под рамки).
        float outset = UILayoutExplorationArt.NarratorFrameOutset * scale;
        skinPortrait.style.display = StyleKeyword.Null;
        skinPortrait.style.left = frame.x - outset;
        skinPortrait.style.top = frame.y - outset;
        skinPortrait.style.width = frame.width + outset * 2f;
        skinPortrait.style.height = frame.height + outset * 2f;
        skinPortraitFrame.style.unitySliceScale = scale;
        if (skinPortraitFrame.style.backgroundImage.value.texture == null)
        {
            skinPortraitFrame.style.borderLeftWidth = skinPortraitFrame.style.borderRightWidth =
                skinPortraitFrame.style.borderTopWidth = skinPortraitFrame.style.borderBottomWidth = Mathf.Max(1f, 2f * scale);
        }
        if (skinUnknown != null)
        {
            // Ровно по прямоугольнику картинки (внутри вынесенной рамки).
            skinUnknown.style.left = outset;
            skinUnknown.style.top = outset;
            skinUnknown.style.right = outset;
            skinUnknown.style.bottom = outset;
        }
        skinEmbroidery.style.left = SkinEmbroideryInset * scale;
        skinEmbroidery.style.top = SkinEmbroideryInset * scale;
        skinEmbroidery.style.width = SkinEmbroideryWidth * scale;
        skinEmbroidery.style.height = SkinEmbroideryHeight * scale;

        if (skinPortraitShadow != null)
        {
            // Сплошная часть совпадает с рамкой и сдвинута вниз-вправо; размытие —
            // поля нарезки, растянутые на SkinPortraitShadowBlur.
            float blur = SkinPortraitShadowBlur * scale;
            float dx = SkinPortraitShadowOffsetX * scale;
            float dy = SkinPortraitShadowOffsetY * scale;
            skinPortraitShadow.style.display = StyleKeyword.Null;
            skinPortraitShadow.style.left = frame.x - outset - blur + dx;
            skinPortraitShadow.style.top = frame.y - outset - blur + dy;
            skinPortraitShadow.style.width = frame.width + (outset + blur) * 2f;
            skinPortraitShadow.style.height = frame.height + (outset + blur) * 2f;
            skinPortraitShadow.style.unitySliceScale = blur / SoftShadowBlur;
        }
    }

    private static void ApplyNarratorFrameTexture(VisualElement frame, Texture2D texture)
    {
        if (texture != null)
        {
            frame.style.backgroundImage = new StyleBackground(texture);
            frame.style.unitySliceLeft = frame.style.unitySliceRight =
                frame.style.unitySliceTop = frame.style.unitySliceBottom = UILayoutExplorationArt.NarratorFrameSlice;
            return;
        }

        frame.style.borderLeftColor = frame.style.borderRightColor =
            frame.style.borderTopColor = frame.style.borderBottomColor = UILayoutExplorationArt.NarratorFrameFallbackColor;
    }

    // Мягкая тень: чёрный квадрат с гауссовым спадом альфы к краям; центр
    // сплошной, поля нарезки — зона размытия. Создаётся один раз в памяти.
    private const int SoftShadowBlur = 32;
    private static Texture2D softShadowTexture;

    private static Texture2D SoftShadowTexture()
    {
        if (softShadowTexture != null)
            return softShadowTexture;
        const int core = 8;
        int size = SoftShadowBlur * 2 + core;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "ExplorationSoftShadow",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave
        };
        float sigma = SoftShadowBlur / 2.6f;
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float cx = x + 0.5f, cy = y + 0.5f;
                float dx = Mathf.Max(0f, Mathf.Max(SoftShadowBlur - cx, cx - (SoftShadowBlur + core)));
                float dy = Mathf.Max(0f, Mathf.Max(SoftShadowBlur - cy, cy - (SoftShadowBlur + core)));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Exp(-(d * d) / (2f * sigma * sigma));
                pixels[y * size + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        softShadowTexture = texture;
        return texture;
    }

}
