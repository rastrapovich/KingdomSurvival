using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Эффект открытия точек исследования (бриф «Exploration Node Reveal FX»,
// 05.12.2026; канон §28.3 — схема читается снизу вверх; NARRATIVE §1.3 —
// видимая связь действия и последствия).
//
// Как работает. Экран помнит отображаемое состояние точек схемы (те же
// правила отбора, что и у RefreshTextNodes: видимая и не слитая с родителем
// точка). Снимок обновляется только когда экран готов показать результат —
// нет сцены разговора, боя, модального окна, отложенного итога и начатого
// действия. Поэтому снимок всегда снят до действия (осмотр «?», RevealOnly,
// итог FinishTextAction, диалог с отложенным итогом, бой), а разница с ним
// показывается один раз — когда схема снова видна. Первый показ, загрузка и
// повторный вход дают исходный снимок без вспышек.
//
// Что вспыхивает: точка, которой не было на схеме, и закрытая точка
// (Locked), если теперь она «?» или доступна. Осмотренная точка меняет
// состояние обычным образом.
//
// Рисунок — один декоративный слой над точками (пропускает ввод): блик по
// маршруту от родителя, вспышка края, ореол и пыль; толчок — масштаб знака
// точки вокруг центра. Время — реальное, не часы мира.
public partial class PrototypeUIController
{
    // Все числа темпа, яркости и пыли — здесь (подстройка на полигоне).
    private static class RevealFx
    {
        // Блик по маршруту: голова проходит линию за GleamDuration, хвост
        // отстаёт на GleamTailLag.
        // 05.12.2026, после проверки пользователя: ярче и медленнее (~0,9 с).
        public const float GleamDuration = 0.25f;
        public const float GleamTailLag = 0.12f;
        public const float GleamTailShare = 0.35f; // длина светлой части, доля маршрута
        public const float GleamWidth = 1.3f;      // доля толщины маршрута
        public const float GleamAlpha = 1f;
        public const float GleamGlowWidth = 3.2f;  // мягкое свечение под бликом, доля толщины
        public const float GleamGlowAlpha = 0.4f;

        // Толчок знака: 88% → 115% → 100%.
        public const float PopStart = 0.25f;
        public const float PopPeakTime = 0.36f;
        public const float PopEnd = 0.50f;
        public const float PopFrom = 0.88f;
        public const float PopPeak = 1.15f;

        // Вспышка края (пик — на пике толчка) и ореол.
        public const float EdgeFadeEnd = 0.62f;
        public const float EdgeAlpha = 1f;
        public const float EdgeWidth = 2.6f;       // px при точке 28 px
        public const float HaloEnd = 0.90f;
        public const float HaloAlpha = 0.6f;
        public const float HaloWidth = 3.4f;       // px при точке 28 px

        // Пыль.
        public const float DustStart = 0.30f;
        public const float DustEnd = 0.95f;
        public const int DustMin = 10;
        public const int DustMax = 14;
        public const float DustFanDegrees = 140f;  // ширина веера
        public const float DustSpeedMin = 75f;     // px/с при точке 28 px
        public const float DustSpeedMax = 135f;
        public const float DustDamping = 4f;
        public const float DustGravity = 40f;      // px/с²
        public const float DustSizeMin = 1.3f;
        public const float DustSizeMax = 2.6f;
        public const float DustStreakShare = 0.35f;

        // Разбежка группы: 120 мс, но вся группа — не дольше GroupSpanMax.
        public const float Stagger = 0.12f;
        public const float GroupSpanMax = 0.5f;
        // Задержка старта: следующий кадр после раскладки.
        public const float StartDelay = 0.03f;
        // При входе в место: схема видна EntryDelay, затем блик от входа.
        public const float EntryDelay = 0.3f;

        public static readonly Color Gold = new Color32(0xDE, 0xB2, 0x60, 0xFF);   // #DEB260
        public static readonly Color Peak = new Color32(0xFA, 0xE2, 0xA0, 0xFF);   // #FAE2A0
        public static readonly Color Ochre = new Color32(0xB8, 0x8A, 0x4A, 0xFF);  // #B88A4A

        // Конец акцента во времени акцента (без маршрута фаза блика пропускается).
        public static float Total => Mathf.Max(DustEnd, HaloEnd);
    }

    private const string RevealNodeClass = "exploration-node--reveal";

    private struct RevealDust
    {
        public float Angle;    // радианы, экранная система (y вниз)
        public float Speed;
        public float Delay;
        public float Life;
        public float Size;
        public bool Streak;
        public float Tone;     // 0 — охра, 1 — золото
    }

    private sealed class RevealAccent
    {
        public string StageId;
        public string FromId;
        public float Delay;
        public RevealDust[] Dust;
        public bool Finished;
    }

    private VisualElement textRevealLayer;
    private IVisualElementScheduledItem textRevealTicker;
    private readonly List<RevealAccent> textRevealAccents = new List<RevealAccent>();
    // Отображаемое состояние точек на момент последнего готового показа.
    private readonly Dictionary<string, ExplorationStageStatus> textRevealSnapshot = new Dictionary<string, ExplorationStageStatus>();
    private bool textRevealBaselinePending = true;
    // Вход в место с карты или из полигона (не загрузка): при первом готовом
    // показе — блик от входа к его прямым продолжениям.
    private bool textRevealEntryPending;
    private float textRevealClock = -1f;
    // Для PlayMode-проверок: сколько акцентов запущено с начала работы
    // контроллера и какие точки получили акцент последним результатом.
    private int textRevealStartedTotal;
    private readonly List<string> textRevealLastIds = new List<string>();

    private void BindTextRevealLayer()
    {
        if (textRevealLayer != null || textArt == null)
            return;
        textRevealLayer = new VisualElement { name = "text-exploration-reveal-fx", pickingMode = PickingMode.Ignore };
        textRevealLayer.AddToClassList("text-exploration-reveal-fx");
        textRevealLayer.generateVisualContent += DrawTextReveal;
        textArt.Add(textRevealLayer); // над маршрутами и точками
        textRevealTicker = textScreen.schedule.Execute(TickTextReveal).Every(16);
        textRevealTicker.Pause();
    }

    // Первый показ экрана, загрузка, повторный вход: снимок без вспышек.
    // Вход загружает исходный снимок, но с бликом от входа (EnterTextExploration).
    private void RequestTextEntryReveal() => textRevealEntryPending = true;

    private void ResetTextReveal()
    {
        ClearTextRevealAccents();
        textRevealSnapshot.Clear();
        textRevealBaselinePending = true;
    }

    private void ClearTextRevealAccents()
    {
        foreach (RevealAccent accent in textRevealAccents)
            RestoreRevealNode(accent.StageId);
        textRevealAccents.Clear();
        textRevealClock = -1f;
        textRevealTicker?.Pause();
        textRevealLayer?.MarkDirtyRepaint();
    }

    private bool TextRevealReady =>
        IsTextExplorationOpen && !textBattleHosting && !IsNarrativeDialogueActive && !HasBlockingModalWork() &&
        textDeferredOutcome == null && !textBattleLaunchRequested && !ExplorationService.HasPending(gameState) &&
        string.IsNullOrEmpty(gameState.LocalExploration.TextBattleStageId);

    private static bool IsRevealTarget(ExplorationStageStatus status) =>
        status == ExplorationStageStatus.Unknown || status == ExplorationStageStatus.Available;

    // Из RefreshTextNodes: сравнить с прошлым готовым показом.
    private void DetectTextReveals()
    {
        if (textScheme == null || !TextRevealReady)
            return;
        Dictionary<string, ExplorationStageStatus> current = new Dictionary<string, ExplorationStageStatus>();
        foreach (ExplorationStageDefinition stage in ExplorationService.VisibleStages(gameState, textScheme))
            current[stage.Id] = ExplorationService.StageStatus(gameState, textScheme, stage);

        List<ExplorationStageDefinition> opened = new List<ExplorationStageDefinition>();
        float extraDelay = 0f;
        if (textRevealBaselinePending && textRevealEntryPending)
        {
            // Вход: только видимые точки, связанные прямо со входом.
            foreach (KeyValuePair<string, ExplorationStageStatus> entry in current)
            {
                ExplorationStageDefinition stage = textScheme.FindStage(entry.Key);
                if (stage == null || ExplorationService.IsEntry(textScheme, stage))
                    continue;
                ExplorationStageDefinition parent = ExplorationService.MapStage(gameState, textScheme,
                    ExplorationService.ParentOf(gameState, textScheme, stage));
                if (parent != null && ExplorationService.IsEntry(textScheme, parent))
                    opened.Add(stage);
            }
            extraDelay = RevealFx.EntryDelay;
        }
        textRevealEntryPending = false;
        if (!textRevealBaselinePending)
        {
            foreach (KeyValuePair<string, ExplorationStageStatus> entry in current)
            {
                if (!IsRevealTarget(entry.Value))
                    continue;
                bool known = textRevealSnapshot.TryGetValue(entry.Key, out ExplorationStageStatus before);
                if (!known || before == ExplorationStageStatus.Locked)
                {
                    ExplorationStageDefinition stage = textScheme.FindStage(entry.Key);
                    if (stage != null && !ExplorationService.IsEntry(textScheme, stage))
                        opened.Add(stage);
                }
            }
        }
        textRevealBaselinePending = false;
        textRevealSnapshot.Clear();
        foreach (KeyValuePair<string, ExplorationStageStatus> entry in current)
            textRevealSnapshot[entry.Key] = entry.Value;
        if (opened.Count > 0)
            StartTextReveals(opened, extraDelay);
    }

    private void StartTextReveals(List<ExplorationStageDefinition> stages, float extraDelay = 0f)
    {
        // Снизу вверх, на одном уровне — слева направо.
        stages.Sort((a, b) =>
        {
            Vector2 pa = StagePoint(a);
            Vector2 pb = StagePoint(b);
            if (!Mathf.Approximately(pa.y, pb.y))
                return pb.y.CompareTo(pa.y);
            return pa.x.CompareTo(pb.x);
        });
        // Новый результат заменяет недоигранный прошлый.
        ClearTextRevealAccents();
        textRevealLastIds.Clear();
        float stagger = stages.Count > 1 ? Mathf.Min(RevealFx.Stagger, RevealFx.GroupSpanMax / (stages.Count - 1)) : 0f;
        for (int i = 0; i < stages.Count; i++)
        {
            ExplorationStageDefinition stage = stages[i];
            ExplorationStageDefinition from = ExplorationService.MapStage(gameState, textScheme,
                ExplorationService.ParentOf(gameState, textScheme, stage));
            bool route = from != null && from.Id != stage.Id && ExplorationService.IsStageVisible(gameState, textScheme, from);
            RevealAccent accent = new RevealAccent
            {
                StageId = stage.Id,
                FromId = route ? from.Id : null,
                Delay = extraDelay + i * stagger,
                Dust = BuildRevealDust(stage.Id + ":" + textRevealStartedTotal)
            };
            textRevealAccents.Add(accent);
            textRevealLastIds.Add(stage.Id);
            textRevealStartedTotal++;
            if (textNodeButtons.TryGetValue(stage.Id, out Button button))
                button.AddToClassList(RevealNodeClass);
        }
        textRevealClock = -1f;
        textRevealTicker?.Resume();
    }

    private static RevealDust[] BuildRevealDust(string key)
    {
        System.Random random = new System.Random(StableHash(key));
        float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
        int count = random.Next(RevealFx.DustMin, RevealFx.DustMax + 1);
        RevealDust[] dust = new RevealDust[count];
        float fan = RevealFx.DustFanDegrees * Mathf.Deg2Rad;
        for (int i = 0; i < count; i++)
        {
            // Ровный веер с небольшим разбросом — без «забора».
            float slot = count > 1 ? i / (float)(count - 1) - 0.5f : 0f;
            dust[i] = new RevealDust
            {
                Angle = slot * fan + R(-0.18f, 0.18f),
                Speed = R(RevealFx.DustSpeedMin, RevealFx.DustSpeedMax),
                Delay = R(0f, 0.06f),
                Life = R(0.40f, RevealFx.DustEnd - RevealFx.DustStart - 0.06f),
                Size = R(RevealFx.DustSizeMin, RevealFx.DustSizeMax),
                Streak = random.NextDouble() < RevealFx.DustStreakShare,
                Tone = R(0f, 1f)
            };
        }
        return dust;
    }

    private static int StableHash(string text)
    {
        unchecked
        {
            int hash = (int)2166136261;
            foreach (char c in text)
                hash = (hash ^ c) * 16777619;
            return hash & 0x7fffffff;
        }
    }

    // Время акцента от его начала; без маршрута фаза блика пропускается.
    private float RevealLocalTime(RevealAccent accent, float now) =>
        now - textRevealClock - accent.Delay + (accent.FromId == null ? RevealFx.GleamDuration : 0f);

    private static float RevealScale(float u)
    {
        if (u <= 0f)
            return 1f;
        if (u <= RevealFx.PopStart)
            return Mathf.Lerp(1f, RevealFx.PopFrom, u / RevealFx.PopStart); // приседает, пока идёт блик
        if (u <= RevealFx.PopPeakTime)
        {
            float k = (u - RevealFx.PopStart) / (RevealFx.PopPeakTime - RevealFx.PopStart);
            return Mathf.Lerp(RevealFx.PopFrom, RevealFx.PopPeak, 1f - (1f - k) * (1f - k));
        }
        if (u <= RevealFx.PopEnd)
        {
            float k = (u - RevealFx.PopPeakTime) / (RevealFx.PopEnd - RevealFx.PopPeakTime);
            return Mathf.Lerp(RevealFx.PopPeak, 1f, Mathf.SmoothStep(0f, 1f, k));
        }
        return 1f;
    }

    private static void SetRevealScale(Button button, float scale)
    {
        StyleScale value = new StyleScale(new Scale(new Vector2(scale, scale)));
        VisualElement body = button.Q("exploration-node-body");
        if (body != null)
            body.style.scale = value;
        VisualElement icon = button.Q("exploration-node-icon");
        if (icon != null)
            icon.style.scale = value;
    }

    private void RestoreRevealNode(string stageId)
    {
        if (!textNodeButtons.TryGetValue(stageId, out Button button))
            return;
        button.RemoveFromClassList(RevealNodeClass);
        VisualElement body = button.Q("exploration-node-body");
        if (body != null)
            body.style.scale = StyleKeyword.Null;
        VisualElement icon = button.Q("exploration-node-icon");
        if (icon != null)
            icon.style.scale = StyleKeyword.Null;
    }

    private void TickTextReveal()
    {
        if (textRevealAccents.Count == 0)
        {
            textRevealTicker?.Pause();
            return;
        }
        if (!IsTextExplorationOpen || textBattleHosting)
        {
            ClearTextRevealAccents();
            return;
        }
        float now = Time.realtimeSinceStartup;
        if (textRevealClock < 0f)
            textRevealClock = now + RevealFx.StartDelay;
        bool any = false;
        foreach (RevealAccent accent in textRevealAccents)
        {
            if (accent.Finished)
                continue;
            float u = RevealLocalTime(accent, now);
            if (u >= RevealFx.Total)
            {
                accent.Finished = true;
                RestoreRevealNode(accent.StageId);
                continue;
            }
            any = true;
            if (textNodeButtons.TryGetValue(accent.StageId, out Button button))
                SetRevealScale(button, RevealScale(u));
        }
        textRevealLayer?.MarkDirtyRepaint();
        if (!any)
        {
            textRevealAccents.Clear();
            textRevealClock = -1f;
            textRevealTicker?.Pause();
        }
    }

    private void DrawTextReveal(MeshGenerationContext context)
    {
        if (textRevealAccents.Count == 0 || textRevealClock < 0f || textScheme == null || textImageRect.width < 1f)
            return;
        float now = Time.realtimeSinceStartup;
        Painter2D painter = context.painter2D;
        float k = Mathf.Max(0.5f, textNodeDiameter / 28f);
        foreach (RevealAccent accent in textRevealAccents)
        {
            ExplorationStageDefinition stage = textScheme.FindStage(accent.StageId);
            if (accent.Finished || stage == null || !textNodeButtons.ContainsKey(accent.StageId))
                continue;
            float u = RevealLocalTime(accent, now);
            if (u < 0f)
                continue;
            Vector2 center = NodePx(StagePoint(stage));
            ExplorationStageDefinition from = accent.FromId != null ? textScheme.FindStage(accent.FromId) : null;
            if (from != null)
                DrawRevealGleam(painter, NodePx(StagePoint(from)), center, u, k);
            DrawRevealEdge(painter, center, u, k);
            DrawRevealDust(painter, accent, from != null ? NodePx(StagePoint(from)) : (Vector2?)null, center, u, k);
        }
    }

    // Узкий медовый блик по существующей линии (концы — как у маршрута).
    private void DrawRevealGleam(Painter2D painter, Vector2 a, Vector2 b, float u, float k)
    {
        Vector2 direction = b - a;
        float full = direction.magnitude;
        float trim = textNodeDiameter * 0.55f;
        float length = full - trim * 2f;
        if (length < 4f)
            return;
        direction /= full;
        Vector2 start = a + direction * trim;
        float head = Mathf.Clamp01(u / RevealFx.GleamDuration);
        float tailEnd = Mathf.Clamp01((u - RevealFx.GleamTailLag) / RevealFx.GleamDuration);
        float tail = Mathf.Max(tailEnd, head - RevealFx.GleamTailShare);
        if (head - tail < 0.005f)
            return;
        float width = Mathf.Max(1.5f, textRouteWidth * RevealFx.GleamWidth);
        painter.lineCap = LineCap.Round;
        // Мягкое тёплое свечение под всей светлой частью — видно на любом фоне.
        painter.strokeColor = WithAlpha(RevealFx.Gold, RevealFx.GleamGlowAlpha);
        painter.lineWidth = Mathf.Max(3f, textRouteWidth * RevealFx.GleamGlowWidth);
        painter.BeginPath();
        painter.MoveTo(start + direction * (length * tail));
        painter.LineTo(start + direction * (length * head));
        painter.Stroke();
        // Хвост темнее и прозрачнее, голова — светлый пик.
        const int pieces = 6;
        for (int i = 0; i < pieces; i++)
        {
            float p0 = Mathf.Lerp(tail, head, i / (float)pieces);
            float p1 = Mathf.Lerp(tail, head, (i + 1) / (float)pieces);
            float w = (i + 1) / (float)pieces;
            Color color = Color.Lerp(RevealFx.Gold, RevealFx.Peak, w);
            color.a = RevealFx.GleamAlpha * w * w;
            painter.strokeColor = color;
            painter.lineWidth = width * Mathf.Lerp(0.6f, 1f, w);
            painter.BeginPath();
            painter.MoveTo(start + direction * (length * p0));
            painter.LineTo(start + direction * (length * p1));
            painter.Stroke();
        }
    }

    // Вспышка по краю оправы и мягкий ореол снаружи — знак внутри не закрыт.
    private void DrawRevealEdge(Painter2D painter, Vector2 center, float u, float k)
    {
        float edge = 0f;
        if (u > RevealFx.PopStart && u < RevealFx.EdgeFadeEnd)
            edge = u <= RevealFx.PopPeakTime
                ? Mathf.SmoothStep(0f, 1f, (u - RevealFx.PopStart) / (RevealFx.PopPeakTime - RevealFx.PopStart))
                : 1f - Mathf.SmoothStep(0f, 1f, (u - RevealFx.PopPeakTime) / (RevealFx.EdgeFadeEnd - RevealFx.PopPeakTime));
        float halo = 0f;
        if (u > RevealFx.PopStart && u < RevealFx.HaloEnd)
            halo = u <= RevealFx.PopPeakTime
                ? (u - RevealFx.PopStart) / (RevealFx.PopPeakTime - RevealFx.PopStart)
                : 1f - (u - RevealFx.PopPeakTime) / (RevealFx.HaloEnd - RevealFx.PopPeakTime);
        float radius = textNodeDiameter * 0.52f * RevealScale(u);
        if (halo > 0.001f)
        {
            float[] shares = { 0.7f, 0.45f, 0.25f, 0.1f };
            for (int i = 0; i < shares.Length; i++)
                Ring(painter, center, radius + (1.8f + i * 3f) * k, RevealFx.HaloWidth * k,
                    WithAlpha(RevealFx.Gold, RevealFx.HaloAlpha * halo * shares[i]));
        }
        if (edge > 0.001f)
            Ring(painter, center, radius, RevealFx.EdgeWidth * k, WithAlpha(RevealFx.Peak, RevealFx.EdgeAlpha * edge));
    }

    // Пылинки веером от точки (прочь от родителя, иначе — вверх), оседают и тают.
    private void DrawRevealDust(Painter2D painter, RevealAccent accent, Vector2? from, Vector2 center, float u, float k)
    {
        float s0 = u - RevealFx.DustStart;
        if (s0 <= 0f)
            return;
        float baseAngle = -Mathf.PI / 2f;
        if (from.HasValue && (center - from.Value).sqrMagnitude > 1f)
        {
            Vector2 away = (center - from.Value).normalized;
            // Схема растёт вверх: веер прочь от родителя, но не вниз.
            away.y = Mathf.Min(away.y, -0.35f);
            baseAngle = Mathf.Atan2(away.y, away.x);
        }
        float radius = textNodeDiameter * 0.5f;
        painter.lineCap = LineCap.Round;
        foreach (RevealDust dust in accent.Dust)
        {
            float s = s0 - dust.Delay;
            if (s <= 0f || s >= dust.Life)
                continue;
            float angle = baseAngle + dust.Angle;
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float speed = dust.Speed * k;
            float travel = speed * (1f - Mathf.Exp(-RevealFx.DustDamping * s)) / RevealFx.DustDamping;
            Vector2 pos = center + dir * (radius + travel) + new Vector2(0f, 0.5f * RevealFx.DustGravity * k * s * s);
            float life = s / dust.Life;
            float alpha = Mathf.Clamp01(s / 0.04f) * Mathf.Pow(1f - life, 1.4f);
            Color color = Color.Lerp(RevealFx.Ochre, RevealFx.Gold, dust.Tone);
            if (life < 0.2f)
                color = Color.Lerp(RevealFx.Peak, color, life / 0.2f);
            color.a = alpha;
            float size = dust.Size * k;
            if (dust.Streak)
            {
                // Короткий неровный штрих по направлению полёта.
                Vector2 velocity = dir * speed * Mathf.Exp(-RevealFx.DustDamping * s) + new Vector2(0f, RevealFx.DustGravity * k * s);
                Vector2 back = velocity.sqrMagnitude > 0.01f ? velocity.normalized : dir;
                painter.strokeColor = color;
                painter.lineWidth = size * 0.8f;
                painter.BeginPath();
                painter.MoveTo(pos);
                painter.LineTo(pos - back * (size * 2.6f) + new Vector2(back.y, -back.x) * (size * 0.4f));
                painter.Stroke();
            }
            else
            {
                painter.fillColor = color;
                painter.BeginPath();
                painter.Arc(pos, size * 0.6f, new Angle(0f), new Angle(360f));
                painter.ClosePath();
                painter.Fill();
            }
        }
    }

    private static void Ring(Painter2D painter, Vector2 center, float radius, float width, Color color)
    {
        if (radius <= 0f || color.a <= 0.001f)
            return;
        painter.strokeColor = color;
        painter.lineWidth = width;
        painter.BeginPath();
        painter.Arc(center, radius, new Angle(0f), new Angle(360f));
        painter.ClosePath();
        painter.Stroke();
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a = Mathf.Clamp01(alpha);
        return color;
    }
}
