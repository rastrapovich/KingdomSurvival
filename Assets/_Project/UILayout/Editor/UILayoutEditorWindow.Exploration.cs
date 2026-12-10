using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.DialogueDatabase;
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

        private bool DrawExplorationPreview(Rect canvas, UILayoutScreenDefinition screen, float sx, float sy)
        {
            ExplorationDatabaseAsset exploration = ExplorationDatabaseAsset.Load();
            List<ExplorationSchemeDefinition> samples = exploration?.schemes;
            if (screen == null || samples == null || samples.Count == 0)
                return false;
            ExplorationSchemeDefinition scheme = samples[Mathf.Clamp(explorationSampleIndex, 0, samples.Count - 1)];
            UILayoutElementDefinition column = screen.FindElement("art-column");
            UILayoutElementDefinition art = screen.FindElement(UILayoutExplorationArt.ArtElementId);
            UILayoutElementDefinition node = screen.FindElement(UILayoutExplorationArt.NodeElementId);
            UILayoutElementDefinition route = screen.FindElement(UILayoutExplorationArt.RouteElementId);
            if (scheme == null || column == null)
                return false;

            UILayoutScreenDefinition dialogue = database.FindScreen(UILayoutDatabaseAsset.NarrativeDialogueScreenId);
            UILayoutElementDefinition panel = dialogue?.FindElement("panel");
            string pictureKey = explorationSampleSeed + ":" + scheme.Id;
            ExplorationPictureEntry picture = exploration.BackgroundEntryFor(scheme, pictureKey);

            List<(string Id, string ParentId)> nodes = new List<(string, string)>();
            int count = Mathf.Max(1, scheme.PoolPointsMax);
            for (int i = 1; i <= count; i++)
                nodes.Add((ExplorationSchemeDefinition.SlotPrefix + i.ToString("00"), string.Empty));
            List<ExplorationLayoutPoint> layout = ExplorationLayout.Generate(explorationSampleSeed, scheme.ImageAspect, ExplorationSchemeDefinition.EntryId, nodes);

            Rect columnRect = column.Rect;
            if (panel != null && panel.Rect.xMin > columnRect.xMin)
                columnRect.xMax = panel.Rect.xMin;
            Rect frame = ToCanvasRect(canvas, columnRect, sx, sy);
            Texture2D placeBackground = picture?.Picture ?? ExplorationDatabaseAsset.LoadBackground(scheme);
            Texture2D background = placeBackground ?? art?.Texture;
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
            DrawNarratorEntrance(canvas, dialogue, scheme, exploration, picture, placeBackground, sx, sy);
            return true;
        }

        private void DrawNarratorEntrance(Rect canvas, UILayoutScreenDefinition dialogue, ExplorationSchemeDefinition scheme,
            ExplorationDatabaseAsset exploration, ExplorationPictureEntry picture, Texture2D placeBackground, float sx, float sy)
        {
            if (dialogue == null)
                return;

            if (dialogue.FindElement("panel") is UILayoutElementDefinition panel)
            {
                Rect panelRect = ToCanvasRect(canvas, panel.Rect, sx, sy);
                Rect visiblePanel = Rect.MinMaxRect(panelRect.xMin, Mathf.Max(canvas.yMin, panelRect.yMin),
                    panelRect.xMax, Mathf.Min(canvas.yMax, panelRect.yMax));
                EditorGUI.DrawRect(visiblePanel, new Color(0.08f, 0.08f, 0.08f));
                DrawElementImage(panelRect, panel, sx, sy);
                DrawSlicedFrame(visiblePanel, PreviewArt("Skin/panel_frame_9slice"), canvas.height);
            }

            if (dialogue.FindElement("portrait") is UILayoutElementDefinition portrait)
            {
                Rect bounds = ToCanvasRect(canvas, portrait.Rect, sx, sy);
                EditorGUI.DrawRect(bounds, new Color(0.12f, 0.13f, 0.13f));
                DialogueSpeakerData speaker = dialogueDatabase?.FindSpeaker("narrator");
                Sprite sprite = exploration.narratorPortrait != null ? exploration.narratorPortrait : speaker?.Portrait;
                Texture2D illustration = picture?.Picture ?? (sprite == null ? placeBackground : null);
                if (illustration != null)
                {
                    Vector2 sourceSize = new Vector2(illustration.width, illustration.height);
                    Rect crop = ExplorationPictureEntry.Crop(bounds.size, sourceSize, picture?.Focus ?? Vector2.one * 0.5f,
                        picture?.Zoom ?? 1f);
                    crop = UILayoutExplorationArt.ApplyNarratorImageLayout(crop, sourceSize, bounds.size, portrait,
                        database.ReferenceResolution, canvas.size);
                    Color previous = GUI.color;
                    Color tint = portrait.Tint;
                    tint.a *= portrait.Opacity;
                    GUI.BeginGroup(bounds);
                    GUI.color = tint;
                    GUI.DrawTexture(crop, illustration, ScaleMode.StretchToFill);
                    GUI.color = previous;
                    GUI.EndGroup();
                }
                else if (sprite != null)
                {
                    DrawNarrativePortraitImage(bounds, portrait, sprite,
                        exploration.narratorPortrait != null ? null : speaker, database.ReferenceResolution, canvas.size);
                }
                else
                    DrawElementImage(bounds, portrait, sx, sy);
                DrawNarratorFrame(bounds, canvas.height);
            }

            DrawPreviewText(canvas, dialogue.FindElement("speaker"), exploration.NarratorDisplayName, sx, sy);
            DrawPreviewText(canvas, dialogue.FindElement("text"), scheme.EntryTitle + "\n\n" + scheme.EntryDescription, sx, sy);
            DrawPreviewText(canvas, dialogue.FindElement("choices"), "Выйти", sx, sy);
        }

        private void OpenNarratorLayoutOnClick(Rect canvas, float sx, float sy)
        {
            Event current = Event.current;
            if (current.type != EventType.MouseDown || current.button != 0 || !canvas.Contains(current.mousePosition))
                return;

            UILayoutScreenDefinition dialogue = database.FindScreen(UILayoutDatabaseAsset.NarrativeDialogueScreenId);
            UILayoutElementDefinition portrait = dialogue?.FindElement("portrait");
            if (portrait == null || !ToCanvasRect(canvas, portrait.Rect, sx, sy).Contains(current.mousePosition))
                return;
            for (int i = 0; i < database.Screens.Count; i++)
            {
                if (database.Screens[i] != dialogue)
                    continue;
                screenIndex = i;
                break;
            }
            for (int i = 0; i < dialogue.Elements.Count; i++)
            {
                if (dialogue.Elements[i] != portrait)
                    continue;
                elementIndex = i;
                break;
            }

            previewNarrator = true;
            previewNarratorEntrance = true;
            current.Use();
            Repaint();
        }

        private void DrawNarratorFrame(Rect bounds, float canvasHeight)
        {
            float outset = UILayoutExplorationArt.NarratorFrameOutset * canvasHeight / UILayoutExplorationArt.DialogueSkinReferenceHeight;
            bounds = Rect.MinMaxRect(bounds.xMin - outset, bounds.yMin - outset, bounds.xMax + outset, bounds.yMax + outset);
            Texture2D texture = PreviewArt("Skin/portrait_frame_9slice");
            if (texture != null)
            {
                DrawSlicedFrame(bounds, texture, canvasHeight);
                return;
            }

            Color color = UILayoutExplorationArt.NarratorFrameFallbackColor;
            EditorGUI.DrawRect(new Rect(bounds.x, bounds.y, bounds.width, 1f), color);
            EditorGUI.DrawRect(new Rect(bounds.x, bounds.yMax - 1f, bounds.width, 1f), color);
            EditorGUI.DrawRect(new Rect(bounds.x, bounds.y, 1f, bounds.height), color);
            EditorGUI.DrawRect(new Rect(bounds.xMax - 1f, bounds.y, 1f, bounds.height), color);
        }

        private static void DrawSlicedFrame(Rect bounds, Texture2D texture, float canvasHeight)
        {
            if (Event.current.type != EventType.Repaint || texture == null || bounds.width <= 0f || bounds.height <= 0f)
                return;
            int border = UILayoutExplorationArt.NarratorFrameSlice;
            GUIStyle style = new GUIStyle
            {
                normal = { background = texture },
                border = new RectOffset(border, border, border, border)
            };
            float scale = canvasHeight / UILayoutExplorationArt.DialogueSkinReferenceHeight;
            Matrix4x4 previous = GUI.matrix;
            GUIUtility.ScaleAroundPivot(Vector2.one * scale, bounds.position);
            style.Draw(new Rect(bounds.position, bounds.size / scale), GUIContent.none, false, false, false, false);
            GUI.matrix = previous;
        }
    }
}
