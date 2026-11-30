using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.UILayout.Editor
{
    // Экран «Исследование места»: предпросмотр вида места со случайной схемой
    // (та же раскладка, что у партии, ExplorationLayout) в рамке рисунка по
    // той же формуле, что игра (UILayoutExplorationArt.Fit). Показаны вход,
    // «?», пройденная и выбранная точки; значки — картинки «След фонаря»,
    // если они есть. Анимация кольца — только в игре.
    public sealed partial class UILayoutEditorWindow
    {
        private int explorationSampleIndex;
        private int explorationSampleSeed = 1;
        private readonly Dictionary<string, Texture2D> explorationPreviewArt = new Dictionary<string, Texture2D>();

        private static List<ExplorationSchemeDefinition> ExplorationSamples()
        {
            ExplorationDatabaseAsset asset = ExplorationDatabaseAsset.Load();
            return asset != null ? asset.schemes : new List<ExplorationSchemeDefinition>();
        }

        private Texture2D PreviewArt(string path)
        {
            if (!explorationPreviewArt.TryGetValue(path, out Texture2D texture))
            {
                texture = Resources.Load<Texture2D>("ExplorationUI/" + path);
                explorationPreviewArt[path] = texture;
            }
            return texture;
        }

        private void DrawExplorationPreviewToolbar()
        {
            List<ExplorationSchemeDefinition> samples = ExplorationSamples();
            if (samples.Count == 0)
            {
                EditorGUILayout.HelpBox("Нет видов мест в базе «Исследование места».", MessageType.None);
                return;
            }
            string[] names = new string[samples.Count];
            for (int i = 0; i < samples.Count; i++)
                names[i] = samples[i] != null ? samples[i].DisplayName : "—";
            EditorGUILayout.BeginHorizontal();
            explorationSampleIndex = Mathf.Clamp(EditorGUILayout.Popup("Образец места", explorationSampleIndex, names), 0, samples.Count - 1);
            if (GUILayout.Button("Другая схема", GUILayout.Width(110f)))
                explorationSampleSeed++;
            EditorGUILayout.EndHorizontal();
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

            List<(string Id, string ParentId)> nodes = new List<(string, string)>();
            int count = Mathf.Max(1, scheme.PoolPointsMax);
            for (int i = 1; i <= count; i++)
                nodes.Add((ExplorationSchemeDefinition.SlotPrefix + i.ToString("00"), string.Empty));
            List<ExplorationLayoutPoint> layout = ExplorationLayout.Generate(explorationSampleSeed, scheme.ImageAspect, ExplorationSchemeDefinition.EntryId, nodes);

            Rect frame = ToCanvasRect(canvas, column.Rect, sx, sy);
            Texture2D background = ExplorationDatabaseAsset.LoadBackground(scheme) ?? art?.Texture;
            float aspect = background != null && background.height > 0 ? background.width / (float)background.height : scheme.ImageAspect;
            float diameter = (node != null && node.Rect.width > 0f ? node.Rect.width : 28f) * sy;
            List<Vector2> points = new List<Vector2>();
            foreach (ExplorationLayoutPoint point in layout)
                points.Add(new Vector2(point.X, point.Y));
            Vector2 offset = art != null ? new Vector2(art.ImageOffset.x * sx, art.ImageOffset.y * sy) : Vector2.zero;
            Rect image = UILayoutExplorationArt.Fit(frame.size, aspect, art != null ? art.ImageMode : UILayoutImageMode.Cover,
                art != null ? art.ImageScale : 1f, offset, points, diameter * 1.5f);
            image.position += frame.position;

            GUI.BeginClip(frame);
            Rect local = new Rect(image.position - frame.position, image.size);
            if (background != null)
                GUI.DrawTexture(local, background, ScaleMode.StretchToFill);
            else
                EditorGUI.DrawRect(local, new Color(0.16f, 0.15f, 0.13f));

            // Образец состояний: первые точки пройдены, следующая выбрана,
            // дальше — «?».
            Dictionary<string, Vector2> centers = new Dictionary<string, Vector2>();
            foreach (ExplorationLayoutPoint point in layout)
                centers[point.Id] = UILayoutExplorationArt.PointIn(local, new Vector2(point.X, point.Y));
            Color line = route != null ? route.Tint : new Color(0.92f, 0.82f, 0.58f, 0.85f);
            float width = Mathf.Max(1f, (route != null && route.Rect.height > 0f ? route.Rect.height : 4f) * sy);
            Handles.BeginGUI();
            foreach (ExplorationLayoutPoint point in layout)
            {
                if (string.IsNullOrEmpty(point.ParentId))
                    continue;
                Handles.color = new Color(0f, 0f, 0f, 0.55f);
                Handles.DrawAAPolyLine(width + 3f, centers[point.ParentId], centers[point.Id]);
                Handles.color = line;
                Handles.DrawAAPolyLine(width, centers[point.ParentId], centers[point.Id]);
            }
            Handles.EndGUI();

            for (int i = 0; i < layout.Count; i++)
            {
                ExplorationLayoutPoint point = layout[i];
                string body = i == 0 ? "node_entrance" : i <= 2 ? "node_explored" : i == 3 ? "node_selected_body" : "node_unexplored";
                Vector2 center = centers[point.Id];
                float size = diameter * 1.5f;
                Rect square = new Rect(center.x - size / 2f, center.y - size / 2f, size, size);
                Texture2D texture = PreviewArt("Nodes/" + body);
                if (texture != null)
                {
                    if (i == 3 && PreviewArt("Nodes/selected_ring") != null)
                        GUI.DrawTexture(square, PreviewArt("Nodes/selected_ring"), ScaleMode.ScaleToFit);
                    GUI.DrawTexture(square, texture, ScaleMode.ScaleToFit);
                }
                else
                {
                    Handles.BeginGUI();
                    Handles.color = new Color(0.09f, 0.08f, 0.07f, 0.9f);
                    Handles.DrawSolidDisc(center, Vector3.forward, diameter / 2f);
                    Handles.color = i <= 2 && i > 0 ? new Color(0.48f, 0.55f, 0.41f) : new Color(0.87f, 0.7f, 0.38f);
                    Handles.DrawWireDisc(center, Vector3.forward, diameter / 2f, 2f);
                    Handles.EndGUI();
                }
                if (i > 3)
                {
                    GUIStyle style = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.94f, 0.84f, 0.61f) } };
                    GUI.Label(new Rect(center.x - diameter / 2f, center.y - diameter / 2f, diameter, diameter), "?", style);
                }
            }
            GUI.EndClip();
        }
    }
}
