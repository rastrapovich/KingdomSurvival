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

        // Число связных кусков суши в поле пустоты (4-связность).
        private static int LandParts(MapLabData d)
        {
            int n = d.Resolution, parts = 0;
            bool[] seen = new bool[n * n];
            Stack<int> stack = new Stack<int>();
            for (int s = 0; s < n * n; s++)
            {
                if (seen[s] || d.Void[s] > 0.5f)
                    continue;
                parts++;
                seen[s] = true;
                stack.Push(s);
                while (stack.Count > 0)
                {
                    int i = stack.Pop(), x = i % n, z = i / n;
                    foreach (int j in new[] { x > 0 ? i - 1 : -1, x < n - 1 ? i + 1 : -1, z > 0 ? i - n : -1, z < n - 1 ? i + n : -1 })
                        if (j >= 0 && !seen[j] && d.Void[j] <= 0.5f)
                        {
                            seen[j] = true;
                            stack.Push(j);
                        }
                }
            }
            return parts;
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
                // Водопад — одна лента: проявляется на реке из полной прозрачности.
                Assert.AreEqual(0f, edge.Falls.Colors[0].a, 1e-4f, "Лента водопада начинается прозрачной на воде.");
                Assert.AreEqual(1, LandParts(d), "Мелких островков суши у среза нет.");
                // Срез вплотную к игровой области: крайние точки поля — суша.
                Vector2 rim = new Vector2(play.xMin + 1f, play.center.y);
                Assert.IsFalse(d.IsVoid(rim.x, rim.y), "Край игровой области — суша до самого среза.");

                // Пакет 07 (рисунки не в git: без них проверка пропускается).
                MapLabArtSet set = UnityEditor.AssetDatabase.LoadAssetAtPath<MapLabArtSet>(MapLabView.EdgeSetPath);
                MapLabVoidEdge.Kit kit = MapLabVoidEdge.KitOf(set);
                if (!kit.HasWalls)
                {
                    Assert.Pass("Пакет края 07 не подключён — проверка рисунков пропущена.");
                    return;
                }
                Assert.AreEqual(3, kit.Walls.Count, "Старые стены A–C.");
                Assert.AreEqual(2, kit.FreshWalls.Count, "Свежие стены A–B.");
                Assert.IsNotNull(kit.FallBody); Assert.IsNotNull(kit.FallLip); Assert.IsNotNull(kit.FallFoam); Assert.IsNotNull(kit.FallMist);
                Assert.IsNotNull(kit.RoadDebris, "Обломок C — у дороги.");
                Assert.IsNotNull(kit.Crack);
                Assert.AreEqual(3, kit.Roots.Count, "Корни A–C.");
                Assert.AreEqual(1, kit.FreshRoots.Count, "Корни D — у свежего скола.");
                MapLabVoidEdge.Result art = MapLabVoidEdge.Build(d, s, kit);
                Assert.Greater(art.Entries.Count, 0, "Стены — рисунки пакета.");
                foreach (string key in art.Walls.Keys)
                    Assert.IsFalse(key.StartsWith("~"), "Заглушка вместо рисунка: " + key);
                Assert.IsFalse(art.Decor.Exists(x => x.Entry == kit.FallFoam), "Статичной пены-карточки на водопаде нет.");
                foreach (MapLabVoidEdge.Decor x in art.Decor)
                    Assert.IsFalse(d.IsVoid(x.Position.x, x.Position.z, 0.45f), "Спрайт над бездной: " + x.Entry.Id);
            }
            finally
            {
                Object.DestroyImmediate(s);
            }
        }

        // Живая карта показывается в интерфейсе текстурой с альфой: полупрозрачные
        // слои (корни, кромка, туман, водопад) не должны прорезать в ней дыры —
        // иначе сквозь них светит фон интерфейса (белые ободки и стыки у края).
        [Test]
        public void LiveMap_AtVoidEdge_RenderTextureStaysOpaque()
        {
            if (MapLabGameAssets.Load() == null)
                Assert.Ignore("Нет MapLabGameAssets.");
            GeneratedWorldMap plan = KingdomSurvival.WorldMapVisual.WorldMapVisualRuntime.BuildFreePlayMap(11);
            MapLabGameLive.World world = MapLabGameLive.Build(plan, null);
            try
            {
                Assert.That(world.Ready, Is.True, world.Error);
                if (!MapLabGameLive.CurrentHasVoid)
                    Assert.Ignore("У карты автора нет края над бездной.");
                string folder = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Logs", "MapLabVoid");
                System.IO.Directory.CreateDirectory(folder);
                (string Name, Rect Visible)[] shots =
                {
                    ("live-whole", new Rect(-4f, -4f, 108f, 108f)),
                    ("live-south", new Rect(30f, 72f, 36f, 32f)),
                    ("live-west", new Rect(-6f, 35f, 32f, 28f)),
                    ("live-fall-close", new Rect(41.5f, 95f, 6.75f, 6f)),
                    ("live-edge-close", new Rect(31f, 94f, 6.75f, 6f)),
                    ("live-fall2-close", new Rect(28.5f, 95.5f, 6.75f, 6f)),
                    ("live-fall-base", new Rect(41.5f, 98.5f, 6.75f, 6f)),
                    ("live-fall2-base", new Rect(28.5f, 99f, 6.75f, 6f)),
                    ("live-fall-top", new Rect(43.4f, 99.4f, 2.25f, 2f)),
                    ("live-fall2-top", new Rect(30.9f, 97.3f, 2.7f, 2.4f)),
                };
                foreach ((string name, Rect visible) in shots)
                {
                    RenderTexture rt = MapLabGameLive.Render(world, visible, 1600, 900);
                    Assert.That(rt, Is.Not.Null);
                    RenderTexture previous = RenderTexture.active;
                    RenderTexture.active = rt;
                    Texture2D image = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                    image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    image.Apply();
                    RenderTexture.active = previous;
                    Color32[] pixels = image.GetPixels32();
                    // Карта альфы: чёрное — дыра в текстуре карты.
                    Texture2D mask = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    Color32[] maskPixels = new Color32[pixels.Length];
                    for (int i = 0; i < pixels.Length; i++)
                        maskPixels[i] = new Color32(pixels[i].a, pixels[i].a, pixels[i].a, 255);
                    mask.SetPixels32(maskPixels);
                    mask.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + "-alpha.png"), mask.EncodeToPNG());
                    Object.DestroyImmediate(mask);
                    int holes = 0;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        if (pixels[i].a < 250)
                            holes++;
                        // Кадр «как в интерфейсе»: поверх белого фона по альфе.
                        float a = pixels[i].a / 255f;
                        pixels[i] = new Color32((byte)(pixels[i].r * a + 255f * (1f - a)), (byte)(pixels[i].g * a + 255f * (1f - a)), (byte)(pixels[i].b * a + 255f * (1f - a)), 255);
                    }
                    image.SetPixels32(pixels);
                    image.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), image.EncodeToPNG());
                    Object.DestroyImmediate(image);
                    float share = holes / (float)pixels.Length;
                    Debug.Log($"{name}: полупрозрачных пикселей {share:P2}");
                    Assert.That(share, Is.LessThan(0.001f), name + ": текстура карты прозрачна в " + share.ToString("P2") + " пикселей.");
                }
            }
            finally
            {
                MapLabGameLive.Clear();
            }
        }
    }
}
