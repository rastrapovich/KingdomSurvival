using NUnit.Framework;

// v1.78: местность «Пустота» — непроходима, вне дорог; «свежий скол» хранится;
// река, доведённая до пустоты, падает водопадом, недоведённая — предупреждение.
public sealed class AuthoredWorldMapVoidTests
{
    private static AuthoredWorldMapData Map(int columns = 40, int rows = 30)
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(columns, rows);
        data.Villages.Clear();
        return data;
    }

    private static AuthoredPoint At(AuthoredWorldMapData data, int column, int row)
    {
        data.Grid.CellCenter(new WorldMapHexCell(column, row), out double x, out double y);
        return new AuthoredPoint(x, y);
    }

    private static void PaintVoid(AuthoredWorldMapData data, int c0, int c1, int r0, int r1)
    {
        WorldMapHexGrid g = data.Grid;
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
                data.Terrain[g.IndexOf(new WorldMapHexCell(c, r))] = (byte)WorldMapGameplayTerrainType.Void;
    }

    [Test]
    public void Void_IsNeverTraversable_EvenIfRuleSaysSo()
    {
        WorldMapMovementRules rules = WorldMapMovementRules.CreateDefault();
        Assert.IsFalse(rules.IsTraversable(WorldMapGameplayTerrainType.Void));
        rules.Terrain.RemoveAll(r => r != null && r.Terrain == WorldMapGameplayTerrainType.Void);
        rules.Terrain.Insert(0, new WorldMapTerrainRule { Terrain = WorldMapGameplayTerrainType.Void, Traversable = true });
        Assert.IsFalse(rules.IsTraversable(WorldMapGameplayTerrainType.Void), "Пустота непроходима при любом правиле.");
        Assert.AreEqual("Пустота", WorldMapTerrainLabels.Name(WorldMapGameplayTerrainType.Void));
    }

    [Test]
    public void FreshEdge_SurvivesCommitAndReachesBuiltMap()
    {
        AuthoredWorldMapData data = Map();
        PaintVoid(data, 18, 22, 12, 16);
        AuthoredPoint p = At(data, 17, 14);
        AuthoredWorldMapEditing.PaintFreshEdge(data, p.X, p.Y, 1f, true);
        data.Commit();
        Assert.IsFalse(string.IsNullOrEmpty(data.FreshEdgeCells), "Скол записан в данные.");

        AuthoredWorldMapData copy = UnityEngine.JsonUtility.FromJson<AuthoredWorldMapData>(UnityEngine.JsonUtility.ToJson(data));
        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(copy, 5);
        Assert.Greater(map.FreshEdgeCells.Count, 0, "Скол доходит до карты партии.");
        int index = copy.Grid.IndexOf(new WorldMapHexCell(17, 14));
        Assert.Contains(index, map.FreshEdgeCells);

        AuthoredWorldMapEditing.PaintFreshEdge(copy, p.X, p.Y, 3f, false);
        copy.Commit();
        Assert.AreEqual(0, AuthoredWorldMapBuilder.Build(copy, 5).FreshEdgeCells.Count, "Ластик снимает скол.");
    }

    [Test]
    public void River_IntoVoid_FallsAndStops_NearVoid_Warns()
    {
        AuthoredWorldMapData data = Map();
        PaintVoid(data, 16, 24, 18, 24);
        AuthoredRiver into = new AuthoredRiver { StartWidth = 1f, EndWidth = 1f };
        into.Points.Add(At(data, 20, 2));
        into.Points.Add(At(data, 20, 22));
        data.Rivers.Add(into);
        AuthoredRiver near = new AuthoredRiver { StartWidth = 1f, EndWidth = 1f };
        near.Points.Add(At(data, 6, 2));
        near.Points.Add(At(data, 14, 20));
        data.Rivers.Add(near);
        data.Commit();

        AuthoredWorldMapLayout layout = AuthoredWorldMapLayout.Compute(data);
        Assert.IsTrue(layout.Rivers[0].ReachesVoid, "Река до пустоты — водопад.");
        foreach (int cell in layout.Rivers[0].Cells)
            Assert.AreNotEqual((byte)WorldMapGameplayTerrainType.Void, layout.Terrain[cell], "Русло не прорезает пустоту.");
        Assert.IsFalse(layout.Rivers[1].ReachesVoid);
        Assert.IsTrue(layout.Problems.Exists(pr => pr.Text.Contains("пустот")), "Предупреждение об устье у пустоты.");

        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 5);
        Assert.IsTrue(map.Rivers.Exists(r => r.FallsIntoVoid));
    }
}
