using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

// Бросок D12 для активной проверки (канон v1.77 §27.12.5): сверху —
// сложность числом; кубик кувыркается ~1,5 с и ложится заранее известной
// гранью (результат уже решён детерминированно — анимация его не меняет);
// при преимуществе/помехе — два кубика, отброшенный тускнеет. Лёгший
// засчитанный кубик коротко подпрыгивает, в верхней точке за ним вспыхивает
// ореол (успех — светлое золото, провал — красный; натуральные 12/1 — ярче
// и шире) и остаётся слабым свечением; после приземления — «Успех/Провал»,
// пояснение и галочка (решения пользователя 07.12.2026).
// Клик пропускает анимацию; после броска окно закрывает только сам игрок
// кнопкой-галочкой (решение пользователя 07.12.2026).
// Кубик рисуется сеткой UI Toolkit (generateVisualContent) — без камеры и
// RenderTexture, поэтому не зависит от рендерера карты. Грани — рисунки
// Resources/D12Dice/D12_Bone_Face_01…12 (бриф ProjectDocs/D12_DICE_ART_BRIEF_RU.md;
// растр не в Git); без них — однотонные грани и число поверх кубика.
public sealed class D12DiceRollOverlay : MonoBehaviour
{
    private const float TumbleSeconds = 1.5f;
    private const float ViewWidth = 576f;
    private const float ViewHeight = 200f;
    // Кубик ниже центра блока: сверху место под подскоки и ореол.
    private const float DieCenterY = 122f;
    private const float TumbleBounce = 0.3f;
    private const float HopDelay = 0.15f;
    private const float HopSeconds = 0.35f;
    private const float HopHeight = 0.25f;
    private const float GlowRadiusPixels = 92f;
    // Перспектива как у прежней камеры: кубик на расстоянии 4,2, ~148 px на единицу.
    private const float CameraDistance = 4.2f;
    private const float PixelsPerUnit = 148f;
    private static readonly Color BoneColor = new Color(0.91f, 0.86f, 0.74f);
    private static readonly Color SuccessColor = new Color(0.98f, 0.84f, 0.48f);
    private static readonly Color FailureColor = new Color(0.92f, 0.30f, 0.24f);
    private static readonly Color SuccessGlow = new Color(1.00f, 0.86f, 0.50f);
    private static readonly Color FailureGlow = new Color(0.88f, 0.16f, 0.10f);

    private NarrativeCheckPresentationData data;
    private Action onDone;
    private VisualElement overlay;
    private VisualElement panel;
    private VisualElement diceView;
    private Label resultLabel;
    private Label breakdownLabel;
    private Label naturalLabel;
    private Button confirmButton;
    private readonly List<Die> dice = new List<Die>();
    private float elapsed;
    private bool revealed;
    private bool textShown;
    private bool finished;
    private float glow;

    private sealed class Die
    {
        public int Value;
        public Quaternion Target;
        public Vector3 SpinAxis;
        public float SpinDegrees;
        public float RestX;
        public bool Discarded;
        public Quaternion Rotation;
        public float Lift;
        public float Scale = 1f;
        public Label ValueLabel;
    }

    // Показать бросок. root — корень интерфейса; onDone — после закрытия.
    public static D12DiceRollOverlay Play(VisualElement root, NarrativeCheckPresentationData data, Action onDone)
    {
        if (root == null || data == null || !data.HasDice)
        {
            onDone?.Invoke();
            return null;
        }
        GameObject host = new GameObject("D12 Dice Roll");
        D12DiceRollOverlay roll = host.AddComponent<D12DiceRollOverlay>();
        roll.Begin(root, data, onDone);
        return roll;
    }

    // Шанс до броска: та же математика, что и в расчёте проверки.
    public static double ChanceBeforeRoll(NarrativeCheckPresentationData data)
    {
        int bonus = data.Total - data.KeptDie;
        return NarrativeProbabilityTable.GetSuccessProbability(data.Difficulty - bonus, data.Edge);
    }

    private void Begin(VisualElement root, NarrativeCheckPresentationData presentation, Action done)
    {
        data = presentation;
        onDone = done;
        BuildDice();
        BuildInterface(root);
        foreach (Die die in dice)
            ApplyPose(die, 0f);
    }

    // ------------------------------------------------------------------
    // Кубики
    // ------------------------------------------------------------------

    private void BuildDice()
    {
        if (data.DieTwo > 0)
        {
            bool firstKept = data.DieOne == data.KeptDie;
            dice.Add(CreateDie(data.DieOne, -0.75f, 0, !firstKept));
            dice.Add(CreateDie(data.DieTwo, 0.75f, 1, firstKept));
        }
        else
        {
            dice.Add(CreateDie(data.DieOne, 0f, 0, false));
        }
    }

    private Die CreateDie(int value, float restX, int index, bool discarded)
    {
        D12Geometry geometry = D12Geometry.Instance;
        Die die = new Die { Value = value, RestX = restX, Discarded = discarded };

        // Конечный поворот: грань value смотрит в камеру чуть снизу, цифра стоит прямо.
        int targetFace = Array.IndexOf(geometry.FaceValues, value);
        Vector3 view = new Vector3(0f, 0.28f, -1f).normalized;
        Quaternion align = Quaternion.FromToRotation(geometry.FaceNormals[targetFace], view);
        Vector3 currentUp = Vector3.ProjectOnPlane(align * geometry.FaceUps[targetFace], view);
        Vector3 wantedUp = Vector3.ProjectOnPlane(Vector3.up, view);
        float twist = Vector3.SignedAngle(currentUp, wantedUp, view);
        die.Target = Quaternion.AngleAxis(twist, view) * align;

        System.Random random = new System.Random(value * 31 + index * 7 + data.Total);
        die.SpinAxis = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
        die.SpinAxis = die.SpinAxis.sqrMagnitude < 0.01f ? Vector3.right : die.SpinAxis.normalized;
        die.SpinDegrees = 900f + (float)random.NextDouble() * 540f;
        return die;
    }

    private void ApplyPose(Die die, float time01)
    {
        float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(time01), 3f);
        die.Rotation = die.Target * Quaternion.AngleAxis(die.SpinDegrees * (1f - eased), die.SpinAxis);
        die.Lift = Mathf.Abs(Mathf.Sin(time01 * Mathf.PI * 3.2f)) * TumbleBounce * (1f - eased);
        die.Scale = time01 >= 1f ? 1f : 1f + 0.06f * Mathf.Sin(Mathf.Clamp01((time01 - 0.85f) / 0.15f) * Mathf.PI);
        diceView?.MarkDirtyRepaint();
    }

    private static Texture2D[] faceTextures;
    private static bool faceTexturesLoaded;

    // Рисунки граней по значению (индекс = значение − 1); null — не все 12.
    private static Texture2D[] FaceTextures()
    {
        if (faceTexturesLoaded)
            return faceTextures;
        faceTexturesLoaded = true;
        Texture2D[] result = new Texture2D[12];
        for (int value = 1; value <= 12; value++)
        {
            result[value - 1] = Resources.Load<Texture2D>("D12Dice/D12_Bone_Face_" + value.ToString("00", CultureInfo.InvariantCulture));
            if (result[value - 1] == null)
                return faceTextures = null;
        }
        return faceTextures = result;
    }

    // Отрисовка: перспективная проекция, видимы только грани к зрителю
    // (додекаэдр выпуклый — сортировка не нужна), освещение — оттенком вершин.
    private void DrawDice(MeshGenerationContext context)
    {
        D12Geometry geometry = D12Geometry.Instance;
        Texture2D[] textures = FaceTextures();
        Vector3 light = new Vector3(-0.45f, 0.65f, -0.62f).normalized;
        Vector2 viewCenter = new Vector2(diceView.contentRect.width * 0.5f, DieCenterY);
        Vertex[] vertices = new Vertex[6];
        ushort[] indices = new ushort[30];
        foreach (Die die in dice)
        {
            if (glow > 0.001f && !die.Discarded)
                DrawGlow(context, Project(new Vector3(die.RestX, die.Lift, 0f), viewCenter));
            Vector3 center = new Vector3(die.RestX, die.Lift, 0f);
            bool dim = revealed && die.Discarded;
            for (int face = 0; face < 12; face++)
            {
                Vector3 normal = die.Rotation * geometry.FaceNormals[face];
                Vector3 faceCenter = center + die.Rotation * (geometry.FaceNormals[face] * geometry.Inradius * die.Scale);
                // Камера в (0, 0, −CameraDistance), смотрит вдоль +z.
                if (Vector3.Dot(normal, faceCenter - new Vector3(0f, 0f, -CameraDistance)) >= 0f)
                    continue;

                float shade = (0.55f + 0.45f * Mathf.Max(0f, Vector3.Dot(normal, light))) * (dim ? 0.45f : 1f);
                Color tint = textures != null ? Color.white : BoneColor;
                Color32 centerTint = WithAlpha(tint * Mathf.Min(1f, shade * 1.06f));
                Color32 rimTint = WithAlpha(tint * (shade * 0.9f));

                vertices[0] = MakeVertex(Project(faceCenter, viewCenter), centerTint, geometry.FaceArtCenterUV);
                Vector3[] corners = geometry.FaceCorners(face);
                for (int i = 0; i < 5; i++)
                {
                    Vector3 corner = center + die.Rotation * (corners[i] * die.Scale);
                    vertices[i + 1] = MakeVertex(Project(corner, viewCenter), rimTint, geometry.FaceCornerUV(face, i));
                }
                // Оба обхода — треугольник виден при любом правиле отсечения.
                for (int i = 0; i < 5; i++)
                {
                    ushort a = (ushort)(1 + i);
                    ushort b = (ushort)(1 + (i + 1) % 5);
                    indices[i * 6 + 0] = 0; indices[i * 6 + 1] = a; indices[i * 6 + 2] = b;
                    indices[i * 6 + 3] = 0; indices[i * 6 + 4] = b; indices[i * 6 + 5] = a;
                }
                MeshWriteData mesh = textures != null
                    ? context.Allocate(6, 30, textures[geometry.FaceValues[face] - 1])
                    : context.Allocate(6, 30);
                mesh.SetAllVertices(vertices);
                mesh.SetAllIndices(indices);
            }
        }
    }

    // Ореол: веер с прозрачным краем, обход по часовой (ось y вниз).
    private void DrawGlow(MeshGenerationContext context, Vector2 center)
    {
        const int segments = 32;
        bool natural = data.NaturalSuccess || data.NaturalFailure;
        Color color = data.Success ? SuccessGlow : FailureGlow;
        float radius = GlowRadiusPixels * (natural ? 1.3f : 1f) * (0.85f + 0.15f * glow);
        float alpha = Mathf.Clamp01(glow * (natural ? 1f : 0.8f));
        Vertex[] vertices = new Vertex[1 + segments * 2];
        vertices[0] = MakeVertex(center, Tint(color, alpha), Vector2.zero);
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            vertices[1 + i] = MakeVertex(center + direction * radius * 0.45f, Tint(color, alpha * 0.6f), Vector2.zero);
            vertices[1 + segments + i] = MakeVertex(center + direction * radius, Tint(color, 0f), Vector2.zero);
        }
        ushort[] indices = new ushort[segments * 9];
        for (int i = 0; i < segments; i++)
        {
            ushort inner = (ushort)(1 + i), innerNext = (ushort)(1 + (i + 1) % segments);
            ushort outer = (ushort)(1 + segments + i), outerNext = (ushort)(1 + segments + (i + 1) % segments);
            int k = i * 9;
            indices[k] = 0; indices[k + 1] = inner; indices[k + 2] = innerNext;
            indices[k + 3] = inner; indices[k + 4] = outer; indices[k + 5] = outerNext;
            indices[k + 6] = inner; indices[k + 7] = outerNext; indices[k + 8] = innerNext;
        }
        MeshWriteData mesh = context.Allocate(vertices.Length, indices.Length);
        mesh.SetAllVertices(vertices);
        mesh.SetAllIndices(indices);
    }

    private static Color32 Tint(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }

    private static Vector2 Project(Vector3 point, Vector2 viewCenter)
    {
        float perspective = CameraDistance / (CameraDistance + point.z);
        return new Vector2(viewCenter.x + point.x * PixelsPerUnit * perspective,
                           viewCenter.y - point.y * PixelsPerUnit * perspective);
    }

    private static Vertex MakeVertex(Vector2 position, Color32 tint, Vector2 uv)
    {
        return new Vertex { position = new Vector3(position.x, position.y, Vertex.nearZ), tint = tint, uv = uv };
    }

    private static Color32 WithAlpha(Color color)
    {
        color.a = 1f;
        return color;
    }

    // ------------------------------------------------------------------
    // Интерфейс
    // ------------------------------------------------------------------

    private void BuildInterface(VisualElement root)
    {
        overlay = new VisualElement { name = "d12-roll-overlay", pickingMode = PickingMode.Position };
        overlay.style.position = Position.Absolute;
        overlay.style.left = overlay.style.top = overlay.style.right = overlay.style.bottom = 0f;
        overlay.style.backgroundColor = new Color(0f, 0f, 0f, 0.58f);
        overlay.style.alignItems = Align.Center;
        overlay.style.justifyContent = Justify.Center;
        overlay.RegisterCallback<PointerDownEvent>(OnClick);

        panel = new VisualElement();
        panel.style.width = 620f;
        panel.style.paddingTop = panel.style.paddingBottom = 14f;
        panel.style.paddingLeft = panel.style.paddingRight = 22f;
        panel.style.backgroundColor = new Color(0.10f, 0.08f, 0.06f, 0.94f);
        panel.style.borderTopWidth = panel.style.borderBottomWidth = panel.style.borderLeftWidth = panel.style.borderRightWidth = 1f;
        Color border = new Color(0.55f, 0.45f, 0.30f, 0.9f);
        panel.style.borderTopColor = panel.style.borderBottomColor = panel.style.borderLeftColor = panel.style.borderRightColor = border;
        panel.style.alignItems = Align.Center;
        overlay.Add(panel);

        // Порядок (решение пользователя 07.12.2026): сложность числом → кубик →
        // «Успех/Провал» → пояснение → галочка.
        Label title = MakeLabel("Сложность " + data.Difficulty.ToString(CultureInfo.InvariantCulture), 22f, BoneColor, true);
        panel.Add(title);

        diceView = new VisualElement { name = "d12-dice-view", pickingMode = PickingMode.Ignore };
        diceView.style.width = ViewWidth;
        diceView.style.height = ViewHeight;
        diceView.generateVisualContent += DrawDice;
        panel.Add(diceView);

        // Без рисунков граней — число выпавшей грани поверх кубика после броска.
        if (FaceTextures() == null)
        {
            foreach (Die die in dice)
            {
                die.ValueLabel = MakeLabel(string.Empty, 44f, new Color(0.20f, 0.13f, 0.08f), true);
                die.ValueLabel.style.position = Position.Absolute;
                die.ValueLabel.style.width = 120f;
                die.ValueLabel.style.left = ViewWidth * 0.5f + die.RestX * PixelsPerUnit - 60f;
                die.ValueLabel.style.top = DieCenterY - 34f;
                diceView.Add(die.ValueLabel);
            }
        }

        // Место под текст отведено заранее — строки не прыгают при появлении.
        resultLabel = MakeLabel(string.Empty, 34f, data.Success ? SuccessColor : FailureColor, true);
        resultLabel.style.marginTop = 0f;
        resultLabel.style.height = 42f;
        Color textGlow = data.Success ? SuccessGlow : FailureGlow;
        textGlow.a = 0.75f;
        resultLabel.style.textShadow = new TextShadow { offset = Vector2.zero, blurRadius = 10f, color = textGlow };
        panel.Add(resultLabel);
        breakdownLabel = MakeLabel(string.Empty, 15f, new Color(0.86f, 0.80f, 0.68f), false);
        breakdownLabel.style.minHeight = 20f;
        panel.Add(breakdownLabel);
        if (data.NaturalSuccess || data.NaturalFailure)
        {
            naturalLabel = MakeLabel(string.Empty, 14f, data.NaturalSuccess ? SuccessColor : FailureColor, true);
            naturalLabel.style.minHeight = 18f;
            panel.Add(naturalLabel);
        }
        confirmButton = BuildConfirmButton();
        panel.Add(confirmButton);

        root.Add(overlay);
        overlay.BringToFront();
    }

    private static Label MakeLabel(string text, float size, Color color, bool bold)
    {
        Label label = new Label(text);
        label.style.fontSize = size;
        label.style.color = color;
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.whiteSpace = WhiteSpace.Normal;
        label.style.marginTop = 4f;
        if (bold)
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
        return label;
    }


    private void OnClick(PointerDownEvent evt)
    {
        evt.StopPropagation();
        if (textShown)
            return;
        // Пропуск: сразу итог — кубик лежит, ореол уже спокойный, текст виден.
        Reveal();
        elapsed = TumbleSeconds + HopDelay + HopSeconds + 2f;
        ShowText();
        UpdateLanded();
    }

    // Кнопка-галочка: появляется, когда кубик лёг; рисуется Painter2D,
    // чтобы не зависеть от наличия символа ✓ в шрифте.
    private Button BuildConfirmButton()
    {
        Button button = new Button(Finish) { name = "d12-roll-confirm", tooltip = "Закрыть" };
        button.style.width = 64f;
        button.style.height = 52f;
        button.style.marginTop = 8f;
        button.style.backgroundColor = new Color(0.18f, 0.15f, 0.11f, 1f);
        Color edge = new Color(0.72f, 0.60f, 0.38f, 1f);
        button.style.borderTopWidth = button.style.borderBottomWidth = button.style.borderLeftWidth = button.style.borderRightWidth = 2f;
        button.style.borderTopColor = button.style.borderBottomColor = button.style.borderLeftColor = button.style.borderRightColor = edge;
        button.style.borderTopLeftRadius = button.style.borderTopRightRadius = button.style.borderBottomLeftRadius = button.style.borderBottomRightRadius = 4f;
        button.style.visibility = Visibility.Hidden;
        button.generateVisualContent += context =>
        {
            Rect rect = button.contentRect;
            Painter2D painter = context.painter2D;
            painter.strokeColor = BoneColor;
            painter.lineWidth = 5f;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.x + rect.width * 0.24f, rect.y + rect.height * 0.52f));
            painter.LineTo(new Vector2(rect.x + rect.width * 0.43f, rect.y + rect.height * 0.74f));
            painter.LineTo(new Vector2(rect.x + rect.width * 0.78f, rect.y + rect.height * 0.28f));
            painter.Stroke();
        };
        button.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
        return button;
    }

    private void Reveal()
    {
        if (revealed)
            return;
        revealed = true;
        foreach (Die die in dice)
        {
            ApplyPose(die, 1f);
            if (die.ValueLabel != null)
                die.ValueLabel.text = die.Value.ToString(CultureInfo.InvariantCulture);
        }

        diceView.MarkDirtyRepaint();
    }

    // После приземления подскока: итог, пояснение, галочка.
    private void ShowText()
    {
        if (textShown)
            return;
        textShown = true;
        string dicePart = data.DieTwo > 0
            ? "D12: " + data.DieOne + " и " + data.DieTwo + " → " + data.KeptDie
            : "D12: " + data.DieOne;
        string context = data.AppliedContextModifier == 0 ? string.Empty
            : (data.AppliedContextModifier > 0 ? " + " : " − ") + Math.Abs(data.AppliedContextModifier) + " обстоятельства";
        breakdownLabel.text = dicePart + " + " + data.QualityLabel + " " + data.QualityValue + context +
                              " = " + data.Total + " против " + data.Difficulty;
        if (naturalLabel != null)
            naturalLabel.text = data.NaturalSuccess ? "НАТУРАЛЬНАЯ 12 — успех при любом итоге" : "НАТУРАЛЬНАЯ 1 — провал при любом итоге";
        resultLabel.text = data.Success ? "УСПЕХ" : "ПРОВАЛ";
        confirmButton.style.visibility = Visibility.Visible;
    }

    // Кубик лёг: подскок засчитанного, ореол (вспышка в верхней точке, затем
    // слабое остаточное свечение), после приземления — текст.
    private void UpdateLanded()
    {
        float since = elapsed - TumbleSeconds - HopDelay;
        float hop = Mathf.Clamp01(since / HopSeconds);
        foreach (Die die in dice)
            die.Lift = die.Discarded || since <= 0f ? 0f : 4f * HopHeight * hop * (1f - hop);
        float apex = HopSeconds * 0.5f;
        float residual = data.NaturalSuccess || data.NaturalFailure ? 0.5f : 0.35f;
        glow = since <= 0f ? 0f
             : since < apex ? since / apex
             : residual + (1f - residual) * Mathf.Exp(-(since - apex) / 0.35f);
        if (since >= HopSeconds)
            ShowText();
        diceView.MarkDirtyRepaint();
    }


    private void Update()
    {
        if (finished)
            return;
        elapsed += Time.unscaledDeltaTime;
        if (!revealed)
        {
            float time01 = Mathf.Clamp01(elapsed / TumbleSeconds);
            foreach (Die die in dice)
                ApplyPose(die, time01);
            if (time01 >= 1f)
                Reveal();
        }
        else if (elapsed < TumbleSeconds + HopDelay + HopSeconds + 3f)
        {
            UpdateLanded();
        }
    }

    private void Finish()
    {
        if (finished)
            return;
        finished = true;
        overlay?.RemoveFromHierarchy();
        Action done = onDone;
        onDone = null;
        Destroy(gameObject);
        done?.Invoke();
    }

    private void OnDestroy()
    {
        overlay?.RemoveFromHierarchy();
    }
}

// Геометрия правильного додекаэдра: 12 пятиугольных граней, значения
// противоположных граней в сумме дают 13 (как у настоящего D12).
public sealed class D12Geometry
{
    private static D12Geometry instance;
    public static D12Geometry Instance => instance ?? (instance = new D12Geometry());

    public readonly Vector3[] FaceNormals = new Vector3[12];
    public readonly Vector3[] FaceUps = new Vector3[12];
    public readonly int[] FaceValues = new int[12];
    public readonly int[] FaceVertexStart = new int[12];
    public readonly float Inradius;
    private readonly Vector3[][] faceCorners = new Vector3[12][];

    private D12Geometry()
    {
        float phi = (1f + Mathf.Sqrt(5f)) / 2f;
        float inv = 1f / phi;
        List<Vector3> corners = new List<Vector3>();
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
            corners.Add(new Vector3(x, y, z));
        for (int a = -1; a <= 1; a += 2)
        for (int b = -1; b <= 1; b += 2)
        {
            corners.Add(new Vector3(0f, a * inv, b * phi));
            corners.Add(new Vector3(a * inv, b * phi, 0f));
            corners.Add(new Vector3(a * phi, 0f, b * inv));
        }
        // Нормировать: описанная сфера радиуса 0,5.
        float scale = 0.5f / Mathf.Sqrt(3f);
        for (int i = 0; i < corners.Count; i++)
            corners[i] *= scale;

        // Нормали граней — вершины двойственного икосаэдра (того же поворота), парами ±.
        List<Vector3> normals = new List<Vector3>();
        for (int a = -1; a <= 1; a += 2)
        for (int b = -1; b <= 1; b += 2)
        {
            normals.Add(new Vector3(a, 0f, b * phi).normalized);
            normals.Add(new Vector3(0f, a * phi, b).normalized);
            normals.Add(new Vector3(a * phi, b, 0f).normalized);
        }
        // Пары противоположных: значение k и 13 − k.
        bool[] assigned = new bool[12];
        int nextValue = 1;
        int faceIndex = 0;
        for (int i = 0; i < normals.Count; i++)
        {
            if (assigned[i])
                continue;
            int opposite = normals.FindIndex(n => Vector3.Dot(n, normals[i]) < -0.99f);
            assigned[i] = true;
            assigned[opposite] = true;
            FaceNormals[faceIndex] = normals[i];
            FaceValues[faceIndex] = nextValue;
            faceIndex++;
            FaceNormals[faceIndex] = normals[opposite];
            FaceValues[faceIndex] = 13 - nextValue;
            faceIndex++;
            nextValue++;
        }

        float inradius = 0f;
        for (int face = 0; face < 12; face++)
        {
            Vector3 normal = FaceNormals[face];
            List<Vector3> nearest = new List<Vector3>(corners);
            nearest.Sort((p, q) => Vector3.Dot(q, normal).CompareTo(Vector3.Dot(p, normal)));
            List<Vector3> five = nearest.GetRange(0, 5);
            Vector3 center = Vector3.zero;
            foreach (Vector3 corner in five)
                center += corner;
            center /= 5f;
            inradius = center.magnitude;
            Vector3 reference = (five[0] - center).normalized;
            Vector3 side = Vector3.Cross(normal, reference);
            five.Sort((p, q) =>
            {
                float ap = Mathf.Atan2(Vector3.Dot(p - center, side), Vector3.Dot(p - center, reference));
                float aq = Mathf.Atan2(Vector3.Dot(q - center, side), Vector3.Dot(q - center, reference));
                return ap.CompareTo(aq);
            });
            faceCorners[face] = five.ToArray();
            FaceUps[face] = reference;
        }
        Inradius = inradius;
    }

    // Пятиугольник на рисунке грани (1024×1024): центр и радиус до вершины
    // по внешнему краю рамки, в долях UV; вершина пятиугольника — вверху.
    public readonly Vector2 FaceArtCenterUV = new Vector2(0.5f, 1f - 554f / 1024f);
    private const float FaceArtRadius = 448f / 1024f;

    public Vector3[] FaceCorners(int face) => faceCorners[face];

    // UV вершины грани: направление от центра грани в осях (вправо, вверх).
    public Vector2 FaceCornerUV(int face, int corner)
    {
        Vector3 center = FaceNormals[face] * Inradius;
        Vector3 radial = (faceCorners[face][corner] - center).normalized;
        Vector3 up = FaceUps[face];
        Vector3 right = Vector3.Cross(FaceNormals[face], up);
        return FaceArtCenterUV + FaceArtRadius * new Vector2(Vector3.Dot(radial, right), Vector3.Dot(radial, up));
    }
}
