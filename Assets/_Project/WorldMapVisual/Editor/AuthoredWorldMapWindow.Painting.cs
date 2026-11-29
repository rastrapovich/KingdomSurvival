using KingdomSurvival.MapLab;
using KingdomSurvival.MapLabBridge;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // 12Ф-8: вид «🎨 Рисунок» — живописная карта MapLab под полупрозрачной
    // схемой.
    //  • Мгновенно: клетки, изменённые после показанного рисунка, сразу видны
    //    схемой поверх живописи (заплатка, AuthoredWorldMapDiff).
    //  • В фоне: через PaintDelay после правки рисунок пересобирается по шагам
    //    (MapLabLivePreview); покраска переиспользуется вне изменённого
    //    участка — перекрашиваются только тайлы вокруг правки. Первая сборка
    //    и сборка после изменения размера карты — полные.
    // Окно не замирает; новая правка во время сборки — следующая сборка сразу
    // после неё.
    public sealed partial class AuthoredWorldMapWindow
    {
        private const double PaintDelay = 0.6;

        private bool showPainting;
        private float schemaAlpha = 0.35f;
        private bool paintInk;
        private MapLabLivePreview paintBuild;
        private GeneratedWorldMap paintBuildPlan;
        private MapLabLivePreview paintShown;
        private GeneratedWorldMap paintShownPlan;
        private bool[] paintStale;
        private bool paintDirty = true;
        private double paintChangedAt;
        private string paintNote = string.Empty;

        private bool Painted => showPainting && paintShown != null && paintShown.Tiles.Count > 0;

        private void DrawPaintingToolbar()
        {
            bool on = GUILayout.Toggle(showPainting, new GUIContent("🎨 Рисунок", "Живописная карта MapLab под схемой; правка видна сразу заплаткой схемы, живопись догоняет в фоне"), EditorStyles.toolbarButton);
            if (on != showPainting)
            {
                showPainting = on;
                textureDirty = true;
                if (on && paintShown == null)
                    paintDirty = true;
                if (on && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D12)
                    ShowNotification(new GUIContent("Direct3D 12: после «Рисунка» Unity иногда падает при закрытии.\nНадёжно — Direct3D 11 (см. руководство Редактора карты)."), 4.0);
            }
            if (!showPainting)
                return;
            GUILayout.Label("схема", EditorStyles.miniLabel, GUILayout.Width(36f));
            float alpha = GUILayout.HorizontalSlider(schemaAlpha, 0f, 1f, GUILayout.Width(70f));
            if (!Mathf.Approximately(alpha, schemaAlpha))
            {
                schemaAlpha = alpha;
                textureDirty = true;
            }
            bool ink = GUILayout.Toggle(paintInk, new GUIContent("тушь", "Тушевые линии в рисунке: красивее, но каждая сборка дольше на 3–4 с"), EditorStyles.toolbarButton);
            if (ink != paintInk)
            {
                paintInk = ink;
                // Другая настройка рисунка — покраску прежней сборки не переиспользовать.
                paintShownPlan = null;
                NotifyPaintingChanged();
            }
        }

        private void NotifyPaintingChanged()
        {
            paintDirty = true;
            paintChangedAt = EditorApplication.timeSinceStartup;
            if (showPainting)
                RefreshStale();
        }

        // Заплатка: клетки, которые отличаются от показанного рисунка.
        private void RefreshStale()
        {
            if (paintShownPlan == null)
            {
                paintStale = null;
                return;
            }
            Data.Commit();
            AuthoredWorldMapDiff.Result diff = AuthoredWorldMapDiff.Compare(paintShownPlan, AuthoredWorldMapBuilder.Build(Data, previewSeed), 0f);
            paintStale = diff.Incomparable ? null : diff.Changed;
            textureDirty = true;
        }

        // Прозрачность схемы в клетке: поверх рисунка — по ползунку, на
        // изменённых клетках — непрозрачно.
        private float SchemaAlphaAt(int cell)
        {
            if (!Painted)
                return 1f;
            if (paintStale == null && paintShownPlan == null)
                return 1f;
            return paintStale != null && cell < paintStale.Length && paintStale[cell] ? 1f : schemaAlpha;
        }

        private string PaintingStatus
        {
            get
            {
                if (paintBuild != null && !paintBuild.Done)
                    return $"Рисунок: обновляется {paintBuild.Progress * 100f:0}% ({paintBuild.Stage})" + (paintDirty ? ", дальше — ещё раз" : string.Empty);
                if (paintDirty)
                    return "Рисунок: обновится после паузы";
                return paintNote;
            }
        }

        private void PaintingUpdate()
        {
            FlushHeavy();
            if (!showPainting || asset == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (paintBuild != null)
            {
                // Несколько шагов за кадр редактора: пока шаг ждёт фонового
                // расчёта, MoveNext возвращается сразу.
                for (int i = 0; i < 4 && !paintBuild.Done; i++)
                    paintBuild.Advance();
                if (!paintBuild.Done)
                {
                    Repaint();
                    return;
                }
                if (string.IsNullOrEmpty(paintBuild.Error))
                {
                    paintShown?.DestroyTiles();
                    paintShown = paintBuild;
                    paintShownPlan = paintBuildPlan;
                    paintNote = paintBuild.RepaintedTiles >= 0
                        ? $"Рисунок обновлён за {paintBuild.BuildMs / 1000.0:0.0} с (перекрашено {paintBuild.RepaintedTiles} из {paintBuild.TotalTiles} участков)"
                        : $"Рисунок построен за {paintBuild.BuildMs / 1000.0:0.0} с";
                    RefreshStale();
                }
                else
                {
                    paintBuild.DestroyTiles();
                    paintNote = "Рисунок: " + paintBuild.Error;
                    paintDirty = false;
                }
                paintBuild = null;
                paintBuildPlan = null;
                Repaint();
                return;
            }
            if (!paintDirty || dragging || EditorApplication.timeSinceStartup - paintChangedAt < PaintDelay)
                return;
            paintDirty = false;
            Data.Commit();
            WorldMapGeneratorAsset generator = WorldMapVisualRuntime.LoadGenerator();
            GeneratedWorldMap plan = AuthoredWorldMapStories.BuildPopulated(Data, previewSeed, generator != null ? generator.Settings : null);

            // Участок для перекраски — что изменилось с показанного рисунка.
            MapLabTiledPainter.Result reuse = null;
            Rect dirty = default;
            if (paintShown?.Paint != null && paintShownPlan != null)
            {
                AuthoredWorldMapDiff.Result diff = AuthoredWorldMapDiff.Compare(paintShownPlan, plan);
                if (!diff.Incomparable)
                {
                    if (diff.Count == 0)
                    {
                        // Географию правка не меняла (название, заметка) — рисунок тот же.
                        paintShownPlan = plan;
                        RefreshStale();
                        return;
                    }
                    reuse = paintShown.Paint;
                    dirty = Rect.MinMaxRect(diff.XMin, diff.YMin, diff.XMax, diff.YMax);
                }
            }
            paintBuildPlan = plan;
            paintBuild = MapLabLivePreview.Start(plan, 3f, reuse, dirty, paintInk);
            Repaint();
        }

        private void PaintingDispose()
        {
            paintBuild?.Cancel();
            paintBuild?.DestroyTiles();
            paintBuild = null;
            paintShown?.DestroyTiles();
            paintShown = null;
            paintShownPlan = null;
        }

        // Холст: рисунок (если включён) и поверх — схема (прозрачность по
        // клеткам задана в её пикселях, SchemaAlphaAt).
        private void DrawCanvasImage(Rect local)
        {
            if (Painted && Event.current.type == EventType.Repaint)
            {
                foreach ((Texture2D tile, Rect percent) in paintShown.Tiles)
                {
                    if (tile == null)
                        continue;
                    Rect r = new Rect(local.x + percent.x / 100f * local.width, local.y + percent.y / 100f * local.height,
                        percent.width / 100f * local.width, percent.height / 100f * local.height);
                    GUI.DrawTexture(r, tile, ScaleMode.StretchToFill, false);
                }
            }
            GUI.DrawTexture(local, texture, ScaleMode.StretchToFill, true);
        }
    }
}
