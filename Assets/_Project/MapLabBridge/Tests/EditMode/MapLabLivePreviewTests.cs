using System.Diagnostics;
using KingdomSurvival.WorldMapVisual;
using NUnit.Framework;
using Debug = UnityEngine.Debug;

namespace KingdomSurvival.MapLabBridge.Tests
{
    // 12Ф-8: живой рисунок Редактора карты — пошаговая сборка MapLab карты
    // автора доходит до снимка плитками; главный поток между шагами свободен.
    public sealed class MapLabLivePreviewTests
    {
        [Test]
        public void AuthoredMap_BuildsStepwise_IntoTiles()
        {
            WorldMapVisualRuntime.ApplyMovementRules();
            GeneratedWorldMap plan = WorldMapVisualRuntime.BuildFreePlayMap(1);
            // Вторая сборка подряд — как в окне после правки (наборы рисунков уже загружены).
            for (int run = 0; run < 2; run++)
                Build(plan, run);
        }

        private static void Build(GeneratedWorldMap plan, int run)
        {
            MapLabLivePreview preview = MapLabLivePreview.Start(plan);
            try
            {
                Stopwatch watch = Stopwatch.StartNew();
                double longestStep = 0.0;
                System.Text.StringBuilder slow = new System.Text.StringBuilder();
                int steps = 0;
                while (!preview.Done && watch.Elapsed.TotalSeconds < 240.0)
                {
                    double before = watch.Elapsed.TotalMilliseconds;
                    string stage = preview.Stage;
                    preview.Advance();
                    double took = watch.Elapsed.TotalMilliseconds - before;
                    if (took > 150.0)
                        slow.Append(stage).Append(" → ").Append(preview.Stage).Append(": ").Append(took.ToString("0")).Append(" мс; ");
                    longestStep = System.Math.Max(longestStep, took);
                    steps++;
                    System.Threading.Thread.Sleep(5);
                }
                Assert.IsTrue(preview.Done, "Сборка завершилась.");
                Assert.IsEmpty(preview.Error, preview.Error);
                Assert.Greater(preview.Tiles.Count, 0, "Снимок есть.");
                Debug.Log($"MapLab live preview #{run + 1}: {plan.HexesAcross} клеток за {preview.BuildMs / 1000.0:0.0} с, шагов {steps}, самый долгий шаг на главном потоке {longestStep:0} мс, плиток {preview.Tiles.Count}. Долгие шаги: {slow}");
            }
            finally
            {
                preview.Cancel();
                preview.DestroyTiles();
            }
        }
    }
}
