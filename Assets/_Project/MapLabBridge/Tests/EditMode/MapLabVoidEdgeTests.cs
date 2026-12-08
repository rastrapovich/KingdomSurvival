using System.Collections.Generic;
using KingdomSurvival.MapLab;
using NUnit.Framework;
using UnityEngine;

namespace KingdomSurvival.MapLabBridge.Tests
{
    // v1.78: край над бездной — пустота автора и края карты доходят до MapLab,
    // рельеф там проваливается, срез замкнут, река падает водопадом.
    public sealed class MapLabVoidEdgeTests
    {
        private static AuthoredPoint At(AuthoredWorldMapData data, int column, int row)
        {
            data.Grid.CellCenter(new WorldMapHexCell(column, row), out double x, out double y);
            return new AuthoredPoint(x, y);
        }

        [Test]
        public void AuthoredVoid_CutsRelief_BuildsEdgeAndWaterfall()
        {
            AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
            data.Villages.Clear();
            WorldMapHexGrid g = data.Grid;
            for (int r = 12; r <= 19; r++)
                for (int c = 22; c <= 30; c++)
                    data.Terrain[g.IndexOf(new WorldMapHexCell(c, r))] = (byte)WorldMapGameplayTerrainType.Void;
            AuthoredRiver river = new AuthoredRiver { StartWidth = 1f, EndWidth = 1f };
            river.Points.Add(At(data, 8, 6));
            river.Points.Add(At(data, 18, 14));
            river.Points.Add(At(data, 25, 15));
            data.Rivers.Add(river);
            data.Commit();

            GeneratedWorldMap plan = AuthoredWorldMapBuilder.Build(data, 5);
            Assert.IsTrue(plan.Rivers.Exists(l => l.FallsIntoVoid), "Река автора доведена до пустоты.");
            MapLabSettings s = ScriptableObject.CreateInstance<MapLabSettings>();
            try
            {
                MapLabSettings.ApplyPresetDefaults(s, MapLabPresetKind.RiverValley);
                s.General.Quality = MapLabQuality.Samples129;
                s.Stage03.Look = MapLabLook.Stage05;
                MapLabComposition c = MapLabRegionPlan.Apply(plan, s, false);
                Assert.IsTrue(c.VoidEdges, "Края карты всегда обрываются.");
                Assert.IsNotNull(c.PlanVoid);
                Assert.IsTrue(System.Array.Exists(c.PlanVoid, v => v > 0.5f), "Пустота автора в плане.");


                MapLabData d = MapLabGenerator.Generate(s, null);
                Assert.IsTrue(d.HasVoid, "Поле пустоты построено.");
                Assert.IsTrue(d.IsVoid(0.5f, 0.5f), "Угол данных — бездна.");
                Rect play = d.PlayRect;
                Vector2 hole = new Vector2(play.xMin + play.width * 26.5f / 40f, play.yMin + play.height * (1f - 15.5f / 30f));
                Vector2 land = new Vector2(play.xMin + play.width * 8f / 40f, play.yMin + play.height * (1f - 24f / 30f));
                Assert.IsFalse(d.IsVoid(land.x, land.y), "Суша не провалилась.");
                Assert.Less(d.SampleHeight(hole.x, hole.y), d.VoidLand, "Рельеф в проломе уходит вниз.");
                foreach (MapLabPlacement o in d.Objects)
                    Assert.IsFalse(d.IsVoid(o.Position.x, o.Position.z, 0.6f), "Объект висит над бездной.");

                List<List<Vector2>> loops = MapLabVoidEdge.Contours(d);
                Assert.GreaterOrEqual(loops.Count, 2, "Внешний край и пролом — два контура.");
                MapLabVoidEdge.Result edge = MapLabVoidEdge.Build(d, s, MapLabVoidEdge.KitOf());
                Assert.Greater(edge.Stats.Pieces, 0, "Стены среза построены.");
                Assert.Greater(edge.Stats.Falls, 0, "Водопад на устье.");
                foreach (MapLabCliffs06.MeshData m in edge.Walls.Values)
                    foreach (Vector3 p in m.Positions)
                        Assert.IsFalse(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z), "NaN в срезе.");
            }
            finally
            {
                Object.DestroyImmediate(s);
            }
        }
    }
}
