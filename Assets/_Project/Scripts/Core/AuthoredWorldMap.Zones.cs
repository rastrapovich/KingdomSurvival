using System;
using System.Collections.Generic;

// 12Ф-4 «Зоны» (бриф WORLD_MAP_EDITOR_BRIEF_RU.md §4.4): именованные области
// автора поверх типов клеток. Зона леса задаёт густоту, ширину редеющей
// опушки и поляны рисунка; у любой зоны может быть свой пул встреч в дороге.
// В карте партии зоны — районы (GeneratedWorldMap.Districts, DistrictCells).

[Serializable]
public sealed class AuthoredZone
{
    public string Name = string.Empty;
    // Вид района: GeneratedMapDistrict.DeepForest, ForestEdge, Settled, ...
    public string Kind = GeneratedMapDistrict.DeepForest;
    // Пул Базы встреч для дорожных встреч в зоне (пусто — обычный).
    public string EncounterPoolId = string.Empty;
    // Лес: 0 — редколесье, 1 — сплошной.
    public float ForestDensity = 1f;
    // Опушка: на сколько клеток от края лес редеет.
    public float ForestEdgeHexes = 1.5f;
    // Поляны: 0 — нет, 1 — много.
    public float Clearings = 0.2f;
}

public static class AuthoredWorldMapZones
{
    public static readonly string[] Kinds =
    {
        GeneratedMapDistrict.DeepForest,
        GeneratedMapDistrict.ForestEdge,
        GeneratedMapDistrict.Settled,
        GeneratedMapDistrict.Waterside,
        GeneratedMapDistrict.Upland,
        GeneratedMapDistrict.Open
    };

    public static string KindTitle(string kind)
    {
        switch (kind)
        {
            case GeneratedMapDistrict.DeepForest: return "Глухой лес";
            case GeneratedMapDistrict.ForestEdge: return "Опушка";
            case GeneratedMapDistrict.Settled: return "Пашня";
            case GeneratedMapDistrict.Waterside: return "Приречье";
            case GeneratedMapDistrict.Upland: return "Нагорье";
            default: return "Открытая земля";
        }
    }

    public static bool IsForest(string kind) =>
        kind == GeneratedMapDistrict.DeepForest || kind == GeneratedMapDistrict.ForestEdge;

    // Тип клетки, который ставит кисть зоны (если включено): лес — «Лес»,
    // пашня — «Поле», остальные — не меняют.
    public static WorldMapGameplayTerrainType? TerrainFor(string kind)
    {
        if (IsForest(kind))
            return WorldMapGameplayTerrainType.Forest;
        if (kind == GeneratedMapDistrict.Settled)
            return WorldMapGameplayTerrainType.Field;
        return null;
    }

    public static string DisplayName(AuthoredWorldMapData data, int index)
    {
        AuthoredZone zone = data.Zones[index];
        return string.IsNullOrWhiteSpace(zone.Name) ? KindTitle(zone.Kind) + " " + (index + 1) : zone.Name;
    }

    private static bool Protected(byte t) =>
        t == (byte)WorldMapGameplayTerrainType.Water || t == (byte)WorldMapGameplayTerrainType.Road ||
        t == (byte)WorldMapGameplayTerrainType.Trail || t == (byte)WorldMapGameplayTerrainType.Cliffs ||
        t == (byte)WorldMapGameplayTerrainType.Void;

    // Кисть зоны: zoneIndex — номер в списке, -1 — стереть зону.
    public static void Paint(AuthoredWorldMapData data, int zoneIndex, double px, double py, float radiusHexes, bool setTerrain)
    {
        byte[] zones = data.ZoneMap;
        byte[] terrain = data.Terrain;
        WorldMapGameplayTerrainType? type = zoneIndex >= 0 ? TerrainFor(data.Zones[zoneIndex].Kind) : null;
        foreach ((int index, float _) in AuthoredWorldMapEditing.CellsInBrush(data, px, py, radiusHexes, 0f))
        {
            zones[index] = (byte)(zoneIndex + 1);
            if (setTerrain && type.HasValue && !Protected(terrain[index]))
                terrain[index] = (byte)type.Value;
        }
    }

    // Заливка: связная область того же типа клетки, что под кликом,
    // становится зоной (лес целиком — одним кликом).
    public static int Fill(AuthoredWorldMapData data, int zoneIndex, int startIndex)
    {
        byte[] zones = data.ZoneMap;
        byte[] terrain = data.Terrain;
        if (startIndex < 0 || startIndex >= zones.Length)
            return 0;
        WorldMapHexGrid g = data.Grid;
        byte type = terrain[startIndex];
        byte value = (byte)(zoneIndex + 1);
        bool[] seen = new bool[zones.Length];
        Queue<int> queue = new Queue<int>();
        queue.Enqueue(startIndex);
        seen[startIndex] = true;
        int filled = 0;
        while (queue.Count > 0)
        {
            int index = queue.Dequeue();
            zones[index] = value;
            filled++;
            WorldMapHexCell cell = g.CellAt(index);
            for (int dir = 0; dir < 6; dir++)
            {
                WorldMapHexCell n = cell.Neighbor(dir);
                if (!g.IsInside(n))
                    continue;
                int ni = g.IndexOf(n);
                if (seen[ni] || terrain[ni] != type)
                    continue;
                seen[ni] = true;
                queue.Enqueue(ni);
            }
        }
        return filled;
    }

    public static AuthoredZone Add(AuthoredWorldMapData data, string kind)
    {
        if (data.Zones.Count >= 250)
            return null;
        AuthoredZone zone = new AuthoredZone { Kind = kind };
        if (!IsForest(kind))
        {
            zone.ForestEdgeHexes = 0f;
            zone.Clearings = 0f;
        }
        data.Zones.Add(zone);
        return zone;
    }

    // Удалить зону: её клетки — без зоны, номера следующих сдвигаются.
    public static void Delete(AuthoredWorldMapData data, int zoneIndex)
    {
        if (zoneIndex < 0 || zoneIndex >= data.Zones.Count)
            return;
        byte[] zones = data.ZoneMap;
        byte removed = (byte)(zoneIndex + 1);
        for (int i = 0; i < zones.Length; i++)
        {
            if (zones[i] == removed)
                zones[i] = 0;
            else if (zones[i] > removed)
                zones[i]--;
        }
        data.Zones.RemoveAt(zoneIndex);
    }

    public static int CellCount(AuthoredWorldMapData data, int zoneIndex)
    {
        int n = 0;
        byte value = (byte)(zoneIndex + 1);
        foreach (byte z in data.ZoneMap)
            if (z == value)
                n++;
        return n;
    }

    // Районы карты партии из зон автора.
    public static void AddDistricts(AuthoredWorldMapData data, GeneratedWorldMap map)
    {
        if (data.Zones == null || data.Zones.Count == 0)
            return;
        WorldMapHexGrid g = data.Grid;
        byte[] zones = data.ZoneMap;
        int count = data.Zones.Count;
        int[] cells = new int[count];
        double[] sx = new double[count], sy = new double[count];
        for (int i = 0; i < zones.Length; i++)
        {
            int z = zones[i] - 1;
            if (z < 0 || z >= count)
                continue;
            g.CellCenter(g.CellAt(i), out double x, out double y);
            cells[z]++;
            sx[z] += x;
            sy[z] += y;
        }
        for (int z = 0; z < count; z++)
        {
            AuthoredZone zone = data.Zones[z];
            map.Districts.Add(new GeneratedMapDistrict
            {
                Id = "zone-" + (z + 1),
                Kind = zone.Kind ?? GeneratedMapDistrict.Open,
                Name = zone.Name ?? string.Empty,
                EncounterPoolId = zone.EncounterPoolId ?? string.Empty,
                Authored = true,
                CellCount = cells[z],
                XPercent = cells[z] > 0 ? g.PixelToPercentX(sx[z] / cells[z]) : 0f,
                YPercent = cells[z] > 0 ? g.PixelToPercentY(sy[z] / cells[z]) : 0f,
                ForestDensity = Clamp01(zone.ForestDensity),
                ForestEdgeHexes = Math.Max(0f, zone.ForestEdgeHexes),
                Clearings = Clamp01(zone.Clearings)
            });
        }
        map.DistrictCells = Convert.ToBase64String(zones);
    }

    // Покров леса по клеткам для рисунка (0..1): клетки «Лес»/«Болото»,
    // густота зоны, редеющая опушка и поляны. Без зоны — сплошной лес.
    public static float[] ForestCover(GeneratedWorldMap map)
    {
        WorldMapHexGrid g = map.CreateGrid();
        WorldMapTerrainLayer terrain = map.CreateTerrainLayer();
        int count = g.CellCount;
        float[] cover = new float[count];
        int[] distance = new int[count];
        Queue<int> queue = new Queue<int>();
        for (int i = 0; i < count; i++)
        {
            WorldMapGameplayTerrainType t = terrain.GetAtIndex(i);
            bool forest = t == WorldMapGameplayTerrainType.Forest || t == WorldMapGameplayTerrainType.Swamp;
            distance[i] = forest ? int.MaxValue : 0;
            if (!forest)
                queue.Enqueue(i);
        }
        // Шаги до ближайшей не-лесной клетки.
        while (queue.Count > 0)
        {
            int index = queue.Dequeue();
            WorldMapHexCell cell = g.CellAt(index);
            for (int dir = 0; dir < 6; dir++)
            {
                WorldMapHexCell n = cell.Neighbor(dir);
                if (!g.IsInside(n))
                    continue;
                int ni = g.IndexOf(n);
                if (distance[ni] <= distance[index] + 1)
                    continue;
                distance[ni] = distance[index] + 1;
                queue.Enqueue(ni);
            }
        }
        byte[] districts = null;
        if (!string.IsNullOrEmpty(map.DistrictCells))
        {
            try { districts = Convert.FromBase64String(map.DistrictCells); }
            catch (FormatException) { districts = null; }
        }
        for (int i = 0; i < count; i++)
        {
            if (distance[i] == 0)
                continue;
            float density = 1f, edge = 0f, clearings = 0f;
            int z = districts != null && i < districts.Length ? districts[i] - 1 : -1;
            if (z >= 0 && z < map.Districts.Count && map.Districts[z].Authored)
            {
                GeneratedMapDistrict d = map.Districts[z];
                density = d.ForestDensity;
                edge = d.ForestEdgeHexes;
                clearings = d.Clearings;
            }
            // Клетки леса у края — 1 шаг; редеет на edge клеток вглубь.
            float edgeFactor = edge > 0.01f ? 0.45f + 0.55f * Clamp01((distance[i] - 1) / edge) : 1f;
            float hole = Math.Max(0f, (Hash01(i, map.Seed) - 0.55f) / 0.45f);
            cover[i] = Clamp01((0.5f + 0.5f * density) * edgeFactor * (1f - clearings * hole));
        }
        return cover;
    }

    private static float Clamp01(float v) => float.IsNaN(v) ? 0f : Math.Max(0f, Math.Min(1f, v));

    private static float Hash01(int index, int seed)
    {
        unchecked
        {
            uint x = (uint)(index * 2654435761u ^ (uint)seed * 40503u);
            x ^= x >> 15;
            x *= 2246822519u;
            x ^= x >> 13;
            return (x & 0xffffff) / (float)0x1000000;
        }
    }
}
