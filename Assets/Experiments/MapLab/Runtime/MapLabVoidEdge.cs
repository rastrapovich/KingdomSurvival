using System.Collections.Generic;
using UnityEngine;

namespace KingdomSurvival.MapLab
{
    // v1.78: край над бездной (LORE §17.0, канон §9.9.1). По полю пустоты
    // (MapLabData.Void, срез по 0.5) — замкнутые контуры кромки; вдоль каждого
    // одна непрерывная лента-стена вниз на глубину среза: травяная кромка
    // ложится назад на площадку, ниже — пласты породы, растворяющиеся в
    // темноте. Стены, обращённые от камеры, шейдер скал не рисует — как у
    // уступов ревизии 06. Под стенами — полоса дымки. Реки, пересекающие
    // кромку, срываются водопадом. Рисунки — пакет края (WORLD_EDGE_ART_BRIEF_RU,
    // роли edge_wall / edge_roots / waterfall_*); без пакета — процедурные
    // заглушки той же раскладки.
    public static class MapLabVoidEdge
    {
        public const string PlaceholderWall = "~edge-wall";
        public const string PlaceholderFresh = "~edge-wall-fresh";

        public sealed class Kit
        {
            public readonly List<MapLabArtEntry> Walls = new List<MapLabArtEntry>();
            public readonly List<MapLabArtEntry> FreshWalls = new List<MapLabArtEntry>();
            public readonly List<MapLabArtEntry> Roots = new List<MapLabArtEntry>();
            public readonly List<MapLabArtEntry> FreshRoots = new List<MapLabArtEntry>();
            // Пакет 07: обломки у кромки (A, B), обломок у дороги в никуда (C),
            // трещина свежего скола, гребень и пена водопада.
            public readonly List<MapLabArtEntry> Debris = new List<MapLabArtEntry>();
            public MapLabArtEntry FallBody, FallMist, FallLip, FallFoam, RoadDebris, FreshDebris, Crack;
            public bool HasWalls => Walls.Count > 0;
        }

        // Раскладка одного рисунка стены: линии кромки и растворения, масштаб.
        public struct WallArt
        {
            public string Key;
            public float Width, Height, Ppu, LipPx, FadeEndPx;
            public float RockUnits => (FadeEndPx - LipPx) / Mathf.Max(1f, Ppu);
        }

        // Спрайт 50° у кромки: ставится в план мелочи (карточки этапа 05).
        public struct Decor
        {
            public MapLabArtEntry Entry;
            public Vector3 Position;
            public float Scale;
        }

        public sealed class Stats
        {
            public int Contours, Pieces, FreshPieces, Falls, Roots, Debris, Cracks;
            public float Length;
        }

        public sealed class Result
        {
            public readonly Dictionary<string, MapLabCliffs06.MeshData> Walls = new Dictionary<string, MapLabCliffs06.MeshData>();
            public readonly Dictionary<string, MapLabArtEntry> Entries = new Dictionary<string, MapLabArtEntry>();
            public readonly MapLabCliffs06.MeshData Haze = new MapLabCliffs06.MeshData();
            public readonly MapLabCliffs06.MeshData Falls = new MapLabCliffs06.MeshData();
            public readonly MapLabCliffs06.MeshData Mist = new MapLabCliffs06.MeshData();
            public readonly List<Decor> Decor = new List<Decor>();
            public readonly Stats Stats = new Stats();
        }

        public static Stats LastStats = new Stats();

        public static Kit KitOf(params MapLabArtSet[] sets)
        {
            Kit kit = new Kit();
            HashSet<string> seen = new HashSet<string>();
            foreach (MapLabArtSet set in sets)
            {
                if (set == null)
                    continue;
                foreach (MapLabArtEntry e in set.Entries)
                {
                    if (e == null || !e.HasTexture || e.EffectiveWeight <= 0f || string.IsNullOrEmpty(e.Role) || !seen.Add(e.Id))
                        continue;
                    bool fresh = e.Id.IndexOf("Fresh", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    switch (e.Role)
                    {
                        case "edge_wall":
                            // Линии стены: RockTopPx — кромка дёрна (lip_y), BasePx — конец растворения (fade_end_y).
                            if (e.RockTopPx >= 0f && e.BasePx > e.RockTopPx)
                                (fresh ? kit.FreshWalls : kit.Walls).Add(e);
                            break;
                        case "edge_roots":
                            (fresh || e.Id.EndsWith("_D") ? kit.FreshRoots : kit.Roots).Add(e);
                            break;
                        case "waterfall_body": kit.FallBody = e; break;
                        case "waterfall_mist": kit.FallMist = e; break;
                        case "waterfall_lip": kit.FallLip = e; break;
                        case "waterfall_foam": kit.FallFoam = e; break;
                        case "edge_crack": kit.Crack = e; break;
                        case "edge_debris":
                            // C — у дороги, упёршейся в пустоту; B (дерево на комле) — и у свежего скола.
                            if (e.Id.EndsWith("_C"))
                                kit.RoadDebris = e;
                            else
                            {
                                kit.Debris.Add(e);
                                if (e.Id.EndsWith("_B"))
                                    kit.FreshDebris = e;
                            }
                            break;
                    }
                }
            }
            kit.Walls.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            kit.FreshWalls.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            kit.Roots.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            kit.FreshRoots.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            kit.Debris.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return kit;
        }

        public static WallArt ArtOf(MapLabArtEntry e) => new WallArt
        {
            Key = e.Id, Width = e.Width, Height = e.Height, Ppu = Mathf.Max(1f, e.PxPerUnit), LipPx = e.RockTopPx, FadeEndPx = e.BasePx
        };

        // Заглушка в пропорциях брифа: 2400 × 1800, кромка 100, растворение 1750.
        public static WallArt PlaceholderArt(bool fresh) => new WallArt
        {
            Key = fresh ? PlaceholderFresh : PlaceholderWall, Width = 2400f, Height = 1800f, Ppu = 100f, LipPx = 100f, FadeEndPx = 1750f
        };

        // ---------- Контуры кромки ----------

        // Линии поля пустоты на уровне 0.5 (marching squares), сцеплённые в
        // полилинии мира XZ. Замкнутые контуры повторяют первую точку в конце.
        public static List<List<Vector2>> Contours(MapLabData data, float level = 0.5f)
        {
            List<List<Vector2>> result = new List<List<Vector2>>();
            if (data?.Void == null)
                return result;
            int n = data.Resolution;
            float[] f = data.Void;
            Dictionary<int, List<int>> links = new Dictionary<int, List<int>>();
            Dictionary<int, Vector2> points = new Dictionary<int, Vector2>();

            int H(int x, int z) => (z * n + x) * 2;
            int V(int x, int z) => (z * n + x) * 2 + 1;
            Vector2 Point(int id)
            {
                if (points.TryGetValue(id, out Vector2 p))
                    return p;
                int cell = id >> 1;
                int x = cell % n, z = cell / n;
                int x1 = (id & 1) == 0 ? x + 1 : x, z1 = (id & 1) == 0 ? z : z + 1;
                float a = f[z * n + x], b = f[z1 * n + x1];
                float t = Mathf.Abs(b - a) > 1e-6f ? Mathf.Clamp01((level - a) / (b - a)) : 0.5f;
                p = new Vector2(Mathf.Lerp(x, x1, t) * data.Cell, Mathf.Lerp(z, z1, t) * data.Cell);
                points[id] = p;
                return p;
            }
            void Link(int a, int b)
            {
                if (!links.TryGetValue(a, out List<int> la)) links[a] = la = new List<int>(2);
                if (!links.TryGetValue(b, out List<int> lb)) links[b] = lb = new List<int>(2);
                la.Add(b);
                lb.Add(a);
            }

            for (int z = 0; z < n - 1; z++)
            {
                for (int x = 0; x < n - 1; x++)
                {
                    float va = f[z * n + x], vb = f[z * n + x + 1], vc = f[(z + 1) * n + x + 1], vd = f[(z + 1) * n + x];
                    int code = (va > level ? 1 : 0) | (vb > level ? 2 : 0) | (vc > level ? 4 : 0) | (vd > level ? 8 : 0);
                    if (code == 0 || code == 15)
                        continue;
                    int bottom = H(x, z), right = V(x + 1, z), top = H(x, z + 1), left = V(x, z);
                    switch (code)
                    {
                        case 1: case 14: Link(left, bottom); break;
                        case 2: case 13: Link(bottom, right); break;
                        case 3: case 12: Link(left, right); break;
                        case 4: case 11: Link(right, top); break;
                        case 6: case 9: Link(bottom, top); break;
                        case 7: case 8: Link(left, top); break;
                        case 5: case 10:
                        {
                            // Седло: по среднему в центре клетки.
                            bool centerIn = (va + vb + vc + vd) * 0.25f > level;
                            bool aIn = code == 5;
                            if (aIn == centerIn)
                            {
                                Link(left, top);
                                Link(bottom, right);
                            }
                            else
                            {
                                Link(left, bottom);
                                Link(right, top);
                            }
                            break;
                        }
                    }
                }
            }

            HashSet<int> used = new HashSet<int>();
            // Сначала открытые цепочки (концы у края данных), затем замкнутые.
            List<int> starts = new List<int>();
            foreach (KeyValuePair<int, List<int>> pair in links)
                if (pair.Value.Count == 1)
                    starts.Add(pair.Key);
            starts.Sort();
            List<int> rest = new List<int>(links.Keys);
            rest.Sort();
            starts.AddRange(rest);
            foreach (int start in starts)
            {
                if (used.Contains(start))
                    continue;
                List<Vector2> line = new List<Vector2>();
                int prev = -1, current = start;
                while (current >= 0 && used.Add(current))
                {
                    line.Add(Point(current));
                    int next = -1;
                    foreach (int other in links[current])
                    {
                        if (other != prev && !used.Contains(other))
                        {
                            next = other;
                            break;
                        }
                    }
                    if (next < 0 && links[current].Contains(start) && start != prev && line.Count > 2)
                        line.Add(Point(start));
                    prev = current;
                    current = next;
                }
                if (line.Count >= 3)
                    result.Add(line);
            }
            return result;
        }

        private struct Station
        {
            public Vector2 P, Outward;
        }

        // Наружу — к пустоте: по градиенту поля.
        private static Vector2 OutwardAt(MapLabData data, Vector2 p, Vector2 fallback)
        {
            float e = data.Cell;
            Vector2 g = new Vector2(data.SampleVoid(p.x + e, p.y) - data.SampleVoid(p.x - e, p.y),
                                    data.SampleVoid(p.x, p.y + e) - data.SampleVoid(p.x, p.y - e));
            return g.sqrMagnitude > 1e-8f ? g.normalized : fallback;
        }

        // Сглаживание (Chaikin), переразбивка через 0.5 ед. и обход так, чтобы
        // для зрителя со стороны пустоты U рисунка рос вправо.
        private static List<Station> Smooth(MapLabData data, List<Vector2> raw)
        {
            List<Vector2> points = new List<Vector2>(raw);
            for (int pass = 0; pass < 2; pass++)
            {
                List<Vector2> next = new List<Vector2> { points[0] };
                for (int i = 0; i < points.Count - 1; i++)
                {
                    next.Add(Vector2.Lerp(points[i], points[i + 1], 0.25f));
                    next.Add(Vector2.Lerp(points[i], points[i + 1], 0.75f));
                }
                next.Add(points[points.Count - 1]);
                points = next;
            }
            List<Vector2> even = MapLabGeometry.Resample(points, 0.5f);
            List<Station> result = new List<Station>(even.Count);
            if (even.Count < 3)
                return result;
            float sense = 0f;
            for (int i = 0; i < even.Count; i++)
            {
                Vector2 t = even[Mathf.Min(even.Count - 1, i + 1)] - even[Mathf.Max(0, i - 1)];
                t = t.sqrMagnitude > 1e-8f ? t.normalized : Vector2.right;
                Vector2 o = OutwardAt(data, even[i], new Vector2(t.y, -t.x));
                // Вправо для зрителя, смотрящего на стену из пустоты (вдоль −o).
                Vector2 right = new Vector2(-o.y, o.x);
                sense += Vector2.Dot(t, right);
                result.Add(new Station { P = even[i], Outward = o });
            }
            if (sense < 0f)
                result.Reverse();
            return result;
        }

        // Линия обрезки рельефа (шейдер рельефа отбрасывает поле выше CutLevel + 0.02).
        // Стена ставится ровно на неё: сглаженный контур уходит от настоящей
        // границы на долю клетки — отсюда щель в бездну или рельеф поверх кромки.
        public const float CutLevel = 0.55f;

        private static Vector2 SnapToCut(MapLabData data, Vector2 p, Vector2 o)
        {
            Vector2 lo = p - o * data.Cell * 1.5f, hi = p + o * data.Cell * 1.5f;
            if (data.SampleVoid(lo.x, lo.y) >= CutLevel || data.SampleVoid(hi.x, hi.y) <= CutLevel)
                return p;
            for (int k = 0; k < 14; k++)
            {
                Vector2 m = (lo + hi) * 0.5f;
                if (data.SampleVoid(m.x, m.y) > CutLevel) hi = m; else lo = m;
            }
            return (lo + hi) * 0.5f;
        }

        private sealed class Profile
        {
            public float[] Arc, Top;
            public Vector2[] Wall, Outward;

            public void At(float s, out Vector2 wall, out Vector2 outward, out float top)
            {
                int i = System.Array.BinarySearch(Arc, s);
                if (i < 0) i = ~i;
                i = Mathf.Clamp(i, 1, Arc.Length - 1);
                float t = Mathf.InverseLerp(Arc[i - 1], Arc[i], s);
                wall = Vector2.Lerp(Wall[i - 1], Wall[i], t);
                outward = Vector2.Lerp(Outward[i - 1], Outward[i], t);
                outward = outward.sqrMagnitude > 1e-8f ? outward.normalized : Outward[i];
                top = Mathf.Lerp(Top[i - 1], Top[i], t);
            }
        }

        // ---------- Сборка ----------

        public static Result Build(MapLabData data, MapLabSettings settings, Kit kit)
        {
            Result result = new Result();
            if (data == null || !data.HasVoid)
            {
                LastStats = result.Stats;
                return result;
            }
            kit ??= new Kit();
            MapLabVoidSettings vs = settings.Void;
            float depth = Mathf.Max(4f, vs.Depth);
            // Стена у самого контура: рельеф обрезан полем пустоты по той же линии.
            float push = 0f;
            MapLabComposition c = data.Composition;
            fallSpots = FindFalls(data);
            List<List<Vector2>> contours = Contours(data);
            TreeGrid trees = new TreeGrid(data);
            for (int k = 0; k < contours.Count; k++)
            {
                List<Station> line = Smooth(data, contours[k]);
                if (line.Count < 3)
                    continue;
                int count = line.Count;
                Profile profile = new Profile { Arc = new float[count], Top = new float[count], Wall = new Vector2[count], Outward = new Vector2[count] };
                for (int i = 0; i < count; i++)
                {
                    if (i > 0)
                        profile.Arc[i] = profile.Arc[i - 1] + Vector2.Distance(line[i - 1].P, line[i].P);
                    Vector2 o = line[i].Outward, p = SnapToCut(data, line[i].P, o);
                    profile.Outward[i] = o;
                    profile.Wall[i] = p + o * push;
                    // Край площадки — верх суши за кромкой (не провал под ней).
                    float a = data.SampleHeight(p.x - o.x * data.Cell * 1.6f, p.y - o.y * data.Cell * 1.6f);
                    float b = data.SampleHeight(p.x - o.x * data.Cell * 2.6f, p.y - o.y * data.Cell * 2.6f);
                    // В русле — уровень воды, а не дно: иначе над водопадом щель в стене.
                    float wa = WaterAt(data, p - o * data.Cell * 1.6f), wb = WaterAt(data, p - o * data.Cell * 2.6f);
                    // И высота у самой кромки: если рельеф к краю поднимается, верх стены
                    // ниже края травы — под ним видна бездна (тёмная линия).
                    float e0 = data.SampleHeight(p.x, p.y), e1 = data.SampleHeight(p.x - o.x * data.Cell * 0.7f, p.y - o.y * data.Cell * 0.7f);
                    profile.Top[i] = Mathf.Max(Mathf.Max(Mathf.Max(a, b), Mathf.Max(e0, e1)), Mathf.Max(wa, wb), data.VoidLand + 0.35f);
                }
                float length = profile.Arc[count - 1];
                if (length < 2f)
                    continue;
                result.Stats.Contours++;
                result.Stats.Length += length;

                // Куски по ширине плитки; свежий скол — где автор отметил клетки.
                WallArt baseArt = kit.HasWalls ? ArtOf(kit.Walls[0]) : PlaceholderArt(false);
                float scale = depth / Mathf.Max(0.5f, baseArt.RockUnits);
                float tile = baseArt.Width / baseArt.Ppu * scale;
                int pieces = Mathf.Max(1, Mathf.RoundToInt(length / tile));
                float step = length / pieces;
                for (int j = 0; j < pieces; j++)
                {
                    float s0 = j * step, s1 = (j + 1) * step;
                    profile.At((s0 + s1) * 0.5f, out Vector2 midWall, out Vector2 midOut, out _);
                    Vector2 land = midWall - midOut * (push + data.Cell * 2.5f);
                    bool fresh = c != null && c.PlanFresh != null && c.SamplePlan(c.PlanFresh, land) > 0.3f;
                    WallArt art;
                    MapLabArtEntry entry = null;
                    uint h = MapLabRandom.Hash(j / 2, k * 7919 + data.Seed, 0x3C6EF372u);
                    if (fresh && kit.FreshWalls.Count > 0)
                        entry = kit.FreshWalls[(int)(h % (uint)kit.FreshWalls.Count)];
                    else if (!fresh && kit.HasWalls)
                        entry = kit.Walls[(int)(h % (uint)kit.Walls.Count)];
                    art = entry != null ? ArtOf(entry) : PlaceholderArt(fresh);
                    if (entry != null)
                        result.Entries[art.Key] = entry;
                    if (!result.Walls.TryGetValue(art.Key, out MapLabCliffs06.MeshData mesh))
                        result.Walls[art.Key] = mesh = new MapLabCliffs06.MeshData();
                    WallStrip(mesh, data, profile, art, s0, s1, depth);
                    result.Stats.Pieces++;
                    if (fresh)
                        result.Stats.FreshPieces++;
                }
                HazeStrip(result.Haze, profile, length, depth);
                EdgeDecor(result, data, profile, length, kit, k, depth, scale, push, trees);
            }
            // Водопаду нужен отступ: гребень на воде до кромки, тело — за ней.
            BuildFalls(result, data, depth, Mathf.Max(push, data.Cell * 0.8f), kit);
            RoadEnds(result, data, push, kit);
            LastStats = result.Stats;
            return result;
        }

        // Зелёная бахрома рисунка стены ниже lip_y (замер пакета 07, с запасом).
        private const float FringePx = 135f;

        // Лента стены: травяная кромка (назад на площадку) → верх стены → низ.
        private static void WallStrip(MapLabCliffs06.MeshData mesh, MapLabData data, Profile profile, WallArt art, float s0, float s1, float depth)
        {
            float scale = depth / Mathf.Max(0.5f, art.RockUnits);
            float vLip = 1f - art.LipPx / art.Height, vEnd = 1f - art.FadeEndPx / art.Height;
            float lipUnits = art.LipPx / art.Ppu * scale;
            float span = s1 - s0;
            int steps = Mathf.Max(2, Mathf.CeilToInt(span / 0.75f));
            int start = mesh.Positions.Count;
            for (int j = 0; j <= steps; j++)
            {
                float f = j / (float)steps;
                profile.At(s0 + span * f, out Vector2 wall, out Vector2 o, out float top);
                // Кромка зелени над почвой стоит почти стоймя (лёгкий наклон внутрь):
                // она перекрывает край рельефа и шов с ним, а не лежит под рельефом.
                Vector2 lip = wall - o * (lipUnits * 0.35f);
                Color col = Color.white;
                Vector3 n = new Vector3(o.x, 0f, o.y);
                // Над устьем реки зелени нет: вода переливается через ровный край.
                // Над стеной видимая вода (русло доходит до кромки) — не берег.
                bool underWater = VisibleWet(data, wall.x - o.x * 0.4f, wall.y - o.y * 0.4f) || VisibleWet(data, wall.x - o.x * 1f, wall.y - o.y * 1f);
                bool fall = underWater && AtFall(wall);
                float rise = NearWater(data, wall, o) || fall ? 0f : 1f;
                // Под струёй верх стены чуть ниже воды: край стены (тушь, дёрн
                // рисунка) уходит под гребень и не читается сквозь воду.
                if (fall)
                    top -= 0.3f;
                lip = Vector2.Lerp(wall, lip, rise);
                // Под водой рисунок стены начинается ниже зелёной бахромы: она
                // свисает с кромки ~на 120 px ниже lip_y (пакет 07) и иначе
                // зелёной полосой просвечивает сквозь гребень струи.
                float vTop = underWater ? vLip - FringePx / art.Height : vLip;
                Add(mesh, new Vector3(lip.x, top + lipUnits * 0.95f * rise, lip.y), n, new Vector2(f, Mathf.Lerp(vTop, 1f, rise)), o, col);
                Add(mesh, new Vector3(wall.x, top, wall.y), n, new Vector2(f, vTop), o, col);
                Add(mesh, new Vector3(wall.x, top - depth, wall.y), n, new Vector2(f, vEnd), o, col);
            }
            for (int j = 0; j < steps; j++)
            {
                int a = start + j * 3, b = a + 3;
                for (int r = 0; r < 2; r++)
                {
                    mesh.Indices.Add(a + r); mesh.Indices.Add(a + r + 1); mesh.Indices.Add(b + r + 1);
                    mesh.Indices.Add(a + r); mesh.Indices.Add(b + r + 1); mesh.Indices.Add(b + r);
                }
            }
        }

        // ---------- Корни, обломки, трещины ----------

        // Деревья суши в сетке 8 ед. — для корней под кромкой.
        private sealed class TreeGrid
        {
            private const float CellSize = 8f;
            private readonly Dictionary<long, List<Vector2>> cells = new Dictionary<long, List<Vector2>>();

            public TreeGrid(MapLabData data)
            {
                foreach (MapLabPlacement o in data.Objects)
                {
                    if (o.Kind != MapLabObjectKind.Deciduous && o.Kind != MapLabObjectKind.DeciduousGroup && o.Kind != MapLabObjectKind.Conifer)
                        continue;
                    long key = Key(Mathf.FloorToInt(o.Position.x / CellSize), Mathf.FloorToInt(o.Position.z / CellSize));
                    if (!cells.TryGetValue(key, out List<Vector2> list))
                        cells[key] = list = new List<Vector2>();
                    list.Add(new Vector2(o.Position.x, o.Position.z));
                }
            }

            private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

            public bool Near(Vector2 p, float radius)
            {
                int x0 = Mathf.FloorToInt((p.x - radius) / CellSize), x1 = Mathf.FloorToInt((p.x + radius) / CellSize);
                int z0 = Mathf.FloorToInt((p.y - radius) / CellSize), z1 = Mathf.FloorToInt((p.y + radius) / CellSize);
                float r2 = radius * radius;
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        if (cells.TryGetValue(Key(x, z), out List<Vector2> list))
                            foreach (Vector2 t in list)
                                if ((t - p).sqrMagnitude <= r2)
                                    return true;
                return false;
            }
        }

        private static bool FreshAt(MapLabData data, Profile profile, float s, float push)
        {
            MapLabComposition c = data.Composition;
            if (c == null || c.PlanFresh == null)
                return false;
            profile.At(s, out Vector2 wall, out Vector2 o, out _);
            return c.SamplePlan(c.PlanFresh, wall - o * (push + data.Cell * 2.5f)) > 0.3f;
        }

        private static bool Wet(MapLabData data, Vector2 p) => !float.IsNegativeInfinity(WaterAt(data, p));

        // Устье у стены: вода у самой стены или за ней по нормали и вдоль кромки
        // (река подходит к срезу и наискось). Там нет кромки зелени и корней.
        private static bool NearWater(MapLabData data, Vector2 wall, Vector2 o)
        {
            Vector2 along = new Vector2(-o.y, o.x);
            float[] back = { 0.3f, data.Cell * 0.6f, data.Cell * 1.6f };
            foreach (float d in back)
                foreach (float side in new[] { 0f, -0.6f, 0.6f })
                    if (Wet(data, wall - o * d + along * side))
                        return true;
            return false;
        }

        // Уровень воды в ближайшем отсчёте или −∞, если там сухо.
        private static float WaterAt(MapLabData data, Vector2 p)
        {
            if (data.WaterLevel == null)
                return float.NegativeInfinity;
            data.GridCoords(p.x, p.y, out int x0, out int z0, out float fx, out float fz);
            float w = data.WaterLevel[data.Index(fx < 0.5f ? x0 : x0 + 1, fz < 0.5f ? z0 : z0 + 1)];
            return float.IsNaN(w) ? float.NegativeInfinity : w;
        }

        // Точка суши в dist от стены, годная для спрайта (не вода и не бездна).
        private static bool LandSpot(MapLabData data, Profile profile, float s, float push, float dist, out Vector3 spot)
        {
            profile.At(s, out Vector2 wall, out Vector2 o, out _);
            Vector2 p = wall - o * (push + dist);
            spot = new Vector3(p.x, data.SampleHeight(p.x, p.y), p.y);
            return !data.IsVoid(p.x, p.y, 0.2f) && !Wet(data, p) && !NearWater(data, wall, o) && !AtFall(wall);
        }

        // Вдоль кромки, нерегулярным шагом: корни под дёрном у деревьев (в 1–2
        // клетках карты), редкие обломки, у свежего скола — трещины и комли.
        private static void EdgeDecor(Result result, MapLabData data, Profile profile, float length, Kit kit, int contour, float depth, float scale, float push, TreeGrid trees)
        {
            uint seed = (uint)MapLabRandom.StreamSeed(data.Seed, "void-edge-decor", MapLabData.AlgorithmVersion);
            int n = 0;
            float Rand() => MapLabRandom.Hash(n++, contour, seed) / (float)uint.MaxValue;
            // Корни.
            if (kit.Roots.Count > 0 || kit.FreshRoots.Count > 0)
            {
                for (float s = Rand() * 4f; s < length; s += 1.2f)
                {
                    profile.At(s, out Vector2 wall, out Vector2 o, out _);
                    if (!trees.Near(wall - o * (push + 4f), 10f))
                        continue;
                    // Не под водопадом и не у устья: корень просвечивал бы сквозь воду.
                    if (AtFall(wall) || NearWater(data, wall, o))
                        continue;
                    bool fresh = FreshAt(data, profile, s, push);
                    List<MapLabArtEntry> pool = fresh && kit.FreshRoots.Count > 0 ? kit.FreshRoots : kit.Roots.Count > 0 ? kit.Roots : kit.FreshRoots;
                    if (Rand() > 0.6f)
                    {
                        s += 2f;
                        continue;
                    }
                    MapLabArtEntry e = pool[(int)(Rand() * pool.Count) % pool.Count];
                    float w = e.Width / Mathf.Max(1f, e.PxPerUnit) * scale * Mathf.Lerp(0.85f, 1.1f, Rand());
                    if (s - w * 0.5f < 0f || s + w * 0.5f > length)
                        continue;
                    // Ни один край рисунка корня не заходит под струю.
                    profile.At(s - w * 0.5f, out Vector2 wl, out _, out _);
                    profile.At(s + w * 0.5f, out Vector2 wr, out _, out _);
                    if (AtFall(wl) || AtFall(wr))
                        continue;
                    RootQuad(result, profile, e, s, w, w * e.Height / Mathf.Max(1f, e.Width));
                    result.Stats.Roots++;
                    s += w * 0.5f + Mathf.Lerp(3f, 9f, Rand());
                }
            }
            // Обломки у кромки: редко; у свежего скола — чаще, с трещинами.
            if (kit.Debris.Count > 0 || kit.Crack != null)
            {
                for (float s = Rand() * 20f; s < length; )
                {
                    bool fresh = FreshAt(data, profile, s, push);
                    if (fresh && kit.Crack != null && Rand() < 0.55f && LandSpot(data, profile, s, push, Mathf.Lerp(1.5f, 3.5f, Rand()), out Vector3 c))
                    {
                        result.Decor.Add(new Decor { Entry = kit.Crack, Position = c, Scale = Mathf.Lerp(0.8f, 1.15f, Rand()) });
                        result.Stats.Cracks++;
                    }
                    MapLabArtEntry e = fresh && kit.FreshDebris != null && Rand() < 0.5f ? kit.FreshDebris
                        : kit.Debris.Count > 0 && Rand() < (fresh ? 0.6f : 0.35f) ? kit.Debris[(int)(Rand() * kit.Debris.Count) % kit.Debris.Count] : null;
                    if (e != null && LandSpot(data, profile, s, push, Mathf.Lerp(0.8f, 2.6f, Rand()), out Vector3 d))
                    {
                        result.Decor.Add(new Decor { Entry = e, Position = d, Scale = Mathf.Lerp(0.85f, 1.15f, Rand()) });
                        result.Stats.Debris++;
                    }
                    s += fresh ? Mathf.Lerp(7f, 14f, Rand()) : Mathf.Lerp(28f, 70f, Rand());
                }
            }
        }

        // Корни — рисунок фасадом на стене: верх холста на кромке дёрна, лента
        // по дуге (4 столбца), чуть впереди стены. Рисуется шейдером скал.
        private static void RootQuad(Result result, Profile profile, MapLabArtEntry e, float s, float width, float height)
        {
            if (!result.Walls.TryGetValue(e.Id, out MapLabCliffs06.MeshData mesh))
                result.Walls[e.Id] = mesh = new MapLabCliffs06.MeshData();
            result.Entries[e.Id] = e;
            const int columns = 4;
            int start = mesh.Positions.Count;
            for (int j = 0; j <= columns; j++)
            {
                float f = j / (float)columns;
                profile.At(s + (f - 0.5f) * width, out Vector2 wall, out Vector2 o, out float top);
                Vector2 p = wall + o * 0.08f;
                Vector3 n = new Vector3(o.x, 0f, o.y);
                Add(mesh, new Vector3(p.x, top + 0.12f, p.y), n, new Vector2(f, 1f), o, Color.white);
                Add(mesh, new Vector3(p.x, top + 0.12f - height, p.y), n, new Vector2(f, 0f), o, Color.white);
            }
            for (int j = 0; j < columns; j++)
            {
                int a = start + j * 2, b = a + 2;
                mesh.Indices.Add(a); mesh.Indices.Add(a + 1); mesh.Indices.Add(b + 1);
                mesh.Indices.Add(a); mesh.Indices.Add(b + 1); mesh.Indices.Add(b);
            }
        }

        // Дорога, упёршаяся в пустоту: обломок C на последнем куске полотна.
        private static void RoadEnds(Result result, MapLabData data, float push, Kit kit)
        {
            if (kit.RoadDebris == null)
                return;
            foreach (MapLabPolyline road in data.Roads)
            {
                for (int i = 1; i < road.Points.Count; i++)
                {
                    Vector2 a = road.Points[i - 1], b = road.Points[i];
                    if (data.IsVoid(a.x, a.y) || !data.IsVoid(b.x, b.y))
                        continue;
                    Vector2 edge = Crossing(data, a, b);
                    Vector2 p = edge - (b - a).normalized * (push + 1.6f);
                    if (!data.IsVoid(p.x, p.y, 0.2f))
                    {
                        result.Decor.Add(new Decor { Entry = kit.RoadDebris, Position = new Vector3(p.x, data.SampleHeight(p.x, p.y), p.y), Scale = 1f });
                        result.Stats.Debris++;
                    }
                    break;
                }
            }
        }

        // Точка кромки на отрезке суша → пустота — делением пополам.
        private static Vector2 Crossing(MapLabData data, Vector2 a, Vector2 b)
        {
            float lo = 0f, hi = 1f;
            for (int it = 0; it < 12; it++)
            {
                float mid = (lo + hi) * 0.5f;
                Vector2 m = Vector2.Lerp(a, b, mid);
                if (data.IsVoid(m.x, m.y)) hi = mid; else lo = mid;
            }
            return Vector2.Lerp(a, b, lo);
        }

        // Дымка у основания: полоса чуть впереди стены, v 0..1 снизу вверх.
        // На изломах среза полоса тает (соседние куски не складываются в
        // жёсткую вертикальную кромку); плотность по длине — клочьями рисунка.
        private static void HazeStrip(MapLabCliffs06.MeshData mesh, Profile profile, float length, float depth)
        {
            int steps = Mathf.Max(2, Mathf.CeilToInt(length / 1.2f));
            int start = mesh.Positions.Count;
            for (int j = 0; j <= steps; j++)
            {
                float s = length * j / steps;
                profile.At(s, out Vector2 wall, out Vector2 o, out float top);
                profile.At(Mathf.Max(0f, s - 2.5f), out _, out Vector2 o0, out _);
                profile.At(Mathf.Min(length, s + 2.5f), out _, out Vector2 o1, out _);
                float bend = MapLabGeometry.SmoothStep(0.55f, 0.95f, Vector2.Dot(o0, o1));
                Vector2 p = wall + o * 1.1f;
                Vector3 n = new Vector3(o.x, 0f, o.y);
                float u = s / 46f;
                Color c = new Color(1f, 1f, 1f, bend);
                Add(mesh, new Vector3(p.x, top - depth * 0.3f, p.y), n, new Vector2(u, 1f), o, c);
                Add(mesh, new Vector3(p.x, top - depth * 1.45f, p.y), n, new Vector2(u, 0f), o, c);
            }
            for (int j = 0; j < steps; j++)
            {
                int a = start + j * 2, b = a + 2;
                mesh.Indices.Add(a); mesh.Indices.Add(a + 1); mesh.Indices.Add(b + 1);
                mesh.Indices.Add(a); mesh.Indices.Add(b + 1); mesh.Indices.Add(b);
            }
        }

        // Водопады: где русло пересекает кромку. Гребень — на воде за кромкой,
        // тело — вертикальная лента вниз (U поперёк, V по мировой высоте —
        // прокрутку даёт шейдер), внизу — шлейф брызг.
        private struct FallSpot
        {
            public Vector2 Edge, T, Across;
            public float Width, Level;
        }

        // Места водопадов текущей сборки: у них стена без кромки зелени и корней
        // (вода переливается через край по всей ширине струи, и у косого устья).
        private static List<FallSpot> fallSpots = new List<FallSpot>();

        private static bool AtFall(Vector2 wall)
        {
            foreach (FallSpot f in fallSpots)
            {
                Vector2 d = wall - f.Edge;
                if (Mathf.Abs(Vector2.Dot(d, f.Across)) <= f.Width * 0.5f / 0.75f + 0.6f && Mathf.Abs(Vector2.Dot(d, f.T)) <= 4.5f)
                    return true;
            }
            return false;
        }

        private static void BuildFalls(Result result, MapLabData data, float depth, float push, Kit kit)
        {
            foreach (FallSpot f in fallSpots)
            {
                AddFall(result, data, f.Edge, f.T, f.Across, f.Width, f.Level, depth, push, kit.FallBody, kit.FallMist);
                result.Stats.Falls++;
            }
        }

        private static List<FallSpot> FindFalls(MapLabData data)
        {
            List<FallSpot> spots = new List<FallSpot>();
            foreach (MapLabRiver river in data.Rivers)
            {
                if (river.Points.Count < 2)
                    continue;
                for (int i = 1; i < river.Points.Count; i++)
                {
                    Vector2 a = river.Points[i - 1], b = river.Points[i];
                    if (data.IsVoid(a.x, a.y) || !data.IsVoid(b.x, b.y))
                        continue;
                    Vector2 edge = Crossing(data, a, b);
                    // Струя падает по нормали среза, а не по линии реки: река
                    // подходит к краю и наискось, и у угла — струя всё равно
                    // висит на стене, а не ложится на берег и траву.
                    Vector2 t = OutwardAt(data, edge, (b - a).normalized);
                    edge = SnapToCut(data, edge, t);
                    Vector2 across = new Vector2(-t.y, t.x);
                    // Видимая ширина струи = ширина русла (вода видна на всю ширину Widths).
                    float width = Mathf.Max(0.8f, i - 1 < river.Widths.Count ? river.Widths[i - 1] : 3f);
                    float level = i - 1 < river.Levels.Count && !float.IsNaN(river.Levels[i - 1]) ? river.Levels[i - 1] : data.SampleHeight(a.x, a.y);
                    // Ширина и середина струи — по видимой воде вдоль кромки
                    // (вода доходит до линии стены): струя ровно продолжает реку.
                    if (MeasureWater(data, edge - t * 0.35f, across, width * 2.5f, out float left, out float right))
                    {
                        edge += across * ((right - left) * 0.5f);
                        width = Mathf.Max(0.8f, left + right);
                    }
                    MouthAlongCut(data, ref edge, t, across, ref width);
                    spots.Add(new FallSpot { Edge = edge, T = t, Across = across, Width = width, Level = level });
                    break;
                }
            }
            return spots;
        }

        // Устье по самой кромке: поперёк струи ищется непрерывный участок, где
        // видимая вода доходит до линии стены (у косого среза он уже и смещён
        // относительно ширины русла). Середина и ширина струи — по нему.
        private static void MouthAlongCut(MapLabData data, ref Vector2 edge, Vector2 t, Vector2 across, ref float width)
        {
            const float step = 0.2f;
            float reach = width * 1.25f + 1f;
            int n = Mathf.CeilToInt(reach * 2f / step);
            bool[] flowing = new bool[n + 1];
            for (int k = 0; k <= n; k++)
            {
                Vector2 q = edge + across * (-reach + k * step);
                float s = CutShift(data, q, t);
                if (float.IsNaN(s))
                    continue;
                Vector2 lip = q + t * s;
                flowing[k] = VisibleWet(data, lip.x - t.x * 0.4f, lip.y - t.y * 0.4f) || VisibleWet(data, lip.x - t.x * 1f, lip.y - t.y * 1f);
            }
            // Самый длинный непрерывный участок.
            int bestStart = -1, bestLength = 0;
            for (int k = 0; k <= n;)
            {
                if (!flowing[k]) { k++; continue; }
                int j = k;
                while (j <= n && flowing[j]) j++;
                if (j - k > bestLength) { bestLength = j - k; bestStart = k; }
                k = j;
            }
            if (bestLength * step < 0.8f)
                return;
            float a = -reach + bestStart * step, b = -reach + (bestStart + bestLength - 1) * step;
            edge += across * ((a + b) * 0.5f);
            width = Mathf.Max(0.8f, b - a + step);
        }

        // Расстояние вдоль t от p до линии стены (CutLevel), в пределах ±4 ед.; NaN — не нашли.
        private static float CutShift(MapLabData data, Vector2 p, Vector2 t)
        {
            const float reach = 4f, step = 0.1f;
            float prev = data.SampleVoid(p.x - t.x * reach, p.y - t.y * reach);
            if (prev > CutLevel)
                return float.NaN;
            for (float s = -reach + step; s <= reach; s += step)
            {
                Vector2 q = p + t * s;
                float cur = data.SampleVoid(q.x, q.y);
                if (cur > CutLevel)
                    return s - step * Mathf.Clamp01((cur - CutLevel) / Mathf.Max(1e-4f, cur - prev));
                prev = cur;
            }
            return float.NaN;
        }

        // Видимая вода: дно заметно ниже уровня. Пологий берег у самой воды
        // (дно на сотые доли ниже уровня) на карте — трава, не река.
        private static bool VisibleWet(MapLabData data, float x, float z) => data.IsUnderWater(x, z, -0.1f);

        // Доля воды вокруг точки (5 отсчётов в радиусе 0.4): мягкий край ленты у берега.
        private static float WetShare(MapLabData data, Vector2 p)
        {
            if (data.WaterLevel == null)
                return 0f;
            const float r = 0.4f;
            int wet = 0;
            if (VisibleWet(data, p.x, p.y)) wet++;
            if (VisibleWet(data, p.x + r, p.y)) wet++;
            if (VisibleWet(data, p.x - r, p.y)) wet++;
            if (VisibleWet(data, p.x, p.y + r)) wet++;
            if (VisibleWet(data, p.x, p.y - r)) wet++;
            return wet / 5f;
        }

        // Видимая вода поперёк русла от точки: расстояния до берега влево и вправо.
        private static bool MeasureWater(MapLabData data, Vector2 p, Vector2 across, float max, out float left, out float right)
        {
            left = right = 0f;
            if (data.WaterLevel == null || !VisibleWet(data, p.x, p.y))
                return false;
            const float step = 0.05f;
            while (left < max && VisibleWet(data, p.x - across.x * (left + step), p.y - across.y * (left + step)))
                left += step;
            while (right < max && VisibleWet(data, p.x + across.x * (right + step), p.y + across.y * (right + step)))
                right += step;
            return left + right > 0.3f;
        }

        private static void AddFall(Result result, MapLabData data, Vector2 edge, Vector2 t, Vector2 across, float width, float level, float depth, float push, MapLabArtEntry body, MapLabArtEntry mistArt)
        {
            MapLabCliffs06.MeshData m = result.Falls;
            int columns = 16;
            // Одна непрерывная движущаяся лента: проявляется на реке выше по
            // течению (без плашки с жёстким краем), перегибается через гребень
            // и падает вниз до растворения. Отдельного статичного гребня нет.
            // Soft — доля мягкого спада альфы к бокам (на воде струя сливается с рекой).
            (Vector2 Offset, float Y, float Alpha, float Foam, float Soft, float River)[] rows =
            {
                (-t * (push + 3.2f), level + 0.03f, 0f, 0f, 1f, 1f),
                (-t * (push + 1.9f), level + 0.03f, 0.3f, 0f, 1f, 1f),
                (-t * (push + 0.8f), level + 0.03f, 0.7f, 0.05f, 0.8f, 0.97f),
                (t * (push * 0.5f), level - 0.02f, 1f, 0.15f, 0.1f, 0.8f),
                (t * (push + 0.1f), level - 0.35f, 1f, 0.3f, 0f, 0.6f),
                (t * (push + 0.3f), level - depth * 0.15f, 1f, 0.25f, 0f, 0.3f),
                (t * (push + 0.45f), level - depth * 0.4f, 1f, 0.15f, 0f, 0.08f),
                (t * (push + 0.55f), level - depth * 0.8f, 0.8f, 0.1f, 0.25f, 0f),
                (t * (push + 0.6f), level - depth * 1.3f, 0f, 0f, 0.25f, 0f),
            };
            // Рисунок тела: видимая струя ~75% холста, плитка по высоте — 2 ширины холста.
            bool art = body != null;
            float span = art ? width / 0.75f : width;
            float tileHeight = art ? span * body.Height / Mathf.Max(1f, body.Width) : 6f;
            int start = m.Positions.Count;
            // Срез поперёк устья бывает косым: каждая полоса струи начинается
            // со своей точки линии стены (сдвиг вдоль t), гребень идёт по кромке.
            float[] shift = new float[columns + 1];
            for (int col = 0; col <= columns; col++)
                shift[col] = CutShift(data, edge + across * ((col / (float)columns - 0.5f) * span), t);
            // Полоса без точки среза (край струи над сушей или бездной) — сдвиг
            // ближайшей найденной: верх струи не выскакивает над кромкой.
            for (int col = 0; col <= columns; col++)
            {
                if (!float.IsNaN(shift[col]))
                    continue;
                float found = 0f;
                for (int d = 1; d <= columns; d++)
                {
                    if (col - d >= 0 && !float.IsNaN(shift[col - d])) { found = shift[col - d]; break; }
                    if (col + d <= columns && !float.IsNaN(shift[col + d])) { found = shift[col + d]; break; }
                }
                shift[col] = found;
            }
            // Полоса струи видна, только если через кромку над ней течёт вода:
            // у косого устья край ленты над берегом гаснет (сглажено соседями).
            float[] flow = new float[columns + 1];
            for (int col = 0; col <= columns; col++)
            {
                Vector2 lip = edge + t * shift[col] + across * ((col / (float)columns - 0.5f) * span);
                flow[col] = Mathf.Max(WetShare(data, lip - t * 0.5f), WetShare(data, lip - t * 1.2f));
            }
            float[] flowSmooth = new float[columns + 1];
            for (int col = 0; col <= columns; col++)
                flowSmooth[col] = (flow[Mathf.Max(0, col - 1)] + flow[col] * 2f + flow[Mathf.Min(columns, col + 1)]) * 0.25f;
            float v = 0f;
            for (int r = 0; r < rows.Length; r++)
            {
                if (r > 0)
                    v -= Vector3.Distance(new Vector3(rows[r - 1].Offset.x, rows[r - 1].Y, rows[r - 1].Offset.y), new Vector3(rows[r].Offset.x, rows[r].Y, rows[r].Offset.y)) / tileHeight;
                for (int col = 0; col <= columns; col++)
                {
                    float f = col / (float)columns;
                    // Края струи тоньше: альфа спадает к бокам.
                    float side = art ? 1f : Mathf.Sin(f * Mathf.PI);
                    float soft = Mathf.Sin(f * Mathf.PI);
                    side = Mathf.Lerp(side, soft * soft, rows[r].Soft);
                    // На воде лента чуть уже русла, вниз — слегка расширяется.
                    // Падающая струя — ровной ширины: брызги внизу ложатся точно по ней.
                    bool onWater = r <= 3;
                    // На воде видимая часть рисунка (75% холста) — внутри русла.
                    float spread = onWater ? 0.85f : 1f;
                    Vector2 p = edge + t * shift[col] + rows[r].Offset + across * ((f - 0.5f) * span * spread);
                    // R — доля сдвига глубины к камере (_DepthPull): только падающая
                    // часть; лента на реке остаётся под кустами и камышом берега.
                    // На реке лента видна только над водой: у берега и травы гаснет.
                    // За линией стены (вода у среза, оставленная до обрезки) — тоже нет.
                    float wet = r == 3 ? flowSmooth[col] : onWater ? flowSmooth[col] * WetShare(data, p) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, CutLevel, data.SampleVoid(p.x, p.y)))) : flowSmooth[col];
                    Color c = new Color(onWater ? 0f : 1f, 1f, 1f, rows[r].Alpha * side * wet);
                    // На реке лента лежит поверх видимой воды (вода непрозрачна и пишет глубину).
                    float y = onWater ? Mathf.Max(rows[r].Y, WaterAt(data, p) + 0.08f) : rows[r].Y;
                    m.Positions.Add(new Vector3(p.x, y, p.y));
                    m.Normals.Add(new Vector3(t.x, 0f, t.y));
                    m.Uv.Add(new Vector2(art ? f : f * width / 4f, v));
                    m.Outward.Add(new Vector2(rows[r].Foam, rows[r].River));
                    m.Colors.Add(c);
                }
            }
            for (int r = 0; r < rows.Length - 1; r++)
            {
                for (int col = 0; col < columns; col++)
                {
                    int a = start + r * (columns + 1) + col, b = a + columns + 1;
                    m.Indices.Add(a); m.Indices.Add(a + 1); m.Indices.Add(b + 1);
                    m.Indices.Add(a); m.Indices.Add(b + 1); m.Indices.Add(b);
                }
            }
            // Шлейф брызг внизу: квадрат поперёк струи, uv 0..1.
            MapLabCliffs06.MeshData mist = result.Mist;
            int ms = mist.Positions.Count;
            // Брызги — в плоскости тела струи на этой высоте (без сдвига к камере).
            Vector2 center = edge + t * (shift[columns / 2] + push + 0.56f);
            // Рисунок брызг: центральные 512 из 768 px совпадают с телом струи —
            // видимая ширина = ширина тела (струя ровной ширины),
            // верх брызг выше конца тела — долгий взаимный переход.
            float w = mistArt != null ? span * mistArt.Width / 512f : width * 2.4f;
            float top = mistArt != null ? level - depth * 0.6f : level - depth * 0.55f;
            float bottom = mistArt != null ? top - w * mistArt.Height / Mathf.Max(1f, mistArt.Width) : level - depth * 1.35f;
            // Трапеция: сверху брызги уже струи (видимая часть рисунка внутри тела),
            // книзу расходятся до полной ширины — без уступа сбоку от струи.
            // Ширины по видимому шлейфу рисунка (замер пакета 07): у тела видимая
            // часть — 72% холста, у брызг шлейф вверху — 48%, к середине — 39%.
            // Квад шире так, чтобы шлейф по пикселям совпадал с телом струи у
            // стыка и не сужался до самого растворения внизу.
            float bodyVisible = art ? span * 0.723f : width;
            float[] widths = mistArt != null
                ? new[] { bodyVisible / 0.48f, bodyVisible / 0.39f, bodyVisible / 0.30f }
                : new[] { span * 0.9f, Mathf.Lerp(span * 0.9f, w, 0.55f), w };
            // Три ряда: верх прозрачный (переход из тела струи без ступеньки),
            // к 55% высоты — полная непрозрачность (долгий переход тела в брызги).
            float[] fs = { 0f, 0.55f, 1f };
            float[] alphas = { 0f, 1f, 1f };
            for (int r = 0; r < 3; r++)
            {
                float y = Mathf.Lerp(top, bottom, fs[r]), mv = 1f - fs[r];
                Vector2 l = center - across * widths[r] * 0.5f, rgt = center + across * widths[r] * 0.5f;
                AddMist(mist, new Vector3(l.x, y, l.y), new Vector2(0f, mv), t, alphas[r]);
                AddMist(mist, new Vector3(rgt.x, y, rgt.y), new Vector2(1f, mv), t, alphas[r]);
            }
            for (int r = 0; r < 2; r++)
            {
                int a = ms + r * 2, b = a + 2;
                mist.Indices.Add(a); mist.Indices.Add(a + 1); mist.Indices.Add(b + 1);
                mist.Indices.Add(a); mist.Indices.Add(b + 1); mist.Indices.Add(b);
            }
        }

        private static void AddMist(MapLabCliffs06.MeshData m, Vector3 p, Vector2 uv, Vector2 t, float alpha = 1f)
        {
            m.Positions.Add(p);
            m.Normals.Add(new Vector3(t.x, 0f, t.y));
            m.Uv.Add(uv);
            m.Outward.Add(Vector2.zero);
            m.Colors.Add(new Color(1f, 1f, 1f, alpha));
        }

        private static void Add(MapLabCliffs06.MeshData m, Vector3 p, Vector3 n, Vector2 uv, Vector2 o, Color c)
        {
            m.Positions.Add(p);
            m.Normals.Add(n);
            m.Uv.Add(uv);
            m.Outward.Add(o);
            m.Colors.Add(c);
        }

        // ---------- Фон бездны ----------

        // Большой горизонтальный лист под всей картой: на нём шейдер бездны
        // рисует градиент и огоньки. Ниже любого среза.
        public static Mesh BackgroundMesh(MapLabData data, MapLabSettings settings)
        {
            float y = data.MinHeight - Mathf.Max(4f, settings.Void.Depth) * 2.2f;
            float half = data.Size * 3f;
            Vector2 c = new Vector2(data.Size * 0.5f, data.Size * 0.5f);
            Mesh mesh = new Mesh { name = "MapLab Void", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(c.x - half, y, c.y - half), new Vector3(c.x - half, y, c.y + half),
                new Vector3(c.x + half, y, c.y + half), new Vector3(c.x + half, y, c.y - half),
            });
            mesh.SetUVs(0, new List<Vector2> { Vector2.zero, Vector2.up, Vector2.one, Vector2.right });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- Заглушки рисунков (до пакета края) ----------

        // Стена: дёрн, почва, глина, пласты песчаника и сланца, глыбы, растворение.
        // Свежий скол — светлее, пласты чище, дёрн рваный. Тайл по горизонтали.
        public static Texture2D PlaceholderWallTexture(bool fresh, int seed)
        {
            const int w = 256, h = 192;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = fresh ? "Edge Wall Fresh (заглушка)" : "Edge Wall (заглушка)", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            MapLabNoise noise = new MapLabNoise((uint)(seed * 31 + (fresh ? 7 : 3)));
            Color32[] px = new Color32[w * h];
            // Доли высоты холста по брифу: кромка 100/1800, растворение до 1750/1800.
            float lipV = 100f / 1800f, fadeStart = 1250f / 1800f, fadeEnd = 1750f / 1800f;
            Color grass = new Color(0.6f, 0.59f, 0.29f), grassDark = new Color(0.45f, 0.48f, 0.25f);
            Color soil = new Color(0.42f, 0.29f, 0.18f), clay = new Color(0.61f, 0.42f, 0.25f);
            Color sand = new Color(0.72f, 0.58f, 0.36f), shale = new Color(0.49f, 0.45f, 0.38f);
            Color deep = new Color(0.35f, 0.31f, 0.27f), abyss = new Color(0.12f, 0.13f, 0.16f);
            if (fresh)
            {
                sand = Color.Lerp(sand, new Color(0.86f, 0.74f, 0.52f), 0.5f);
                shale = Color.Lerp(shale, new Color(0.7f, 0.64f, 0.54f), 0.5f);
                clay = Color.Lerp(clay, new Color(0.8f, 0.58f, 0.36f), 0.4f);
            }
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w;
                    // Бесшовно по горизонтали: шум по окружности.
                    float ang = u * Mathf.PI * 2f;
                    float nx = Mathf.Cos(ang) * 1.6f, ny = Mathf.Sin(ang) * 1.6f;
                    float wob = noise.Fbm(nx + 3f, ny + 5f, 3);
                    float d = 1f - y / (float)(h - 1); // 0 — верх холста, 1 — низ
                    float dd = d + wob * 0.035f;
                    Color col;
                    float a = 1f;
                    float lipEdge = lipV + (fresh ? 0.03f : 0.015f) * noise.Fbm(nx * 2f, ny * 2f + 9f, 2);
                    if (dd < lipEdge)
                        col = Color.Lerp(grass, grassDark, Mathf.Clamp01(noise.Fbm(nx * 3f, ny * 3f, 2) + 0.5f));
                    else
                    {
                        float r = (dd - lipEdge) / (fadeEnd - lipEdge); // 0 у кромки, 1 в конце растворения
                        if (r < 0.06f) col = soil;
                        else if (r < 0.14f + wob * 0.03f) col = clay;
                        else if (r < 0.62f)
                        {
                            // Пласты разной толщины: полосы по шуму.
                            float band = Mathf.Sin((r * 38f + wob * 3f) ) * 0.5f + 0.5f;
                            float layer = noise.Fbm(r * 9f, nx * 0.4f, 2) * 0.5f + 0.5f;
                            col = Color.Lerp(sand, shale, Mathf.SmoothStep(0.35f, 0.65f, band * 0.7f + layer * 0.3f));
                        }
                        else
                            col = Color.Lerp(deep, abyss, Mathf.InverseLerp(0.62f, 1f, r));
                        // Тени под полками и лёгкое зерно.
                        float grain = noise.Fbm(nx * 6f + r * 20f, ny * 6f, 2) * 0.08f;
                        col *= 0.94f + grain;
                        if (d > fadeStart)
                            col = Color.Lerp(col, abyss, Mathf.InverseLerp(fadeStart, fadeEnd, d));
                        a = d >= fadeEnd ? 0f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeStart + (fadeEnd - fadeStart) * 0.4f, fadeEnd, d));
                    }
                    col.a = a;
                    px[y * w + x] = col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        // Дымка: клочья тумана — плотность по шуму (бесшовно по U), неровный
        // верх с завитками, мягкие верх и низ без обрыва альфы. Цвет — из настроек.
        public static Texture2D HazeTexture(Color haze)
        {
            const int w = 256, h = 128;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Edge Haze", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            tex.wrapModeV = TextureWrapMode.Clamp;
            MapLabNoise noise = new MapLabNoise(911u);
            MapLabNoise wisp = new MapLabNoise(1907u);
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // v: 0 — низ полосы, 1 — верх.
                    float v = y / (float)(h - 1);
                    float ang = x / (float)w * Mathf.PI * 2f;
                    float cx = Mathf.Cos(ang), cy = Mathf.Sin(ang);
                    float billow = noise.Fbm(cx * 0.9f + 3f, cy * 0.9f + v * 1.1f, 3);
                    float top = 0.66f + wisp.Fbm(cx * 0.8f, cy * 0.8f, 2) * 0.3f;
                    float edges = MapLabGeometry.SmoothStep(0f, 0.4f, v) * (1f - MapLabGeometry.SmoothStep(top - 0.35f, top + 0.12f, v));
                    float density = MapLabGeometry.SmoothStep(-0.45f, 0.5f, billow);
                    Color c = haze;
                    // Плотные клочья чуть светлее, просветы — прозрачнее.
                    c.r = Mathf.Lerp(haze.r * 0.9f, Mathf.Min(1f, haze.r * 1.12f), density);
                    c.g = Mathf.Lerp(haze.g * 0.9f, Mathf.Min(1f, haze.g * 1.12f), density);
                    c.b = Mathf.Lerp(haze.b * 0.92f, Mathf.Min(1f, haze.b * 1.1f), density);
                    c.a = haze.a * edges * (0.25f + 0.75f * density) * 0.8f;
                    px[y * w + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        // Тело водопада: вертикальные струи разной ширины, бесшовно по V и U.
        public static Texture2D WaterfallTexture()
        {
            const int w = 128, h = 256;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Edge Waterfall (заглушка)", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            MapLabNoise noise = new MapLabNoise(4242u);
            Color light = new Color(0.62f, 0.7f, 0.74f), dark = new Color(0.36f, 0.46f, 0.52f), foam = new Color(0.85f, 0.87f, 0.85f);
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float au = x / (float)w * Mathf.PI * 2f, av = y / (float)h * Mathf.PI * 2f;
                    float streak = noise.Fbm(Mathf.Cos(au) * 3f, Mathf.Sin(au) * 3f, 3) * 0.5f + 0.5f;
                    float ripple = noise.Fbm(Mathf.Cos(au) * 2f + Mathf.Cos(av) * 1.2f, Mathf.Sin(au) * 2f + Mathf.Sin(av) * 1.2f, 2) * 0.5f + 0.5f;
                    float k = Mathf.Clamp01(streak * 0.75f + ripple * 0.4f - 0.1f);
                    Color c = Color.Lerp(dark, light, k);
                    c = Color.Lerp(c, foam, Mathf.SmoothStep(0.72f, 0.95f, k));
                    c.a = Mathf.Lerp(0.55f, 0.95f, k);
                    px[y * w + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        // Шлейф брызг: мягкое облако, растворяющееся книзу и к бокам.
        public static Texture2D MistTexture()
        {
            const int s = 128;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { name = "Edge Mist (заглушка)", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            MapLabNoise noise = new MapLabNoise(7331u);
            Color32[] px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)(s - 1), v = y / (float)(s - 1);
                    float side = Mathf.Sin(u * Mathf.PI);
                    float vertical = Mathf.SmoothStep(0f, 0.6f, v) * (1f - Mathf.SmoothStep(0.85f, 1f, v));
                    float n = noise.Fbm(u * 4f, v * 4f, 3) * 0.5f + 0.5f;
                    float a = Mathf.Clamp01(side * side * vertical * (0.5f + n * 0.7f)) * 0.8f;
                    px[y * s + x] = new Color(0.8f, 0.83f, 0.84f, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }
    }
}
