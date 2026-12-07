using System.Collections.Generic;
using NUnit.Framework;

// 12Ф-5 «Места, детали и рисунки»: место Базы карты встаёт там, где его
// поставил автор; своё место — точка игры; детали и рисунки — в карте
// партии; раскидка, тропы к местам, проверка.
public sealed class AuthoredWorldMapPlacesTests
{
    private static AuthoredPoint At(AuthoredWorldMapData data, int column, int row)
    {
        data.Grid.CellCenter(new WorldMapHexCell(column, row), out double x, out double y);
        return new AuthoredPoint(x, y);
    }

    private static List<WorldMapLocationTemplateData> Templates() => new List<WorldMapLocationTemplateData>
    {
        new WorldMapLocationTemplateData { Id = "mine", Name = "Старая шахта", Threat = "средняя", ExplorationHours = 2, InitiallyDiscovered = true, InitiallyVisibleOnMap = true },
        new WorldMapLocationTemplateData { Id = "ruins", Name = "Руины", Threat = "низкая", ExplorationHours = 1, InitiallyDiscovered = true, InitiallyVisibleOnMap = true }
    };

    [Test]
    public void BaseLocation_StandsWhereAuthorPutIt_OthersAreLeftOut()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 30);
        AuthoredPoint mineAt = At(data, 40, 8);
        data.Places.Add(new AuthoredPlace { At = mineAt, LocationId = "mine" });

        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 11);
        Assert.AreEqual(1, map.Landmarks.Count);
        Assert.IsTrue(map.SpawnSlots.Exists(s => s.Tags.Contains("place:mine")));

        GameState state = new CampaignSetup { WorldSeed = 11, MapHexesAcross = map.HexesAcross }.CreateCampaign(Templates(), null, map);
        LocationData mine = state.FindLocation("mine");
        Assert.IsNotNull(mine, "Шахта на карте.");
        WorldMapHexGrid g = map.CreateGrid();
        Assert.Less(g.DistanceHexes(mine.MapXPercent, mine.MapYPercent, g.PixelToPercentX(mineAt.X), g.PixelToPercentY(mineAt.Y)), 1.0,
            "Шахта — в точке автора.");
        Assert.AreEqual("mine", mine.PlaceKind);
        Assert.IsNull(state.FindLocation("ruins"), "Руины автор не ставил — их нет.");
    }

    [Test]
    public void CustomPlace_Feature_AndDecor_ReachTheCampaignMap()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 30);
        data.Places.Add(new AuthoredPlace { At = At(data, 10, 6), Name = "Сгоревшая мельница", Description = "Чёрные венцы сруба.", Threat = "низкая", ExplorationHours = 1.5, Hidden = true });
        data.Features.Add(new AuthoredFeature { At = At(data, 12, 20), RuleId = "cemetery", Name = "Кладбище", Visual = "Grave_Marker_A*5" });
        data.Decor.Add(new AuthoredDecor { At = At(data, 30, 20), Visual = "Map05_Rock_Angular_B" });

        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 3);
        Assert.AreEqual(1, map.Features.Count);
        Assert.AreEqual("Кладбище", map.Features[0].Name);
        Assert.AreEqual(1, map.Decor.Count);
        Assert.AreEqual(AuthoredWorldMapPlaces.DecorKind, map.Decor[0].Kind);

        GameState state = new CampaignSetup { WorldSeed = 3, MapHexesAcross = map.HexesAcross }.CreateCampaign(generatedMap: map);
        LocationData mill = state.Locations.Find(l => l.Name == "Сгоревшая мельница");
        Assert.IsNotNull(mill, "Своё место — точка игры.");
        Assert.AreEqual(1.5, mill.ExplorationHours, 1e-6);

        GeneratedWorldMap loaded = UnityEngine.JsonUtility.FromJson<GeneratedWorldMap>(UnityEngine.JsonUtility.ToJson(map));
        Assert.AreEqual("Map05_Rock_Angular_B", loaded.Decor[0].Visual, "Рисунки переживают сохранение.");
    }

    [Test]
    public void Scatter_RespectsSpacingAndWater_EraseRemoves()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredPoint c = At(data, 20, 14);
        foreach ((int index, float _) in AuthoredWorldMapEditing.CellsInBrush(data, c.X + data.Grid.HexWidth * 2, c.Y, 1.5f, 0f))
            data.Terrain[index] = (byte)WorldMapGameplayTerrainType.Water;
        AuthoredWorldMapLayout layout = AuthoredWorldMapLayout.Compute(data);
        int added = AuthoredWorldMapPlaces.Scatter(data, layout, new[] { "Bush_01", "Boulder_01" }, c.X, c.Y, 4f, 20, 0.6f, new System.Random(1));
        Assert.Greater(added, 5);
        double spacing = 0.6 * data.Grid.HexWidth;
        for (int i = 0; i < data.Decor.Count; i++)
        {
            AuthoredPoint p = data.Decor[i].At;
            Assert.AreNotEqual((byte)WorldMapGameplayTerrainType.Water, layout.Terrain[data.Grid.IndexOf(data.Grid.CellAtPixel(p.X, p.Y))]);
            for (int j = i + 1; j < data.Decor.Count; j++)
                Assert.GreaterOrEqual(AuthoredWorldMapLines.Dist(p.X, p.Y, data.Decor[j].At.X, data.Decor[j].At.Y), spacing - 1e-3);
        }
        Assert.AreEqual(added, AuthoredWorldMapPlaces.EraseDecor(data, c.X, c.Y, 6f));
    }

    [Test]
    public void TrailsToPlaces_ConnectsPlaceToRoad()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 30);
        AuthoredWorldMapRoads.ConnectVillages(data, 0f, 0, false, 0.3f);
        data.Places.Add(new AuthoredPlace { At = At(data, 5, 4), Name = "Яма" });
        WorldMapMovementRules rules = new WorldMapMovementRules();
        Assert.IsTrue(AuthoredWorldMapValidation.Check(data, rules).Exists(p => p.Text.Contains("тропа")));

        Assert.AreEqual(1, AuthoredWorldMapPlaces.TrailsToPlaces(data));
        Assert.IsTrue(data.Roads[data.Roads.Count - 1].Trail);
        Assert.IsFalse(AuthoredWorldMapValidation.Check(data, rules).Exists(p => p.Text.Contains("тропа")));
        Assert.AreEqual(0, AuthoredWorldMapPlaces.TrailsToPlaces(data), "Повторно — ничего.");
    }

    [Test]
    public void Validation_PlaceInWater_RepeatedBaseLocationIsAllowed()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredPoint wet = At(data, 5, 5);
        data.Terrain[data.Grid.IndexOf(new WorldMapHexCell(5, 5))] = (byte)WorldMapGameplayTerrainType.Water;
        data.Places.Add(new AuthoredPlace { At = wet, Name = "Мокрое" });
        data.Places.Add(new AuthoredPlace { At = At(data, 30, 10), LocationId = "mine" });
        data.Places.Add(new AuthoredPlace { At = At(data, 32, 20), LocationId = "mine" });
        List<AuthoredWorldMapValidation.Problem> problems = AuthoredWorldMapValidation.Check(data, new WorldMapMovementRules());
        Assert.IsTrue(problems.Exists(p => p.IsError && p.Text.Contains("Мокрое")));
        // 07.12.2026: повтор места Базы карты — отдельные места, не ошибка.
        Assert.IsFalse(problems.Exists(p => p.IsError && p.Text.StartsWith("mine")));
    }

    [Test]
    public void Resize_MovesPlaces()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(30, 20);
        data.Places.Add(new AuthoredPlace { At = At(data, 5, 5) });
        data.Decor.Add(new AuthoredDecor { At = At(data, 6, 6), Visual = "x" });
        AuthoredWorldMapEditing.Resize(data, 3, 0, 2, 0);
        Assert.AreEqual(At(data, 8, 7).X, data.Places[0].At.X, 0.01f);
        Assert.AreEqual(At(data, 9, 8).Y, data.Decor[0].At.Y, 0.01f);
    }
}
