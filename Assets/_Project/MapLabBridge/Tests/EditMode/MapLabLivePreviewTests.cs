using System.Diagnostics;
using KingdomSurvival.MapLab;
using KingdomSurvival.WorldMapVisual;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace KingdomSurvival.MapLabBridge.Tests
{
    // 12Ф-8: живой рисунок Редактора карты — пошаговая сборка MapLab карты
    // автора доходит до снимка плитками; следующая сборка после небольшой
    // правки перекрашивает только тайлы вокруг неё и идёт заметно быстрее.
    public sealed class MapLabLivePreviewTests
    {
        [Test]
        public void AuthoredMap_BuildsStepwise_ThenRepaintsOnlyTheEditedArea()
        {
            WorldMapVisualRuntime.ApplyMovementRules();
            AuthoredWorldMapData data = JsonUtility.FromJson<AuthoredWorldMapData>(JsonUtility.ToJson(WorldMapVisualRuntime.LoadAuthoredMap().Data));
            data.Invalidate();
            GeneratedWorldMap first = AuthoredWorldMapBuilder.Build(data, 1);
            MapLabLivePreview full = Build(first, null, default, "полная");
            Assert.AreEqual(-1, full.RepaintedTiles, "Первая сборка — полная покраска.");
            Assert.IsNotNull(full.Paint, "Покраска сохранена для следующей сборки.");

            // Правка: холм на небольшом участке посередине карты.
            WorldMapHexGrid g = data.Grid;
            g.CellCenter(new WorldMapHexCell(data.Columns / 2, data.Rows / 2), out double x, out double y);
            for (int i = 0; i < 8; i++)
                AuthoredWorldMapEditing.ApplyHeight(data, AuthoredWorldMapEditing.HeightBrush.Raise, x, y, 2f, 1f, 0.5f);
            data.Commit();
            GeneratedWorldMap second = AuthoredWorldMapBuilder.Build(data, 1);
            double r = 5.0 * g.HexWidth;
            Rect dirty = Rect.MinMaxRect(g.PixelToPercentX(x - r), g.PixelToPercentY(y - r), g.PixelToPercentX(x + r), g.PixelToPercentY(y + r));
            MapLabLivePreview partial = Build(second, full.Paint, dirty, "участок");
            Assert.Greater(partial.RepaintedTiles, 0, "Участок перекрашен.");
            Assert.Less(partial.RepaintedTiles, partial.TotalTiles / 2, "Перекрашена меньшая часть тайлов.");
            Assert.Less(partial.BuildMs, full.BuildMs, "С переиспользованием быстрее полной сборки.");
            full.DestroyTiles();
            partial.DestroyTiles();
        }

        private static MapLabLivePreview Build(GeneratedWorldMap plan, MapLabTiledPainter.Result reuse, Rect dirty, string name)
        {
            MapLabLivePreview preview = MapLabLivePreview.Start(plan, 3f, reuse, dirty);
            Stopwatch watch = Stopwatch.StartNew();
            double longestStep = 0.0;
            while (!preview.Done && watch.Elapsed.TotalSeconds < 240.0)
            {
                double before = watch.Elapsed.TotalMilliseconds;
                preview.Advance();
                longestStep = System.Math.Max(longestStep, watch.Elapsed.TotalMilliseconds - before);
                System.Threading.Thread.Sleep(5);
            }
            Assert.IsTrue(preview.Done, name + ": сборка завершилась.");
            Assert.IsEmpty(preview.Error, preview.Error);
            Assert.Greater(preview.Tiles.Count, 0, name + ": снимок есть.");
            Debug.Log($"MapLab live preview ({name}): {plan.HexesAcross} клеток за {preview.BuildMs / 1000.0:0.0} с, тайлов перекрашено {preview.RepaintedTiles} из {preview.TotalTiles}, самый долгий шаг главного потока {longestStep:0} мс. Этапы: {preview.Phases}");
            return preview;
        }
    }
}
