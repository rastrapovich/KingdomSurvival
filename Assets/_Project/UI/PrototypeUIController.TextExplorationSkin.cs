using UnityEngine;
using UnityEngine.UIElements;

// Оформление окна исследования места (набор «Старая шахта», 30.11.2026).
// Только декоративные слои вокруг уже работающих элементов общего окна
// диалога: матовый фон и фаска панели, тесьма у правой границы панели,
// рамка и вышитый уголок врезки рассказчика, тень под именем. Картинки и
// поля нарезки — TextExploration.uss (класс темы
// .narrative-dialogue-overlay--exploration); здесь — только создание слоёв
// один раз и их геометрия по живой раскладке. Позиции и размеры панели,
// врезки, имени и кнопок не меняются. Декор не ловит клики и фокус и живёт
// вне очищаемых контейнеров истории и кнопок.
public partial class PrototypeUIController
{
    private const string SkinClass = "text-exploration-skin";
    private const string SkinPanelFillName = "text-exploration-skin-panel-fill";
    private const string SkinPanelFrameName = "text-exploration-skin-panel-frame";
    private const string SkinRailName = "text-exploration-skin-rail";
    private const string SkinPortraitName = "text-exploration-skin-portrait";
    private const string SkinSpeakerShadowName = "text-exploration-skin-speaker-shadow";

    // Мерки выбранного макета (1677 × 938): по ним считается общий масштаб
    // декора относительно высоты окна.
    private const float SkinMockupHeight = 938f;
    private const float SkinRailWidth = 33f;
    private const float SkinRailEdge = 5f;
    private const float SkinMotifAspect = 192f / 136f;
    private const float SkinEmbroideryWidth = 66f;
    private const float SkinEmbroideryHeight = 62f;
    private const float SkinEmbroideryInset = 8f;
    private const float SkinPortraitFrameMargin = 2f; // прозрачная кромка portrait_frame_9slice.png и полупрозрачный край фаски
    private const float SkinShadowHeight = 58f;
    private const float SkinShadowPad = 22f;

    private VisualElement skinPanelFill;
    private VisualElement skinPanelFrame;
    private VisualElement skinRail;
    private VisualElement skinRailMotifs;
    private VisualElement skinPortrait;
    private VisualElement skinEmbroidery;
    private VisualElement skinPortraitFrame;
    private VisualElement skinSpeakerShadow;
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
            int index = IndexAfterLayoutBackground(panel);
            panel.Insert(index, skinPanelFill);
            panel.Insert(index + 1, skinPanelFrame);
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
            skinPortrait.Add(skinEmbroidery);
            skinPortrait.Add(skinPortraitFrame);
            narrativeDialogueOverlay.Insert(narrativeDialogueOverlay.IndexOf(narrativePortrait) + 1, skinPortrait);
            narrativePortrait.RegisterCallback<GeometryChangedEvent>(_ => ScheduleExplorationSkinLayout());
        }

        if (narrativeSpeakerLabel != null && (skinSpeakerShadow == null || skinSpeakerShadow.parent != narrativeDialogueOverlay))
        {
            skinSpeakerShadow?.RemoveFromHierarchy();
            skinSpeakerShadow = SkinLayer(SkinSpeakerShadowName, "text-exploration-skin-speaker-shadow");
            narrativeDialogueOverlay.Insert(narrativeDialogueOverlay.IndexOf(narrativeSpeakerLabel), skinSpeakerShadow);
            narrativeSpeakerLabel.RegisterCallback<GeometryChangedEvent>(_ => ScheduleExplorationSkinLayout());
        }

        ScheduleExplorationSkinLayout();
    }

    // Фон из UI Конструктора (если у панели задан рисунок) остаётся самым нижним.
    private const string LayoutBackgroundLayerName = "__ui-layout-background"; // UILayoutRuntimeApplier.BackgroundLayerName

    private static int IndexAfterLayoutBackground(VisualElement panel)
    {
        VisualElement background = panel.Q<VisualElement>(LayoutBackgroundLayerName);
        return background != null && background.parent == panel ? panel.IndexOf(background) + 1 : 0;
    }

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
        if (narrativeDialogueOverlay == null || !narrativeDialogueOverlay.ClassListContains(ExplorationOverlayClass))
            return;
        VisualElement panel = narrativeDialogueOverlay.Q<VisualElement>("narrative-dialogue-panel");
        Rect screen = narrativeDialogueOverlay.layout;
        if (panel == null || screen.width < 1f || screen.height < 1f)
            return;
        float scale = screen.height / SkinMockupHeight;
        Rect panelRect = panel.layout;

        // Фаска — по видимой части панели (панель раскладки выходит за край экрана).
        if (skinPanelFrame != null)
        {
            skinPanelFrame.style.top = Mathf.Max(0f, -panelRect.y);
            skinPanelFrame.style.bottom = Mathf.Max(0f, panelRect.yMax - screen.height);
            skinPanelFrame.style.unitySliceScale = scale;
        }

        LayoutExplorationRail(panelRect, screen, scale);
        LayoutExplorationPortraitSkin(scale);
        LayoutExplorationSpeakerShadow(scale);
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
            return;
        }
        // У PNG рамки по внешнему краю прозрачная кромка, а угол скруглён:
        // рамка выносится на кромку, чтобы её край лёг ровно по краю картинки,
        // а углы картинки скругляет USS (иначе они торчат из-под рамки).
        float outset = SkinPortraitFrameMargin * scale;
        skinPortrait.style.display = StyleKeyword.Null;
        skinPortrait.style.left = frame.x - outset;
        skinPortrait.style.top = frame.y - outset;
        skinPortrait.style.width = frame.width + outset * 2f;
        skinPortrait.style.height = frame.height + outset * 2f;
        skinPortraitFrame.style.unitySliceScale = scale;
        skinEmbroidery.style.left = SkinEmbroideryInset * scale;
        skinEmbroidery.style.top = SkinEmbroideryInset * scale;
        skinEmbroidery.style.width = SkinEmbroideryWidth * scale;
        skinEmbroidery.style.height = SkinEmbroideryHeight * scale;
    }

    // Тень — под фактическим текстом имени, по его выравниванию.
    private void LayoutExplorationSpeakerShadow(float scale)
    {
        if (skinSpeakerShadow == null || narrativeSpeakerLabel == null)
            return;
        Rect label = narrativeSpeakerLabel.layout;
        string text = narrativeSpeakerLabel.text;
        if (string.IsNullOrEmpty(text) || label.width < 1f || narrativeSpeakerLabel.resolvedStyle.display != DisplayStyle.Flex)
        {
            skinSpeakerShadow.style.display = DisplayStyle.None;
            return;
        }
        float textWidth = Mathf.Min(label.width,
            narrativeSpeakerLabel.MeasureTextSize(text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x);
        float x;
        switch (narrativeSpeakerLabel.resolvedStyle.unityTextAlign)
        {
            case TextAnchor.UpperRight:
            case TextAnchor.MiddleRight:
            case TextAnchor.LowerRight:
                x = label.xMax - textWidth;
                break;
            case TextAnchor.UpperCenter:
            case TextAnchor.MiddleCenter:
            case TextAnchor.LowerCenter:
                x = label.center.x - textWidth * 0.5f;
                break;
            default:
                x = label.x;
                break;
        }
        float pad = SkinShadowPad * scale;
        float height = Mathf.Max(label.height, SkinShadowHeight * scale);
        skinSpeakerShadow.style.display = StyleKeyword.Null;
        skinSpeakerShadow.style.left = x - pad;
        skinSpeakerShadow.style.width = textWidth + pad * 2f;
        skinSpeakerShadow.style.top = label.center.y - height * 0.5f;
        skinSpeakerShadow.style.height = height;
    }
}
