using NUnit.Framework;

// 12Ф-7 «Проверка»: время пути от лагеря по правилам местности игры,
// предупреждения о далёком месте, пустой зоне и рисунках за краем.
public sealed class AuthoredWorldMapTravelTests
{
    private static AuthoredPoint At(AuthoredWorldMapData data, int column, int row)
    {
        data.Grid.CellCenter(new WorldMapHexCell(column, row), out double x, out double y);
        return new AuthoredPoint(x, y);
    }

    private static int Cell(AuthoredWorldMapData data, int column, int row) => data.Grid.IndexOf(new WorldMapHexCell(column, row));

    [Test]
    public void Hours_GrowWithDistance_ForestIsSlower_WaterBlocks()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 20);
        data.Villages.Clear();
        data.StartColumn = 5;
        data.StartRow = 10;
        WorldMapMovementRules rules = new WorldMapMovementRules();

        double[] open = AuthoredWorldMapTravel.HoursFromStart(data, AuthoredWorldMapLayout.Compute(data), rules);
        Assert.AreEqual(0.0, open[Cell(data, 5, 10)]);
        Assert.Greater(open[Cell(data, 25, 10)], open[Cell(data, 15, 10)]);

        for (int c = 6; c < 40; c++)
            data.Terrain[Cell(data, c, 10)] = (byte)WorldMapGameplayTerrainType.Forest;
        for (int r = 0; r < 20; r++)
            if (r != 10)
                data.Terrain[Cell(data, 20, r)] = (byte)WorldMapGameplayTerrainType.Water;
        double[] mixed = AuthoredWorldMapTravel.HoursFromStart(data, AuthoredWorldMapLayout.Compute(data), rules);
        Assert.Greater(mixed[Cell(data, 15, 10)], open[Cell(data, 15, 10)], "Лес медленнее.");
        Assert.IsFalse(double.IsInfinity(mixed[Cell(data, 30, 10)]), "Через просвет в воде дойти можно.");

        data.Terrain[Cell(data, 20, 10)] = (byte)WorldMapGameplayTerrainType.Water;
        double[] cut = AuthoredWorldMapTravel.HoursFromStart(data, AuthoredWorldMapLayout.Compute(data), rules);
        Assert.IsTrue(double.IsInfinity(cut[Cell(data, 30, 10)]), "За сплошной водой — не дойти.");
    }

    [Test]
    public void FarPlace_EmptyZone_AndDecorOutside_AreWarned()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(60, 20);
        data.Villages.Clear();
        data.StartColumn = 2;
        data.StartRow = 10;
        data.FarPlaceHours = 12f; // правила по умолчанию: клетка — 4 ч
        data.Places.Add(new AuthoredPlace { At = At(data, 58, 10), Name = "Дальняя яма" });
        data.Places.Add(new AuthoredPlace { At = At(data, 3, 10), Name = "Ближняя яма" });
        AuthoredWorldMapZones.Add(data, GeneratedMapDistrict.Waterside);
        data.Decor.Add(new AuthoredDecor { At = new AuthoredPoint(-50, -50), Visual = "x" });

        var problems = AuthoredWorldMapValidation.Check(data, new WorldMapMovementRules());
        Assert.IsTrue(problems.Exists(p => p.Text.Contains("Дальняя яма") && p.Text.Contains("ч пути")));
        Assert.IsFalse(problems.Exists(p => p.Text.Contains("Ближняя яма") && p.Text.Contains("ч пути")));
        Assert.IsTrue(problems.Exists(p => p.Text.Contains("нет ни одной клетки")));
        Assert.IsTrue(problems.Exists(p => p.Text.Contains("за краем карты")));

        // Деревня рядом с дальним местом — уже не далеко.
        data.Villages.Add(new AuthoredVillage { Column = 57, Row = 10 });
        problems = AuthoredWorldMapValidation.Check(data, new WorldMapMovementRules());
        Assert.IsFalse(problems.Exists(p => p.Text.Contains("Дальняя яма") && p.Text.Contains("ч пути")));
    }
}
