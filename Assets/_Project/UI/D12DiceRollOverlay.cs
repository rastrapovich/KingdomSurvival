using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

// Бросок D12 для активной проверки (канон v1.77 §27.12.5): до броска —
// сложность и шанс; кубик кувыркается ~1,5 с и ложится заранее известной
// гранью (результат уже решён детерминированно — анимация его не меняет);
// при преимуществе/помехе — два кубика, отброшенный тускнеет; затем
// расшифровка и крупно «Успех/Провал», натуральные 12/1 — вспышкой.
// Клик пропускает анимацию, второй клик закрывает. Грани — рисунки
// Resources/D12Dice/D12_Bone_Face_01…12 (бриф ProjectDocs/D12_DICE_ART_BRIEF_RU.md;
// растр не в Git); без них — процедурная заглушка с цифрами.
public sealed class D12DiceRollOverlay : MonoBehaviour
{
    private const float TumbleSeconds = 1.5f;
    private const float HoldSeconds = 1.8f;
    private const int RenderLayer = 31;
    private static readonly Vector3 RigOrigin = new Vector3(0f, -5000f, 0f);
    private static readonly Color BoneColor = new Color(0.91f, 0.86f, 0.74f);
    private static readonly Color InkColor = new Color(0.20f, 0.13f, 0.08f);
    private static readonly Color SuccessColor = new Color(0.62f, 0.80f, 0.45f);
    private static readonly Color FailureColor = new Color(0.86f, 0.40f, 0.33f);
    private static readonly Color NaturalSuccessFlash = new Color(0.95f, 0.78f, 0.30f, 0.55f);
    private static readonly Color NaturalFailureFlash = new Color(0.75f, 0.15f, 0.12f, 0.55f);

    private NarrativeCheckPresentationData data;
    private Action onDone;
    private VisualElement overlay;
    private VisualElement panel;
    private Label resultLabel;
    private Label breakdownLabel;
    private Label naturalLabel;
    private Camera diceCamera;
    private RenderTexture renderTexture;
    private readonly List<Die> dice = new List<Die>();
    private float elapsed;
    private bool revealed;
    private bool finished;

    private sealed class Die
    {
        public GameObject Root;
        public Mesh Mesh;
        public Color[] Colors;
        public Vector3[] FaceNormals;
        public int[] FaceVertexStart;
        public TextMesh[] Digits;
        public bool Textured;
        public Quaternion Target;
        public Vector3 SpinAxis;
        public float SpinDegrees;
        public Vector3 RestPosition;
        public bool Discarded;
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
        BuildScene();
        BuildInterface(root);
    }

    // ------------------------------------------------------------------
    // Сцена кубиков
    // ------------------------------------------------------------------

    private void BuildScene()
    {
        renderTexture = new RenderTexture(640, 320, 24, RenderTextureFormat.ARGB32) { name = "D12 Dice", antiAliasing = 4 };
        GameObject cameraObject = new GameObject("D12 Dice Camera");
        cameraObject.transform.SetParent(transform, false);
        cameraObject.transform.position = RigOrigin;
        cameraObject.layer = RenderLayer;
        diceCamera = cameraObject.AddComponent<Camera>();
        diceCamera.clearFlags = CameraClearFlags.SolidColor;
        diceCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        diceCamera.cullingMask = 1 << RenderLayer;
        diceCamera.fieldOfView = 26f;
        diceCamera.nearClipPlane = 0.1f;
        diceCamera.farClipPlane = 20f;
        diceCamera.allowHDR = false;
        diceCamera.targetTexture = renderTexture;

        bool two = data.DieTwo > 0;
        int keptFace = data.KeptDie;
        if (two)
        {
            bool firstKept = data.DieOne == keptFace;
            dice.Add(CreateDie(data.DieOne, new Vector3(-0.75f, 0f, 4.2f), 0, !firstKept));
            dice.Add(CreateDie(data.DieTwo, new Vector3(0.75f, 0f, 4.2f), 1, firstKept));
        }
        else
        {
            dice.Add(CreateDie(data.DieOne, new Vector3(0f, 0f, 4.2f), 0, false));
        }
    }

    private Die CreateDie(int value, Vector3 offset, int index, bool discarded)
    {
        D12Geometry geometry = D12Geometry.Instance;
        Die die = new Die
        {
            Root = new GameObject("D12 " + value),
            FaceNormals = geometry.FaceNormals,
            FaceVertexStart = geometry.FaceVertexStart,
            RestPosition = RigOrigin + offset,
            Discarded = discarded
        };
        die.Root.transform.SetParent(transform, false);
        die.Root.layer = RenderLayer;
        die.Mesh = geometry.CreateMesh();
        die.Colors = new Color[die.Mesh.vertexCount];
        die.Root.AddComponent<MeshFilter>().sharedMesh = die.Mesh;
        Material[] artMaterials = FaceMaterials(geometry);
        die.Textured = artMaterials != null;
        Material[] materials = new Material[12];
        for (int face = 0; face < 12; face++)
            materials[face] = die.Textured ? artMaterials[face] : DiceMaterial();
        die.Root.AddComponent<MeshRenderer>().sharedMaterials = materials;
        if (die.Textured)
        {
            ApplyPoseTarget(die, geometry, value, index);
            return die;
        }

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        die.Digits = new TextMesh[12];
        for (int face = 0; face < 12; face++)
        {
            GameObject digit = new GameObject("Face " + geometry.FaceValues[face]);
            digit.layer = RenderLayer;
            digit.transform.SetParent(die.Root.transform, false);
            Vector3 normal = geometry.FaceNormals[face];
            digit.transform.localPosition = normal * (geometry.Inradius + 0.004f);
            digit.transform.localRotation = Quaternion.LookRotation(-normal, geometry.FaceUps[face]);
            TextMesh text = digit.AddComponent<TextMesh>();
            int faceValue = geometry.FaceValues[face];
            text.text = faceValue == 6 || faceValue == 9 ? faceValue + "." : faceValue.ToString(CultureInfo.InvariantCulture);
            text.font = font;
            text.fontSize = 64;
            text.characterSize = 0.0105f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = InkColor;
            if (font != null)
                digit.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            die.Digits[face] = text;
        }

        ApplyPoseTarget(die, geometry, value, index);
        return die;
    }

    // Конечный поворот: грань value смотрит в камеру чуть снизу, цифра стоит прямо.
    private void ApplyPoseTarget(Die die, D12Geometry geometry, int value, int index)
    {
        int targetFace = Array.IndexOf(geometry.FaceValues, value);
        Vector3 view = new Vector3(0f, 0.28f, -1f).normalized;
        Quaternion align = Quaternion.FromToRotation(geometry.FaceNormals[targetFace], view);
        Vector3 currentUp = Vector3.ProjectOnPlane(align * geometry.FaceUps[targetFace], view);
        Vector3 wantedUp = Vector3.ProjectOnPlane(Vector3.up, view);
        float twist = Vector3.SignedAngle(currentUp, wantedUp, view);
        die.Target = Quaternion.AngleAxis(twist, view) * align;

        System.Random random = new System.Random(value * 31 + index * 7 + data.Total);
        die.SpinAxis = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).normalized;
        if (die.SpinAxis.sqrMagnitude < 0.01f)
            die.SpinAxis = Vector3.right;
        die.SpinDegrees = 900f + (float)random.NextDouble() * 540f;
        ApplyPose(die, 0f);
    }

    private static Material diceMaterial;
    private static Material[] faceMaterials;
    private static bool faceMaterialsLoaded;

    // Материалы граней по рисункам; null — рисунков нет (не все 12).
    private static Material[] FaceMaterials(D12Geometry geometry)
    {
        if (faceMaterialsLoaded)
            return faceMaterials;
        faceMaterialsLoaded = true;
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
        Material[] result = new Material[12];
        for (int face = 0; face < 12; face++)
        {
            int faceValue = geometry.FaceValues[face];
            Texture2D texture = Resources.Load<Texture2D>("D12Dice/D12_Bone_Face_" + faceValue.ToString("00", CultureInfo.InvariantCulture));
            if (texture == null)
                return faceMaterials = null;
            Material material = new Material(shader) { name = "D12 Face " + faceValue };
            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", Color.white);
            result[face] = material;
        }
        return faceMaterials = result;
    }

    private static Material DiceMaterial()
    {
        if (diceMaterial != null)
            return diceMaterial;
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
        diceMaterial = new Material(shader) { name = "D12 Dice (placeholder)" };
        if (diceMaterial.HasProperty("_BaseColor"))
            diceMaterial.SetColor("_BaseColor", Color.white);
        return diceMaterial;
    }

    private void ApplyPose(Die die, float time01)
    {
        float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(time01), 3f);
        Quaternion rotation = die.Target * Quaternion.AngleAxis(die.SpinDegrees * (1f - eased), die.SpinAxis);
        float bounce = Mathf.Abs(Mathf.Sin(time01 * Mathf.PI * 3.2f)) * 0.55f * (1f - eased);
        die.Root.transform.SetPositionAndRotation(die.RestPosition + Vector3.up * bounce, rotation);
        float pop = time01 >= 1f ? 1f : 1f + 0.06f * Mathf.Sin(Mathf.Clamp01((time01 - 0.85f) / 0.15f) * Mathf.PI);
        die.Root.transform.localScale = Vector3.one * pop;
        Shade(die, rotation, revealed && die.Discarded);
    }

    // Простое освещение цветом вершин: грань к свету светлее, кромка темнее.
    private static void Shade(Die die, Quaternion rotation, bool dim)
    {
        Vector3 light = new Vector3(-0.45f, 0.65f, -0.62f).normalized;
        float dimFactor = dim ? 0.42f : 1f;
        for (int face = 0; face < 12; face++)
        {
            Vector3 world = rotation * die.FaceNormals[face];
            float shade = (0.48f + 0.52f * Mathf.Max(0f, Vector3.Dot(world, light))) * dimFactor;
            // С рисунком цвет кости — в текстуре, вершины только освещают.
            Color tint = die.Textured ? Color.white : BoneColor;
            Color center = tint * Mathf.Min(1f, shade * (die.Textured ? 1.08f : 1f));
            Color rim = tint * (shade * (die.Textured ? 0.92f : 0.80f));
            center.a = rim.a = 1f;
            int start = die.FaceVertexStart[face];
            die.Colors[start] = center;
            for (int i = 1; i <= 5; i++)
                die.Colors[start + i] = rim;
            if (die.Digits == null)
                continue;
            Color ink = InkColor;
            ink.a = dim ? 0.45f : 1f;
            die.Digits[face].color = ink;
        }
        die.Mesh.colors = die.Colors;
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
        panel.style.paddingTop = panel.style.paddingBottom = 18f;
        panel.style.paddingLeft = panel.style.paddingRight = 22f;
        panel.style.backgroundColor = new Color(0.10f, 0.08f, 0.06f, 0.94f);
        panel.style.borderTopWidth = panel.style.borderBottomWidth = panel.style.borderLeftWidth = panel.style.borderRightWidth = 1f;
        Color border = new Color(0.55f, 0.45f, 0.30f, 0.9f);
        panel.style.borderTopColor = panel.style.borderBottomColor = panel.style.borderLeftColor = panel.style.borderRightColor = border;
        panel.style.alignItems = Align.Center;
        overlay.Add(panel);

        Label title = MakeLabel(NarrativeCheckPresentationBuilder.BuildSourceLabel(data).ToUpperInvariant(), 20f, BoneColor, true);
        panel.Add(title);

        int percent = (int)Math.Round(ChanceBeforeRoll(data) * 100.0, MidpointRounding.AwayFromZero);
        string edge = NarrativeCheckPresentationText.DescribeEdge(data.Edge);
        Label info = MakeLabel("Сложность " + NarrativeDifficultyLabels.Describe(data.Difficulty) + "  ·  шанс " + percent + "%" +
                               (string.IsNullOrEmpty(edge) ? string.Empty : "  ·  " + edge + " (два D12)"), 14f, new Color(0.80f, 0.74f, 0.62f), false);
        panel.Add(info);

        VisualElement diceView = new VisualElement();
        diceView.style.width = 576f;
        diceView.style.height = 288f;
        diceView.style.backgroundImage = Background.FromRenderTexture(renderTexture);
        panel.Add(diceView);

        breakdownLabel = MakeLabel(string.Empty, 15f, new Color(0.86f, 0.80f, 0.68f), false);
        panel.Add(breakdownLabel);
        naturalLabel = MakeLabel(string.Empty, 15f, NaturalSuccessFlash, true);
        panel.Add(naturalLabel);
        resultLabel = MakeLabel(string.Empty, 34f, BoneColor, true);
        panel.Add(resultLabel);
        Label hint = MakeLabel("клик — пропустить", 11f, new Color(0.6f, 0.55f, 0.45f), false);
        panel.Add(hint);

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
        if (!revealed)
        {
            elapsed = TumbleSeconds;
            Reveal();
        }
        else
        {
            Finish();
        }
    }

    private void Reveal()
    {
        if (revealed)
            return;
        revealed = true;
        foreach (Die die in dice)
            ApplyPose(die, 1f);

        string dicePart = data.DieTwo > 0
            ? "D12: " + data.DieOne + " и " + data.DieTwo + " → " + data.KeptDie
            : "D12: " + data.DieOne;
        string context = data.AppliedContextModifier == 0 ? string.Empty
            : (data.AppliedContextModifier > 0 ? " + " : " − ") + Math.Abs(data.AppliedContextModifier) + " обстоятельства";
        breakdownLabel.text = dicePart + " + " + data.QualityLabel + " " + data.QualityValue + context +
                              " = " + data.Total + " против " + data.Difficulty;
        if (data.NaturalSuccess || data.NaturalFailure)
        {
            naturalLabel.text = data.NaturalSuccess ? "НАТУРАЛЬНАЯ 12 — успех при любом итоге" : "НАТУРАЛЬНАЯ 1 — провал при любом итоге";
            naturalLabel.style.color = data.NaturalSuccess ? NaturalSuccessFlash : NaturalFailureFlash;
            Color flash = data.NaturalSuccess ? NaturalSuccessFlash : NaturalFailureFlash;
            panel.style.backgroundColor = flash;
            panel.schedule.Execute(() => panel.style.backgroundColor = new Color(0.10f, 0.08f, 0.06f, 0.94f)).StartingIn(380);
        }
        resultLabel.text = data.Success ? "УСПЕХ" : "ПРОВАЛ";
        resultLabel.style.color = data.Success ? SuccessColor : FailureColor;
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
        else if (elapsed >= TumbleSeconds + HoldSeconds)
        {
            Finish();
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
        if (diceCamera != null)
            diceCamera.targetTexture = null;
        if (renderTexture != null)
        {
            renderTexture.Release();
            Destroy(renderTexture);
        }
        foreach (Die die in dice)
        {
            if (die.Mesh != null)
                Destroy(die.Mesh);
        }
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
    private static readonly Vector2 FaceArtCenter = new Vector2(0.5f, 1f - 554f / 1024f);
    private const float FaceArtRadius = 448f / 1024f;

    // Меш: на грань центр + 5 вершин (свои, чтобы цвет грани был ровным);
    // каждая грань — отдельный сабмеш под свой рисунок.
    public Mesh CreateMesh()
    {
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int>[] faceTriangles = new List<int>[12];
        for (int face = 0; face < 12; face++)
        {
            List<int> triangles = faceTriangles[face] = new List<int>();
            FaceVertexStart[face] = vertices.Count;
            Vector3[] five = faceCorners[face];
            Vector3 center = FaceNormals[face] * Inradius;
            Vector3 up = FaceUps[face];
            Vector3 right = Vector3.Cross(FaceNormals[face], up);
            int start = vertices.Count;
            vertices.Add(center);
            uvs.Add(FaceArtCenter);
            foreach (Vector3 corner in five)
            {
                Vector3 radial = (corner - center).normalized;
                vertices.Add(corner);
                uvs.Add(FaceArtCenter + FaceArtRadius * new Vector2(Vector3.Dot(radial, right), Vector3.Dot(radial, up)));
            }
            for (int i = 0; i < 5; i++)
            {
                int a = start + 1 + i;
                int b = start + 1 + (i + 1) % 5;
                // Лицевая сторона Unity — та, куда смотрит Cross(b − a, c − a) треугольника (a, b, c).
                Vector3 cross = Vector3.Cross(vertices[a] - center, vertices[b] - center);
                if (Vector3.Dot(cross, FaceNormals[face]) < 0f)
                {
                    triangles.Add(start);
                    triangles.Add(b);
                    triangles.Add(a);
                }
                else
                {
                    triangles.Add(start);
                    triangles.Add(a);
                    triangles.Add(b);
                }
            }
        }
        Mesh mesh = new Mesh { name = "D12" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 12;
        for (int face = 0; face < 12; face++)
            mesh.SetTriangles(faceTriangles[face], face);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
