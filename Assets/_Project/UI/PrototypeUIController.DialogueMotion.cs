using UnityEngine;
using UnityEngine.UIElements;

// 06.12.2026: появление диалогового окна — одно правило для всех окон слоя
// narrative-dialogue-overlay (разговоры, места, поселения, события). Окно
// выезжает сверху вниз и мягко встаёт на место, затем сверху падает портрет
// (с подписью говорящего) и «приземляется» короткой пружинкой. Длительности —
// DialogueAnimationSettings. Анимация меняет только translate/opacity панели
// и портрета; изображение и кадр портрета (защищённый конвейер) не трогаются.
// Закрытие анимируется отдельно — HideNarrativeOverlayAnimated.
public partial class PrototypeUIController
{
    private bool dialogueMotionWasShown;
    private float dialogueMotionTime = -1f;
    private float dialogueMotionLast;
    private IVisualElementScheduledItem dialogueMotionTicker;
    private VisualElement dialogueMotionPanel;

    // Запускается при привязке слоя диалога: тик — в обновлении панели UI,
    // до раскладки и отрисовки, поэтому первый кадр уже со сдвигом.
    private void EnsureDialogueMotion()
    {
        if (dialogueMotionTicker != null || narrativeDialogueOverlay == null)
            return;
        dialogueMotionPanel = narrativeDialogueOverlay.Q<VisualElement>("narrative-dialogue-panel");
        dialogueMotionLast = Time.realtimeSinceStartup;
        dialogueMotionTicker = narrativeDialogueOverlay.schedule.Execute(TickDialogueMotion).Every(0);
    }

    private bool NarrativeOverlayShownInline =>
        narrativeDialogueOverlay != null &&
        narrativeDialogueOverlay.style.display.keyword == StyleKeyword.Undefined &&
        narrativeDialogueOverlay.style.display.value == DisplayStyle.Flex;

    private void TickDialogueMotion()
    {
        TickDialogueExitWatch();
        TickDialogueChoicesScroll();
        float now = Time.realtimeSinceStartup;
        float dt = Mathf.Clamp(now - dialogueMotionLast, 0f, 0.1f);
        dialogueMotionLast = now;
        bool shown = NarrativeOverlayShownInline;
        if (shown && !dialogueMotionWasShown)
            dialogueMotionTime = 0f;
        dialogueMotionWasShown = shown;
        if (!shown || dialogueMotionTime < 0f)
            return;

        DialogueAnimationSettings s = DialogueAnimationSettings.Current;
        dialogueMotionTime += dt;
        float panelT = Mathf.Clamp01(dialogueMotionTime / Mathf.Max(0.01f, s.PanelEnterSeconds));
        float portraitStart = s.PanelEnterSeconds + s.PortraitDelaySeconds;
        float portraitT = Mathf.Clamp01((dialogueMotionTime - portraitStart) / Mathf.Max(0.01f, s.PortraitDropSeconds));

        if (dialogueMotionPanel != null)
            dialogueMotionPanel.style.translate = new Translate(Length.Percent(0f), Length.Percent(-130f * (1f - EaseOutCubic(panelT))));
        // Портрет падает одним блоком со своей рамкой, вышивкой, тенью и
        // подложкой подписи (слои оформления — соседи портрета, раскладка их
        // не сдвигает): общий сдвиг в пикселях от высоты портрета.
        float portraitHeight = narrativePortrait != null && !float.IsNaN(narrativePortrait.layout.height)
            ? narrativePortrait.layout.height
            : 0f;
        if (portraitHeight < 1f)
            portraitHeight = 300f;
        float drop = -1.4f * portraitHeight * (1f - EaseOutBack(portraitT, s.PortraitBounce));
        float fade = Mathf.Clamp01(portraitT * 4f);
        foreach (VisualElement element in DialogueMotionPortraitBlock())
            ApplyDialogueMotionPortrait(element, drop, fade);

        if (panelT >= 1f && portraitT >= 1f)
        {
            dialogueMotionTime = -1f;
            if (dialogueMotionPanel != null)
                dialogueMotionPanel.style.translate = StyleKeyword.Null;
            foreach (VisualElement element in DialogueMotionPortraitBlock())
                ClearDialogueMotionPortrait(element);
        }
    }

    private System.Collections.Generic.IEnumerable<VisualElement> DialogueMotionPortraitBlock()
    {
        yield return narrativePortrait;
        yield return narrativeSpeakerLabel;
        yield return narrativeRoleLabel;
        yield return skinPortrait;
        yield return skinPortraitShadow;
        yield return skinSpeakerHalo;
    }

    private static void ApplyDialogueMotionPortrait(VisualElement element, float dropPixels, float opacity)
    {
        if (element == null)
            return;
        element.style.translate = new Translate(Length.Pixels(0f), Length.Pixels(dropPixels));
        element.style.opacity = opacity;
    }

    private static void ClearDialogueMotionPortrait(VisualElement element)
    {
        if (element == null)
            return;
        element.style.translate = StyleKeyword.Null;
        element.style.opacity = StyleKeyword.Null;
    }

    private static float EaseOutCubic(float t)
    {
        float u = 1f - t;
        return 1f - u * u * u;
    }

    private static float EaseOutBack(float t, float overshoot)
    {
        float c3 = overshoot + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + overshoot * u * u;
    }

    // ---------- Закрытие ----------

    private VisualElement dialogueExitGhost;

    // Слой уже скрыт логикой (display: none — её признак «окно закрыто»);
    // закрытие показывает снимок-призрак: копия панели уезжает вверх.
    private void PlayDialogueExitGhost()
    {
        if (dialogueMotionPanel == null || narrativeDialogueOverlay?.parent == null)
            return;
        Rect bounds = dialogueMotionPanel.worldBound;
        if (float.IsNaN(bounds.width) || bounds.width < 4f || bounds.height < 4f)
            return;
        dialogueExitGhost?.RemoveFromHierarchy();
        VisualElement parent = narrativeDialogueOverlay.parent;
        Rect local = parent.WorldToLocal(bounds);
        // Хозяин призрака — с классами слоя (оформление панели задают селекторы
        // слоя); затемнение слоя гаснет вместе с уезжающей панелью.
        VisualElement host = new VisualElement { name = "narrative-dialogue-exit-ghost", pickingMode = PickingMode.Ignore };
        foreach (string c in narrativeDialogueOverlay.GetClasses())
            host.AddToClassList(c);
        host.style.position = Position.Absolute;
        host.style.left = host.style.top = host.style.right = host.style.bottom = 0f;
        host.style.display = DisplayStyle.Flex;
        VisualElement ghost = new VisualElement { pickingMode = PickingMode.Ignore };
        foreach (string c in dialogueMotionPanel.GetClasses())
            ghost.AddToClassList(c);
        ghost.style.position = Position.Absolute;
        ghost.style.left = local.x;
        ghost.style.top = local.y;
        ghost.style.width = local.width;
        ghost.style.height = local.height;
        ghost.style.marginLeft = ghost.style.marginTop = ghost.style.marginRight = ghost.style.marginBottom = 0f;
        host.Add(ghost);
        parent.Add(host);
        dialogueExitGhost = host;
        float start = Time.realtimeSinceStartup;
        float seconds = Mathf.Max(0.01f, DialogueAnimationSettings.Current.PanelExitSeconds);
        ghost.schedule.Execute(timer =>
        {
            float t = Mathf.Clamp01((Time.realtimeSinceStartup - start) / seconds);
            float e = t * t;
            ghost.style.translate = new Translate(Length.Percent(0f), Length.Percent(-130f * e));
            host.style.opacity = 1f - e;
            if (t >= 1f)
            {
                host.RemoveFromHierarchy();
                if (dialogueExitGhost == host)
                    dialogueExitGhost = null;
            }
        }).Every(0).Until(() => host.parent == null);
    }

    // Тик слежения за закрытием: был показан — стал скрыт.
    private bool dialogueExitWatchShown;

    private void TickDialogueExitWatch()
    {
        bool shown = NarrativeOverlayShownInline;
        if (dialogueExitWatchShown && !shown)
            PlayDialogueExitGhost();
        if (shown && dialogueExitGhost != null)
        {
            dialogueExitGhost.RemoveFromHierarchy();
            dialogueExitGhost = null;
        }
        dialogueExitWatchShown = shown;
    }
}
