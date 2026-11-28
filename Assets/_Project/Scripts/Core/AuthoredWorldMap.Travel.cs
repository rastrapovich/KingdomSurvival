using System;
using System.Collections.Generic;

// 12Ф-7 «Проверка» (бриф WORLD_MAP_EDITOR_BRIEF_RU.md §4.9): время пути от
// лагеря по клеткам карты автора — те же правила местности, что у игры
// (WorldMapMovementRules.HoursPerHex), мосты и броды проходимы. По нему —
// слой «Время пути» в редакторе и предупреждение о далёких местах.
public static class AuthoredWorldMapTravel
{
    public const float DefaultFarPlaceHours = 24f;

    // Часы пути от лагеря до каждой клетки; бесконечность — не дойти.
    public static double[] HoursFromStart(AuthoredWorldMapData data, AuthoredWorldMapLayout layout, WorldMapMovementRules rules = null)
    {
        WorldMapHexCell start = new WorldMapHexCell(data.StartColumn, data.StartRow);
        return HoursFrom(data, layout, rules, data.Grid.IsInside(start) ? new[] { data.Grid.IndexOf(start) } : new int[0]);
    }

    // Часы пути от ближайшего из источников до каждой клетки.
    public static double[] HoursFrom(AuthoredWorldMapData data, AuthoredWorldMapLayout layout, WorldMapMovementRules rules, IEnumerable<int> sources)
    {
        rules ??= WorldMapMovementRules.Current;
        WorldMapHexGrid g = data.Grid;
        int count = g.CellCount;
        double[] hours = new double[count];
        for (int i = 0; i < count; i++)
            hours[i] = double.PositiveInfinity;
        double[] cost = new double[count];
        for (int i = 0; i < count; i++)
        {
            WorldMapGameplayTerrainType t = (WorldMapGameplayTerrainType)layout.Terrain[i];
            cost[i] = rules.IsTraversable(t) ? Math.Max(0.01, rules.HoursPerHex(t)) : double.PositiveInfinity;
        }
        SortedSet<(double H, int Cell)> open = new SortedSet<(double, int)>();
        foreach (int from in sources)
        {
            if (from < 0 || from >= count || double.IsInfinity(cost[from]) || hours[from] == 0.0)
                continue;
            hours[from] = 0.0;
            open.Add((0.0, from));
        }
        while (open.Count > 0)
        {
            (double h, int cell) = open.Min;
            open.Remove(open.Min);
            if (h > hours[cell])
                continue;
            WorldMapHexCell c = g.CellAt(cell);
            for (int dir = 0; dir < 6; dir++)
            {
                WorldMapHexCell n = c.Neighbor(dir);
                if (!g.IsInside(n))
                    continue;
                int ni = g.IndexOf(n);
                if (double.IsInfinity(cost[ni]))
                    continue;
                // Шаг — средняя цена двух клеток.
                double next = h + (cost[cell] + cost[ni]) * 0.5;
                if (next >= hours[ni])
                    continue;
                if (!double.IsInfinity(hours[ni]))
                    open.Remove((hours[ni], ni));
                hours[ni] = next;
                open.Add((next, ni));
            }
        }
        return hours;
    }

    public static double MaxFinite(double[] hours)
    {
        double max = 0.0;
        foreach (double h in hours)
            if (!double.IsInfinity(h) && h > max)
                max = h;
        return max;
    }

    // Предупреждения: место далеко от поселений, пустая зона, рисунок за
    // краем карты.
    public static void Check(AuthoredWorldMapData data, AuthoredWorldMapLayout layout, WorldMapMovementRules rules,
        List<AuthoredWorldMapValidation.Problem> problems)
    {
        WorldMapHexGrid g = data.Grid;
        float far = data.FarPlaceHours > 0f ? data.FarPlaceHours : DefaultFarPlaceHours;
        if (data.Places != null && data.Places.Count > 0)
        {
            List<int> homes = new List<int> { g.IndexOf(new WorldMapHexCell(data.StartColumn, data.StartRow)) };
            if (data.Villages != null)
                foreach (AuthoredVillage v in data.Villages)
                    if (v != null && g.IsInside(new WorldMapHexCell(v.Column, v.Row)))
                        homes.Add(g.IndexOf(new WorldMapHexCell(v.Column, v.Row)));
            double[] hours = HoursFrom(data, layout, rules, homes);
            for (int i = 0; i < data.Places.Count; i++)
            {
                AuthoredPlace place = data.Places[i];
                if (place?.At == null)
                    continue;
                WorldMapHexCell cell = g.CellAtPixel(place.At.X, place.At.Y);
                double best = hours[g.IndexOf(cell)];
                if (double.IsInfinity(best))
                    continue; // недостижимость уже ошибка проверки мест
                if (best > far)
                    problems.Add(new AuthoredWorldMapValidation.Problem
                    {
                        Text = AuthoredWorldMapPlaces.DisplayName(place, i) + $": дальше {far:0} ч пути от лагеря и деревень.",
                        Column = cell.Column,
                        Row = cell.Row
                    });
            }
        }
        if (data.Zones != null)
            for (int z = 0; z < data.Zones.Count; z++)
                if (AuthoredWorldMapZones.CellCount(data, z) == 0)
                    problems.Add(new AuthoredWorldMapValidation.Problem
                    {
                        Text = "Зона «" + AuthoredWorldMapZones.DisplayName(data, z) + "»: в ней нет ни одной клетки.",
                        Column = data.StartColumn,
                        Row = data.StartRow
                    });
        if (data.Decor != null)
        {
            int outside = 0;
            WorldMapHexCell first = default;
            foreach (AuthoredDecor d in data.Decor)
                if (d?.At != null && (d.At.X < 0 || d.At.Y < 0 || d.At.X > g.CanvasWidth || d.At.Y > g.CanvasHeight))
                {
                    if (outside++ == 0)
                        first = g.CellAtPixel(d.At.X, d.At.Y);
                }
            if (outside > 0)
                problems.Add(new AuthoredWorldMapValidation.Problem
                {
                    Text = $"Рисунков за краем карты: {outside} (после уменьшения карты). Их не видно — удалите ластиком раскидки.",
                    Column = first.Column,
                    Row = first.Row
                });
        }
    }
}
