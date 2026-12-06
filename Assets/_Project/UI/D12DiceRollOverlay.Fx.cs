using UnityEngine;
using UnityEngine.UIElements;

// Свет итога броска D12 (решение пользователя 07.12.2026): тот же язык, что у
// открытия точек исследования (PrototypeUIController.TextExplorationRevealFx):
// медовая палитра, вспышка края, кольца ореола, разлёт пылинок. Сверх того —
// мягкое свечение и медленно вращающиеся расходящиеся лучи за кубиком, ударная
// волна в верхней точке подскока и золотая пыль, которая всё время падает,
// пока окно открыто. Провал — те же формы в красной гамме. Натуральные 12/1 —
// ярче, шире, больше лучей и пылинок.
// Задний слой (свечение, лучи) — сетка в DrawDice до граней кубика; передний
// (край, кольца, волна, пыль) — отдельный элемент поверх кубика.
public sealed partial class D12DiceRollOverlay
{
    // Все числа темпа, яркости и пыли — здесь.
    private static class DiceFx
    {
        public const float DieRadius = 76f;           // px, примерно край кубика
        // Свечение: ядро и широкое.
        public const float CoreRadius = 96f;
        public const float CoreAlpha = 0.55f;
        public const float WideRadius = 165f;
        public const float WideAlpha = 0.22f;
        // Лучи.
        public const int Rays = 12;
        public const int NaturalRays = 16;
        public const float RayStart = 40f;
        public const float RayLengthMin = 120f;
        public const float RayLengthMax = 185f;
        public const float RayHalfWidthMin = 0.045f;  // рад
        public const float RayHalfWidthMax = 0.085f;
        public const float RayAlpha = 0.42f;
        public const float RayTurnDegreesPerSecond = 7f;
        // Вспышка края и ореол (как у точек: пик в верхней точке подскока).
        public const float EdgeFade = 0.45f;
        public const float EdgeWidth = 4f;
        public const float HaloFade = 0.9f;
        public const float HaloAlpha = 0.6f;
        public const float HaloWidth = 5f;
        // Ударная волна.
        public const float WaveSeconds = 0.6f;
        public const float WaveTo = 175f;
        // Разлёт искр в верхней точке.
        public const int Burst = 16;
        public const int NaturalBurst = 24;
        public const float BurstSpeedMin = 110f;
        public const float BurstSpeedMax = 230f;
        public const float BurstDamping = 3.2f;
        public const float BurstGravity = 70f;
        // Падающая пыль.
        public const int Dust = 26;
        public const int NaturalDust = 38;
        public const float DustSpread = 170f;         // px по обе стороны от кубика
        public const float DustFallMin = 14f;         // px/с
        public const float DustFallMax = 34f;
        public const float DustSizeMin = 1.2f;
        public const float DustSizeMax = 2.8f;

        public static readonly Color Gold = new Color32(0xDE, 0xB2, 0x60, 0xFF);   // #DEB260
        public static readonly Color Peak = new Color32(0xFA, 0xE2, 0xA0, 0xFF);   // #FAE2A0
        public static readonly Color Ochre = new Color32(0xB8, 0x8A, 0x4A, 0xFF);  // #B88A4A
        public static readonly Color Red = new Color32(0xC8, 0x3A, 0x2A, 0xFF);
        public static readonly Color RedPeak = new Color32(0xFF, 0x9A, 0x7A, 0xFF);
        public static readonly Color Ember = new Color32(0x8A, 0x26, 0x18, 0xFF);
    }

    private struct FxParticle
    {
        public float A;     // угол или доля по ширине
        public float B;     // скорость
        public float C;     // размер
        public float D;     // фаза
        public float E;     // оттенок
    }

    private VisualElement fxFront;
    private FxParticle[] rays;
    private FxParticle[] burst;
    private FxParticle[] dust;

    private bool Natural => data.NaturalSuccess || data.NaturalFailure;
    private Color FxMain => data.Success ? DiceFx.Gold : DiceFx.Red;
    private Color FxPeak => data.Success ? DiceFx.Peak : DiceFx.RedPeak;
    private Color FxDeep => data.Success ? DiceFx.Ochre : DiceFx.Ember;

    // Время от верхней точки подскока (отрицательное — ещё до неё).
    private float FxTime => elapsed - TumbleSeconds - HopDelay - HopSeconds * 0.5f;

    private void BuildFrontFx()
    {
        System.Random random = new System.Random(data.Total * 97 + data.KeptDie * 13 + data.Difficulty);
        float R() => (float)random.NextDouble();
        rays = new FxParticle[Natural ? DiceFx.NaturalRays : DiceFx.Rays];
        for (int i = 0; i < rays.Length; i++)
            rays[i] = new FxParticle
            {
                A = (i + (R() - 0.5f) * 0.5f) * Mathf.PI * 2f / rays.Length,
                B = Mathf.Lerp(DiceFx.RayLengthMin, DiceFx.RayLengthMax, R()),
                C = Mathf.Lerp(DiceFx.RayHalfWidthMin, DiceFx.RayHalfWidthMax, R()),
                D = R() * Mathf.PI * 2f
            };
        burst = new FxParticle[Natural ? DiceFx.NaturalBurst : DiceFx.Burst];
        for (int i = 0; i < burst.Length; i++)
            burst[i] = new FxParticle
            {
                A = R() * Mathf.PI * 2f,
                B = Mathf.Lerp(DiceFx.BurstSpeedMin, DiceFx.BurstSpeedMax, R()),
                C = Mathf.Lerp(1.6f, 3.2f, R()),
                D = Mathf.Lerp(0.55f, 1.0f, R()),
                E = R()
            };
        dust = new FxParticle[Natural ? DiceFx.NaturalDust : DiceFx.Dust];
        for (int i = 0; i < dust.Length; i++)
            dust[i] = new FxParticle
            {
                A = R() * 2f - 1f,
                B = Mathf.Lerp(DiceFx.DustFallMin, DiceFx.DustFallMax, R()),
                C = Mathf.Lerp(DiceFx.DustSizeMin, DiceFx.DustSizeMax, R()),
                D = R(),
                E = R()
            };

        fxFront = new VisualElement { name = "d12-roll-fx", pickingMode = PickingMode.Ignore };
        fxFront.style.position = Position.Absolute;
        fxFront.style.left = fxFront.style.top = fxFront.style.right = fxFront.style.bottom = 0f;
        fxFront.generateVisualContent += DrawFrontFx;
        diceView.Add(fxFront);
    }

    private Vector2 KeptDieCenter()
    {
        Vector2 viewCenter = new Vector2(diceView.contentRect.width * 0.5f, DieCenterY);
        foreach (Die die in dice)
        {
            if (!die.Discarded)
                return Project(new Vector3(die.RestX, die.Lift, 0f), viewCenter);
        }
        return viewCenter;
    }

    // ------------------------------------------------------------------
    // Задний слой: свечение и лучи (до граней кубика)
    // ------------------------------------------------------------------

    private void DrawBackFx(MeshGenerationContext context, Vector2 center)
    {
        float scale = Natural ? 1.25f : 1f;
        float breath = 1f + 0.06f * Mathf.Sin(elapsed * 2.1f);
        DrawRadial(context, center, DiceFx.WideRadius * scale * breath, FxMain, DiceFx.WideAlpha * glow * (Natural ? 1.3f : 1f));
        DrawRays(context, center, scale);
        DrawRadial(context, center, DiceFx.CoreRadius * scale, FxPeak, DiceFx.CoreAlpha * glow);
    }

    // Мягкое пятно: веер с плавным спадом (три кольца), обход по часовой.
    private static void DrawRadial(MeshGenerationContext context, Vector2 center, float radius, Color color, float alpha)
    {
        if (alpha <= 0.002f || radius <= 0f)
            return;
        const int segments = 40;
        float[] radii = { 0.3f, 0.62f, 1f };
        float[] alphas = { 0.75f, 0.32f, 0f };
        Vertex[] vertices = new Vertex[1 + segments * radii.Length];
        vertices[0] = MakeVertex(center, Tint(color, Mathf.Clamp01(alpha)), Vector2.zero);
        for (int ring = 0; ring < radii.Length; ring++)
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            vertices[1 + ring * segments + i] = MakeVertex(center + direction * radius * radii[ring],
                Tint(color, Mathf.Clamp01(alpha * alphas[ring])), Vector2.zero);
        }
        ushort[] indices = new ushort[segments * 3 + (radii.Length - 1) * segments * 6];
        int k = 0;
        for (int i = 0; i < segments; i++)
        {
            indices[k++] = 0;
            indices[k++] = (ushort)(1 + i);
            indices[k++] = (ushort)(1 + (i + 1) % segments);
        }
        for (int ring = 0; ring < radii.Length - 1; ring++)
        for (int i = 0; i < segments; i++)
        {
            ushort inner = (ushort)(1 + ring * segments + i);
            ushort innerNext = (ushort)(1 + ring * segments + (i + 1) % segments);
            ushort outer = (ushort)(1 + (ring + 1) * segments + i);
            ushort outerNext = (ushort)(1 + (ring + 1) * segments + (i + 1) % segments);
            indices[k++] = inner; indices[k++] = outer; indices[k++] = outerNext;
            indices[k++] = inner; indices[k++] = outerNext; indices[k++] = innerNext;
        }
        MeshWriteData mesh = context.Allocate(vertices.Length, indices.Length);
        mesh.SetAllVertices(vertices);
        mesh.SetAllIndices(indices);
    }

    // Расходящиеся лучи: тонкие клинья от кубика, к концу тают; медленно
    // поворачиваются, длина и яркость каждого чуть дышат.
    private void DrawRays(MeshGenerationContext context, Vector2 center, float scale)
    {
        float appear = Mathf.Clamp01(FxTime / 0.35f);
        if (appear <= 0f || rays == null)
            return;
        float turn = elapsed * DiceFx.RayTurnDegreesPerSecond * Mathf.Deg2Rad;
        Vertex[] vertices = new Vertex[rays.Length * 4];
        ushort[] indices = new ushort[rays.Length * 6];
        for (int i = 0; i < rays.Length; i++)
        {
            FxParticle ray = rays[i];
            float pulse = 0.65f + 0.35f * Mathf.Sin(elapsed * 1.4f + ray.D);
            float angle = ray.A + turn;
            float half = ray.C;
            float length = ray.B * scale * (0.9f + 0.1f * Mathf.Sin(elapsed * 0.9f + ray.D * 1.7f)) * Mathf.Lerp(0.6f, 1f, appear);
            float alpha = DiceFx.RayAlpha * appear * pulse * (Natural ? 1.2f : 1f) * Mathf.Max(glow, 0.6f);
            Vector2 baseA = center + Direction(angle - half * 2.2f) * DiceFx.RayStart;
            Vector2 baseB = center + Direction(angle + half * 2.2f) * DiceFx.RayStart;
            Vector2 tipA = center + Direction(angle - half) * length;
            Vector2 tipB = center + Direction(angle + half) * length;
            int v = i * 4;
            vertices[v] = MakeVertex(baseA, Tint(FxPeak, alpha), Vector2.zero);
            vertices[v + 1] = MakeVertex(tipA, Tint(FxMain, 0f), Vector2.zero);
            vertices[v + 2] = MakeVertex(tipB, Tint(FxMain, 0f), Vector2.zero);
            vertices[v + 3] = MakeVertex(baseB, Tint(FxPeak, alpha), Vector2.zero);
            int n = i * 6;
            indices[n] = (ushort)v; indices[n + 1] = (ushort)(v + 1); indices[n + 2] = (ushort)(v + 2);
            indices[n + 3] = (ushort)v; indices[n + 4] = (ushort)(v + 2); indices[n + 5] = (ushort)(v + 3);
        }
        MeshWriteData mesh = context.Allocate(vertices.Length, indices.Length);
        mesh.SetAllVertices(vertices);
        mesh.SetAllIndices(indices);
    }

    private static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

    // ------------------------------------------------------------------
    // Передний слой: край, ореол, волна, искры, падающая пыль
    // ------------------------------------------------------------------

    private void DrawFrontFx(MeshGenerationContext context)
    {
        if (!revealed)
            return;
        Painter2D painter = context.painter2D;
        Vector2 center = KeptDieCenter();
        float t = FxTime;
        float scale = Natural ? 1.25f : 1f;

        // Падающая пыль — с самого приземления и пока окно открыто.
        DrawFallingDust(painter, center, scale);
        if (t < 0f)
            return;

        // Ударная волна.
        if (t < DiceFx.WaveSeconds)
        {
            float u = t / DiceFx.WaveSeconds;
            float eased = 1f - Mathf.Pow(1f - u, 3f);
            float radius = Mathf.Lerp(DiceFx.DieRadius, DiceFx.WaveTo * scale, eased);
            RingStroke(painter, center, radius, Mathf.Lerp(7f, 1f, u), Tint(FxPeak, (1f - u) * 0.9f));
            RingStroke(painter, center, radius * 0.92f, Mathf.Lerp(14f, 3f, u), Tint(FxMain, (1f - u) * 0.35f));
        }

        // Ореол: четыре кольца, гаснут.
        if (t < DiceFx.HaloFade)
        {
            float halo = 1f - t / DiceFx.HaloFade;
            float[] shares = { 0.7f, 0.45f, 0.25f, 0.1f };
            for (int i = 0; i < shares.Length; i++)
                RingStroke(painter, center, DiceFx.DieRadius + 3f + i * 5f, DiceFx.HaloWidth,
                    Tint(FxMain, DiceFx.HaloAlpha * halo * shares[i] * (Natural ? 1.3f : 1f)));
        }

        // Вспышка края.
        if (t < DiceFx.EdgeFade)
        {
            float edge = 1f - Mathf.SmoothStep(0f, 1f, t / DiceFx.EdgeFade);
            RingStroke(painter, center, DiceFx.DieRadius, DiceFx.EdgeWidth, Tint(FxPeak, edge));
        }

        // Искры веером, оседают и тают (как пыль открытия точки).
        if (burst != null)
        {
            painter.lineCap = LineCap.Round;
            foreach (FxParticle spark in burst)
            {
                float life = spark.D;
                if (t >= life)
                    continue;
                Vector2 dir = Direction(spark.A);
                float speed = spark.B * scale;
                float travel = speed * (1f - Mathf.Exp(-DiceFx.BurstDamping * t)) / DiceFx.BurstDamping;
                Vector2 pos = center + dir * (DiceFx.DieRadius * 0.8f + travel) + new Vector2(0f, 0.5f * DiceFx.BurstGravity * t * t);
                float l = t / life;
                Color color = Color.Lerp(FxDeep, FxMain, spark.E);
                if (l < 0.25f)
                    color = Color.Lerp(FxPeak, color, l / 0.25f);
                color.a = Mathf.Clamp01(t / 0.03f) * Mathf.Pow(1f - l, 1.3f);
                Vector2 velocity = dir * speed * Mathf.Exp(-DiceFx.BurstDamping * t) + new Vector2(0f, DiceFx.BurstGravity * t);
                Vector2 back = velocity.sqrMagnitude > 0.01f ? velocity.normalized : dir;
                painter.strokeColor = color;
                painter.lineWidth = spark.C;
                painter.BeginPath();
                painter.MoveTo(pos);
                painter.LineTo(pos - back * (spark.C * 3.2f));
                painter.Stroke();
            }
        }
    }

    // Пыль сверху вниз по столбу над и вокруг кубика: медленно падает,
    // покачивается, мерцает; появляется и тает у краёв, цикл бесконечен.
    private void DrawFallingDust(Painter2D painter, Vector2 center, float scale)
    {
        if (dust == null)
            return;
        float appear = Mathf.Clamp01((elapsed - TumbleSeconds) / 0.6f);
        if (appear <= 0f)
            return;
        float top = 4f;
        float bottom = diceView.contentRect.height + 6f;
        float span = bottom - top;
        foreach (FxParticle mote in dust)
        {
            float y = top + Mathf.Repeat(mote.D * span + elapsed * mote.B, span);
            float fall = (y - top) / span;
            float x = center.x + mote.A * DiceFx.DustSpread * scale + Mathf.Sin(elapsed * 0.8f + mote.D * 9f) * 6f;
            float edges = Mathf.Clamp01(fall / 0.15f) * Mathf.Clamp01((1f - fall) / 0.25f);
            float twinkle = 0.55f + 0.45f * Mathf.Sin(elapsed * (2.2f + mote.E * 2.5f) + mote.D * 20f);
            // Ближе к кубику — чуть ярче.
            float near = 1f - Mathf.Clamp01(Mathf.Abs(x - center.x) / (DiceFx.DustSpread * scale + 1f)) * 0.5f;
            Color color = Color.Lerp(FxMain, FxPeak, mote.E * twinkle);
            color.a = appear * edges * twinkle * near * 0.9f;
            if (color.a <= 0.01f)
                continue;
            float size = mote.C * (Natural ? 1.15f : 1f);
            // Мягкий отсвет и яркая сердцевина.
            Color soft = color;
            soft.a *= 0.25f;
            painter.fillColor = soft;
            painter.BeginPath();
            painter.Arc(new Vector2(x, y), size * 1.9f, new Angle(0f), new Angle(360f));
            painter.ClosePath();
            painter.Fill();
            painter.fillColor = color;
            painter.BeginPath();
            painter.Arc(new Vector2(x, y), size * 0.7f, new Angle(0f), new Angle(360f));
            painter.ClosePath();
            painter.Fill();
        }
    }

    private static void RingStroke(Painter2D painter, Vector2 center, float radius, float width, Color color)
    {
        if (radius <= 0f || color.a <= 0.002f)
            return;
        painter.strokeColor = color;
        painter.lineWidth = width;
        painter.BeginPath();
        painter.Arc(center, radius, new Angle(0f), new Angle(360f));
        painter.ClosePath();
        painter.Stroke();
    }
}
