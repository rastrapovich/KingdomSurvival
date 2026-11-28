using System;
using System.Collections.Generic;

// 12Ф-6 «Истории и группы мира» (бриф WORLD_MAP_EDITOR_BRIEF_RU.md §4.7–4.8):
// якоря — точки с устойчивым ID, на которые встают роли историй (тайник
// пилота и будущие квесты), и группы мира, поставленные автором.

[Serializable]
public sealed class AuthoredAnchor
{
    // Устойчивый ID латиницей (old-riverbed-cache). Не переименовывать после выпуска.
    public string Id = string.Empty;
    public string Name = string.Empty;
    public string Note = string.Empty;
    public AuthoredPoint At = new AuthoredPoint();
    // Область поиска вокруг точки (0 — точно в точке).
    public float RadiusHexes;
}

[Serializable]
public sealed class AuthoredGroup
{
    // Пресет «Население и угрозы» генератора (wolf-pack, band …).
    public string PresetId = string.Empty;
    public string Name = string.Empty;
    public AuthoredPoint At = new AuthoredPoint();
    // 0 — радиус территории из пресета.
    public float RadiusHexes;
}

// Якорь в карте партии.
[Serializable]
public sealed class GeneratedMapAnchor
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public string Note = string.Empty;
    public int Cell;
    public float XPercent;
    public float YPercent;
    public float RadiusHexes;
}

public static class AuthoredWorldMapStories
{
    // Якорь тайника пилота «Тайник у старого русла» (FreePlayCacheStory).
    public const string CacheAnchorId = "old-riverbed-cache";

    public static bool IsValidId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;
        foreach (char c in id)
            if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_' || c == '.'))
                return false;
        return true;
    }

    public static string NewId(AuthoredWorldMapData data)
    {
        for (int n = 1; ; n++)
        {
            string id = "anchor-" + n;
            if (!data.Anchors.Exists(a => a != null && a.Id == id))
                return id;
        }
    }

    public static void AddTo(AuthoredWorldMapData data, GeneratedWorldMap map)
    {
        if (data.Anchors == null)
            return;
        WorldMapHexGrid g = data.Grid;
        foreach (AuthoredAnchor anchor in data.Anchors)
        {
            if (anchor?.At == null || !IsValidId(anchor.Id))
                continue;
            map.Anchors.Add(new GeneratedMapAnchor
            {
                Id = anchor.Id,
                Name = anchor.Name ?? string.Empty,
                Note = anchor.Note ?? string.Empty,
                Cell = g.IndexOf(g.CellAtPixel(anchor.At.X, anchor.At.Y)),
                XPercent = Math.Max(0f, Math.Min(100f, g.PixelToPercentX(anchor.At.X))),
                YPercent = Math.Max(0f, Math.Min(100f, g.PixelToPercentY(anchor.At.Y))),
                RadiusHexes = Math.Max(0f, anchor.RadiusHexes)
            });
        }
    }

    public static List<AuthoredGroupPlacement> Placements(AuthoredWorldMapData data)
    {
        List<AuthoredGroupPlacement> result = new List<AuthoredGroupPlacement>();
        if (data.Groups == null)
            return result;
        WorldMapHexGrid g = data.Grid;
        foreach (AuthoredGroup group in data.Groups)
            if (group?.At != null && !string.IsNullOrWhiteSpace(group.PresetId))
                result.Add(new AuthoredGroupPlacement
                {
                    PresetId = group.PresetId,
                    Name = group.Name ?? string.Empty,
                    Cell = g.IndexOf(g.CellAtPixel(group.At.X, group.At.Y)),
                    RadiusHexes = group.RadiusHexes
                });
        return result;
    }

    // Карта партии с населением: генератор поверх карты автора.
    public static GeneratedWorldMap BuildPopulated(AuthoredWorldMapData data, int seed, WorldMapGenerationSettings settings)
    {
        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, seed);
        WorldMapGenerator.PopulateAuthored(map, settings, seed, data.AutoPopulation, Placements(data));
        return map;
    }

    public static void Check(AuthoredWorldMapData data, bool[] reached, Func<int, bool> passable,
        List<AuthoredWorldMapValidation.Problem> problems)
    {
        WorldMapHexGrid g = data.Grid;
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        if (data.Anchors != null)
            foreach (AuthoredAnchor anchor in data.Anchors)
            {
                if (anchor?.At == null)
                    continue;
                WorldMapHexCell cell = g.CellAtPixel(anchor.At.X, anchor.At.Y);
                string name = string.IsNullOrWhiteSpace(anchor.Name) ? anchor.Id : anchor.Name;
                if (!IsValidId(anchor.Id))
                    problems.Add(new AuthoredWorldMapValidation.Problem { IsError = true, Text = "Якорь «" + name + "»: ID только латиницей, цифрами, «-», «_», «.».", Column = cell.Column, Row = cell.Row });
                else if (!ids.Add(anchor.Id))
                    problems.Add(new AuthoredWorldMapValidation.Problem { IsError = true, Text = "Якорь «" + anchor.Id + "» повторяется.", Column = cell.Column, Row = cell.Row });
                int index = g.IndexOf(cell);
                if (!passable(index))
                    problems.Add(new AuthoredWorldMapValidation.Problem { IsError = true, Text = "Якорь «" + name + "»: на непроходимой клетке.", Column = cell.Column, Row = cell.Row });
                else if (reached != null && !reached[index])
                    problems.Add(new AuthoredWorldMapValidation.Problem { IsError = true, Text = "Якорь «" + name + "»: от лагеря не дойти.", Column = cell.Column, Row = cell.Row });
            }
        if (data.Groups != null)
            foreach (AuthoredGroup group in data.Groups)
            {
                if (group?.At == null)
                    continue;
                WorldMapHexCell cell = g.CellAtPixel(group.At.X, group.At.Y);
                if (!passable(g.IndexOf(cell)))
                    problems.Add(new AuthoredWorldMapValidation.Problem
                    {
                        IsError = true,
                        Text = "Группа «" + (string.IsNullOrWhiteSpace(group.Name) ? group.PresetId : group.Name) + "»: на непроходимой клетке.",
                        Column = cell.Column,
                        Row = cell.Row
                    });
            }
    }
}
