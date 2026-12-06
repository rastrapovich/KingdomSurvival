using KingdomSurvival.WorldMapVisual;
using UnityEngine;
using UnityEngine.UIElements;

// 06.12.2026: чрезвычайное событие на карте (происшествие, решение) сначала
// отмечается «!» над героем, затем открывается окно события. Знак — тот же
// рисованный «!» меток карты (WorldMapMarkerArt.Exclamation). Под ним —
// тёплое тушевое пятно с неровным краем и несколькими брызгами, без неона и
// бликов: знак падает сверху, приземляется с приплюснутостью, качнувшись,
// встаёт и растворяется вместе с пятном. Длительность —
// DialogueAnimationSettings.AlertSeconds (0 — сразу окно). Найденное место и
// уведомления о прибытии — без знака.
public partial class PrototypeUIController
{
    private const float EventAlertBox = 200f;
    private const float EventAlertMarkHeight = 64f;

    private object eventAlertDoneFor;
    private object eventAlertRunningFor;
    private float eventAlertStart;
    private float eventAlertT;
    private int eventAlertSeed;
    private VisualElement eventAlertElement;
    private VisualElement eventAlertMark;

    // Тушь: тёплый тёмно-коричневый; подмывка — охра.
    private static readonly Color EventAlertInk = new Color(0.22f, 0.12f, 0.07f);
    private static readonly Color EventAlertWash = new Color(0.86f, 0.62f, 0.33f);

    private object CurrentEmergencyKey =>
        openedDecision != null && openedDecision.DefinitionId != LocationDiscoveredDefinitionId ? openedDecision
        : openedIncident != null ? (object)openedIncident
        : null;

    // True — окно события ждёт конца знака.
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
        eventAlertSeed = Random.Range(0, 100000);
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
        ApplyEventAlertMark(0f);
    }

    private void TickEventAlert()
    {
        if (eventAlertRunningFor == null || eventAlertElement == null)
            return;
        float seconds = Mathf.Max(0.05f, DialogueAnimationSettings.Current.AlertSeconds);
        eventAlertT = Mathf.Clamp01((Time.realtimeSinceStartup - eventAlertStart) / seconds);
        // Событие сняли, пока шёл знак, — знак тоже.
        if (!ReferenceEquals(CurrentEmergencyKey, eventAlertRunningFor) || !IsWorldMapScreenOpen)
            eventAlertT = 1f;
        PositionEventAlert();
        ApplyEventAlertMark(eventAlertT);
        eventAlertElement.MarkDirtyRepaint();
        if (eventAlertT >= 1f)
        {
            eventAlertDoneFor = eventAlertRunningFor;
            eventAlertRunningFor = null;
            eventAlertElement.style.display = DisplayStyle.None;
        }
    }

    // Доли времени: падение, приземление, покачивание, стоит, растворение.
    private const float AlertFallEnd = 0.2f;
    private const float AlertSquashEnd = 0.3f;
    private const float AlertSettleEnd = 0.5f;
    private const float AlertDissolveStart = 0.78f;

    private static float EventAlertDissolve(float t) =>
        t <= AlertDissolveStart ? 0f : Mathf.Clamp01((t - AlertDissolveStart) / (1f - AlertDissolveStart));

    private void ApplyEventAlertMark(float t)
    {
        if (eventAlertMark == null)
            return;
        float y, sx, sy, angle;
        if (t < AlertFallEnd)
        {
            // Падает сверху, чуть вытянутый.
            float k = t / AlertFallEnd;
            y = -46f * (1f - k * k);
            sx = 0.9f;
            sy = 1.18f;
            angle = 0f;
        }
        else if (t < AlertSquashEnd)
        {
            // Приземлился: приплюснут, затем выпрямляется.
            float k = (t - AlertFallEnd) / (AlertSquashEnd - AlertFallEnd);
            float squash = Mathf.Sin(k * Mathf.PI);
            y = 0f;
            sx = Mathf.Lerp(0.9f, 1f, k) + 0.2f * squash;
            sy = Mathf.Lerp(1.18f, 1f, k) - 0.24f * squash;
            angle = 0f;
        }
        else
        {
            // Качнулся и встал; на растворении чуть всплывает.
            float k = (t - AlertSquashEnd) / (1f - AlertSquashEnd);
            float settle = t < AlertSettleEnd ? (t - AlertSquashEnd) / (AlertSettleEnd - AlertSquashEnd) : 1f;
            angle = 7f * Mathf.Exp(-4f * settle) * Mathf.Sin(settle * Mathf.PI * 3f);
            float dissolve = EventAlertDissolve(t);
            y = -10f * dissolve * dissolve;
            float breathe = 1f + 0.03f * Mathf.Sin(k * Mathf.PI * 2f) * (1f - dissolve);
            sx = sy = breathe + 0.06f * dissolve;
        }
        float opacity = Mathf.Clamp01(t / 0.06f) * (1f - EventAlertDissolve(t));
        eventAlertMark.style.translate = new Translate(Length.Pixels(0f), Length.Pixels(y));
        eventAlertMark.style.scale = new Scale(new Vector3(sx, sy, 1f));
        eventAlertMark.style.rotate = new Rotate(Angle.Degrees(angle));
        eventAlertMark.style.opacity = opacity;
    }

    private void EnsureEventAlertElement()
    {
        if (eventAlertElement != null || worldMapViewport == null)
            return;
        eventAlertElement = new VisualElement { name = "world-map-event-alert", pickingMode = PickingMode.Ignore };
        eventAlertElement.style.position = Position.Absolute;
        eventAlertElement.style.width = EventAlertBox;
        eventAlertElement.style.height = EventAlertBox;
        eventAlertElement.style.display = DisplayStyle.None;
        eventAlertElement.generateVisualContent += DrawEventAlert;

        WorldMapMarkerSymbol symbol = WorldMapMarkerArt.Load()?.Exclamation;
        if (symbol?.Texture != null)
        {
            // Рисованный «!» меток карты; видимая часть — EventAlertMarkHeight.
            Rect visible = symbol.Visible.height > 0.01f ? symbol.Visible : new Rect(0f, 0f, 1f, 1f);
            float size = EventAlertMarkHeight / visible.height;
            float aspect = symbol.Texture.height > 0 ? (float)symbol.Texture.width / symbol.Texture.height : 1f;
            float width = size * aspect;
            // Центр видимой части — в центре коробки; опора (низ знака) — для приплюскивания.
            float visibleCenterX = (visible.x + visible.width * 0.5f) * width;
            float visibleCenterY = (visible.y + visible.height * 0.5f) * size;
            float visibleBottom = (visible.y + visible.height) * size;
            VisualElement mark = new VisualElement { name = "world-map-event-alert-mark", pickingMode = PickingMode.Ignore };
            mark.style.position = Position.Absolute;
            mark.style.width = width;
            mark.style.height = size;
            mark.style.left = EventAlertBox * 0.5f - visibleCenterX;
            mark.style.top = EventAlertBox * 0.5f - visibleCenterY;
            mark.style.backgroundImage = new StyleBackground(Background.FromTexture2D(symbol.Texture));
            mark.style.transformOrigin = new TransformOrigin(Length.Pixels(visibleCenterX), Length.Pixels(visibleBottom));
            eventAlertMark = mark;
        }
        else
        {
            // Без рисунка меток — простой знак текстом.
            Label mark = new Label("!") { name = "world-map-event-alert-mark", pickingMode = PickingMode.Ignore };
            mark.style.position = Position.Absolute;
            mark.style.left = mark.style.right = mark.style.top = mark.style.bottom = 0f;
            mark.style.unityTextAlign = TextAnchor.MiddleCenter;
            mark.style.fontSize = 64;
            mark.style.unityFontStyleAndWeight = FontStyle.Bold;
            mark.style.color = new Color(0.95f, 0.86f, 0.66f);
            mark.style.unityTextOutlineColor = EventAlertInk;
            mark.style.unityTextOutlineWidth = 0.3f;
            mark.style.transformOrigin = new TransformOrigin(Length.Percent(50f), Length.Percent(70f));
            eventAlertMark = mark;
        }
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
        eventAlertElement.style.left = at.x - EventAlertBox * 0.5f;
        eventAlertElement.style.top = at.y - EventAlertBox * 0.5f - Mathf.Clamp(46f * worldMapZoom, 40f, 140f);
    }

    // Тушевое пятно: неровный край (сумма гармоник от зерна вспышки),
    // светлая подмывка внутри и несколько брызг, разлетающихся при ударе.
    private void DrawEventAlert(MeshGenerationContext context)
    {
        if (eventAlertRunningFor == null)
            return;
        Painter2D p = context.painter2D;
        Vector2 c = new Vector2(EventAlertBox * 0.5f, EventAlertBox * 0.5f + 6f);
        float t = eventAlertT;
        float dissolve = EventAlertDissolve(t);
        float fade = 1f - dissolve;
        // Пятно расплывается в момент удара знака.
        float spread = Mathf.Clamp01((t - AlertFallEnd * 0.8f) / 0.22f);
        if (spread <= 0f || fade <= 0f)
            return;
        float grow = EaseOutCubic(spread);
        System.Random random = new System.Random(eventAlertSeed);
        float p1 = (float)random.NextDouble() * 6.283f;
        float p2 = (float)random.NextDouble() * 6.283f;
        float p3 = (float)random.NextDouble() * 6.283f;

        Color ink = EventAlertInk;
        ink.a = 0.5f * fade;
        FillInkBlot(p, c, 50f * grow * (1f + 0.05f * dissolve), p1, p2, p3, ink);
        Color wash = EventAlertWash;
        wash.a = 0.32f * fade;
        FillInkBlot(p, c + new Vector2(-3f, -4f), 34f * grow, p2, p3, p1, wash);

        // Брызги: 6 капель с разными углами и дальностью.
        for (int i = 0; i < 6; i++)
        {
            float angle = (i / 6f) * 6.283f + (float)random.NextDouble() * 0.7f;
            float reach = 58f + (float)random.NextDouble() * 26f;
            float size = 2.2f + (float)random.NextDouble() * 2.6f;
            float fly = Mathf.Clamp01(spread * 1.3f);
            float distance = Mathf.Lerp(30f, reach, EaseOutCubic(fly));
            Vector2 at = c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.8f) * distance;
            Color drop = EventAlertInk;
            drop.a = 0.55f * fade * Mathf.Clamp01(fly * 3f);
            p.fillColor = drop;
            p.BeginPath();
            p.Arc(at, size * Mathf.Lerp(1.3f, 1f, fly), 0f, 360f);
            p.Fill();
        }
    }

    private static void FillInkBlot(Painter2D p, Vector2 center, float radius, float p1, float p2, float p3, Color color)
    {
        if (radius < 1f)
            return;
        const int Points = 40;
        p.fillColor = color;
        p.BeginPath();
        for (int i = 0; i <= Points; i++)
        {
            float a = i / (float)Points * 6.283f;
            float r = radius * (1f + 0.11f * Mathf.Sin(3f * a + p1) + 0.07f * Mathf.Sin(5f * a + p2) + 0.04f * Mathf.Sin(9f * a + p3));
            Vector2 point = center + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.82f);
            if (i == 0)
                p.MoveTo(point);
            else
                p.LineTo(point);
        }
        p.ClosePath();
        p.Fill();
    }
}
