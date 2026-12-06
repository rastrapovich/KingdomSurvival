using System.Collections.Generic;
using KingdomSurvival.MapLab;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // 12Ф-5: места, детали и рисунки — палитра из баз, клик или
    // перетаскивание на карту, кисть раскидки, «Тропы к местам».
    public sealed partial class AuthoredWorldMapWindow
    {
        private enum PlaceMode
        {
            Places,
            Features,
            Decor
        }

        private sealed class PaletteItem
        {
            public string Key;
            public string Title;
            public string Hint;
            public Texture2D Preview;
        }

        private const string DragKey = "KingdomSurvival.AuthoredMap.Palette";
        private static readonly string[] PlaceModeTitles = { "Места", "Детали", "Рисунки" };

        private PlaceMode placeMode;
        private string paletteSearch = string.Empty;
        private string selectedPalette;
        private readonly HashSet<string> scatterSet = new HashSet<string>();
        private bool scatterBrush;
        private bool eraseDecor;
        private float scatterDensity = 0.4f;
        private float scatterSpacing = 0.5f;
        private int selectedObject = -1;
        private bool draggingObject;
        private Vector2 paletteScroll;
        private System.Random scatterRandom = new System.Random(7);

        private List<PaletteItem> placePalette, featurePalette, decorPalette;
        private Dictionary<string, Texture2D> artPreviews;

        // ---------------- Палитры ----------------

        private List<PaletteItem> Palette
        {
            get
            {
                switch (placeMode)
                {
                    case PlaceMode.Features: return featurePalette ??= BuildFeaturePalette();
                    case PlaceMode.Decor: return decorPalette ??= BuildDecorPalette();
                    default: return placePalette ??= BuildPlacePalette();
                }
            }
        }

        private static List<PaletteItem> BuildPlacePalette()
        {
            List<PaletteItem> items = new List<PaletteItem>
            {
                new PaletteItem { Key = string.Empty, Title = "Своё место", Hint = "Место без записи в Базе карты: название, описание, угроза, исследование" }
            };
            WorldMapDatabaseAsset database = WorldMapVisualRuntime.LoadDatabase();
            if (database != null)
                foreach (WorldMapLocationTemplateData t in database.BuildRuntimeLocationTemplates())
                    items.Add(new PaletteItem { Key = t.Id, Title = string.IsNullOrWhiteSpace(t.Name) ? t.Id : t.Name, Hint = t.InteractionDescription });
            // Общие виды мест исследования (окно «Исследование места»): сколько
            // угодно мест одного вида; название — случайное из пула вида.
            foreach ((string id, string name) in ExplorationKinds())
                items.Add(new PaletteItem
                {
                    Key = ExploreKeyPrefix + id,
                    Title = "Вид места: " + name,
                    Hint = "Место исследования этого вида: точки, встречи, картинки и название — из базы «Исследование места»"
                });
            return items;
        }

        private const string ExploreKeyPrefix = "explore:";

        // Виды мест из базы исследования (без ссылки на её сборку).
        private static List<(string Id, string Name)> ExplorationKinds()
        {
            List<(string, string)> result = new List<(string, string)>();
            Object asset = AssetDatabase.LoadAssetAtPath<Object>("Assets/_Project/BattlefieldDatabase/Resources/BattlefieldDatabase/KingdomSurvivalExploration.asset");
            SerializedProperty schemes = asset != null ? new SerializedObject(asset).FindProperty("schemes") : null;
            for (int i = 0; schemes != null && i < schemes.arraySize; i++)
            {
                SerializedProperty scheme = schemes.GetArrayElementAtIndex(i);
                if (scheme.FindPropertyRelative("SandboxOnly")?.boolValue ?? false)
                    continue;
                string id = scheme.FindPropertyRelative("Id")?.stringValue;
                string name = scheme.FindPropertyRelative("DisplayName")?.stringValue;
                if (!string.IsNullOrEmpty(id))
                    result.Add((id, string.IsNullOrWhiteSpace(name) ? id : name));
            }
            return result;
        }

        private static string ExplorationKindName(string id)
        {
            foreach ((string kindId, string name) in ExplorationKinds())
                if (kindId == id)
                    return name;
            return id;
        }

        private static List<PaletteItem> BuildFeaturePalette()
        {
            List<PaletteItem> items = new List<PaletteItem>();
            WorldMapGeneratorAsset generator = WorldMapVisualRuntime.LoadGenerator();
            if (generator?.Settings?.Features != null)
                foreach (WorldMapLandmarkRule rule in generator.Settings.Features)
                    if (rule != null && !string.IsNullOrWhiteSpace(rule.Id))
                        items.Add(new PaletteItem { Key = rule.Id, Title = string.IsNullOrWhiteSpace(rule.Name) ? rule.Id : rule.Name, Hint = rule.Description });
            return items;
        }

        private List<PaletteItem> BuildDecorPalette()
        {
            List<PaletteItem> items = new List<PaletteItem>();
            HashSet<string> seen = new HashSet<string>();
            artPreviews = new Dictionary<string, Texture2D>();
            foreach (string guid in AssetDatabase.FindAssets("t:MapLabArtSet"))
            {
                MapLabArtSet set = AssetDatabase.LoadAssetAtPath<MapLabArtSet>(AssetDatabase.GUIDToAssetPath(guid));
                if (set?.Entries == null)
                    continue;
                foreach (MapLabArtEntry e in set.Entries)
                {
                    if (e == null || string.IsNullOrEmpty(e.Id) || !seen.Add(e.Id))
                        continue;
                    items.Add(new PaletteItem { Key = e.Id, Title = e.Id, Hint = set.name, Preview = e.Texture });
                    if (e.Texture != null)
                        artPreviews[e.Id] = e.Texture;
                }
            }
            items.Sort((a, b) => string.CompareOrdinal(a.Title, b.Title));
            return items;
        }

        private Texture2D ArtPreview(string id)
        {
            if (artPreviews == null)
                decorPalette ??= BuildDecorPalette();
            return id != null && artPreviews.TryGetValue(id, out Texture2D t) ? t : null;
        }

        // ---------------- Инспектор ----------------

        private void DrawPlacesInspector()
        {
            PlaceMode next = (PlaceMode)GUILayout.Toolbar((int)placeMode, PlaceModeTitles);
            if (next != placeMode)
            {
                placeMode = next;
                selectedObject = -1;
                selectedPalette = null;
            }

            if (placeMode == PlaceMode.Decor)
            {
                scatterBrush = EditorGUILayout.Toggle(new GUIContent("Кисть раскидки", "Мазок раскидывает отмеченные рисунки"), scatterBrush);
                if (scatterBrush)
                {
                    eraseDecor = GUILayout.Toolbar(eraseDecor ? 1 : 0, new[] { "Раскидать", "Ластик" }) == 1;
                    brushRadius = EditorGUILayout.Slider("Размер, клеток", brushRadius, 0.5f, 10f);
                    if (!eraseDecor)
                    {
                        scatterDensity = EditorGUILayout.Slider(new GUIContent("Плотность"), scatterDensity, 0.05f, 1f);
                        scatterSpacing = EditorGUILayout.Slider(new GUIContent("Не ближе, клеток"), scatterSpacing, 0.1f, 3f);
                        EditorGUILayout.LabelField("Отмечено рисунков: " + scatterSet.Count, EditorStyles.miniLabel);
                    }
                }
            }

            schemeMarkers = EditorGUILayout.ToggleLeft(new GUIContent("Схема (кружки вместо рисунков)", "Места, детали и деревни — кружками, как раньше; иначе — рисунками пропсов в масштабе игры"), schemeMarkers);
            DrawSelectedObject();
            if (placeMode == PlaceMode.Places && selectedObject >= 0 && selectedObject < Data.Places.Count)
                DrawEntranceInspector(PlaceVisual(Data.Places[selectedObject]));
            else if (placeMode == PlaceMode.Features && selectedObject >= 0 && selectedObject < Data.Features.Count)
                DrawEntranceInspector(Data.Features[selectedObject].Visual);
            DrawEntranceProblems();

            Header("Палитра");
            paletteSearch = EditorGUILayout.TextField(paletteSearch, EditorStyles.toolbarSearchField);
            paletteScroll = EditorGUILayout.BeginScrollView(paletteScroll, GUILayout.MinHeight(160f), GUILayout.MaxHeight(320f));
            foreach (PaletteItem item in Palette)
            {
                if (!string.IsNullOrEmpty(paletteSearch) &&
                    item.Title.IndexOf(paletteSearch, System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.Key.IndexOf(paletteSearch, System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                DrawPaletteItem(item);
            }
            EditorGUILayout.EndScrollView();
            if (placeMode == PlaceMode.Places)
            {
                List<string> missing = new List<string>();
                foreach (PaletteItem item in Palette)
                    if (!string.IsNullOrEmpty(item.Key) && !item.Key.StartsWith(ExploreKeyPrefix) && !Data.Places.Exists(p => p.LocationId == item.Key))
                        missing.Add(item.Title);
                if (missing.Count > 0)
                    EditorGUILayout.HelpBox("Не на карте (в партии не появятся): " + string.Join(", ", missing), MessageType.None);
                if (GUILayout.Button(new GUIContent("Тропы к местам", "От каждого места без дороги рядом — тропа к ближайшей дороге")))
                {
                    Undo.RecordObject(asset, "Редактор карты: тропы к местам");
                    int added = AuthoredWorldMapPlaces.TrailsToPlaces(Data);
                    MarkChanged(true);
                    ShowNotification(new GUIContent(added == 0 ? "Тропы уже есть" : "Добавлено троп: " + added), 1.5);
                }
            }
            EditorGUILayout.HelpBox("Выберите в палитре и кликните по карте или перетащите на карту. Клик по поставленному — выбрать, тянуть — двигать, Del — удалить.", MessageType.None);
        }

        private void DrawPaletteItem(PaletteItem item)
        {
            EditorGUILayout.BeginHorizontal();
            if (placeMode == PlaceMode.Decor && scatterBrush)
            {
                bool on = scatterSet.Contains(item.Key);
                bool now = EditorGUILayout.Toggle(on, GUILayout.Width(16f));
                if (now != on)
                {
                    if (now) scatterSet.Add(item.Key);
                    else scatterSet.Remove(item.Key);
                }
            }
            if (item.Preview != null)
                GUILayout.Label(item.Preview, GUILayout.Width(28f), GUILayout.Height(28f));
            bool selected = selectedPalette == item.Key;
            Rect r = GUILayoutUtility.GetRect(new GUIContent(item.Title, item.Hint), selected ? EditorStyles.boldLabel : EditorStyles.label, GUILayout.Height(item.Preview != null ? 28f : 18f));
            GUI.Label(r, new GUIContent(item.Title, item.Hint), selected ? EditorStyles.boldLabel : EditorStyles.label);
            Event e = Event.current;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
            {
                selectedPalette = item.Key;
                selectedObject = -1;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && r.Contains(e.mousePosition) && selectedPalette == item.Key)
            {
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.SetGenericData(DragKey, ((int)placeMode) + "|" + item.Key);
                DragAndDrop.objectReferences = new Object[0];
                DragAndDrop.StartDrag(item.Title);
                e.Use();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawSelectedObject()
        {
            switch (placeMode)
            {
                case PlaceMode.Places:
                    if (selectedObject < 0 || selectedObject >= Data.Places.Count)
                        return;
                    DrawPlaceInspector(Data.Places[selectedObject]);
                    break;
                case PlaceMode.Features:
                    if (selectedObject < 0 || selectedObject >= Data.Features.Count)
                        return;
                    {
                        AuthoredFeature f = Data.Features[selectedObject];
                        Header("Деталь");
                        EditorGUI.BeginChangeCheck();
                        string name = EditorGUILayout.TextField("Название", f.Name);
                        EditorGUILayout.LabelField("Описание");
                        string description = EditorGUILayout.TextArea(f.Description, GUILayout.MinHeight(40f));
                        string visual = EditorGUILayout.TextField(new GUIContent("Рисунок", "ID набора MapLab: A, A*7, A+B"), f.Visual);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(asset, "Редактор карты: деталь");
                            f.Name = name;
                            f.Description = description;
                            f.Visual = visual;
                            MarkChanged(true);
                        }
                        DrawViewSlots(f.Visual, id =>
                        {
                            Undo.RecordObject(asset, "Редактор карты: ракурс детали");
                            f.Visual = id;
                            MarkChanged(true);
                        });
                    }
                    break;
                case PlaceMode.Decor:
                    if (selectedObject < 0 || selectedObject >= Data.Decor.Count)
                        return;
                    Header("Рисунок");
                    {
                        AuthoredDecor d = Data.Decor[selectedObject];
                        EditorGUILayout.LabelField(d.Visual);
                        DrawViewSlots(d.Visual, id =>
                        {
                            Undo.RecordObject(asset, "Редактор карты: ракурс рисунка");
                            d.Visual = id;
                            MarkChanged(true);
                        });
                    }
                    break;
            }
            if (GUILayout.Button("Удалить (Del)"))
                DeleteSelectedObject();
        }

        private void DrawPlaceInspector(AuthoredPlace place)
        {
            Header(!string.IsNullOrEmpty(place.ExplorationKindId) ? "Вид места: " + ExplorationKindName(place.ExplorationKindId)
                : string.IsNullOrEmpty(place.LocationId) ? "Своё место" : "Место Базы карты: " + place.LocationId);
            if (!string.IsNullOrEmpty(place.ExplorationKindId))
                EditorGUILayout.HelpBox("Пустое название — в каждой партии случайное из пула названий вида. Исследование внутри — точки, встречи и картинки этого вида.", MessageType.None);
            EditorGUI.BeginChangeCheck();
            bool custom = string.IsNullOrEmpty(place.LocationId);
            string name = place.Name, description = place.Description, threat = place.Threat;
            double hours = place.ExplorationHours;
            int supply = place.RewardArmySupply, gold = place.RewardArmyGold;
            if (custom)
            {
                name = EditorGUILayout.TextField("Название", place.Name);
                EditorGUILayout.LabelField("Описание");
                description = EditorGUILayout.TextArea(place.Description, GUILayout.MinHeight(40f));
                threat = EditorGUILayout.TextField(new GUIContent("Угроза", "низкая, средняя, высокая …"), place.Threat);
                hours = EditorGUILayout.Slider(new GUIContent("Исследование, ч"), (float)place.ExplorationHours, 0f, 12f);
                supply = EditorGUILayout.IntSlider("Награда: припасы", place.RewardArmySupply, 0, 50);
                gold = EditorGUILayout.IntSlider("Награда: серебро", place.RewardArmyGold, 0, 50);
            }
            else
                EditorGUILayout.HelpBox("Название, описание и содержание — из Базы карты и истории места.", MessageType.None);
            bool hidden = EditorGUILayout.Toggle(new GUIContent("Скрыто до находки", "Не видно на карте, пока отряд его не найдёт"), place.Hidden);
            string visual = EditorGUILayout.TextField(new GUIContent("Рисунок", "ID набора MapLab; пусто — по виду места"), place.Visual);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(asset, "Редактор карты: место");
                place.Name = name;
                place.Description = description;
                place.Threat = threat;
                place.ExplorationHours = hours;
                place.RewardArmySupply = supply;
                place.RewardArmyGold = gold;
                place.Hidden = hidden;
                place.Visual = visual;
                MarkChanged(true);
            }
            if (string.IsNullOrWhiteSpace(place.Visual))
                EditorGUILayout.HelpBox("Чтобы выбрать или подгрузить ракурсы, впишите ID рисунка (например, Cave_Entrance_A).", MessageType.None);
            DrawViewSlots(place.Visual, id =>
            {
                Undo.RecordObject(asset, "Редактор карты: ракурс места");
                place.Visual = id;
                MarkChanged(true);
            });
            if (custom)
                EditorGUILayout.HelpBox("Описание места не утверждает его историю: новые факты мира — сначала в LORE.", MessageType.None);
        }

        // ---------------- Холст ----------------

        private AuthoredPoint ObjectPoint(int index)
        {
            switch (placeMode)
            {
                case PlaceMode.Features: return Data.Features[index].At;
                case PlaceMode.Decor: return Data.Decor[index].At;
                default: return Data.Places[index].At;
            }
        }

        private int ObjectCount => placeMode == PlaceMode.Features ? Data.Features.Count : placeMode == PlaceMode.Decor ? Data.Decor.Count : Data.Places.Count;

        private int HitObject(double px, double py)
        {
            double pick = PickPixels * 1.4 * CanvasPerScreenPixel;
            int best = -1;
            // Рисунки: попадание по самому рисунку (ближний к зрителю — поверх).
            if (placeMode != PlaceMode.Decor && !schemeMarkers)
            {
                int top = -1;
                float topY = float.MinValue;
                for (int i = 0; i < ObjectCount; i++)
                {
                    AuthoredPoint p = ObjectPoint(i);
                    string visual = placeMode == PlaceMode.Features ? Data.Features[i].Visual : PlaceVisual(Data.Places[i]);
                    if (HitProp(px, py, p.X, p.Y, visual) && p.Y > topY)
                    {
                        top = i;
                        topY = p.Y;
                    }
                }
                if (top >= 0)
                    return top;
            }
            for (int i = 0; i < ObjectCount; i++)
            {
                AuthoredPoint p = ObjectPoint(i);
                double d = AuthoredWorldMapLines.Dist(px, py, p.X, p.Y);
                if (d < pick)
                {
                    pick = d;
                    best = i;
                }
            }
            return best;
        }

        private bool dragUndoRecorded;
        private Vector2 dragGrab;

        private void PlacePointerDown(double px, double py)
        {
            dragGrab = Vector2.zero;
            if (placeMode == PlaceMode.Decor && scatterBrush)
            {
                PlacePointerDrag(px, py);
                return;
            }
            int hit = HitObject(px, py);
            if (hit >= 0)
            {
                selectedObject = hit;
                draggingObject = true;
                dragUndoRecorded = false;
                dragGrab = new Vector2((float)px - ObjectPoint(hit).X, (float)py - ObjectPoint(hit).Y);
                Repaint();
                return;
            }
            if (selectedPalette == null)
            {
                ShowNotification(new GUIContent("Выберите в палитре, что поставить"), 1.5);
                dragging = false;
                return;
            }
            AddFromPalette(placeMode, selectedPalette, px, py);
            draggingObject = true;
        }

        private void PlacePointerDrag(double px, double py)
        {
            if (placeMode == PlaceMode.Decor && scatterBrush)
            {
                Undo.RecordObject(asset, "Редактор карты: раскидка");
                if (eraseDecor)
                    AuthoredWorldMapPlaces.EraseDecor(Data, px, py, brushRadius);
                else
                {
                    if (scatterSet.Count == 0)
                    {
                        ShowNotification(new GUIContent("Отметьте рисунки в палитре"), 1.5);
                        dragging = false;
                        return;
                    }
                    int count = Mathf.Max(1, Mathf.RoundToInt(scatterDensity * brushRadius * brushRadius));
                    AuthoredWorldMapPlaces.Scatter(Data, Layout, new List<string>(scatterSet), px, py, brushRadius, count, scatterSpacing, scatterRandom);
                }
                MarkChanged(true);
                return;
            }
            if (!draggingObject || selectedObject < 0 || selectedObject >= ObjectCount)
                return;
            // 06.12.2026: одна запись отмены на перетаскивание и лёгкая правка:
            // положение объекта не меняет местность — без пересборки схемы.
            if (!dragUndoRecorded)
            {
                Undo.RecordObject(asset, "Редактор карты: двигать");
                dragUndoRecorded = true;
            }
            AuthoredPoint p = ObjectPoint(selectedObject);
            p.X = (float)px - dragGrab.x;
            p.Y = (float)py - dragGrab.y;
            MarkObjectsMoved();
        }

        private void AddFromPalette(PlaceMode mode, string key, double px, double py)
        {
            Undo.RecordObject(asset, "Редактор карты: поставить");
            AuthoredPoint at = new AuthoredPoint(px, py);
            switch (mode)
            {
                case PlaceMode.Places:
                    if (key != null && key.StartsWith(ExploreKeyPrefix))
                        Data.Places.Add(new AuthoredPlace { At = at, ExplorationKindId = key.Substring(ExploreKeyPrefix.Length), Threat = "неизвестна" });
                    else
                        Data.Places.Add(new AuthoredPlace { At = at, LocationId = key ?? string.Empty, Threat = string.IsNullOrEmpty(key) ? "неизвестна" : string.Empty });
                    break;
                case PlaceMode.Features:
                {
                    WorldMapLandmarkRule rule = WorldMapVisualRuntime.LoadGenerator()?.Settings?.Features?.Find(r => r != null && r.Id == key);
                    Data.Features.Add(new AuthoredFeature
                    {
                        At = at,
                        RuleId = key,
                        Name = rule?.Name ?? key,
                        Description = rule?.Description ?? string.Empty,
                        Visual = rule?.Visual ?? string.Empty
                    });
                    break;
                }
                default:
                    Data.Decor.Add(new AuthoredDecor { At = at, Visual = key });
                    break;
            }
            placeMode = mode;
            selectedObject = ObjectCount - 1;
            MarkChanged(true);
        }

        private void DeleteSelectedObject()
        {
            if (selectedObject < 0 || selectedObject >= ObjectCount)
                return;
            Undo.RecordObject(asset, "Редактор карты: удалить");
            switch (placeMode)
            {
                case PlaceMode.Features: Data.Features.RemoveAt(selectedObject); break;
                case PlaceMode.Decor: Data.Decor.RemoveAt(selectedObject); break;
                default: Data.Places.RemoveAt(selectedObject); break;
            }
            selectedObject = -1;
            MarkChanged(true);
        }

        // Перетаскивание из палитры на холст (работает при любом инструменте).
        private void HandlePaletteDrop(Event e)
        {
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform)
                return;
            if (!(DragAndDrop.GetGenericData(DragKey) is string payload) || !canvasRect.Contains(e.mousePosition))
                return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform && ScreenToCanvas(e.mousePosition, out double px, out double py))
            {
                DragAndDrop.AcceptDrag();
                int bar = payload.IndexOf('|');
                PlaceMode mode = (PlaceMode)int.Parse(payload.Substring(0, bar));
                SelectTool(Tool.Places);
                AddFromPalette(mode, payload.Substring(bar + 1), px, py);
            }
            e.Use();
        }

        // ---------------- Рисунок на схеме ----------------

        private void DrawPlaces(Rect local)
        {
            WorldMapHexGrid g = Data.Grid;
            float hexPx = local.width / Mathf.Max(1, Data.Columns);
            bool mine = tool == Tool.Places;
            if (Event.current.type == EventType.Repaint)
                for (int i = 0; i < Data.Decor.Count; i++)
                {
                    AuthoredDecor d = Data.Decor[i];
                    Vector2 p = CanvasToLocal(local, g, d.At.X, d.At.Y);
                    Texture2D t = ArtPreview(d.Visual);
                    float size = Mathf.Max(6f, hexPx * 0.7f);
                    if (t != null)
                        GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size, size, size), t, ScaleMode.ScaleToFit);
                    else
                        Disc(p, Mathf.Max(2f, hexPx * 0.12f), new Color(0.3f, 0.3f, 0.3f, 0.8f));
                    if (mine && placeMode == PlaceMode.Decor && selectedObject == i)
                        Ring(p, size * 0.6f, new Color(1f, 0.85f, 0.3f));
                }

            GUIStyle label = PropLabel;
            for (int i = 0; i < Data.Features.Count; i++)
            {
                AuthoredFeature f = Data.Features[i];
                bool featureSelected = mine && placeMode == PlaceMode.Features && selectedObject == i;
                if (DrawProp(local, g, f.At.X, f.At.Y, f.Visual, featureSelected, hexPx > 10f ? f.Name : null, "f" + i))
                    continue;
                Vector2 p = CanvasToLocal(local, g, f.At.X, f.At.Y);
                float r = Mathf.Max(4f, hexPx * 0.25f);
                Disc(p, r + 1.5f, new Color(0f, 0f, 0f, 0.8f));
                Disc(p, r, new Color(0.35f, 0.7f, 0.65f));
                if (mine && placeMode == PlaceMode.Features && selectedObject == i)
                    Ring(p, r * 1.8f, new Color(1f, 0.85f, 0.3f));
                if (hexPx > 10f)
                    GUI.Label(new Rect(p.x - 70f, p.y + r, 140f, 14f), f.Name, label);
            }
            for (int i = 0; i < Data.Places.Count; i++)
            {
                AuthoredPlace place = Data.Places[i];
                bool placeSelected = mine && placeMode == PlaceMode.Places && selectedObject == i;
                if (DrawProp(local, g, place.At.X, place.At.Y, PlaceVisual(place), placeSelected, AuthoredWorldMapPlaces.DisplayName(place, i), "p" + i))
                    continue;
                Vector2 p = CanvasToLocal(local, g, place.At.X, place.At.Y);
                float r = Mathf.Max(6f, hexPx * 0.45f);
                Disc(p, r + 2f, new Color(0f, 0f, 0f, 0.85f));
                Disc(p, r, place.Hidden ? new Color(0.55f, 0.45f, 0.6f) : new Color(0.75f, 0.35f, 0.25f));
                if (mine && placeMode == PlaceMode.Places && selectedObject == i)
                    Ring(p, r * 1.6f, new Color(1f, 0.85f, 0.3f));
                GUI.Label(new Rect(p.x - 80f, p.y + r + 1f, 160f, 16f), AuthoredWorldMapPlaces.DisplayName(place, i), label);
            }
            if (mine && draggingObject && placeMode != PlaceMode.Decor && selectedObject >= 0 && selectedObject < ObjectCount)
                DrawDragCell(local, ObjectPoint(selectedObject).X, ObjectPoint(selectedObject).Y);
        }
    }
}
