using System;
using System.Collections.Generic;

// 12Ф-5 «Места, детали и ассеты» (бриф WORLD_MAP_EDITOR_BRIEF_RU.md §4.6):
// автор ставит на карту исследуемые места (из Базы карты или своё), детали
// мест (правила деталей генератора: видимое без своего экрана) и отдельные
// рисунки (камни, кусты, кресты) — по одному или кистью раскидки.

[Serializable]
public sealed class AuthoredPlace
{
    public AuthoredPoint At = new AuthoredPoint();
    // Место Базы карты (mine, ruins …); пусто — своё место автора.
    public string LocationId = string.Empty;
    public string Name = string.Empty;
    public string Description = string.Empty;
    public string Threat = string.Empty;
    public bool Hidden;
    public double ExplorationHours = 1.0;
    public int RewardArmySupply;
    public int RewardArmyGold;
    // Рисунок места на карте (ID набора MapLab); пусто — по виду.
    public string Visual = string.Empty;
    // Вид места исследования (Шахта, Пещера, Стоянка…): место открывает его
    // исследование, название без своего — случайное из пула вида.
    public string ExplorationKindId = string.Empty;
}

[Serializable]
public sealed class AuthoredFeature
{
    public AuthoredPoint At = new AuthoredPoint();
    // Правило детали генератора (cemetery, nets …) — откуда взяты рисунок и описание.
    public string RuleId = string.Empty;
    public string Name = string.Empty;
    public string Description = string.Empty;
    public string Visual = string.Empty;
}

[Serializable]
public sealed class AuthoredDecor
{
    public AuthoredPoint At = new AuthoredPoint();
    public string Visual = string.Empty;
}

public static class AuthoredWorldMapPlaces
{
    public const string CustomKind = "place";
    public const string DecorKind = "decor";

    public static string Kind(AuthoredPlace place)
    {
        if (!string.IsNullOrWhiteSpace(place.LocationId))
            return place.LocationId.Trim();
        // Место вида исследования — знак карты этого вида (шахта, пещера…).
        if (!string.IsNullOrWhiteSpace(place.ExplorationKindId))
        {
            ExplorationSchemeDefinition kind = ExplorationCatalog.FindScheme(place.ExplorationKindId.Trim());
            if (kind != null && !string.IsNullOrWhiteSpace(kind.MapArtKind))
                return kind.MapArtKind.Trim();
        }
        return CustomKind;
    }

    public static string DisplayName(AuthoredPlace place, int index) =>
        !string.IsNullOrWhiteSpace(place.Name) ? place.Name
        : !string.IsNullOrWhiteSpace(place.LocationId) ? place.LocationId
        : !string.IsNullOrWhiteSpace(place.ExplorationKindId) ? (ExplorationCatalog.FindScheme(place.ExplorationKindId)?.DisplayName ?? place.ExplorationKindId)
        : "Место " + (index + 1);

    // Название с номером среди мест того же вида («mine №2»): одинаковых
    // мест на карте может быть сколько угодно, каждое — отдельное место.
    public static string DisplayName(AuthoredWorldMapData data, int index)
    {
        AuthoredPlace place = data.Places[index];
        string name = DisplayName(place, index);
        if (!string.IsNullOrWhiteSpace(place.Name))
            return name;
        string kind = Kind(place);
        int number = 0, total = 0;
        for (int i = 0; i < data.Places.Count; i++)
        {
            if (data.Places[i]?.At == null || Kind(data.Places[i]) != kind)
                continue;
            total++;
            if (i <= index)
                number++;
        }
        return total > 1 ? name + " №" + number : name;
    }

    // Места Базы карты, которые на авторской карте поставил автор.
    public static HashSet<string> LinkedLocationIds(GeneratedWorldMap map)
    {
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        if (map?.Landmarks != null)
            foreach (GeneratedMapSite site in map.Landmarks)
                if (site != null && !string.IsNullOrWhiteSpace(site.LocationId))
                    ids.Add(site.LocationId);
        return ids;
    }

    // На авторской карте место Базы карты появляется только там, где его
    // поставил автор: без этого оно встало бы в запасной слот наугад.
    public static List<WorldMapLocationTemplateData> FilterTemplates(
        IReadOnlyList<WorldMapLocationTemplateData> templates, GeneratedWorldMap map)
    {
        List<WorldMapLocationTemplateData> result = new List<WorldMapLocationTemplateData>();
        if (templates == null)
            return result;
        HashSet<string> linked = LinkedLocationIds(map);
        foreach (WorldMapLocationTemplateData template in templates)
            if (template != null && linked.Contains(template.Id))
                result.Add(template);
        return result;
    }

    // Сборка: места — Landmarks и слоты «place:<id>», детали — Features,
    // рисунки — Decor.
    public static void AddTo(AuthoredWorldMapData data, GeneratedWorldMap map)
    {
        WorldMapHexGrid g = data.Grid;
        Dictionary<string, int> numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        if (data.Places != null)
        {
            foreach (AuthoredPlace place in data.Places)
            {
                if (place?.At == null)
                    continue;
                string kind = Kind(place);
                GeneratedMapSite site = Site(g, place.At, kind);
                site.LocationId = place.LocationId?.Trim() ?? string.Empty;
                site.Name = place.Name ?? string.Empty;
                site.Description = place.Description ?? string.Empty;
                site.Threat = place.Threat ?? string.Empty;
                site.Hidden = place.Hidden;
                site.ExplorationHours = Math.Max(0.0, place.ExplorationHours);
                site.RewardArmySupply = Math.Max(0, place.RewardArmySupply);
                site.RewardArmyGold = Math.Max(0, place.RewardArmyGold);
                site.Visual = place.Visual ?? string.Empty;
                site.ExplorationKindId = place.ExplorationKindId?.Trim() ?? string.Empty;
                map.Landmarks.Add(site);

                numbers.TryGetValue(kind, out int n);
                numbers[kind] = n + 1;
                List<string> tags = new List<string>();
                if (!string.IsNullOrEmpty(site.LocationId))
                    tags.Add(WorldMapLandmarkRule.PlaceTagPrefix + site.LocationId);
                double r = 0.35 * g.HexWidth;
                map.SpawnSlots.Add(new GeneratedSpawnSlot
                {
                    Id = kind + "-" + (n + 1),
                    Tags = tags,
                    MinXPercent = Clamp(g.PixelToPercentX(place.At.X - r)),
                    MaxXPercent = Clamp(g.PixelToPercentX(place.At.X + r)),
                    MinYPercent = Clamp(g.PixelToPercentY(place.At.Y - r)),
                    MaxYPercent = Clamp(g.PixelToPercentY(place.At.Y + r))
                });
            }
        }
        if (data.Features != null)
            foreach (AuthoredFeature feature in data.Features)
            {
                if (feature?.At == null)
                    continue;
                GeneratedMapSite site = Site(g, feature.At, string.IsNullOrWhiteSpace(feature.RuleId) ? "feature" : feature.RuleId);
                site.Name = feature.Name ?? string.Empty;
                site.Description = feature.Description ?? string.Empty;
                site.Visual = feature.Visual ?? string.Empty;
                map.Features.Add(site);
            }
        if (data.Decor != null)
            foreach (AuthoredDecor decor in data.Decor)
            {
                if (decor?.At == null || string.IsNullOrWhiteSpace(decor.Visual))
                    continue;
                GeneratedMapSite site = Site(g, decor.At, DecorKind);
                site.Visual = decor.Visual;
                map.Decor.Add(site);
            }
    }

    private static GeneratedMapSite Site(WorldMapHexGrid g, AuthoredPoint at, string kind) => new GeneratedMapSite
    {
        Kind = kind,
        Cell = g.IndexOf(g.CellAtPixel(at.X, at.Y)),
        XPercent = Math.Max(0f, Math.Min(100f, g.PixelToPercentX(at.X))),
        YPercent = Math.Max(0f, Math.Min(100f, g.PixelToPercentY(at.Y))),
        DrawMark = true
    };

    private static float Clamp(float value) => Math.Max(0.5f, Math.Min(99.5f, value));

    // Кисть раскидки: count рисунков из visuals в круге, не ближе minSpacing
    // друг к другу и к уже стоящим; не в воду и не на дорогу.
    public static int Scatter(AuthoredWorldMapData data, AuthoredWorldMapLayout layout, IList<string> visuals,
        double px, double py, float radiusHexes, int count, float minSpacingHexes, Random random)
    {
        if (visuals == null || visuals.Count == 0 || count <= 0)
            return 0;
        WorldMapHexGrid g = data.Grid;
        double radius = Math.Max(0.3, radiusHexes) * g.HexWidth;
        double spacing = Math.Max(0.05, minSpacingHexes) * g.HexWidth;
        int added = 0;
        for (int attempt = 0; attempt < count * 6 && added < count; attempt++)
        {
            double a = random.NextDouble() * Math.PI * 2.0;
            double d = Math.Sqrt(random.NextDouble()) * radius;
            double x = px + Math.Cos(a) * d, y = py + Math.Sin(a) * d;
            if (x < 0 || y < 0 || x > g.CanvasWidth || y > g.CanvasHeight)
                continue;
            int cell = g.IndexOf(g.CellAtPixel(x, y));
            byte t = layout.Terrain[cell];
            if (t == (byte)WorldMapGameplayTerrainType.Water || t == (byte)WorldMapGameplayTerrainType.Road ||
                t == (byte)WorldMapGameplayTerrainType.Trail)
                continue;
            bool crowded = false;
            foreach (AuthoredDecor other in data.Decor)
                if (AuthoredWorldMapLines.Dist(x, y, other.At.X, other.At.Y) < spacing)
                {
                    crowded = true;
                    break;
                }
            if (crowded)
                continue;
            data.Decor.Add(new AuthoredDecor { At = new AuthoredPoint(x, y), Visual = visuals[random.Next(visuals.Count)] });
            added++;
        }
        return added;
    }

    public static int EraseDecor(AuthoredWorldMapData data, double px, double py, float radiusHexes)
    {
        double radius = Math.Max(0.3, radiusHexes) * data.Grid.HexWidth;
        return data.Decor.RemoveAll(d => d?.At == null || AuthoredWorldMapLines.Dist(px, py, d.At.X, d.At.Y) <= radius);
    }

    // «Тропы к местам»: от каждого места без дороги рядом — тропа к ближайшей
    // клетке дороги (нет дорог — к ближайшей деревне или лагерю).
    public static int TrailsToPlaces(AuthoredWorldMapData data)
    {
        WorldMapHexGrid g = data.Grid;
        int added = 0;
        foreach (AuthoredPlace place in data.Places)
        {
            if (place?.At == null)
                continue;
            AuthoredWorldMapLayout layout = AuthoredWorldMapLayout.Compute(data);
            WorldMapHexCell cell = g.CellAtPixel(place.At.X, place.At.Y);
            if (NearRoad(g, layout, cell))
                continue;
            double best = double.MaxValue, bx = 0, by = 0;
            foreach (int roadCell in layout.RoadSet)
            {
                g.CellCenter(g.CellAt(roadCell), out double x, out double y);
                double d = AuthoredWorldMapLines.Dist(place.At.X, place.At.Y, x, y);
                if (d < best)
                {
                    best = d;
                    bx = x;
                    by = y;
                }
            }
            if (best == double.MaxValue)
                foreach ((double x, double y) in AuthoredWorldMapRoads.NodeCenters(data))
                {
                    double d = AuthoredWorldMapLines.Dist(place.At.X, place.At.Y, x, y);
                    if (d < best)
                    {
                        best = d;
                        bx = x;
                        by = y;
                    }
                }
            if (best == double.MaxValue)
                continue;
            AuthoredRoad trail = new AuthoredRoad { Trail = true, Straightness = 0.2f };
            trail.Points.Add(new AuthoredPoint(place.At.X, place.At.Y));
            trail.Points.Add(new AuthoredPoint(bx, by));
            data.Roads.Add(trail);
            added++;
        }
        return added;
    }

    public static bool NearRoad(WorldMapHexGrid g, AuthoredWorldMapLayout layout, WorldMapHexCell cell)
    {
        if (!g.IsInside(cell))
            return false;
        if (layout.RoadSet.Contains(g.IndexOf(cell)))
            return true;
        for (int dir = 0; dir < 6; dir++)
        {
            WorldMapHexCell n = cell.Neighbor(dir);
            if (g.IsInside(n) && layout.RoadSet.Contains(g.IndexOf(n)))
                return true;
        }
        return false;
    }

    // Проверка мест: непроходимая клетка, недостижимость. Повтор места Базы
    // карты — не ошибка: копии становятся отдельными местами своего вида.
    public static void Check(AuthoredWorldMapData data, AuthoredWorldMapLayout layout, bool[] reached,
        Func<int, bool> passable, List<AuthoredWorldMapValidation.Problem> problems)
    {
        if (data.Places == null)
            return;
        WorldMapHexGrid g = data.Grid;
        for (int i = 0; i < data.Places.Count; i++)
        {
            AuthoredPlace place = data.Places[i];
            if (place?.At == null)
                continue;
            string name = DisplayName(data, i);
            WorldMapHexCell cell = g.CellAtPixel(place.At.X, place.At.Y);
            int index = g.IndexOf(cell);
            if (!passable(index))
                problems.Add(new AuthoredWorldMapValidation.Problem { IsError = true, Text = name + ": стоит на непроходимой клетке.", Column = cell.Column, Row = cell.Row });
            else if (reached != null && !reached[index])
                problems.Add(new AuthoredWorldMapValidation.Problem { IsError = true, Text = name + ": от лагеря до него не дойти.", Column = cell.Column, Row = cell.Row });
            if (layout.RoadSet.Count > 0 && !NearRoad(g, layout, cell))
                problems.Add(new AuthoredWorldMapValidation.Problem { Text = name + ": к нему не ведёт тропа («Тропы к местам»).", Column = cell.Column, Row = cell.Row });
            CheckSecondaryExit(data, place, name, reached, passable, problems);
        }
    }

    // Второй выход вида места («Исследование места» → вид → «Второй выход»):
    // смещение от входа в ширинах клетки и шагах ряда. Если автор подвинул
    // место или его выход, смещение может упереться в воду или скалу —
    // тогда кнопка «Выйти через другой ход» в игре не появится.
    public static bool TrySecondaryExitCell(AuthoredWorldMapData data, AuthoredPlace place, out WorldMapHexCell exit)
    {
        exit = default;
        if (place?.At == null || string.IsNullOrWhiteSpace(place.ExplorationKindId))
            return false;
        ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme(place.ExplorationKindId.Trim());
        if (scheme == null || (scheme.SecondaryExitColumns == 0f && scheme.SecondaryExitRows == 0f))
            return false;
        WorldMapHexGrid g = data.Grid;
        exit = g.CellAtPixel(place.At.X + scheme.SecondaryExitColumns * g.HexWidth, place.At.Y + scheme.SecondaryExitRows * g.RowStep);
        return true;
    }

    private static void CheckSecondaryExit(AuthoredWorldMapData data, AuthoredPlace place, string name, bool[] reached,
        Func<int, bool> passable, List<AuthoredWorldMapValidation.Problem> problems)
    {
        if (!TrySecondaryExitCell(data, place, out WorldMapHexCell exit))
            return;
        WorldMapHexGrid g = data.Grid;
        string kind = ExplorationCatalog.FindScheme(place.ExplorationKindId.Trim())?.DisplayName ?? place.ExplorationKindId;
        if (!g.IsInside(exit) || !passable(g.IndexOf(exit)))
            problems.Add(new AuthoredWorldMapValidation.Problem
            {
                IsError = true,
                Text = name + ": второй выход (вид «" + kind + "», «Исследование места») ведёт за край карты или на непроходимую клетку.",
                Column = exit.Column,
                Row = exit.Row
            });
        else if (reached != null && !reached[g.IndexOf(exit)])
            problems.Add(new AuthoredWorldMapValidation.Problem
            {
                Text = name + ": от второго выхода не дойти до лагеря.",
                Column = exit.Column,
                Row = exit.Row
            });
    }
}
