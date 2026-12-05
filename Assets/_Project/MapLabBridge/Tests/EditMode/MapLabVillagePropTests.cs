using System.Linq;
using KingdomSurvival.MapLab;
using NUnit.Framework;
using UnityEngine;

namespace KingdomSurvival.MapLabBridge.Tests
{
    // 12Х (канон v1.76): деревня на карте — один рисунок-пропс (деталь места
    // своей деревни). MapLab не строит ни дворов, ни изб, ни зданий услуг; даже
    // старая ручная планировка в сборку не попадает. Пока заказанных рисунков
    // нет — временная замена из изб Stage05.
    public sealed class MapLabVillagePropTests
    {
        [Test]
        public void Village_IsOneProp_NoHousesEvenForOldManualLayout()
        {
            AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
            data.Villages.RemoveAt(1);
            AuthoredVillage village = data.Villages[0];
            // Старая карта с ручной планировкой: здания читаются, но не строятся.
            village.ManualLayout = true;
            WorldMapHexGrid g = data.Grid;
            g.CellCenter(new WorldMapHexCell(village.Column, village.Row), out double x, out double y);
            village.Buildings.Add(new AuthoredBuilding { At = new AuthoredPoint(x + 40, y), Role = "tavern" });
            GeneratedWorldMap plan = AuthoredWorldMapBuilder.Build(data, 3);
            GeneratedMapSite site = plan.Villages.First(v => !v.IsStart);
            Assert.IsFalse(site.ManualLayout, "Ручная планировка в карту партии не попадает.");
            Assert.IsEmpty(site.Buildings);

            MapLabGameAssets assets = MapLabGameAssets.Load();
            Assert.IsNotNull(assets?.Profile, "Профиль рисунка игры.");
            MapLabSettings s = Object.Instantiate(assets.Profile);
            try
            {
                MapLabComposition c = MapLabRegionPlan.Apply(plan, s);
                MapLabComposition.Settlement st = c.Settlements.Single();
                Assert.IsTrue(st.PropOnly, "Деревня — пропсом.");
                (Vector2 Position, string Visual, string Kind) prop = c.Features.Single(f => f.Kind == GeneratedMapSite.VillageKind);
                Assert.Less(Vector2.Distance(prop.Position, st.Center), 0.01f, "Пропс — в центре деревни.");
                StringAssert.EndsWith(MapLabRegionPlan.VillagePlaceholderVisual, prop.Visual, "Последний запасной рисунок — временная замена.");

                s.General.Quality = MapLabQuality.Samples257;
                if (s.Stage05.Art == null)
                    s.Stage05.Art = UnityEditor.AssetDatabase.LoadAssetAtPath<MapLabArtSet>("Assets/_Project/Art/MapLabStage05/MapLabArtSet_Stage05.asset");
                MapLabData d = MapLabGenerator.Generate(s, null);
                Assert.AreEqual(0, d.Objects.Count(o => o.Kind == MapLabObjectKind.House || o.Kind == MapLabObjectKind.Barn), "Изб и амбаров деревни нет.");
                Assert.AreEqual(0, d.ServiceBuildings.Count, "Зданий услуг на карте нет.");
            }
            finally
            {
                Object.DestroyImmediate(s);
            }
        }

        [Test]
        public void VillageVisual_ByProfileKindAndAuthorChoice()
        {
            GeneratedMapSite small = new GeneratedMapSite { Size = 1, Variant = 0 };
            Assert.AreEqual("Village_Road_A", MapLabRegionPlan.VillageVisual(small).Split('|')[0], "Без профиля — по размеру, вариант — по месту.");
            GeneratedMapSite big = new GeneratedMapSite { Size = 3, Variant = 4 };
            Assert.AreEqual("Village_Fort_B", MapLabRegionPlan.VillageVisual(big).Split('|')[0]);
            GeneratedMapSite chosen = new GeneratedMapSite { Visual = "Village_Trade_C" };
            Assert.AreEqual("Village_Trade_C|" + MapLabRegionPlan.VillagePlaceholderVisual, MapLabRegionPlan.VillageVisual(chosen), "Выбор автора — первым.");
        }

        // 05.12.2026: виды мест исследования — свой знак на карте; пока
        // заказанного пропса нет, работает готовый рисунок (последняя альтернатива).
        [Test]
        public void ExplorationPlaceKinds_HaveArtOnTheMapUntilTheirPropArrives()
        {
            foreach (string kind in new[] { "place-camp", "place-bivouac", "place-road", "place-toll", "place-ford", "place-swamp",
                         "place-empty-village", "place-fields", "place-crafts", "place-tower", "place-watchyard" })
            {
                string visual = MapLabRegionPlan.DefaultPlaceVisual(kind);
                StringAssert.StartsWith("Place_", visual, kind);
                string fallback = visual.Split('|').Last();
                Assert.IsNotNull(MapLabGameMap.ArtEntry(MapLabArtBuilder.FeatureParts(fallback)[0].Id), kind);
                Assert.IsTrue(MapLabGameMap.PlaceArt(kind, out Texture2D texture, out _, out _, out _), kind);
                Assert.IsNotNull(texture, kind);
            }
        }

        [Test]
        public void FeatureAlternative_TakesFirstWithArt()
        {
            MapLabArtSet set05 = UnityEditor.AssetDatabase.LoadAssetAtPath<MapLabArtSet>("Assets/_Project/Art/MapLabStage05/MapLabArtSet_Stage05.asset");
            Assert.IsNotNull(set05);
            string visual = "No_Such_Art_X|" + MapLabRegionPlan.VillagePlaceholderVisual;
            Assert.AreEqual(MapLabRegionPlan.VillagePlaceholderVisual, MapLabArtBuilder.ChooseFeatureAlternative(visual, null, set05, null));
            Assert.AreEqual("Grave_Marker_A*3", MapLabArtBuilder.ChooseFeatureAlternative("Grave_Marker_A*3", null, set05, null), "Без «|» — как есть.");
        }
    }
}
