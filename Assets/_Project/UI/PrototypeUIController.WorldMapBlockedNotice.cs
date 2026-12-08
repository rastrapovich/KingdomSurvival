using KingdomSurvival.MapLabBridge;
using UnityEngine;
using UnityEngine.UIElements;

// Надпись у точки клика, когда туда не пройти: за краем карты — «Дальше —
// край карты», на непроходимой местности — короткая причина. Подпись
// всплывает, держится и тает; повторный клик перезапускает её.
public partial class PrototypeUIController
{
    private const float WorldMapBlockedNoticeSeconds = 2.2f;
    private const float WorldMapBlockedNoticeFadeSeconds = 0.6f;

    private Label worldMapBlockedNotice;
    private float worldMapBlockedNoticeStartedAt = -1f;
    private Vector2 worldMapBlockedNoticePercent;

    // Клик по карте: точка за краем или на непроходимой местности — надпись.
    // Возвращает true, если надпись показана.
    private bool ShowWorldMapBlockedNoticeIfNeeded(Vector2 panelPosition, Vector2 clampedPercent)
    {
        string text = WorldMapBlockedText(panelPosition, clampedPercent);
        if (text == null)
            return false;
        ShowWorldMapBlockedNotice(text, clampedPercent);
        return true;
    }

    private string WorldMapBlockedText(Vector2 panelPosition, Vector2 clampedPercent)
    {
        if (worldMap == null)
            return null;
        Vector2 local = worldMap.WorldToLocal(panelPosition);
        float width = Mathf.Max(1f, worldMapCanvasWidth > 0f ? worldMapCanvasWidth : worldMap.resolvedStyle.width);
        float height = Mathf.Max(1f, worldMapCanvasHeight > 0f ? worldMapCanvasHeight : worldMap.resolvedStyle.height);
        float xPercent = local.x / width * 100f;
        float yPercent = local.y / height * 100f;
        MapLabGameLive.World world = MapLabGameLive.Current;
        if (worldMapMapLab != null && world != null && world.Ready)
            yPercent = MapLabGameLive.GroundYFromScreenY(world, WorldMapNavigation.ClampMapX(xPercent), yPercent);

        // Точка срезана к краю — за ней ходить нельзя.
        const float tolerance = 0.05f;
        if (Mathf.Abs(xPercent - clampedPercent.x) > tolerance || Mathf.Abs(yPercent - clampedPercent.y) > tolerance)
            return "Дальше — край карты.";

        // Клик в бездну (клетка пустоты или нарисованный срез) — край карты.
        if (WorldMapNavigation.IsVoidAtPercent(clampedPercent.x, clampedPercent.y))
            return "Дальше — край карты.";
        if (WorldMapNavigation.IsTraversableAtPercent(clampedPercent.x, clampedPercent.y))
            return null;
        switch (WorldMapNavigation.GetTerrainAtPercent(clampedPercent.x, clampedPercent.y))
        {
            case WorldMapGameplayTerrainType.Water:
                return "Вброд тут не перейти.";
            case WorldMapGameplayTerrainType.Mountains:
            case WorldMapGameplayTerrainType.Cliffs:
                return "Туда не забраться.";
            default:
                return "Туда не пройти.";
        }
    }

    private void ShowWorldMapBlockedNotice(string text, Vector2 percent)
    {
        if (worldMapViewport == null)
            return;
        if (worldMapBlockedNotice == null || worldMapBlockedNotice.parent != worldMapViewport)
        {
            worldMapBlockedNotice = new Label { name = "world-map-blocked-notice", pickingMode = PickingMode.Ignore };
            IStyle s = worldMapBlockedNotice.style;
            s.position = Position.Absolute;
            s.left = 0f;
            s.top = 0f;
            s.fontSize = 20f;
            s.unityFontStyleAndWeight = FontStyle.Bold;
            s.color = new Color(0.97f, 0.91f, 0.74f, 1f);
            s.unityTextOutlineColor = new Color(0.12f, 0.09f, 0.05f, 0.9f);
            s.unityTextOutlineWidth = 0.6f;
            s.textShadow = new TextShadow { offset = new Vector2(1f, 2f), blurRadius = 3f, color = new Color(0f, 0f, 0f, 0.65f) };
            s.whiteSpace = WhiteSpace.NoWrap;
            s.unityTextAlign = TextAnchor.MiddleCenter;
            s.display = DisplayStyle.None;
            worldMapViewport.Add(worldMapBlockedNotice);
        }
        worldMapBlockedNotice.text = text;
        worldMapBlockedNoticePercent = percent;
        worldMapBlockedNoticeStartedAt = Time.realtimeSinceStartup;
        worldMapBlockedNotice.BringToFront();
        KeepWorldMapInspectionCardOnTop();
    }

    private void TickWorldMapBlockedNotice(float now)
    {
        if (worldMapBlockedNotice == null)
            return;
        float elapsed = now - worldMapBlockedNoticeStartedAt;
        if (worldMapBlockedNoticeStartedAt < 0f || elapsed >= WorldMapBlockedNoticeSeconds || !IsWorldMapScreenOpen)
        {
            if (worldMapBlockedNotice.style.display != DisplayStyle.None)
                worldMapBlockedNotice.style.display = DisplayStyle.None;
            return;
        }

        // Всплывает чуть вверх; последние доли секунды тает.
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.35f));
        float fade = Mathf.Clamp01((WorldMapBlockedNoticeSeconds - elapsed) / WorldMapBlockedNoticeFadeSeconds);
        Vector2 at = MapPercentToWorldMapViewport(worldMapBlockedNoticePercent.x, worldMapBlockedNoticePercent.y);
        worldMapBlockedNotice.style.display = DisplayStyle.Flex;
        worldMapBlockedNotice.style.opacity = rise * fade;
        float w = worldMapBlockedNotice.resolvedStyle.width;
        float h = worldMapBlockedNotice.resolvedStyle.height;
        if (float.IsNaN(w)) w = 0f;
        if (float.IsNaN(h)) h = 0f;
        worldMapBlockedNotice.style.translate = new Translate(at.x - w * 0.5f, at.y - h - 14f - rise * 18f);
    }
}
