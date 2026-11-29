using KingdomSurvival.MapLab;
using NUnit.Framework;
using UnityEngine;

namespace KingdomSurvival.MapLabBridge.Tests
{
    // Редактор карты: деревня с ручной планировкой — MapLab ставит ровно
    // здания автора; здание с услугой получает свою роль и рисунок.
    public sealed class MapLabManualVillageTests
    {
        [Test]
        public void ManualVillage_PlacesAuthorBuildings_WithServiceRole()
        {
            AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
            data.Villages.RemoveAt(1);
            AuthoredVillage village = data.Villages[0];
            village.ManualLayout = true;
            WorldMapHexGrid g = data.Grid;
            g.CellCenter(new WorldMapHexCell(village.Column, village.Row), out double x, out double y);
            village.Buildings.Add(new AuthoredBuilding { Kind = AuthoredBuilding.Well, At = new AuthoredPoint(x, y) });
            village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x + 40, y), Role = "tavern" });
            village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x - 40, y), Variant = 1, View = 2 });
            village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x, y + 40), Kind = AuthoredBuilding.Barn });
            GeneratedWorldMap plan = AuthoredWorldMapBuilder.Build(data, 3);

            MapLabGameAssets assets = MapLabGameAssets.Load();
            Assert.IsNotNull(assets?.Profile, "Профиль рисунка игры.");
            MapLabSettings s = Object.Instantiate(assets.Profile);
            try
            {
                MapLabComposition c = MapLabRegionPlan.Apply(plan, s);
                MapLabComposition.Settlement st = c.Settlements.Find(x2 => x2.ManualLayout);
                Assert.IsNotNull(st, "Деревня автора — с ручной планировкой.");
                Assert.AreEqual(4, st.Buildings.Count);

                s.General.Quality = MapLabQuality.Samples257;
                if (s.Stage05.Art == null)
                    s.Stage05.Art = UnityEditor.AssetDatabase.LoadAssetAtPath<MapLabArtSet>("Assets/_Project/Art/MapLabStage05/MapLabArtSet_Stage05.asset");
                MapLabData d = MapLabGenerator.Generate(s, null);
                int houses = 0, barns = 0, taverns = 0;
                foreach (MapLabPlacement o in d.Objects)
                {
                    if (o.Kind == MapLabObjectKind.House) houses++;
                    if (o.Kind == MapLabObjectKind.Barn) barns++;
                    if (o.Role == "tavern" && o.SettlementId == st.Id) taverns++;
                }
                Assert.AreEqual(2, houses, "Ровно избы автора (без случайных дворов).");
                Assert.AreEqual(1, barns);
                Assert.AreEqual(1, taverns, "Корчма — с ролью и деревней.");
            }
            finally
            {
                Object.DestroyImmediate(s);
            }
        }

        [Test]
        public void ManualVillage_UsesArtChosenFromAssetBase()
        {
            AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
            data.Villages.RemoveAt(1);
            AuthoredVillage village = data.Villages[0];
            village.ManualLayout = true;
            WorldMapHexGrid g = data.Grid;
            g.CellCenter(new WorldMapHexCell(village.Column, village.Row), out double x, out double y);
            // Тёсовая изба сзади слева, баня набора мест (без услуги), амбар
            // спереди слева, корчма на рисунке обычной избы.
            village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x + 40, y), Art = "Map05_House_Shingle_A_BackLeft" });
            village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x - 40, y), Art = "Bathhouse_A_FrontRight" });
            village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x, y + 40), Kind = AuthoredBuilding.Barn, Art = "Map05_Barn_A_FrontLeft" });
            village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x, y - 40), Role = "tavern", Art = "Map05_House_Thatch_A_BackRight" });
            GeneratedWorldMap plan = AuthoredWorldMapBuilder.Build(data, 3);
            Assert.AreEqual("Bathhouse_A_FrontRight", plan.Villages[1].Buildings[1].Art, "Рисунок — в карте партии.");

            MapLabGameAssets assets = MapLabGameAssets.Load();
            MapLabSettings s = Object.Instantiate(assets.Profile);
            try
            {
                MapLabComposition c = MapLabRegionPlan.Apply(plan, s);
                MapLabComposition.Settlement st = c.Settlements.Find(x2 => x2.ManualLayout);
                s.General.Quality = MapLabQuality.Samples257;
                if (s.Stage05.Art == null)
                    s.Stage05.Art = UnityEditor.AssetDatabase.LoadAssetAtPath<MapLabArtSet>("Assets/_Project/Art/MapLabStage05/MapLabArtSet_Stage05.asset");
                MapLabData d = MapLabGenerator.Generate(s, null);
                bool shingleBackLeft = false, bath = false, barnFrontLeft = false, tavern = false;
                foreach (MapLabPlacement o in d.Objects)
                {
                    shingleBackLeft |= o.Kind == MapLabObjectKind.House && o.ArtGroup == "House_Shingle_A" && o.View == MapLabHouseViews.Index("BackLeft");
                    bath |= o.ArtId == "Bathhouse_A_FrontRight" && string.IsNullOrEmpty(o.Role);
                    barnFrontLeft |= o.Kind == MapLabObjectKind.Barn && o.View == MapLabHouseViews.Index("FrontLeft");
                    tavern |= o.Role == "tavern" && o.ArtGroup == "House_Thatch_A" && o.SettlementId == st.Id && string.IsNullOrEmpty(o.ArtId);
                }
                Assert.IsTrue(shingleBackLeft, "Изба — выбранная группа и ракурс.");
                Assert.IsTrue(bath, "Здание набора мест — своим рисунком, без услуги.");
                Assert.IsTrue(barnFrontLeft, "Амбар — выбранный ракурс.");
                Assert.IsTrue(tavern, "Услуга на избе обычного рисунка сохраняет роль.");

                // Рисунок — по выбранной группе, не по варианту.
                MapLabPlacement probe = new MapLabPlacement { Kind = MapLabObjectKind.House, Variant = 0, ArtGroup = "House_Shingle_A" };
                Assert.AreEqual("House_Shingle_A", MapLabArtBuilder.HouseGroup(s, probe));
            }
            finally
            {
                Object.DestroyImmediate(s);
            }
        }
    }
}
