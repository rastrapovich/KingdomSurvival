using NUnit.Framework;

// Бриф «Поверхности и окружение боевой арены», этап 4: тема дорожной арены
// берётся из известного контекста места; без признаков — подписанный обычный
// пресет, а не вымышленная география.
public sealed class RoadArenaThemeTests
{
    [Test]
    public void TerrainUnderParty_PicksMatchingTheme_WithSource()
    {
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.Forest, null, 1, out string forest), Is.EqualTo(RoadArenaTheme.ForestEdge));
        Assert.That(forest, Does.Contain("лес"));
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.Swamp, null, 1, out _), Is.EqualTo(RoadArenaTheme.BogGlade));
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.Hills, null, 1, out _), Is.EqualTo(RoadArenaTheme.RockySlope));
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.Water, null, 2, out _), Is.EqualTo(RoadArenaTheme.Ford));
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.Water, null, 3, out _), Is.EqualTo(RoadArenaTheme.FordBridge));
    }

    [Test]
    public void GenericTerrain_UsesGroupBiome_OrSignedDefault()
    {
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.Road, WorldPopulationBiome.Ruins, 1, out string ruins), Is.EqualTo(RoadArenaTheme.RuinedHillfort));
        Assert.That(ruins, Does.Contain("биотоп"));
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.Field, string.Empty, 1, out string plain), Is.EqualTo(RoadArenaTheme.DryGlade));
        Assert.That(plain, Does.Contain("обычный пресет"));
    }

    // 06.12.2026: открытая земля у леса — опушка; поле у леса остаётся поляной.
    [Test]
    public void OpenGroundNearForest_IsForestEdge_FieldStaysGlade()
    {
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.OpenGround, true, null, 1, out string edge), Is.EqualTo(RoadArenaTheme.ForestEdge));
        Assert.That(edge, Does.Contain("у леса"));
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.OpenGround, false, null, 1, out _), Is.EqualTo(RoadArenaTheme.DryGlade));
        Assert.That(RoadArenaTheme.For(WorldMapGameplayTerrainType.Field, true, null, 1, out _), Is.EqualTo(RoadArenaTheme.DryGlade));
    }

    [Test]
    public void TerrainLayer_HasNear_FindsForestWithinRadius()
    {
        WorldMapHexGrid grid = new WorldMapHexGrid(1000f, 1000f, 20);
        WorldMapTerrainLayer layer = new WorldMapTerrainLayer(grid);
        WorldMapHexCell center = new WorldMapHexCell(10, 10);
        WorldMapHexCell forest = center.Neighbor(0).Neighbor(0);
        layer.Set(forest, WorldMapGameplayTerrainType.Forest);
        grid.CellCenter(center, out double x, out double y);
        float xp = grid.PixelToPercentX(x), yp = grid.PixelToPercentY(y);
        Assert.That(layer.HasNear(xp, yp, WorldMapGameplayTerrainType.Forest, 2), Is.True);
        Assert.That(layer.HasNear(xp, yp, WorldMapGameplayTerrainType.Forest, 1), Is.False);
    }
}
