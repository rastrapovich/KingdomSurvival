using System.Collections.Generic;
using System.IO;
using KingdomSurvival.QuestWorkshopBridge.Editor;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // 12Ф-6: якоря историй (с подсказкой, какие квесты Мастерской их
    // используют) и группы мира: свои логова и лагеря поверх заселения
    // генератором, с предпросмотром населения на схеме.
    public sealed partial class AuthoredWorldMapWindow
    {
        private enum StoryMode
        {
            Anchors,
            Groups
        }

        private static readonly string[] StoryModeTitles = { "Якоря историй", "Группы мира" };

        private StoryMode storyMode;
        private int selectedAnchor = -1;
        private int selectedGroup = -1;
        private bool draggingStory;
        private string selectedPreset;
        private GeneratedWorldMap populationPreview;
        private int previewSeed = 1;
        private Dictionary<string, List<string>> workshopUses;
        private double workshopReadAt = -100.0;

        // ---------------- Мастерская квестов ----------------

        // ID места игры (unityId места мастерской) → названия квестов с этим местом.
        private Dictionary<string, List<string>> WorkshopUses
        {
            get
            {
                if (workshopUses != null && EditorApplication.timeSinceStartup - workshopReadAt < 30.0)
                    return workshopUses;
                workshopReadAt = EditorApplication.timeSinceStartup;
                workshopUses = new Dictionary<string, List<string>>();
                string path = Path.Combine(Directory.GetCurrentDirectory(), "QuestWorkshop", "workspace.json");
                if (!File.Exists(path))
                    return workshopUses;
                try
                {
                    JsonNode root = new JsonNode(QuestWorkshopJson.Parse(File.ReadAllText(path)));
                    JsonNode ws = root.Has("workspace") ? root["workspace"] : root;
                    Dictionary<string, string> unityByPlace = new Dictionary<string, string>();
                    foreach (JsonNode place in ws["places"].Items())
                        if (place["unityId"].Str().Trim().Length > 0)
                            unityByPlace[place["id"].Str()] = place["unityId"].Str().Trim();
                    foreach (JsonNode quest in ws["quests"].Items())
                    {
                        if (quest["archived"].Bool())
                            continue;
                        foreach (JsonNode placeId in quest["placeIds"].Items())
                        {
                            if (!unityByPlace.TryGetValue(placeId.Str(), out string unityId))
                                continue;
                            if (!workshopUses.TryGetValue(unityId, out List<string> list))
                                workshopUses[unityId] = list = new List<string>();
                            list.Add(quest["title"].Str());
                        }
                    }
                }
                catch (System.Exception error)
                {
                    Debug.LogWarning("Редактор карты: мастерская квестов не прочитана — " + error.Message);
                }
                return workshopUses;
            }
        }

        private void DrawWorkshopUses(string id)
        {
            WorkshopUses.TryGetValue(id ?? string.Empty, out List<string> quests);
            EditorGUILayout.LabelField(quests == null || quests.Count == 0
                ? "В Мастерской квестов не используется."
                : "Квесты Мастерской: " + string.Join(", ", quests), EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("Открыть Мастерскую квестов"))
                EditorApplication.ExecuteMenuItem("Kingdom Survival/Мастерская квестов");
        }

        // ---------------- Инспектор ----------------

        private void DrawStoriesInspector()
        {
            StoryMode next = (StoryMode)GUILayout.Toolbar((int)storyMode, StoryModeTitles);
            if (next != storyMode)
            {
                storyMode = next;
                selectedAnchor = -1;
                selectedGroup = -1;
            }
            if (storyMode == StoryMode.Anchors)
                DrawAnchorsInspector();
            else
                DrawGroupsInspector();
        }

        private void DrawAnchorsInspector()
        {
            Header("Якоря: " + Data.Anchors.Count);
            for (int i = 0; i < Data.Anchors.Count; i++)
            {
                AuthoredAnchor a = Data.Anchors[i];
                string title = string.IsNullOrWhiteSpace(a.Name) ? a.Id : a.Name + "  (" + a.Id + ")";
                if (GUILayout.Toggle(selectedAnchor == i, title, "Button") && selectedAnchor != i)
                {
                    selectedAnchor = i;
                    CenterOnCanvas(a.At.X, a.At.Y);
                }
            }
            if (!Data.Anchors.Exists(a => a.Id == AuthoredWorldMapStories.CacheAnchorId) && GUILayout.Button("+ Якорь тайника пилота (" + AuthoredWorldMapStories.CacheAnchorId + ")"))
                pendingAnchorId = AuthoredWorldMapStories.CacheAnchorId;
            if (!string.IsNullOrEmpty(pendingAnchorId))
                EditorGUILayout.HelpBox("Кликните по карте — якорь «" + pendingAnchorId + "» встанет туда.", MessageType.Info);

            if (selectedAnchor < 0 || selectedAnchor >= Data.Anchors.Count)
            {
                EditorGUILayout.HelpBox("Клик по карте — новый якорь. История находит своё место по ID якоря: тайник пилота — «" + AuthoredWorldMapStories.CacheAnchorId + "». Без якоря история, как раньше, выбирает место сама.", MessageType.None);
                return;
            }
            AuthoredAnchor anchor = Data.Anchors[selectedAnchor];
            Header("Выбранный якорь");
            EditorGUI.BeginChangeCheck();
            string id = EditorGUILayout.TextField(new GUIContent("ID", "Латиницей; после выпуска не менять — по нему его находят истории"), anchor.Id);
            string name = EditorGUILayout.TextField("Название", anchor.Name);
            EditorGUILayout.LabelField("Заметка автора");
            string note = EditorGUILayout.TextArea(anchor.Note, GUILayout.MinHeight(36f));
            float radius = EditorGUILayout.Slider(new GUIContent("Область, клеток", "0 — точно в точке"), anchor.RadiusHexes, 0f, 6f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(asset, "Редактор карты: якорь");
                anchor.Id = id.Trim();
                anchor.Name = name;
                anchor.Note = note;
                anchor.RadiusHexes = radius;
                MarkChanged(true);
            }
            DrawWorkshopUses(anchor.Id);
            if (GUILayout.Button("Удалить якорь (Del)"))
                DeleteStoryObject();
        }

        private string pendingAnchorId;

        private void DrawGroupsInspector()
        {
            EditorGUI.BeginChangeCheck();
            bool auto = EditorGUILayout.ToggleLeft(new GUIContent("Генератор заселяет карту", "Группы сторон (обозы, дозоры, ватаги), звери и необычные обитатели — по правилам «Население и угрозы» генератора, свои в каждой партии"), Data.AutoPopulation);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(asset, "Редактор карты: заселение");
                Data.AutoPopulation = auto;
                MarkChanged(true);
                populationPreview = null;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Показать население", "Как генератор заселит карту в партии с этим seed")))
                RefreshPopulationPreview();
            if (GUILayout.Button("Другой seed", GUILayout.Width(90f)))
            {
                previewSeed++;
                RefreshPopulationPreview();
            }
            if (populationPreview != null && GUILayout.Button("Скрыть", GUILayout.Width(60f)))
                populationPreview = null;
            EditorGUILayout.EndHorizontal();
            if (populationPreview != null)
            {
                EditorGUILayout.LabelField($"Seed {previewSeed}: групп {populationPreview.Actors.Count}, логов и лагерей {populationPreview.PopulationSources.Count}.", EditorStyles.miniLabel);
                foreach (GeneratedPopulationNote note in populationPreview.PopulationReport.Notes)
                    if (!note.Placed)
                        EditorGUILayout.LabelField("⚠ " + note.Message, EditorStyles.wordWrappedMiniLabel);
            }

            Header("Поставить свою группу");
            WorldPopulationSettings pop = WorldVisualPopulation;
            foreach (WorldPopulationPreset preset in pop.Presets)
            {
                if (preset == null || string.IsNullOrEmpty(preset.Id))
                    continue;
                string title = preset.Name + (preset.Enabled ? string.Empty : "  (выключен)");
                if (GUILayout.Toggle(selectedPreset == preset.Id, new GUIContent(title, preset.Description), "Button") && selectedPreset != preset.Id)
                {
                    selectedPreset = preset.Id;
                    selectedGroup = -1;
                }
            }

            Header("Группы автора: " + Data.Groups.Count);
            for (int i = 0; i < Data.Groups.Count; i++)
            {
                AuthoredGroup g = Data.Groups[i];
                if (GUILayout.Toggle(selectedGroup == i, string.IsNullOrWhiteSpace(g.Name) ? g.PresetId : g.Name, "Button") && selectedGroup != i)
                {
                    selectedGroup = i;
                    CenterOnCanvas(g.At.X, g.At.Y);
                }
            }
            if (selectedGroup >= 0 && selectedGroup < Data.Groups.Count)
            {
                AuthoredGroup group = Data.Groups[selectedGroup];
                Header("Выбранная группа: " + group.PresetId);
                EditorGUI.BeginChangeCheck();
                string name = EditorGUILayout.TextField(new GUIContent("Название", "Пусто — название состава"), group.Name);
                float radius = EditorGUILayout.Slider(new GUIContent("Территория, клеток", "0 — из состава"), group.RadiusHexes, 0f, 8f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(asset, "Редактор карты: группа");
                    group.Name = name;
                    group.RadiusHexes = radius;
                    MarkChanged(true);
                }
                if (GUILayout.Button("Удалить группу (Del)"))
                    DeleteStoryObject();
            }
            EditorGUILayout.HelpBox("Выберите состав и кликните по карте: логово или лагерь встанет туда и будет бродить по своей территории. Генератор добавит остальных, если галочка включена. Составы и их числа — «Генератор карты» → «Население и угрозы».", MessageType.None);
        }

        private static WorldPopulationSettings WorldVisualPopulation =>
            WorldMapVisualRuntime.LoadGenerator()?.Settings?.Population ?? WorldPopulationSettings.CreateDefault();

        private void RefreshPopulationPreview()
        {
            Data.Commit();
            WorldMapGeneratorAsset generator = WorldMapVisualRuntime.LoadGenerator();
            populationPreview = AuthoredWorldMapStories.BuildPopulated(Data, previewSeed, generator != null ? generator.Settings : null);
            Repaint();
        }

        // ---------------- Холст ----------------

        private void StoryPointerDown(double px, double py)
        {
            double pick = PickPixels * 1.4 * CanvasPerScreenPixel;
            if (storyMode == StoryMode.Anchors)
            {
                for (int i = 0; i < Data.Anchors.Count; i++)
                    if (AuthoredWorldMapLines.Dist(px, py, Data.Anchors[i].At.X, Data.Anchors[i].At.Y) < pick)
                    {
                        selectedAnchor = i;
                        draggingStory = true;
                        Repaint();
                        return;
                    }
                Undo.RecordObject(asset, "Редактор карты: новый якорь");
                Data.Anchors.Add(new AuthoredAnchor
                {
                    Id = string.IsNullOrEmpty(pendingAnchorId) ? AuthoredWorldMapStories.NewId(Data) : pendingAnchorId,
                    Name = pendingAnchorId == AuthoredWorldMapStories.CacheAnchorId ? "Тайник у старого русла" : string.Empty,
                    At = new AuthoredPoint(px, py)
                });
                pendingAnchorId = null;
                selectedAnchor = Data.Anchors.Count - 1;
                draggingStory = true;
                MarkChanged(true);
                return;
            }
            for (int i = 0; i < Data.Groups.Count; i++)
                if (AuthoredWorldMapLines.Dist(px, py, Data.Groups[i].At.X, Data.Groups[i].At.Y) < pick)
                {
                    selectedGroup = i;
                    draggingStory = true;
                    Repaint();
                    return;
                }
            if (string.IsNullOrEmpty(selectedPreset))
            {
                ShowNotification(new GUIContent("Выберите состав группы"), 1.5);
                dragging = false;
                return;
            }
            Undo.RecordObject(asset, "Редактор карты: новая группа");
            Data.Groups.Add(new AuthoredGroup { PresetId = selectedPreset, At = new AuthoredPoint(px, py) });
            selectedGroup = Data.Groups.Count - 1;
            draggingStory = true;
            populationPreview = null;
            MarkChanged(true);
        }

        private void StoryPointerDrag(double px, double py)
        {
            if (!draggingStory)
                return;
            AuthoredPoint p = storyMode == StoryMode.Anchors
                ? (selectedAnchor >= 0 && selectedAnchor < Data.Anchors.Count ? Data.Anchors[selectedAnchor].At : null)
                : (selectedGroup >= 0 && selectedGroup < Data.Groups.Count ? Data.Groups[selectedGroup].At : null);
            if (p == null)
                return;
            Undo.RecordObject(asset, "Редактор карты: двигать");
            p.X = (float)px;
            p.Y = (float)py;
            populationPreview = null;
            MarkChanged(true);
        }

        private bool HasSelectedStoryObject =>
            storyMode == StoryMode.Anchors ? selectedAnchor >= 0 && selectedAnchor < Data.Anchors.Count
                : selectedGroup >= 0 && selectedGroup < Data.Groups.Count;

        private void DeleteStoryObject()
        {
            if (!HasSelectedStoryObject)
                return;
            Undo.RecordObject(asset, "Редактор карты: удалить");
            if (storyMode == StoryMode.Anchors)
            {
                Data.Anchors.RemoveAt(selectedAnchor);
                selectedAnchor = -1;
            }
            else
            {
                Data.Groups.RemoveAt(selectedGroup);
                selectedGroup = -1;
                populationPreview = null;
            }
            MarkChanged(true);
        }

        private void DrawStories(Rect local)
        {
            WorldMapHexGrid g = Data.Grid;
            float hexPx = local.width / Mathf.Max(1, Data.Columns);
            bool mine = tool == Tool.Stories;
            GUIStyle label = new GUIStyle(EditorStyles.whiteMiniLabel) { alignment = TextAnchor.UpperCenter };

            if (populationPreview != null && mine && storyMode == StoryMode.Groups)
            {
                WorldMapHexGrid pg = populationPreview.CreateGrid();
                foreach (GeneratedMapActor actor in populationPreview.Actors)
                {
                    float x = (float)pg.PercentToPixelX(actor.HomeXPercent), y = (float)pg.PercentToPixelY(actor.HomeYPercent);
                    Vector2 p = CanvasToLocal(local, g, x, y);
                    bool hostile = WorldPopulationBehavior.IsHostileCapable(actor.Behavior);
                    Color c = hostile ? new Color(0.85f, 0.25f, 0.2f) : new Color(0.3f, 0.55f, 0.85f);
                    if (actor.TerritoryRadiusHexes > 0.1f && actor.Loop)
                        Ring(p, actor.TerritoryRadiusHexes * hexPx, new Color(c.r, c.g, c.b, 0.7f));
                    Disc(p, Mathf.Max(3f, hexPx * 0.2f), c);
                    if (hexPx > 8f)
                        GUI.Label(new Rect(p.x - 70f, p.y + 3f, 140f, 14f), actor.Name, label);
                }
            }

            for (int i = 0; i < Data.Groups.Count; i++)
            {
                AuthoredGroup group = Data.Groups[i];
                Vector2 p = CanvasToLocal(local, g, group.At.X, group.At.Y);
                WorldPopulationPreset preset = WorldVisualPopulation.Find(group.PresetId);
                float radius = group.RadiusHexes > 0.1f ? group.RadiusHexes : preset?.TerritoryRadiusHexes ?? 2.5f;
                Ring(p, radius * hexPx, new Color(0.9f, 0.4f, 0.2f, 0.8f));
                Disc(p, Mathf.Max(5f, hexPx * 0.35f) + 1.5f, new Color(0f, 0f, 0f, 0.85f));
                Disc(p, Mathf.Max(5f, hexPx * 0.35f), new Color(0.9f, 0.45f, 0.15f));
                if (mine && storyMode == StoryMode.Groups && selectedGroup == i)
                    Ring(p, Mathf.Max(8f, hexPx * 0.6f), new Color(1f, 0.85f, 0.3f));
                GUI.Label(new Rect(p.x - 80f, p.y + 6f, 160f, 14f), string.IsNullOrWhiteSpace(group.Name) ? preset?.Name ?? group.PresetId : group.Name, label);
            }

            for (int i = 0; i < Data.Anchors.Count; i++)
            {
                AuthoredAnchor anchor = Data.Anchors[i];
                Vector2 p = CanvasToLocal(local, g, anchor.At.X, anchor.At.Y);
                if (anchor.RadiusHexes > 0.05f)
                    Ring(p, anchor.RadiusHexes * hexPx, new Color(0.75f, 0.6f, 1f, 0.8f));
                float r = Mathf.Max(5f, hexPx * 0.3f);
                Disc(p, r + 1.5f, new Color(0f, 0f, 0f, 0.85f));
                Disc(p, r, new Color(0.65f, 0.45f, 0.95f));
                if (mine && storyMode == StoryMode.Anchors && selectedAnchor == i)
                    Ring(p, r * 1.8f, new Color(1f, 0.85f, 0.3f));
                GUI.Label(new Rect(p.x - 80f, p.y + r, 160f, 14f), string.IsNullOrWhiteSpace(anchor.Name) ? anchor.Id : anchor.Name, label);
            }
        }
    }
}
