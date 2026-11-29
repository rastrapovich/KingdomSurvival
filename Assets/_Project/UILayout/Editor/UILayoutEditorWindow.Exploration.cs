using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.UILayout.Editor
{
    // Экран «Исследование места»: предпросмотр образцов шахты и лагеря в
    // рамке рисунка по той же формуле, что игра (UILayoutExplorationArt.Fit),
    // с показом доступного, завершённого, закрытого и выбранного состояний.
    public sealed partial class UILayoutEditorWindow
    {
        private int explorationSampleIndex;

        private static List<ExplorationSchemeDefinition> ExplorationSamples()
        {
            ExplorationDatabaseAsset asset = Resources.Load<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.ResourcesPath);
            return asset != null ? asset.schemes : new List<ExplorationSchemeDefinition>();
        }

        private void DrawExplorationPreviewToolbar()
        {
            List<ExplorationSchemeDefinition> samples = ExplorationSamples();
            if (samples.Count == 0)
            {
                EditorGUILayout.HelpBox("Нет схем в базе «Исследование места».", MessageType.None);
                return;
            }
            string[] names = new string[samples.Count];
            for (int i = 0; i < samples.Count; i++)
                names[i] = samples[i] != null ? samples[i].DisplayName : "—";
            explorationSampleIndex = Mathf.Clamp(EditorGUILayout.Popup("Образец места", explorationSampleIndex, names), 0, samples.Count - 1);
        }

        private void DrawExplorationPreview(Rect canvas, UILayoutScreenDefinition screen, float sx, float sy)
        {
            List<ExplorationSchemeDefinition> samples = ExplorationSamples();
            if (samples.Count == 0)
                return;
            ExplorationSchemeDefinition scheme = samples[Mathf.Clamp(explorationSampleIndex, 0, samples.Count - 1)];
            UILayoutElementDefinition column = screen.FindElement("art-column");
            UILayoutElementDefinition art = screen.FindElement(UILayoutExplorationArt.ArtElementId);
            UILayoutElementDefinition node = screen.FindElement(UILayoutExplorationArt.NodeElementId);
            UILayoutElementDefinition route = screen.FindElement(UILayoutExplorationArt.RouteElementId);
            if (scheme == null || column == null)
                return;

            Rect frame = ToCanvasRect(canvas, column.Rect, sx, sy);
            Texture2D background = ExplorationDatabaseAsset.LoadBackground(scheme) ?? art?.Texture;
            float aspect = background != null && background.height > 0 ? background.width / (float)background.height : scheme.ImageAspect;
            float diameter = (node != null && node.Rect.width > 0f ? node.Rect.width : 56f) * sy;
            List<Vector2> points = new List<Vector2>();
            foreach (ExplorationStageDefinition stage in scheme.Stages)
            {
                if (stage != null && !stage.HiddenAtStart)
                    points.Add(new Vector2(stage.X, stage.Y));
            }
            Vector2 offset = art != null ? new Vector2(art.ImageOffset.x * sx, art.ImageOffset.y * sy) : Vector2.zero;
            Rect image = UILayoutExplorationArt.Fit(frame.size, aspect, art != null ? art.ImageMode : UILayoutImageMode.Cover,
                art != null ? art.ImageScale : 1f, offset, points, diameter);
            image.position += frame.position;

            GUI.BeginClip(frame);
            Rect local = new Rect(image.position - frame.position, image.size);
            if (background != null)
                GUI.DrawTexture(local, background, ScaleMode.StretchToFill);
            else
                EditorGUI.DrawRect(local, new Color(0.16f, 0.15f, 0.13f));

            Color line = route != null ? route.Tint : new Color(0.92f, 0.82f, 0.58f, 0.85f);
            float width = Mathf.Max(1f, (route != null && route.Rect.height > 0f ? route.Rect.height : 4f) * sy);
            Handles.BeginGUI();
            Handles.color = line;
            foreach (ExplorationStageDefinition stage in scheme.Stages)
            {
                if (stage == null || stage.HiddenAtStart)
                    continue;
                foreach (string fromId in stage.LinkedFrom)
                {
                    ExplorationStageDefinition from = scheme.FindStage(fromId);
                    if (from != null && !from.HiddenAtStart)
                        Handles.DrawAAPolyLine(width, UILayoutExplorationArt.PointIn(local, new Vector2(from.X, from.Y)),
                            UILayoutExplorationArt.PointIn(local, new Vector2(stage.X, stage.Y)));
                }
            }
            Handles.EndGUI();

            // Образцы состояний: первый этап после входа — выбранный,
            // второй — завершённый, третий — закрытый, остальные — доступные.
            int index = 0;
            foreach (ExplorationStageDefinition stage in scheme.Stages)
            {
                if (stage == null || stage.HiddenAtStart)
                    continue;
                bool entry = stage.Id == scheme.EntryStageId;
                int sample = entry ? -1 : index++;
                Color border = sample == 1 ? new Color(0.48f, 0.55f, 0.41f) : sample == 2 ? new Color(0.3f, 0.29f, 0.26f) : new Color(0.87f, 0.7f, 0.38f);
                Vector2 center = UILayoutExplorationArt.PointIn(local, new Vector2(stage.X, stage.Y));
                Rect circle = new Rect(center.x - diameter / 2f, center.y - diameter / 2f, diameter, diameter);
                Handles.BeginGUI();
                Handles.color = new Color(0.09f, 0.08f, 0.07f, 0.9f);
                Handles.DrawSolidDisc(center, Vector3.forward, diameter / 2f);
                Handles.color = border;
                Handles.DrawWireDisc(center, Vector3.forward, diameter / 2f, 3f);
                if (sample == 0)
                {
                    Handles.color = new Color(0.98f, 0.93f, 0.78f);
                    Handles.DrawWireDisc(center, Vector3.forward, diameter / 2f + 6f, 2f);
                }
                Handles.EndGUI();
                string icon = entry ? "⌂" : sample == 1 ? "✓" : sample == 2 ? "–" : "•";
                GUIStyle style = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = border } };
                GUI.Label(circle, icon, style);
                GUI.Label(new Rect(center.x - 60f, circle.yMax, 120f, 16f), stage.DisplayShortName,
                    new GUIStyle(EditorStyles.whiteMiniLabel) { alignment = TextAnchor.UpperCenter });
            }
            GUI.EndClip();
        }
    }
}
