using System.Collections.Generic;
using KingdomSurvival.MapLab;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace KingdomSurvival.MapLabBridge
{
    // 01.12.2026 (бриф LOCATION_BATTLE_ARENAS_ART_BRIEF_RU, решения пользователя):
    // подземная арена — пещера, нора, шахта, погреб. Клетки, вырезанные формой
    // поля (MapLabArenaCellKind.Wall), и всё за рамкой — толща породы:
    // - поле «порода / пол» на сетке мира: граница идёт по рёбрам гексов, со
    //   своей неровностью (шум), чтобы пещера не была сотами;
    // - высота толщи — по заслонению: дальняя стена высокая, ближняя низкая
    //   (срез), чтобы толща не закрывала клетки поля на экране;
    // - толща сверху — рисунок по мировым XZ, вырезанный по полю;
    // - лента стены по границе, лицом к полу: дальние и боковые стены видны,
    //   ближние (спиной к камере) отсекаются — на их месте срез края;
    // - вставки (проём хода, крепь), факелы у дальних стен, предметы набора;
    // - темнота: плоскость поверх нижнего кадра умножает цвет на сумрак и
    //   тёплые пятна огня.
    // Толща, стены и срез — в слое объектов: ближняя порода закрывает ноги
    // бойца за ней, как камень и дерево. Правила боя от рисунка не зависят.
    public sealed partial class MapLabArena
    {
        private const string UndergroundGroup = "ArtUnderground";
        private const string DarknessGroup = "ArenaDarkness";
        private const string UndergroundKind = "arena-underground";

        private ArenaUndergroundSet undergroundSet;
        private readonly List<Object> undergroundOwned = new List<Object>();
        private readonly List<Vector4> arenaLights = new List<Vector4>();
        private static Shader undergroundShader, darknessShader;
        private static readonly int ArenaLightsId = Shader.PropertyToID("_ArenaLights");
        private static readonly int ArenaLightCountId = Shader.PropertyToID("_ArenaLightCount");

        // Поле «порода / пол» (>0 — пол) и высота толщи на сетке мира.
        private float[] caveField, caveHeight;
        private int caveCols;
        private float caveStep;
        private readonly List<List<Vector2>> caveChains = new List<List<Vector2>>();
        // Места у дальних стен (мир XZ и нормаль к полу) — для факелов и вставок.
        private readonly List<(Vector2 Point, Vector2 Normal)> farWallSpots = new List<(Vector2, Vector2)>();

        public bool IsUnderground => !string.IsNullOrEmpty(Spec.Underground);
        // Для проверок: сколько отрезков стены и срезов построено, есть ли рисунки набора.
        public int UndergroundWallQuads { get; private set; }
        public int UndergroundRimQuads { get; private set; }
        public bool UndergroundHasArt => undergroundSet != null && undergroundSet.RockTop.Exists(t => t != null);
        public int ArenaLightCount => arenaLights.Count;

        // Высота толщи: дальняя стена и ближний срез (в радиусах гекса).
        private const float WallHighHexes = 2.2f;
        private const float WallLowHexes = 0.3f;

        // ---------- настройка профиля ----------

        private void ConfigureUnderground(MapLabSettings s)
        {
            undergroundSet = ArenaUndergroundKit.Load()?.Find(Spec.Underground);
            ArenaUndergroundSet colors = undergroundSet ?? new ArenaUndergroundSet { Id = Spec.Underground };
            MapLabPalette source = s.PainterlyStyle.Palette != null ? s.PainterlyStyle.Palette : MapLabPalette.CreateFallback();
            MapLabPalette palette = Object.Instantiate(source);
            palette.name = "MapLab Arena Underground Palette";
            palette.hideFlags = HideFlags.HideAndDontSave;
            // Пол вместо травы: камень, глина, утоптанная земля.
            palette.GrassA = colors.FloorMid;
            palette.GrassB = colors.FloorLight;
            palette.GrassDry = colors.FloorDry;
            palette.GrassLush = colors.FloorDark;
            palette.ForestFloor = colors.FloorDark;
            palette.FieldStraw = colors.FloorDry;
            palette.FieldOchre = colors.FloorMid;
            palette.FieldGreen = colors.FloorMid;
            palette.FieldFallow = colors.FloorDark;
            palette.Paper = Color.Lerp(colors.FloorDark, Color.black, 0.35f);
            s.PainterlyStyle.Palette = palette;
            // Травяные фактуры этапа 02 давали полу оливковый оттенок.
            s.Art.GroundTextures = false;
            undergroundOwned.Add(palette);
        }

        // ---------- поле и границы (до декора) ----------

        // Мир XZ всех центров: пол (клетки поля, кроме толщи) и порода.
        private void ComputeCaveField(float side)
        {
            float hex = Spec.HexWorld;
            List<Vector2> floor = new List<Vector2>();
            List<Vector2> rock = new List<Vector2>();
            foreach ((Vector2 center, MapLabArenaCellKind kind) in Spec.Cells)
                (kind == MapLabArenaCellKind.Wall ? rock : floor).Add(ToWorld(center));
            foreach (Vector2 center in Spec.RockCenters)
                rock.Add(ToWorld(center));

            caveStep = hex * 0.16f;
            caveCols = Mathf.Max(8, Mathf.CeilToInt(side / caveStep) + 1);
            caveField = new float[caveCols * caveCols];
            caveHeight = new float[caveCols * caveCols];
            MapLabNoise noise = new MapLabNoise(MapLabRandom.StreamSeed(Spec.Seed, "arena-cave-edge", MapLabData.AlgorithmVersion));
            float lean = sin / Mathf.Max(0.05f, cos);
            for (int z = 0; z < caveCols; z++)
            for (int x = 0; x < caveCols; x++)
            {
                Vector2 p = new Vector2(x * caveStep, z * caveStep);
                float dFloor = float.MaxValue, dRock = float.MaxValue;
                foreach (Vector2 c in floor) dFloor = Mathf.Min(dFloor, (c - p).sqrMagnitude);
                foreach (Vector2 c in rock) dRock = Mathf.Min(dRock, (c - p).sqrMagnitude);
                dFloor = Mathf.Sqrt(dFloor);
                dRock = rock.Count > 0 ? Mathf.Sqrt(dRock) : hex * 4f;
                // Граница Вороного «пол / порода» — рёбра гексов; шум даёт неровный
                // край, небольшой запас — края клеток поля не уходят в стену.
                float g = (dRock - dFloor) / hex + 0.12f + noise.Fbm(p.x / (hex * 1.4f), p.y / (hex * 1.4f), 3) * 0.22f;
                if (dFloor > hex * 2.2f)
                    g = Mathf.Min(g, -0.5f);
                caveField[z * caveCols + x] = g;

                // Высота: не закрывать на экране пол позади (дальше от зрителя).
                float allowed = WallHighHexes * hex;
                foreach (Vector2 c in floor)
                {
                    if (c.y <= p.y || Mathf.Abs(c.x - p.x) > hex * 1.4f)
                        continue;
                    float gap = c.y - p.y - hex * 0.95f;
                    allowed = Mathf.Min(allowed, Mathf.Max(0f, gap) * lean);
                }
                caveHeight[z * caveCols + x] = Mathf.Clamp(allowed, WallLowHexes * hex, WallHighHexes * hex);
            }
            // Плавная высота (без ступенек по столбцам клеток).
            for (int pass = 0; pass < 3; pass++)
            {
                float[] next = new float[caveHeight.Length];
                for (int z = 0; z < caveCols; z++)
                for (int x = 0; x < caveCols; x++)
                {
                    float sum = 0f; int count = 0;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, zz = z + dz;
                        if (xx < 0 || zz < 0 || xx >= caveCols || zz >= caveCols) continue;
                        sum += caveHeight[zz * caveCols + xx];
                        count++;
                    }
                    // Сглаживание только вниз: дальняя стена не наползает на пол.
                    next[z * caveCols + x] = Mathf.Min(caveHeight[z * caveCols + x], sum / count + hex * 0.05f);
                }
                caveHeight = next;
            }
            BuildCaveChains();
        }

        private float FieldAt(Vector2 p) => Bilinear(caveField, p);
        private float HeightAt(Vector2 p) => Bilinear(caveHeight, p);

        private float Bilinear(float[] grid, Vector2 p)
        {
            float fx = Mathf.Clamp(p.x / caveStep, 0f, caveCols - 1.001f);
            float fz = Mathf.Clamp(p.y / caveStep, 0f, caveCols - 1.001f);
            int x = (int)fx, z = (int)fz;
            float tx = fx - x, tz = fz - z;
            float a = grid[z * caveCols + x], b = grid[z * caveCols + x + 1];
            float c = grid[(z + 1) * caveCols + x], d = grid[(z + 1) * caveCols + x + 1];
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), tz);
        }

        // Нормаль к полу (в сторону роста поля).
        private Vector2 FloorNormal(Vector2 p)
        {
            float e = caveStep;
            Vector2 grad = new Vector2(FieldAt(p + new Vector2(e, 0f)) - FieldAt(p - new Vector2(e, 0f)),
                FieldAt(p + new Vector2(0f, e)) - FieldAt(p - new Vector2(0f, e)));
            return grad.sqrMagnitude > 1e-8f ? grad.normalized : Vector2.up;
        }

        // Граница поля на уровне 0 (марширующие квадраты) → цепочки точек.
        private void BuildCaveChains()
        {
            caveChains.Clear();
            List<(Vector2 A, Vector2 B)> segments = new List<(Vector2, Vector2)>();
            Vector2 Edge(int x0, int z0, int x1, int z1)
            {
                float a = caveField[z0 * caveCols + x0], b = caveField[z1 * caveCols + x1];
                float t = Mathf.Abs(a - b) < 1e-6f ? 0.5f : Mathf.Clamp01(a / (a - b));
                return Vector2.Lerp(new Vector2(x0, z0), new Vector2(x1, z1), t) * caveStep;
            }
            for (int z = 0; z < caveCols - 1; z++)
            for (int x = 0; x < caveCols - 1; x++)
            {
                int code = (caveField[z * caveCols + x] > 0f ? 1 : 0) | (caveField[z * caveCols + x + 1] > 0f ? 2 : 0) |
                           (caveField[(z + 1) * caveCols + x + 1] > 0f ? 4 : 0) | (caveField[(z + 1) * caveCols + x] > 0f ? 8 : 0);
                if (code == 0 || code == 15)
                    continue;
                Vector2 bottom = Edge(x, z, x + 1, z), right = Edge(x + 1, z, x + 1, z + 1);
                Vector2 top = Edge(x, z + 1, x + 1, z + 1), left = Edge(x, z, x, z + 1);
                switch (code)
                {
                    case 1: case 14: segments.Add((left, bottom)); break;
                    case 2: case 13: segments.Add((bottom, right)); break;
                    case 3: case 12: segments.Add((left, right)); break;
                    case 4: case 11: segments.Add((right, top)); break;
                    case 6: case 9: segments.Add((bottom, top)); break;
                    case 7: case 8: segments.Add((left, top)); break;
                    case 5: segments.Add((left, bottom)); segments.Add((right, top)); break;
                    case 10: segments.Add((bottom, right)); segments.Add((left, top)); break;
                }
            }
            // Сшивка отрезков по общим концам.
            Dictionary<long, List<int>> byPoint = new Dictionary<long, List<int>>();
            long Key(Vector2 p) => ((long)Mathf.RoundToInt(p.x * 1000f) << 32) ^ (uint)Mathf.RoundToInt(p.y * 1000f);
            for (int i = 0; i < segments.Count; i++)
            {
                foreach (Vector2 end in new[] { segments[i].A, segments[i].B })
                {
                    long key = Key(end);
                    if (!byPoint.TryGetValue(key, out List<int> list))
                        byPoint[key] = list = new List<int>();
                    list.Add(i);
                }
            }
            bool[] used = new bool[segments.Count];
            for (int i = 0; i < segments.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                LinkedList<Vector2> chain = new LinkedList<Vector2>();
                chain.AddLast(segments[i].A);
                chain.AddLast(segments[i].B);
                for (int dir = 0; dir < 2; dir++)
                {
                    while (true)
                    {
                        Vector2 end = dir == 0 ? chain.Last.Value : chain.First.Value;
                        int next = -1;
                        foreach (int candidate in byPoint[Key(end)])
                            if (!used[candidate]) { next = candidate; break; }
                        if (next < 0) break;
                        used[next] = true;
                        Vector2 other = Key(segments[next].A) == Key(end) ? segments[next].B : segments[next].A;
                        if (dir == 0) chain.AddLast(other); else chain.AddFirst(other);
                    }
                }
                List<Vector2> points = Resample(new List<Vector2>(chain), Spec.HexWorld * 0.22f);
                // Сглаживание ломаной (марширующие квадраты дают ступеньки).
                for (int pass = 0; pass < 2; pass++)
                    for (int p = 1; p < points.Count - 1; p++)
                        points[p] = Vector2.Lerp(points[p], (points[p - 1] + points[p + 1]) * 0.5f, 0.5f);
                if (points.Count >= 3)
                    caveChains.Add(points);
            }

            // Дальние стены (лицом к зрителю) внутри кадра — места факелов и вставок.
            farWallSpots.Clear();
            Rect frame = new Rect(Margin, zBottom, Spec.Aspect * k, depth);
            foreach (List<Vector2> chain in caveChains)
                for (int i = 0; i < chain.Count; i += 3)
                {
                    Vector2 n = FloorNormal(chain[i]);
                    if (n.y < -0.55f && frame.Contains(chain[i]) && HeightAt(chain[i]) > Spec.HexWorld * 1.2f)
                        farWallSpots.Add((chain[i], n));
                }
        }

        private static List<Vector2> Resample(List<Vector2> points, float step)
        {
            List<Vector2> result = new List<Vector2>();
            if (points.Count == 0) return result;
            result.Add(points[0]);
            float carry = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                Vector2 a = points[i - 1], b = points[i];
                float length = Vector2.Distance(a, b);
                float t = step - carry;
                while (t <= length)
                {
                    result.Add(Vector2.Lerp(a, b, t / length));
                    t += step;
                }
                carry = length - (t - step);
            }
            if (Vector2.Distance(result[result.Count - 1], points[points.Count - 1]) > step * 0.3f)
                result.Add(points[points.Count - 1]);
            return result;
        }

        // ---------- декор набора (до сборки) ----------

        // Пятна пола на щебне и провале, предметы набора, факелы у дальних стен.
        private void PlaceUndergroundDecor(MapLabComposition c, MapLabRandom rng, List<Vector2> keep, List<Vector2> blocked)
        {
            float hex = Spec.HexWorld;
            string set = string.IsNullOrEmpty(Spec.UndergroundObjectSet) ? Spec.Underground : Spec.UndergroundObjectSet;
            List<MapLabDecorArt> objectArt = Role(MapLabDecorRole.ArenaObject);
            List<MapLabDecorArt> Pool(params string[] kinds)
            {
                foreach (string kind in kinds)
                {
                    List<MapLabDecorArt> pool = objectArt.FindAll(art => art.ObjectKind == kind);
                    if (pool.Count > 0) return pool;
                }
                return new List<MapLabDecorArt>();
            }
            void Put(MapLabDecorArt art, Vector2 p, float widthHexes, bool floor)
            {
                float height = art.Height * (hex * widthHexes) / Mathf.Max(0.05f, art.HalfWidth * 2f);
                MapLabArtEntry sized = MapLabArtAssets.AddSized(decorSet, art, "#cave" + Mathf.RoundToInt(widthHexes * 10f), height);
                if (sized == null) return;
                c.Features.Add((p, sized.Id, UndergroundKind));
                if (floor) groundArtIds.Add(sized.Id);
                decorPlaced.Add((p, hex * 0.5f));
                DecorFeatures++;
            }

            ulong rubbleBit = MapLabArenaSurfaces.Bit(MapLabArenaSurface.Rubble);
            ulong cliffBit = MapLabArenaSurfaces.Bit(MapLabArenaSurface.Cliff);
            List<MapLabDecorArt> scree = Pool(set + ".rubble", "cave.rubble");
            List<MapLabDecorArt> pit = Pool(set + ".pit", "cave.pit");
            bool standingPit = pit.Count > 0 && pit[0].ObjectKind == "mine.pit";
            foreach ((Vector2 center, ulong layers) in Spec.Surfaces)
            {
                Vector2 p = ToWorld(center);
                if ((layers & rubbleBit) != 0UL && scree.Count > 0)
                    Put(MapLabArtAssets.Pick(scree, rng.Value()), p + new Vector2(rng.Range(-0.15f, 0.15f), rng.Range(-0.1f, 0.1f)) * hex, 1.55f, true);
                if ((layers & cliffBit) != 0UL && pit.Count > 0)
                    Put(MapLabArtAssets.Pick(pit, rng.Value()), p, standingPit ? 1.6f : 1.6f, !standingPit);
            }

            // Пятна набора на свободных клетках (нора — подстилка и кости,
            // погреб — зола): мимо стартов и объектов.
            List<MapLabDecorArt> patches = Pool(Spec.Underground + ".floor", set + ".floor");
            if (patches.Count > 0)
            {
                int count = 2 + (int)(rng.Value() * 2f);
                for (int i = 0, attempt = 0; i < count && attempt < 40; attempt++)
                {
                    (Vector2 center, MapLabArenaCellKind kind) = Spec.Cells[(int)(rng.Value() * Spec.Cells.Count) % Spec.Cells.Count];
                    if (kind != MapLabArenaCellKind.Open) continue;
                    Vector2 p = ToWorld(center);
                    bool near = false;
                    foreach (Vector2 q in keep) if (Vector2.Distance(q, p) < hex * 1.2f) { near = true; break; }
                    foreach (Vector2 q in blocked) if (Vector2.Distance(q, p) < hex * 1.2f) { near = true; break; }
                    if (near) continue;
                    Put(MapLabArtAssets.Pick(patches, rng.Value()), p, 1.3f, true);
                    blocked.Add(p);
                    i++;
                }
            }

            // У дальних стен: факелы (2–3), предметы набора, лаз норы.
            List<MapLabDecorArt> torches = Pool("gen.torch");
            List<MapLabDecorArt> props = Pool(Spec.Underground + ".prop", set + ".prop");
            List<MapLabDecorArt> holes = Pool(Spec.Underground + ".hole", set + ".hole");
            List<(Vector2 Point, Vector2 Normal)> spots = new List<(Vector2, Vector2)>(farWallSpots);
            spots.Sort((a, b) => a.Point.x.CompareTo(b.Point.x));
            arenaLights.Clear();
            int torchCount = spots.Count == 0 ? 0 : Mathf.Min(3, 2 + (int)(rng.Value() * 2f));
            for (int i = 0; i < torchCount; i++)
            {
                (Vector2 point, Vector2 normal) = spots[Mathf.Clamp((int)((i + 0.5f) / torchCount * spots.Count), 0, spots.Count - 1)];
                Vector2 p = point + normal * hex * 0.35f;
                if (torches.Count > 0)
                    Put(MapLabArtAssets.Pick(torches, rng.Value()), p, 0.55f, false);
                arenaLights.Add(new Vector4(p.x, p.y, hex * 3.4f, undergroundSet?.TorchStrength ?? 0.55f));
            }
            List<MapLabDecorArt> extras = holes.Count > 0 ? holes : props;
            int extraCount = extras.Count == 0 || spots.Count == 0 ? 0 : 1 + (int)(rng.Value() * 2f);
            for (int i = 0; i < extraCount; i++)
            {
                (Vector2 point, Vector2 normal) = spots[(int)(rng.Value() * spots.Count) % spots.Count];
                Put(MapLabArtAssets.Pick(extras, rng.Value()), point + normal * hex * 0.3f, 1.0f, false);
            }
            // Мягкий общий свет посередине поля — поле читается и без факелов.
            Vector2 middle = ToWorld(new Vector2(Spec.Aspect * 0.5f, 0.55f));
            arenaLights.Add(new Vector4(middle.x, middle.y, hex * 7f, 0.16f));
        }

        // ---------- геометрия (после сборки мира) ----------

        private void BuildUnderground()
        {
            if (caveField == null)
                return;
            if (undergroundShader == null) undergroundShader = Resources.Load<Shader>("MapLabArenaUnderground");
            if (darknessShader == null) darknessShader = Resources.Load<Shader>("MapLabArenaDarkness");
            GameObject group = new GameObject(UndergroundGroup) { hideFlags = HideFlags.HideAndDontSave, layer = Layer };
            group.transform.SetParent(view.transform, false);
            GameObject darkGroup = new GameObject(DarknessGroup) { hideFlags = HideFlags.HideAndDontSave, layer = Layer };
            darkGroup.transform.SetParent(view.transform, false);
            float floorY = mean;
            ArenaUndergroundSet set = undergroundSet;
            uint salt = (uint)Spec.Seed;

            // 1. Толща сверху.
            Texture2D top = Pick(set?.RockTop, salt);
            Material topMaterial = Surface(top, planar: true, cull: CullMode.Back);
            topMaterial.SetFloat("_PlanarScale", Spec.HexWorld * Mathf.Sqrt(3f) * 2f);
            AddMesh(group, "Underground Rock Top", BuildRockTop(floorY), topMaterial);

            // 2. Стены (лицом к полу) и срезы ближнего края.
            List<Texture2D> faces = set?.WallFace?.FindAll(t => t != null) ?? new List<Texture2D>();
            if (faces.Count == 0) faces.Add(null);
            Texture2D rim = Pick(set?.Rim, salt + 7u);
            Dictionary<int, WallMesh> wallMeshes = new Dictionary<int, WallMesh>();
            WallMesh rims = new WallMesh();
            UndergroundWallQuads = 0;
            UndergroundRimQuads = 0;
            for (int ci = 0; ci < caveChains.Count; ci++)
                BuildWall(caveChains[ci], floorY, faces.Count, (uint)ci * 7919u + salt, wallMeshes, rims);
            foreach (KeyValuePair<int, WallMesh> pair in wallMeshes)
                AddMesh(group, "Underground Wall " + pair.Key, pair.Value.ToMesh("Underground Wall"), Surface(faces[pair.Key], false, CullMode.Back));
            if (rims.Positions.Count > 0)
            {
                Material rimMaterial = Surface(rim, false, CullMode.Off);
                // Срез — поверх кромки ближней толщи.
                rimMaterial.renderQueue = 2460;
                AddMesh(group, "Underground Rim", rims.ToMesh("Underground Rim"), rimMaterial);
            }

            // 3. Вставки (проём хода, крепь шахты) на дальних стенах.
            List<Texture2D> inserts = set?.Inserts?.FindAll(t => t != null) ?? new List<Texture2D>();
            if (inserts.Count > 0 && farWallSpots.Count > 0)
            {
                MapLabRandom rng = MapLabRandom.ForStream(Spec.Seed, "arena-cave-inserts", MapLabData.AlgorithmVersion);
                List<(Vector2 Point, Vector2 Normal)> spots = new List<(Vector2, Vector2)>(farWallSpots);
                spots.Sort((a, b) => a.Point.x.CompareTo(b.Point.x));
                // Проём у края каждой стороны: откуда пришёл отряд и противник.
                int[] picks = { 0, spots.Count - 1 };
                for (int i = 0; i < picks.Length; i++)
                {
                    if (i > 0 && picks[i] == picks[0]) break;
                    (Vector2 point, Vector2 normal) = spots[picks[i]];
                    Texture2D texture = inserts[(int)(rng.Value() * inserts.Count) % inserts.Count];
                    float h = Mathf.Min(HeightAt(point), Spec.HexWorld * 1.9f);
                    WallMesh quad = new WallMesh();
                    Vector2 right = new Vector2(-normal.y, normal.x);
                    Vector2 a = point + normal * 0.12f - right * h * 0.5f, b = point + normal * 0.12f + right * h * 0.5f;
                    quad.Quad(new Vector3(a.x, floorY - 0.15f, a.y), new Vector3(b.x, floorY - 0.15f, b.y),
                        new Vector3(b.x, floorY + h, b.y), new Vector3(a.x, floorY + h, a.y), 0f, 1f, 0f, 1f, Color.white);
                    Material insertMaterial = Surface(texture, false, CullMode.Off);
                    insertMaterial.renderQueue = 2455;
                    AddMesh(group, "Underground Insert", quad.ToMesh("Underground Insert"), insertMaterial);
                    arenaLights.Add(new Vector4(point.x + normal.x * Spec.HexWorld, point.y + normal.y * Spec.HexWorld, Spec.HexWorld * 2.4f, 0.18f));
                }
            }

            // 4. Темнота поверх нижнего кадра.
            if (darknessShader != null && darknessShader.isSupported)
            {
                Material dark = new Material(darknessShader) { name = "MapLab Arena Darkness", hideFlags = HideFlags.HideAndDontSave };
                dark.SetColor("_Ambient", set != null ? set.Ambient : new Color(0.58f, 0.55f, 0.53f, 1f));
                undergroundOwned.Add(dark);
                float side = view.Data.Size;
                WallMesh plane = new WallMesh();
                plane.Quad(new Vector3(-side, floorY + 0.05f, -side), new Vector3(side * 2f, floorY + 0.05f, -side),
                    new Vector3(side * 2f, floorY + 0.05f, side * 2f), new Vector3(-side, floorY + 0.05f, side * 2f), 0f, 1f, 0f, 1f, Color.white);
                AddMesh(darkGroup, "Underground Darkness", plane.ToMesh("Underground Darkness"), dark);
            }
        }

        private static Texture2D Pick(List<Texture2D> list, uint salt)
        {
            if (list == null) return null;
            List<Texture2D> usable = list.FindAll(t => t != null);
            return usable.Count == 0 ? null : usable[(int)(salt % (uint)usable.Count)];
        }

        private Material Surface(Texture2D texture, bool planar, CullMode cull)
        {
            Material material = new Material(undergroundShader != null ? undergroundShader : Shader.Find("Hidden/Kingdom Survival/MapLab Arena Underground"))
            {
                name = "MapLab Arena Underground", hideFlags = HideFlags.HideAndDontSave
            };
            // Без рисунка набора — сплошной тёплый камень (заглушка до импорта).
            material.SetTexture("_MainTex", texture != null ? (Texture)texture : Texture2D.whiteTexture);
            material.SetFloat("_Planar", planar ? 1f : 0f);
            material.SetFloat("_Cull", (float)cull);
            material.SetFloat("_Cutoff", 0.5f);
            undergroundOwned.Add(material);
            return material;
        }

        private void AddMesh(GameObject group, string name, Mesh mesh, Material material)
        {
            if (mesh == null || mesh.vertexCount == 0)
                return;
            undergroundOwned.Add(mesh);
            GameObject go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave, layer = Layer };
            go.transform.SetParent(group.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // Толща: сетка мира, высота — по заслонению, альфа вершины — «порода».
        private Mesh BuildRockTop(float floorY)
        {
            int n = caveCols;
            WallMesh mesh = new WallMesh();
            int[] index = new int[n * n];
            for (int i = 0; i < index.Length; i++) index[i] = -1;
            Color Shade(float g) => new Color(0.9f, 0.88f, 0.86f, Mathf.Clamp01(0.5f - g * 3f));
            int Vertex(int x, int z)
            {
                int id = z * n + x;
                if (index[id] >= 0) return index[id];
                index[id] = mesh.Positions.Count;
                float h = caveHeight[id];
                mesh.Add(new Vector3(x * caveStep, floorY + h, z * caveStep), Vector2.zero, Shade(caveField[id]));
                return index[id];
            }
            for (int z = 0; z < n - 1; z++)
            for (int x = 0; x < n - 1; x++)
            {
                // Квадрат, где есть порода (или граница рядом).
                if (caveField[z * n + x] > 0.2f && caveField[z * n + x + 1] > 0.2f &&
                    caveField[(z + 1) * n + x] > 0.2f && caveField[(z + 1) * n + x + 1] > 0.2f)
                    continue;
                int a = Vertex(x, z), b = Vertex(x + 1, z), c = Vertex(x + 1, z + 1), d = Vertex(x, z + 1);
                mesh.Indices.Add(a); mesh.Indices.Add(d); mesh.Indices.Add(c);
                mesh.Indices.Add(a); mesh.Indices.Add(c); mesh.Indices.Add(b);
            }
            return mesh.ToMesh("Underground Rock Top");
        }

        // Лента стены по цепочке: U — по длине дуги (ширина плитки следует высоте,
        // без растяжения), вариант рисунка — на целую плитку (стыки семьи совпадают).
        private void BuildWall(List<Vector2> chain, float floorY, int variants, uint salt, Dictionary<int, WallMesh> meshes, WallMesh rims)
        {
            float hex = Spec.HexWorld;
            const float aspect = 2048f / 768f;
            float sink = hex * 0.12f;
            float u = 0f;
            float rimHeight = hex * 0.55f;
            float rimTile = rimHeight * 8f;
            float rimU = 0f;
            for (int i = 1; i < chain.Count; i++)
            {
                Vector2 a = chain[i - 1], b = chain[i];
                Vector2 mid = (a + b) * 0.5f;
                Vector2 normal = FloorNormal(mid);
                float ha = HeightAt(a), hb = HeightAt(b);
                float length = Vector2.Distance(a, b);
                float span = (ha + hb) * 0.5f + sink;
                float du = length / Mathf.Max(0.2f, span * aspect);
                // Направление обхода: лицевая сторона смотрит на пол.
                Vector2 along = (b - a).normalized;
                bool flip = along.x * normal.y - along.y * normal.x > 0f;
                Vector2 p0 = flip ? b : a, p1 = flip ? a : b;
                float h0 = flip ? hb : ha, h1 = flip ? ha : hb;
                int tile = Mathf.FloorToInt(u + du * 0.5f);
                int variant = variants <= 1 ? 0 : (int)(Hash(salt + (uint)tile * 2654435761u) % (uint)variants);
                if (!meshes.TryGetValue(variant, out WallMesh mesh))
                    meshes[variant] = mesh = new WallMesh();
                // Тон стороны: обращённые к свету (влево и к зрителю) светлее.
                float light = Mathf.Clamp01(0.5f + 0.5f * Vector2.Dot(normal, new Vector2(-0.6f, -0.8f)));
                Color tone = Color.Lerp(new Color(0.74f, 0.72f, 0.72f), Color.white, light);
                float u0 = flip ? u + du : u, u1 = flip ? u : u + du;
                mesh.Quad(new Vector3(p0.x, floorY - sink, p0.y), new Vector3(p1.x, floorY - sink, p1.y),
                    new Vector3(p1.x, floorY + h1 * 1.06f, p1.y), new Vector3(p0.x, floorY + h0 * 1.06f, p0.y),
                    u0, u1, 0f, 1f, tone);
                UndergroundWallQuads++;
                u += du;

                // Ближний край (стена спиной к зрителю): срез у кромки толщи.
                if (normal.y > 0.3f)
                {
                    float rdu = length / rimTile;
                    Vector2 q0 = a + normal * 0.06f, q1 = b + normal * 0.06f;
                    mesh = rims;
                    mesh.Quad(new Vector3(q0.x, floorY + ha - rimHeight, q0.y), new Vector3(q1.x, floorY + hb - rimHeight, q1.y),
                        new Vector3(q1.x, floorY + hb + rimHeight * 0.15f, q1.y), new Vector3(q0.x, floorY + ha + rimHeight * 0.15f, q0.y),
                        rimU, rimU + rdu, 0f, 1f, new Color(0.86f, 0.84f, 0.82f));
                    rimU += rdu;
                    UndergroundRimQuads++;
                }
            }
        }

        private static uint Hash(uint h)
        {
            unchecked
            {
                h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
                return h;
            }
        }

        // Свет для темноты — перед кадром (глобальный массив шейдера).
        private void ApplyArenaLights()
        {
            if (!IsUnderground)
                return;
            Vector4[] lights = new Vector4[16];
            int count = Mathf.Min(16, arenaLights.Count);
            for (int i = 0; i < count; i++)
                lights[i] = arenaLights[i];
            Shader.SetGlobalVectorArray(ArenaLightsId, lights);
            Shader.SetGlobalFloat(ArenaLightCountId, count);
        }

        private void DisposeUnderground()
        {
            foreach (Object owned in undergroundOwned)
                if (owned != null)
                    Object.DestroyImmediate(owned);
            undergroundOwned.Clear();
        }

        // Простая сборка меша (вершины, UV, цвет, треугольники).
        private sealed class WallMesh
        {
            public readonly List<Vector3> Positions = new List<Vector3>();
            public readonly List<Vector2> Uv = new List<Vector2>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Indices = new List<int>();

            public void Add(Vector3 p, Vector2 uv, Color c)
            {
                Positions.Add(p);
                Uv.Add(uv);
                Colors.Add(c);
            }

            // a, b — низ (слева, справа), c, d — верх (справа, слева); лицевая
            // сторона — по часовой стрелке для зрителя перед ней.
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1, float v0, float v1, Color tone)
            {
                int i = Positions.Count;
                Add(a, new Vector2(u0, v0), tone);
                Add(b, new Vector2(u1, v0), tone);
                Add(c, new Vector2(u1, v1), tone);
                Add(d, new Vector2(u0, v1), tone);
                Indices.Add(i); Indices.Add(i + 3); Indices.Add(i + 2);
                Indices.Add(i); Indices.Add(i + 2); Indices.Add(i + 1);
            }

            public Mesh ToMesh(string name)
            {
                Mesh mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
                if (Positions.Count > 65000)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(Positions);
                mesh.SetUVs(0, Uv);
                mesh.SetColors(Colors);
                mesh.SetTriangles(Indices, 0, true);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
