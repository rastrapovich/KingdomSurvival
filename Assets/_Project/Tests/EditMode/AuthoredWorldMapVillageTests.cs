using System.Collections.Generic;
using NUnit.Framework;

// Редактор карты: ручная планировка деревни — здания автора, шаблон,
// перемещение вместе с деревней, сборка и проверка.
public sealed class AuthoredWorldMapVillageTests
{
    [Test]
    public void Template_PutsWellAndHouses_WithServicesFirst()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredVillage village = data.Villages[0];
        village.Size = 2;
        AuthoredWorldMapVillage.FillTemplate(data, village, new List<string> { "tavern", "merchant" });
        Assert.IsTrue(village.Buildings.Exists(b => b.Kind == AuthoredBuilding.Well));
        Assert.AreEqual(1, village.Buildings.FindAll(b => b.Role == "tavern").Count);
        Assert.AreEqual(1, village.Buildings.FindAll(b => b.Role == "merchant").Count);
        Assert.GreaterOrEqual(village.Buildings.FindAll(b => b.Kind == AuthoredBuilding.House).Count, 7);
    }

    // 12Х (канон v1.76): деревня — один рисунок-пропс. Выбор автора доходит
    // до карты партии и переживает сохранение.
    [Test]
    public void VillageProp_ReachesCampaignMap()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        data.Villages[0].Prop = "Village_Trade_B";
        AuthoredWorldMapData copy = UnityEngine.JsonUtility.FromJson<AuthoredWorldMapData>(UnityEngine.JsonUtility.ToJson(data));
        Assert.AreEqual("Village_Trade_B", copy.Villages[0].Prop, "Выбор переживает сохранение карты.");
        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 1);
        Assert.AreEqual("Village_Trade_B", map.Villages[1].Visual);
        Assert.AreEqual(string.Empty, map.Villages[2].Visual, "Без выбора — пусто (рисунок по профилю).");
    }

    // [АРХИВ 05.12.2026] Старая ручная планировка: здания в данных автора
    // сохраняются и двигаются с деревней, но в карту партии не попадают.
    [Test]
    public void ManualVillage_StaysInAuthorData_ButNotInCampaignMap()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredVillage village = data.Villages[0];
        village.ManualLayout = true;
        WorldMapHexGrid g = data.Grid;
        g.CellCenter(new WorldMapHexCell(village.Column, village.Row), out double x, out double y);
        village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x + 10, y), Role = "tavern", View = 0 });
        village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x - 10, y), Kind = AuthoredBuilding.Barn });

        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 1);
        GeneratedMapSite site = map.Villages[1];
        Assert.IsFalse(site.ManualLayout, "12Х: деревня в карте партии — без планировки.");
        Assert.AreEqual(0, site.Buildings.Count);

        int fromColumn = village.Column, fromRow = village.Row;
        village.Column += 2;
        AuthoredWorldMapVillage.MoveBuildings(data, village, fromColumn, fromRow);
        Assert.AreEqual((float)(x + 10 + 2 * g.HexWidth), village.Buildings[0].At.X, 0.01f, "Здания — вместе с деревней.");

        float before = village.Buildings[0].At.X;
        AuthoredWorldMapEditing.Resize(data, 3, 0, 0, 0);
        Assert.AreEqual(before + (float)(3 * g.HexWidth), village.Buildings[0].At.X, 0.01f, "И при изменении размера карты.");
    }

    [Test]
    public void Check_WarnsAboutWetBuildings_AndDuplicateService()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredVillage village = data.Villages[0];
        village.ManualLayout = true;
        WorldMapHexGrid g = data.Grid;
        g.CellCenter(new WorldMapHexCell(3, 3), out double wx, out double wy);
        data.Terrain[g.IndexOf(new WorldMapHexCell(3, 3))] = (byte)WorldMapGameplayTerrainType.Water;
        village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(wx, wy) });
        village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(wx + 200, wy + 200), Role = "tavern" });
        village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(wx + 260, wy + 200), Role = "tavern" });
        List<AuthoredWorldMapValidation.Problem> problems = AuthoredWorldMapValidation.Check(data, new WorldMapMovementRules());
        Assert.IsTrue(problems.Exists(p => p.Text.Contains("на воде")));
        Assert.IsTrue(problems.Exists(p => p.Text.Contains("два здания")));
    }
}
