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
            public MapLabArtEntry FallBody, FallMist;
            public bool HasWalls => Walls.Count > 0;
        }

        // Раскладка одного рисунка стены: линии кромки и растворения, масштаб.
        public struct WallArt
        {
            public string Key;
            public float Width, Height, Ppu, LipPx, FadeEndPx;
            public float RockUnits => (FadeEndPx - LipPx) / Mathf.Max(1f, Ppu);
        }

        public sealed class Stats
        {
            public int Contours, Pieces, FreshPieces, Falls, Roots;
            public float Length;
        }

        public sealed class Result
        {
            public readonly Dictionary<string, MapLabCliffs06.MeshData> Walls = new Dictionary<string, MapLabCliffs06.MeshData>();
            public readonly Dictionary<string, MapLabArtEntry> Entries = new Dictionary<string, MapLabArtEntry>();
            public readonly MapLabCliffs06.MeshData Haze = new MapLabCliffs06.MeshData();
            public readonly MapLabCliffs06.MeshData Falls = new MapLabCliffs06.MeshData();
            public readonly MapLabCliffs06.MeshData Mist = new MapLabCliffs06.MeshData();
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
                    }
                }
            }
            kit.Walls.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            kit.FreshWalls.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            kit.Roots.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            kit.FreshRoots.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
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
            float push = data.Cell * 1.15f;
            MapLabComposition c = data.Composition;
            List<List<Vector2>> contours = Contours(data);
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
                    Vector2 o = line[i].Outward, p = line[i].P;
                    profile.Outward[i] = o;
                    profile.Wall[i] = p + o * push;
                    // Край площадки — верх суши за кромкой (не провал под ней).
                    float a = data.SampleHeight(p.x - o.x * data.Cell * 1.6f, p.y - o.y * data.Cell * 1.6f);
                    float b = data.SampleHeight(p.x - o.x * data.Cell * 2.6f, p.y - o.y * data.Cell * 2.6f);
                    profile.Top[i] = Mathf.Max(a, b, data.VoidLand + 0.35f);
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
            }
            BuildFalls(result, data, depth, push);
            LastStats = result.Stats;
            return result;
        }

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
                Vector2 lip = wall - o * (lipUnits * 1.8f + data.Cell * 1.4f);
                Color col = Color.white;
                Vector3 n = new Vector3(o.x, 0f, o.y);
                Add(mesh, new Vector3(lip.x, Mathf.Max(top, data.SampleHeight(lip.x, lip.y)) + 0.04f, lip.y), Vector3.up, new Vector2(f, 1f), o, col);
                Add(mesh, new Vector3(wall.x, top, wall.y), n, new Vector2(f, vLip), o, col);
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

        // Дымка у основания: полоса чуть впереди стены, v 0..1 сверху вниз.
        private static void HazeStrip(MapLabCliffs06.MeshData mesh, Profile profile, float length, float depth)
        {
            int steps = Mathf.Max(2, Mathf.CeilToInt(length / 1.5f));
            int start = mesh.Positions.Count;
            for (int j = 0; j <= steps; j++)
            {
                float s = length * j / steps;
                profile.At(s, out Vector2 wall, out Vector2 o, out float top);
                Vector2 p = wall + o * 0.6f;
                Vector3 n = new Vector3(o.x, 0f, o.y);
                float u = s / 24f;
                Add(mesh, new Vector3(p.x, top - depth * 0.45f, p.y), n, new Vector2(u, 1f), o, Color.white);
                Add(mesh, new Vector3(p.x, top - depth * 1.3f, p.y), n, new Vector2(u, 0f), o, Color.white);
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
        private static void BuildFalls(Result result, MapLabData data, float depth, float push)
        {
            foreach (MapLabRiver river in data.Rivers)
            {
                if (river.Points.Count < 2)
                    continue;
                for (int i = 1; i < river.Points.Count; i++)
                {
                    Vector2 a = river.Points[i - 1], b = river.Points[i];
                    if (data.IsVoid(a.x, a.y) || !data.IsVoid(b.x, b.y))
                        continue;
                    // Точка кромки на отрезке — делением пополам.
                    float lo = 0f, hi = 1f;
                    for (int it = 0; it < 12; it++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        Vector2 m = Vector2.Lerp(a, b, mid);
                        if (data.IsVoid(m.x, m.y)) hi = mid; else lo = mid;
                    }
                    Vector2 edge = Vector2.Lerp(a, b, lo);
                    Vector2 t = (b - a).normalized;
                    Vector2 across = new Vector2(-t.y, t.x);
                    float width = Mathf.Max(1.5f, i - 1 < river.Widths.Count ? river.Widths[i - 1] : 3f) * 1.05f;
                    float level = i - 1 < river.Levels.Count && !float.IsNaN(river.Levels[i - 1]) ? river.Levels[i - 1] : data.SampleHeight(a.x, a.y);
                    AddFall(result, edge, t, across, width, level, depth, push);
                    result.Stats.Falls++;
                    break;
                }
            }
        }

        private static void AddFall(Result result, Vector2 edge, Vector2 t, Vector2 across, float width, float level, float depth, float push)
        {
            MapLabCliffs06.MeshData m = result.Falls;
            int columns = 4;
            // Ряды: гребень на воде → кромка → вниз; цвет: r,g,b — пена, a — растворение.
            (Vector2 Offset, float Y, float Alpha, float Foam)[] rows =
            {
                (-t * (push * 0.9f), level + 0.03f, 1f, 0.15f),
                (t * push, level - 0.15f, 1f, 1f),
                (t * (push + 0.4f), level - depth * 0.35f, 1f, 0.2f),
                (t * (push + 0.6f), level - depth * 0.8f, 0.85f, 0.1f),
                (t * (push + 0.7f), level - depth * 1.15f, 0f, 0f),
            };
            int start = m.Positions.Count;
            float v = 0f;
            for (int r = 0; r < rows.Length; r++)
            {
                if (r > 0)
                    v -= Vector3.Distance(new Vector3(rows[r - 1].Offset.x, rows[r - 1].Y, rows[r - 1].Offset.y), new Vector3(rows[r].Offset.x, rows[r].Y, rows[r].Offset.y)) / 6f;
                for (int col = 0; col <= columns; col++)
                {
                    float f = col / (float)columns;
                    // Края струи тоньше: альфа спадает к бокам.
                    float side = Mathf.Sin(f * Mathf.PI);
                    Vector2 p = edge + rows[r].Offset + across * ((f - 0.5f) * width * (1f + r * 0.04f));
                    Color c = new Color(1f, 1f, 1f, rows[r].Alpha * Mathf.Lerp(0.35f, 1f, side));
                    m.Positions.Add(new Vector3(p.x, rows[r].Y, p.y));
                    m.Normals.Add(new Vector3(t.x, 0f, t.y));
                    m.Uv.Add(new Vector2(f * width / 4f, v));
                    m.Outward.Add(new Vector2(rows[r].Foam, 0f));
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
            Vector2 center = edge + t * (push + 0.9f);
            float w = width * 2.4f, top = level - depth * 0.55f, bottom = level - depth * 1.35f;
            Vector2 l = center - across * w * 0.5f, rgt = center + across * w * 0.5f;
            AddMist(mist, new Vector3(l.x, top, l.y), new Vector2(0f, 1f), t);
            AddMist(mist, new Vector3(rgt.x, top, rgt.y), new Vector2(1f, 1f), t);
            AddMist(mist, new Vector3(rgt.x, bottom, rgt.y), new Vector2(1f, 0f), t);
            AddMist(mist, new Vector3(l.x, bottom, l.y), new Vector2(0f, 0f), t);
            mist.Indices.Add(ms); mist.Indices.Add(ms + 1); mist.Indices.Add(ms + 2);
            mist.Indices.Add(ms); mist.Indices.Add(ms + 2); mist.Indices.Add(ms + 3);
        }

        private static void AddMist(MapLabCliffs06.MeshData m, Vector3 p, Vector2 uv, Vector2 t)
        {
            m.Positions.Add(p);
            m.Normals.Add(new Vector3(t.x, 0f, t.y));
            m.Uv.Add(uv);
            m.Outward.Add(Vector2.zero);
            m.Colors.Add(Color.white);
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

        // Дымка: вертикальный колокол альфы, цвет — из настроек.
        public static Texture2D HazeTexture(Color haze)
        {
            const int w = 64, h = 64;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Edge Haze", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            MapLabNoise noise = new MapLabNoise(911u);
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = y / (float)(h - 1);
                    float ang = x / (float)w * Mathf.PI * 2f;
                    float n = noise.Fbm(Mathf.Cos(ang) * 2f, Mathf.Sin(ang) * 2f + v * 2f, 2) * 0.35f;
                    float bell = Mathf.Sin(Mathf.Clamp01(v + n * 0.2f) * Mathf.PI);
                    Color c = haze;
                    c.a = haze.a * Mathf.Clamp01(bell * bell * (0.85f + n));
                    px[y * w + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(false);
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
