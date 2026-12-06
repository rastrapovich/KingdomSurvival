using UnityEngine;
using UnityEngine.UIElements;

// 06.12.2026: чрезвычайное событие на карте (происшествие, решение) сначала
// вспыхивает «!» над героем — в духе вспышки открытия точек: тёплый ореол,
// расходящиеся кольца, знак выскакивает и пульсирует; затем открывается
// окно события. Длительность — DialogueAnimationSettings.AlertSeconds (0 —
// сразу окно). Найденное место и уведомления о прибытии — без вспышки.
public partial class PrototypeUIController
{
    private object eventAlertDoneFor;
    private object eventAlertRunningFor;
    private float eventAlertStart;
    private float eventAlertT;
    private VisualElement eventAlertElement;
    private Label eventAlertMark;

    private static readonly Color EventAlertWarm = new Color(1f, 0.78f, 0.35f);
    private static readonly Color EventAlertCore = new Color(0.62f, 0.12f, 0.06f);

    private object CurrentEmergencyKey =>
        openedDecision != null && openedDecision.DefinitionId != LocationDiscoveredDefinitionId ? openedDecision
        : openedIncident != null ? (object)openedIncident
        : null;

    // True — окно события ждёт конца вспышки.
    private bool HoldEventForAlert()
    {
        float seconds = DialogueAnimationSettings.Current.AlertSeconds;
        object key = CurrentEmergencyKey;
        if (seconds <= 0f || key == null || !IsWorldMapScreenOpen || ReferenceEquals(key, eventAlertDoneFor))
            return false;
        if (!ReferenceEquals(key, eventAlertRunningFor))
            StartEventAlert(key);
        return true;
    }

    private void StartEventAlert(object key)
    {
        eventAlertRunningFor = key;
        eventAlertStart = Time.realtimeSinceStartup;
        eventAlertT = 0f;
        EnsureEventAlertElement();
        if (eventAlertElement == null)
        {
            eventAlertDoneFor = key;
            eventAlertRunningFor = null;
            return;
        }
        eventAlertElement.style.display = DisplayStyle.Flex;
        eventAlertElement.BringToFront();
        PositionEventAlert();
    }

    private void TickEventAlert()
    {
        if (eventAlertRunningFor == null || eventAlertElement == null)
            return;
        float seconds = Mathf.Max(0.05f, DialogueAnimationSettings.Current.AlertSeconds);
        eventAlertT = Mathf.Clamp01((Time.realtimeSinceStartup - eventAlertStart) / seconds);
        // Событие сняли, пока шла вспышка, — вспышку тоже.
        if (!ReferenceEquals(CurrentEmergencyKey, eventAlertRunningFor) || !IsWorldMapScreenOpen)
            eventAlertT = 1f;
        PositionEventAlert();
        float pop = eventAlertT < 0.12f ? Mathf.Lerp(0.3f, 1.25f, eventAlertT / 0.12f)
            : eventAlertT < 0.22f ? Mathf.Lerp(1.25f, 1f, (eventAlertT - 0.12f) / 0.1f)
            : 1f + 0.08f * Mathf.Sin((eventAlertT - 0.22f) * Mathf.PI * 6f);
        float fade = eventAlertT > 0.85f ? 1f - (eventAlertT - 0.85f) / 0.15f : 1f;
        if (eventAlertMark != null)
        {
            eventAlertMark.style.scale = new Scale(new Vector3(pop, pop, 1f));
            eventAlertMark.style.opacity = fade;
        }
        eventAlertElement.MarkDirtyRepaint();
        if (eventAlertT >= 1f)
        {
            eventAlertDoneFor = eventAlertRunningFor;
            eventAlertRunningFor = null;
            eventAlertElement.style.display = DisplayStyle.None;
        }
    }

    private void EnsureEventAlertElement()
    {
        if (eventAlertElement != null || worldMapViewport == null)
            return;
        eventAlertElement = new VisualElement { name = "world-map-event-alert", pickingMode = PickingMode.Ignore };
        eventAlertElement.style.position = Position.Absolute;
        eventAlertElement.style.width = 160f;
        eventAlertElement.style.height = 160f;
        eventAlertElement.style.display = DisplayStyle.None;
        eventAlertElement.generateVisualContent += DrawEventAlert;
        eventAlertMark = new Label("!") { pickingMode = PickingMode.Ignore };
        eventAlertMark.style.position = Position.Absolute;
        eventAlertMark.style.left = 0f;
        eventAlertMark.style.right = 0f;
        eventAlertMark.style.top = 0f;
        eventAlertMark.style.bottom = 0f;
        eventAlertMark.style.unityTextAlign = TextAnchor.MiddleCenter;
        eventAlertMark.style.fontSize = 64;
        eventAlertMark.style.unityFontStyleAndWeight = FontStyle.Bold;
        eventAlertMark.style.color = new Color(1f, 0.95f, 0.82f);
        eventAlertMark.style.unityTextOutlineColor = EventAlertCore;
        eventAlertMark.style.unityTextOutlineWidth = 0.25f;
        eventAlertElement.Add(eventAlertMark);
        worldMapViewport.Add(eventAlertElement);
    }

    // Над героем (или в центре карты без похода).
    private void PositionEventAlert()
    {
        if (eventAlertElement == null || worldMapViewport == null)
            return;
        Vector2 at;
        ExpeditionData expedition = gameState?.ActiveExpedition;
        if (expedition != null)
            at = MapPercentToWorldMapViewport(expedition.CurrentMapXPercent, expedition.CurrentMapYPercent);
        else
            at = new Vector2(worldMapViewport.resolvedStyle.width * 0.5f, worldMapViewport.resolvedStyle.height * 0.5f);
        eventAlertElement.style.left = at.x - 80f;
        eventAlertElement.style.top = at.y - 80f - Mathf.Clamp(46f * worldMapZoom, 40f, 140f);
    }

    private void DrawEventAlert(MeshGenerationContext context)
    {
        if (eventAlertRunningFor == null)
            return;
        Painter2D p = context.painter2D;
        Vector2 c = new Vector2(80f, 80f);
        float t = eventAlertT;
        float fade = t > 0.85f ? 1f - (t - 0.85f) / 0.15f : 1f;
        // Ореол: несколько мягких дисков.
        float glow = Mathf.Clamp01(t / 0.1f) * fade * (0.75f + 0.25f * Mathf.Sin(t * Mathf.PI * 8f));
        for (int i = 4; i >= 1; i--)
        {
            Color g = EventAlertWarm;
            g.a = 0.07f * i * glow;
            p.fillColor = g;
            p.BeginPath();
            p.Arc(c, 18f + i * 9f, 0f, 360f);
            p.Fill();
        }
        // Три расходящихся кольца.
        for (int k = 0; k < 3; k++)
        {
            float local = (t - k * 0.22f) / 0.5f;
            if (local <= 0f || local >= 1f)
                continue;
            Color ring = EventAlertWarm;
            ring.a = (1f - local) * 0.85f * fade;
            p.strokeColor = ring;
            p.lineWidth = Mathf.Lerp(5f, 1f, local);
            p.BeginPath();
            p.Arc(c, Mathf.Lerp(20f, 76f, local), 0f, 360f);
            p.Stroke();
        }
        // Ядро под знаком.
        Color core = EventAlertCore;
        core.a = 0.85f * fade * Mathf.Clamp01(t / 0.08f);
        p.fillColor = core;
        p.BeginPath();
        p.Arc(c, 26f, 0f, 360f);
        p.Fill();
        Color edge = EventAlertWarm;
        edge.a = fade;
        p.strokeColor = edge;
        p.lineWidth = 3f;
        p.BeginPath();
        p.Arc(c, 26f, 0f, 360f);
        p.Stroke();
    }
}
