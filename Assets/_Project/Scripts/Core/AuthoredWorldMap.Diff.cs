using System;
using System.Collections.Generic;

// 12Ф-8: что изменилось между двумя сборками карты автора — клетки (тип,
// высота, зона, параметры леса зоны, поселения и места) и их охват. По нему
// Редактор карты сразу показывает изменённые клетки схемой поверх
// живописного рисунка и перекрашивает в MapLab только этот участок.
public static class AuthoredWorldMapDiff
{
    public sealed class Result
    {
        // Сетки разные (размер карты) — сравнивать нельзя, нужна полная сборка.
        public bool Incomparable;
        public bool[] Changed;
        public int Count;
        // Охват изменений в процентах полотна (с запасом); пусто — изменений нет.
        public float XMin = float.MaxValue, YMin = float.MaxValue, XMax = float.MinValue, YMax = float.MinValue;

        public bool Any => Incomparable || Count > 0;
    }

    public static Result Compare(GeneratedWorldMap before, GeneratedWorldMap after, float marginHexes = 3f)
    {
        Result result = new Result();
        if (before == null || after == null || !before.IsValid || !after.IsValid ||
            before.HexesAcross != after.HexesAcross || Math.Abs(before.CanvasHeight - after.CanvasHeight) > 0.01f)
        {
            result.Incomparable = true;
            return result;
        }
        WorldMapHexGrid g = after.CreateGrid();
        int count = g.CellCount;
        result.Changed = new bool[count];
        byte[] ta = before.CreateTerrainLayer().CopyCells(), tb = after.CreateTerrainLayer().CopyCells();
        float[] ha = before.AuthoredElevation() ?? new float[count], hb = after.AuthoredElevation() ?? new float[count];
        byte[] da = Districts(before, count), db = Districts(after, count);
        for (int i = 0; i < count; i++)
        {
            bool changed = ta[i] != tb[i] || Math.Abs(At(ha, i) - At(hb, i)) > 1e-4f || da[i] != db[i];
            // Зона та же, но её лес настроен иначе — меняется рисунок всей зоны.
            if (!changed && db[i] > 0 && !SameDistrict(before, after, db[i] - 1))
                changed = true;
            if (changed)
                result.Changed[i] = true;
        }
        MarkSites(g, result.Changed, before.Villages, after.Villages);
        MarkSites(g, result.Changed, before.Landmarks, after.Landmarks);
        MarkSites(g, result.Changed, before.Features, after.Features);
        MarkSites(g, result.Changed, before.Decor, after.Decor);

        for (int i = 0; i < count; i++)
        {
            if (!result.Changed[i])
                continue;
            result.Count++;
            g.CellCenter(g.CellAt(i), out double x, out double y);
            double m = marginHexes * g.HexWidth;
            result.XMin = Math.Min(result.XMin, g.PixelToPercentX(x - m));
            result.XMax = Math.Max(result.XMax, g.PixelToPercentX(x + m));
            result.YMin = Math.Min(result.YMin, g.PixelToPercentY(y - m));
            result.YMax = Math.Max(result.YMax, g.PixelToPercentY(y + m));
        }
        return result;
    }

    private static float At(float[] values, int i) => i < values.Length ? values[i] : 0f;

    private static byte[] Districts(GeneratedWorldMap map, int count)
    {
        byte[] cells = new byte[count];
        if (string.IsNullOrEmpty(map.DistrictCells))
            return cells;
        try
        {
            byte[] raw = Convert.FromBase64String(map.DistrictCells);
            Array.Copy(raw, cells, Math.Min(raw.Length, count));
        }
        catch (FormatException)
        {
        }
        return cells;
    }

    private static bool SameDistrict(GeneratedWorldMap before, GeneratedWorldMap after, int index)
    {
        if (before.Districts == null || after.Districts == null || index >= before.Districts.Count || index >= after.Districts.Count)
            return false;
        GeneratedMapDistrict a = before.Districts[index], b = after.Districts[index];
        return a.Kind == b.Kind && Math.Abs(a.ForestDensity - b.ForestDensity) < 1e-4f &&
               Math.Abs(a.ForestEdgeHexes - b.ForestEdgeHexes) < 1e-4f && Math.Abs(a.Clearings - b.Clearings) < 1e-4f;
    }

    // Поселения, места и рисунки: клетки тех, что появились, исчезли или изменились.
    private static void MarkSites(WorldMapHexGrid g, bool[] changed, List<GeneratedMapSite> before, List<GeneratedMapSite> after)
    {
        HashSet<string> a = Keys(before), b = Keys(after);
        void Mark(List<GeneratedMapSite> list, HashSet<string> other)
        {
            if (list == null)
                return;
            foreach (GeneratedMapSite site in list)
                if (site != null && !other.Contains(Key(site)) && site.Cell >= 0 && site.Cell < changed.Length)
                    changed[site.Cell] = true;
        }
        Mark(before, b);
        Mark(after, a);
    }

    private static HashSet<string> Keys(List<GeneratedMapSite> list)
    {
        HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
        if (list != null)
            foreach (GeneratedMapSite site in list)
                if (site != null)
                    keys.Add(Key(site));
        return keys;
    }

    private static string Key(GeneratedMapSite site)
    {
        string key = site.Kind + "|" + site.Cell + "|" + site.Size + "|" + site.Visual + "|" + site.Family + "|" + site.Hidden +
                     "|" + site.XPercent.ToString("0.00") + "|" + site.YPercent.ToString("0.00");
        if (site.ManualLayout && site.Buildings != null)
            foreach (GeneratedVillageBuilding b in site.Buildings)
                key += "|" + b.Kind + b.Role + b.Variant + b.View + b.Art + b.XPercent.ToString("0.00") + "," + b.YPercent.ToString("0.00");
        return key;
    }
}
