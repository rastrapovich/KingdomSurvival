using NUnit.Framework;

// 12Ф-4 «Зоны и поселения»: зоны автора (кисть, заливка, ластик, удаление,
// размер), районы карты партии, покров леса с опушкой, профиль деревни.
public sealed class AuthoredWorldMapZonesTests
{
    private static AuthoredPoint At(AuthoredWorldMapData data, int column, int row)
    {
        data.Grid.CellCenter(new WorldMapHexCell(column, row), out double x, out double y);
        return new AuthoredPoint(x, y);
    }

    private static int Cell(AuthoredWorldMapData data, int column, int row) =>
        data.Grid.IndexOf(new WorldMapHexCell(column, row));

    [TearDown]
    public void ResetCatalog() => SettlementCatalog.Reset();

    [Test]
    public void ForestZone_PaintsZoneAndForest_EraseAndFillWork()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredWorldMapZones.Add(data, GeneratedMapDistrict.DeepForest);
        AuthoredPoint p = At(data, 10, 10);
        AuthoredWorldMapZones.Paint(data, 0, p.X, p.Y, 3f, true);
        Assert.AreEqual(1, data.ZoneMap[Cell(data, 10, 10)]);
        Assert.AreEqual(WorldMapGameplayTerrainType.Forest, data.TerrainAt(Cell(data, 10, 10)));

        AuthoredWorldMapZones.Paint(data, -1, p.X, p.Y, 1f, true);
        Assert.AreEqual(0, data.ZoneMap[Cell(data, 10, 10)], "Ластик снимает зону.");
        Assert.AreEqual(WorldMapGameplayTerrainType.Forest, data.TerrainAt(Cell(data, 10, 10)), "Лес остаётся.");

        // Заливка: весь связный лес — зона одним кликом.
        AuthoredWorldMapZones.Add(data, GeneratedMapDistrict.ForestEdge);
        int filled = AuthoredWorldMapZones.Fill(data, 1, Cell(data, 10, 10));
        Assert.Greater(filled, 15);
        Assert.AreEqual(2, data.ZoneMap[Cell(data, 12, 10)]);
        Assert.AreEqual(0, data.ZoneMap[Cell(data, 30, 20)], "Открытая земля не залита.");

        AuthoredWorldMapZones.Delete(data, 0);
        Assert.AreEqual(1, data.ZoneMap[Cell(data, 12, 10)], "Номера следующих зон сдвинулись.");
        Assert.AreEqual(1, data.Zones.Count);
    }

    [Test]
    public void Zones_SurviveCommitAndResize()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(30, 20);
        AuthoredWorldMapZones.Add(data, GeneratedMapDistrict.Waterside);
        data.ZoneMap[Cell(data, 5, 6)] = 1;
        data.Commit();
        data.Invalidate();
        Assert.AreEqual(1, data.ZoneMap[Cell(data, 5, 6)]);
        AuthoredWorldMapEditing.Resize(data, 3, 0, 2, 0);
        Assert.AreEqual(1, data.ZoneMap[Cell(data, 8, 8)]);
    }

    [Test]
    public void Build_GivesDistricts_WithPoolAndForest_AndDistrictAt()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredZone zone = AuthoredWorldMapZones.Add(data, GeneratedMapDistrict.DeepForest);
        zone.Name = "Чёрная пуща";
        zone.EncounterPoolId = "FOREST_POOL";
        zone.ForestDensity = 0.6f;
        AuthoredPoint p = At(data, 10, 10);
        AuthoredWorldMapZones.Paint(data, 0, p.X, p.Y, 3f, true);
        data.Commit();

        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 2);
        Assert.AreEqual(1, map.Districts.Count);
        GeneratedMapDistrict d = map.Districts[0];
        Assert.IsTrue(d.Authored);
        Assert.AreEqual("Чёрная пуща", d.Name);
        Assert.AreEqual("FOREST_POOL", d.EncounterPoolId);
        Assert.Greater(d.CellCount, 15);

        WorldMapHexGrid g = map.CreateGrid();
        Assert.AreSame(d, map.DistrictAt(g.PixelToPercentX(p.X), g.PixelToPercentY(p.Y)));
        AuthoredPoint far = At(data, 35, 25);
        Assert.IsNull(map.DistrictAt(g.PixelToPercentX(far.X), g.PixelToPercentY(far.Y)));

        GeneratedWorldMap loaded = UnityEngine.JsonUtility.FromJson<GeneratedWorldMap>(UnityEngine.JsonUtility.ToJson(map));
        Assert.AreEqual("FOREST_POOL", loaded.DistrictAt(g.PixelToPercentX(p.X), g.PixelToPercentY(p.Y)).EncounterPoolId, "Зона переживает сохранение.");
    }

    [Test]
    public void ForestCover_ThinsAtEdge_AndByDensity()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredZone zone = AuthoredWorldMapZones.Add(data, GeneratedMapDistrict.DeepForest);
        zone.ForestEdgeHexes = 3f;
        zone.Clearings = 0f;
        AuthoredPoint p = At(data, 20, 14);
        AuthoredWorldMapZones.Paint(data, 0, p.X, p.Y, 6f, true);
        data.Commit();

        float[] cover = AuthoredWorldMapZones.ForestCover(AuthoredWorldMapBuilder.Build(data, 2));
        float middle = cover[Cell(data, 20, 14)];
        float edge = cover[Cell(data, 26, 14)];
        Assert.AreEqual(1f, middle, 0.01f, "В глубине — сплошной лес.");
        Assert.Less(edge, 0.75f, "У края — редеет.");
        Assert.AreEqual(0f, cover[Cell(data, 35, 25)], "Вне леса — нет.");

        zone.ForestDensity = 0f;
        float sparse = AuthoredWorldMapZones.ForestCover(AuthoredWorldMapBuilder.Build(data, 2))[Cell(data, 20, 14)];
        Assert.AreEqual(0.5f, sparse, 0.01f, "Редколесье.");
    }

    [Test]
    public void VillageProfile_ChosenByAuthor_IsUsedInCampaign()
    {
        SettlementCatalog.Current = new SettlementCatalogData(new[]
        {
            new SettlementProfileDefinition { Id = "common", Name = "Обычная", AllowGenerated = true, GenerationWeight = 10, GuaranteeInGenerated = true },
            new SettlementProfileDefinition { Id = "rare", Name = "Редкая", AllowGenerated = false, GenerationWeight = 0 }
        });
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 30);
        data.Villages[0].ProfileId = "rare";
        data.Villages[0].Family = GeneratedMapSite.FamilyCraft;

        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 6);
        Assert.AreEqual(GeneratedMapSite.FamilyCraft, map.Villages[1].Family);
        GameState state = new CampaignSetup { WorldSeed = 6, MapHexesAcross = map.HexesAcross }.CreateCampaign(generatedMap: map);
        Assert.IsTrue(state.Settlements.Instances.Exists(i => i.ProfileId == "rare"), "Профиль автора, хотя по весам он не выпадает.");
        Assert.IsTrue(state.Settlements.Instances.Exists(i => i.ProfileId == "common"), "Вторая деревня — по весам.");
    }
}
