using System;
using System.Collections.Generic;

// Редактор карты: ручная планировка деревни. Автор сам ставит здания —
// избы, амбары, колодец и здания услуг (корчма, лавка, доска, знахарка,
// староста, кузница), выбирает ракурс и двигает их. Рисунок MapLab строит
// деревню ровно из этих зданий вместо случайных дворов; здания услуг игра
// находит так же, как у сгенерированной деревни.
[Serializable]
public sealed class AuthoredBuilding
{
    public const string House = "house";
    public const string Barn = "barn";
    public const string Well = "well";

    public AuthoredPoint At = new AuthoredPoint();
    public string Kind = House;
    // Услуга избы (tavern, merchant, board, healer, elder, smithy); пусто — жилая.
    public string Role = string.Empty;
    // Изба: 0 — под соломой, 1 — под тёсом.
    public int Variant;
    // Ракурс рисунка: 0 спереди слева, 1 спереди справа, 2 сзади слева, 3 сзади справа.
    public int View = 1;
    // Рисунок из Базы ассетов MapLab (ID записи: изба/амбар нужного ракурса
    // или здание мест); пусто — по виду, варианту и ракурсу.
    public string Art = string.Empty;
}

// Здание деревни в карте партии (проценты полотна).
[Serializable]
public sealed class GeneratedVillageBuilding
{
    public string Kind = AuthoredBuilding.House;
    public string Role = string.Empty;
    public int Variant;
    public int View = 1;
    public string Art = string.Empty;
    public float XPercent;
    public float YPercent;
}

public static class AuthoredWorldMapVillage
{
    public static readonly string[] Roles = { "tavern", "merchant", "board", "healer", "elder", "smithy" };

    public static string RoleTitle(string role)
    {
        switch (role)
        {
            case "tavern": return "Корчма";
            case "merchant": return "Лавка";
            case "board": return "Доска объявлений";
            case "healer": return "Знахарка";
            case "elder": return "Староста";
            case "smithy": return "Кузница";
            default: return "Жилая изба";
        }
    }

    public static string KindTitle(AuthoredBuilding b)
    {
        if (b.Kind == AuthoredBuilding.Barn)
            return "Амбар";
        if (b.Kind == AuthoredBuilding.Well)
            return "Колодец";
        return string.IsNullOrEmpty(b.Role) ? (b.Variant == 1 ? "Изба (тёс)" : "Изба (солома)") : RoleTitle(b.Role);
    }

    // Шаблон для начала: колодец в центре и избы вокруг (услуги — ближе к
    // колодцу). Дальше автор двигает и меняет их сам.
    public static void FillTemplate(AuthoredWorldMapData data, AuthoredVillage village, IList<string> services)
    {
        WorldMapHexGrid g = data.Grid;
        g.CellCenter(new WorldMapHexCell(village.Column, village.Row), out double cx, out double cy);
        village.Buildings.Clear();
        village.Buildings.Add(new AuthoredBuilding { Kind = AuthoredBuilding.Well, At = new AuthoredPoint(cx, cy) });
        int size = Math.Max(1, Math.Min(3, village.Size));
        int houses = size == 1 ? 4 : size == 2 ? 7 : 11;
        double ring = g.HexWidth * (0.9 + 0.35 * size);
        int servicesLeft = services?.Count ?? 0;
        for (int i = 0; i < houses; i++)
        {
            double angle = i * Math.PI * 2.0 / houses + 0.35;
            double r = ring * (i % 2 == 0 ? 1.0 : 1.25);
            AuthoredBuilding b = new AuthoredBuilding
            {
                At = new AuthoredPoint(cx + Math.Cos(angle) * r, cy + Math.Sin(angle) * r * 0.8),
                Variant = i % 3 == 2 ? 1 : 0,
                // Вход — к колодцу: смотрит вниз экрана — «спереди», вверх — «сзади».
                View = (Math.Sin(angle) < 0 ? 0 : 2) + (Math.Cos(angle) < 0 ? 1 : 0)
            };
            if (i < servicesLeft)
                b.Role = services[i];
            village.Buildings.Add(b);
        }
        if (size >= 2)
            village.Buildings.Add(new AuthoredBuilding { Kind = AuthoredBuilding.Barn, At = new AuthoredPoint(cx + ring * 1.7, cy + ring * 0.6), View = 0 });
    }

    // Сборка: здания ручной деревни — в карту партии.
    public static void AddTo(AuthoredWorldMapData data, AuthoredVillage village, GeneratedMapSite site)
    {
        if (!village.ManualLayout || village.Buildings == null)
            return;
        WorldMapHexGrid g = data.Grid;
        site.ManualLayout = true;
        foreach (AuthoredBuilding b in village.Buildings)
        {
            if (b?.At == null)
                continue;
            site.Buildings.Add(new GeneratedVillageBuilding
            {
                Kind = string.IsNullOrEmpty(b.Kind) ? AuthoredBuilding.House : b.Kind,
                Role = b.Kind == AuthoredBuilding.House ? b.Role ?? string.Empty : string.Empty,
                Variant = b.Variant,
                View = Math.Max(0, Math.Min(3, b.View)),
                Art = b.Kind == AuthoredBuilding.Well ? string.Empty : b.Art ?? string.Empty,
                XPercent = Math.Max(0f, Math.Min(100f, g.PixelToPercentX(b.At.X))),
                YPercent = Math.Max(0f, Math.Min(100f, g.PixelToPercentY(b.At.Y)))
            });
        }
    }

    // Сдвинуть здания вместе с деревней (на разницу центров клеток).
    public static void MoveBuildings(AuthoredWorldMapData data, AuthoredVillage village, int fromColumn, int fromRow)
    {
        if (village.Buildings == null || village.Buildings.Count == 0)
            return;
        WorldMapHexGrid g = data.Grid;
        g.CellCenter(new WorldMapHexCell(fromColumn, fromRow), out double ax, out double ay);
        g.CellCenter(new WorldMapHexCell(village.Column, village.Row), out double bx, out double by);
        foreach (AuthoredBuilding b in village.Buildings)
            if (b?.At != null)
            {
                b.At.X += (float)(bx - ax);
                b.At.Y += (float)(by - ay);
            }
    }

    // Проверка: здание на воде или скалах, повтор услуги в деревне.
    public static void Check(AuthoredWorldMapData data, AuthoredWorldMapLayout layout, List<AuthoredWorldMapValidation.Problem> problems)
    {
        if (data.Villages == null)
            return;
        WorldMapHexGrid g = data.Grid;
        for (int v = 0; v < data.Villages.Count; v++)
        {
            AuthoredVillage village = data.Villages[v];
            if (village?.ManualLayout != true || village.Buildings == null)
                continue;
            string name = string.IsNullOrWhiteSpace(village.Name) ? "Деревня " + (v + 1) : village.Name;
            HashSet<string> roles = new HashSet<string>(StringComparer.Ordinal);
            int wet = 0;
            WorldMapHexCell first = default;
            foreach (AuthoredBuilding b in village.Buildings)
            {
                if (b?.At == null)
                    continue;
                WorldMapHexCell cell = g.CellAtPixel(b.At.X, b.At.Y);
                byte t = layout.Terrain[g.IndexOf(cell)];
                if (t == (byte)WorldMapGameplayTerrainType.Water || t == (byte)WorldMapGameplayTerrainType.Cliffs || t == (byte)WorldMapGameplayTerrainType.Void)
                {
                    if (wet++ == 0)
                        first = cell;
                }
                if (!string.IsNullOrEmpty(b.Role) && !roles.Add(b.Role))
                    problems.Add(new AuthoredWorldMapValidation.Problem { Text = name + ": два здания «" + RoleTitle(b.Role) + "».", Column = cell.Column, Row = cell.Row });
            }
            if (wet > 0)
                problems.Add(new AuthoredWorldMapValidation.Problem { Text = name + $": зданий на воде или скалах — {wet}.", Column = first.Column, Row = first.Row });
            if (village.Buildings.Count == 0)
                problems.Add(new AuthoredWorldMapValidation.Problem { Text = name + ": планировка вручную, но зданий нет.", Column = village.Column, Row = village.Row });
        }
    }
}
