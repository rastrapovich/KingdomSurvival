using NUnit.Framework;

// 12Ф-8: что изменилось между сборками карты — для заплатки схемы поверх
// рисунка и частичной перекраски MapLab.
public sealed class AuthoredWorldMapDiffTests
{
    private static int Cell(AuthoredWorldMapData data, int column, int row) => data.Grid.IndexOf(new WorldMapHexCell(column, row));

    [Test]
    public void HeightEdit_MarksOnlyNearbyCells_AndAreaAroundThem()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        GeneratedWorldMap before = AuthoredWorldMapBuilder.Build(data, 1);
        data.Heights[Cell(data, 20, 14)] = 0.5f;
        data.Commit();
        AuthoredWorldMapDiff.Result diff = AuthoredWorldMapDiff.Compare(before, AuthoredWorldMapBuilder.Build(data, 1), 2f);
        Assert.IsFalse(diff.Incomparable);
        Assert.AreEqual(1, diff.Count);
        Assert.IsTrue(diff.Changed[Cell(data, 20, 14)]);
        Assert.Less(diff.XMax - diff.XMin, 20f, "Охват — участок, не вся карта.");
        Assert.IsFalse(AuthoredWorldMapDiff.Compare(before, before).Any, "Без правок — изменений нет.");
    }

    [Test]
    public void VillageMove_AndZoneForest_AreChanges_ResizeIsIncomparable()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        AuthoredZone zone = AuthoredWorldMapZones.Add(data, GeneratedMapDistrict.DeepForest);
        data.ZoneMap[Cell(data, 5, 5)] = 1;
        data.Commit();
        GeneratedWorldMap before = AuthoredWorldMapBuilder.Build(data, 1);

        data.Villages[0].Column += 3;
        AuthoredWorldMapDiff.Result moved = AuthoredWorldMapDiff.Compare(before, AuthoredWorldMapBuilder.Build(data, 1));
        Assert.AreEqual(2, moved.Count, "Старая и новая клетка деревни.");

        data.Villages[0].Column -= 3;
        zone.ForestDensity = 0.3f;
        AuthoredWorldMapDiff.Result forest = AuthoredWorldMapDiff.Compare(before, AuthoredWorldMapBuilder.Build(data, 1));
        Assert.IsTrue(forest.Changed[Cell(data, 5, 5)], "Лес зоны настроен иначе — клетки зоны изменились.");

        AuthoredWorldMapEditing.Resize(data, 2, 0, 0, 0);
        Assert.IsTrue(AuthoredWorldMapDiff.Compare(before, AuthoredWorldMapBuilder.Build(data, 1)).Incomparable);
    }
}
