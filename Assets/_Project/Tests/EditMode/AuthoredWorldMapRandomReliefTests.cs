using NUnit.Framework;

// Редактор карты: случайный рельеф в области или на всей карте.
public sealed class AuthoredWorldMapRandomReliefTests
{
    private static int Cell(AuthoredWorldMapData data, int column, int row) => data.Grid.IndexOf(new WorldMapHexCell(column, row));

    [Test]
    public void WholeMap_GivesHillsAndLowlands_SameSeedSameResult()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        float[] source = (float[])data.Heights.Clone();
        AuthoredRandomRelief p = new AuthoredRandomRelief { Seed = 5, Height = 0.8f, ScaleHexes = 6f };
        int changed = AuthoredWorldMapRandomRelief.Apply(data, source, p, 0, 0, 0, 0, true);
        Assert.Greater(changed, data.CellCount / 2);
        float min = 1f, max = 0f;
        foreach (float h in data.Heights)
        {
            min = System.Math.Min(min, h);
            max = System.Math.Max(max, h);
        }
        Assert.Greater(max - min, 0.3f, "Есть и холмы, и низины.");
        float[] first = (float[])data.Heights.Clone();
        AuthoredWorldMapRandomRelief.Apply(data, source, p, 0, 0, 0, 0, true);
        Assert.AreEqual(first, data.Heights, "Тот же seed — тот же рельеф.");
        p.Seed = 6;
        AuthoredWorldMapRandomRelief.Apply(data, source, p, 0, 0, 0, 0, true);
        Assert.AreNotEqual(first, data.Heights, "Другой вариант — другой рельеф.");
    }

    [Test]
    public void Area_ChangesOnlyInside_WithSoftEdge()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        for (int i = 0; i < data.CellCount; i++)
            data.Heights[i] = 0.1f;
        float[] source = (float[])data.Heights.Clone();
        WorldMapHexGrid g = data.Grid;
        g.CellCenter(new WorldMapHexCell(10, 10), out double ax, out double ay);
        g.CellCenter(new WorldMapHexCell(30, 20), out double bx, out double by);
        AuthoredRandomRelief p = new AuthoredRandomRelief { Seed = 2, Height = 0.7f, Base = 0.3f, EdgeHexes = 3f, Mode = AuthoredRandomRelief.Blend.Raise };
        AuthoredWorldMapRandomRelief.Apply(data, source, p, ax, ay, bx - ax, by - ay, false);

        Assert.AreEqual(0.1f, data.HeightAt(Cell(data, 2, 2)), 1e-5f, "Вне области — без изменений.");
        Assert.AreEqual(0.1f, data.HeightAt(Cell(data, 38, 28)), 1e-5f);
        Assert.GreaterOrEqual(data.HeightAt(Cell(data, 20, 15)), 0.3f - 1e-4f, "Внутри — не ниже основания.");
        float edge = data.HeightAt(Cell(data, 10, 15)) - 0.1f;
        float middle = data.HeightAt(Cell(data, 20, 15)) - 0.1f;
        Assert.Less(edge, middle, "У края области — мягче, чем в середине.");
        foreach (float h in data.Heights)
            Assert.GreaterOrEqual(h, 0.1f - 1e-5f, "«Только поднять» не опускает.");
    }
}
