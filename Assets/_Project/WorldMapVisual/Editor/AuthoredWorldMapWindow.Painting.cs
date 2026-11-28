using KingdomSurvival.MapLabBridge;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // 12Ф-8: вид «🎨 Рисунок» — живописная карта MapLab под полупрозрачной
    // схемой. После правки (пауза PaintDelay) рисунок пересобирается в фоне
    // по шагам (MapLabLivePreview): окно не замирает, рисовать можно дальше;
    // готовый рисунок подменяет прежний, новая правка во время сборки
    // запускает следующую сразу после неё. Схема по-прежнему мгновенна.
    public sealed partial class AuthoredWorldMapWindow
    {
        private const double PaintDelay = 0.8;

        private bool showPainting;
        private float schemaAlpha = 0.35f;
        private MapLabLivePreview paintBuild;
        private MapLabLivePreview paintShown;
        private bool paintDirty = true;
        private double paintChangedAt;
        private string paintNote = string.Empty;

        private void DrawPaintingToolbar()
        {
            bool on = GUILayout.Toggle(showPainting, new GUIContent("🎨 Рисунок", "Живописная карта MapLab под схемой; после правки обновляется сама в фоне"), EditorStyles.toolbarButton);
            if (on != showPainting)
            {
                showPainting = on;
                if (on && paintShown == null)
                    paintDirty = true;
                if (on && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D12)
                    ShowNotification(new GUIContent("Direct3D 12: после «Рисунка» Unity иногда падает при закрытии.\nНадёжно — Direct3D 11 (см. руководство Редактора карты)."), 4.0);
            }
            if (showPainting)
            {
                GUILayout.Label("схема", EditorStyles.miniLabel, GUILayout.Width(36f));
                schemaAlpha = GUILayout.HorizontalSlider(schemaAlpha, 0f, 1f, GUILayout.Width(70f));
            }
        }

        private void NotifyPaintingChanged()
        {
            paintDirty = true;
            paintChangedAt = EditorApplication.timeSinceStartup;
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
                    paintNote = $"Рисунок обновлён за {paintBuild.BuildMs / 1000.0:0.0} с";
                }
                else
                {
                    paintBuild.DestroyTiles();
                    paintNote = "Рисунок: " + paintBuild.Error;
                    paintDirty = false;
                }
                paintBuild = null;
                Repaint();
                return;
            }
            if (!paintDirty || dragging || EditorApplication.timeSinceStartup - paintChangedAt < PaintDelay)
                return;
            paintDirty = false;
            Data.Commit();
            WorldMapGeneratorAsset generator = WorldMapVisualRuntime.LoadGenerator();
            GeneratedWorldMap plan = AuthoredWorldMapStories.BuildPopulated(Data, previewSeed, generator != null ? generator.Settings : null);
            paintBuild = MapLabLivePreview.Start(plan);
            Repaint();
        }

        private void PaintingDispose()
        {
            paintBuild?.Cancel();
            paintBuild?.DestroyTiles();
            paintBuild = null;
            paintShown?.DestroyTiles();
            paintShown = null;
        }

        // Холст: рисунок (если включён) и поверх — схема.
        private void DrawCanvasImage(Rect local)
        {
            bool painted = showPainting && paintShown != null && paintShown.Tiles.Count > 0;
            if (painted && Event.current.type == EventType.Repaint)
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
            Color previous = GUI.color;
            if (painted)
                GUI.color = new Color(1f, 1f, 1f, schemaAlpha);
            if (!painted || schemaAlpha > 0.01f)
                GUI.DrawTexture(local, texture, ScaleMode.StretchToFill, true);
            GUI.color = previous;
        }
    }
}
