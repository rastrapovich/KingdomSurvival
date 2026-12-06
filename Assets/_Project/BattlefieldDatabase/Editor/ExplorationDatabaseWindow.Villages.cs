using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.SettlementDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.BattlefieldDatabase.Editor
{
    // 06.12.2026: вид места «Деревня» — фон (перетаскиванием), точки на рисунке
    // и жители. Дела точек — действия профиля Базы поселений; торговцы, цены,
    // корчма и доска правятся там.
    public sealed partial class ExplorationDatabaseWindow
    {
        private enum PlaceFilter { All, Places, Villages }
        private static readonly string[] PlaceFilterNames = { "Все", "Места", "Деревни" };
        private PlaceFilter placeFilter;
        private int selectedVillage = -1;
        private int selectedVillagePoint = -1;
        private int draggingVillagePoint = -1;

        private bool ShowPlaceSchemes => placeFilter != PlaceFilter.Villages;

        private void DrawPlaceFilter()
        {
            placeFilter = (PlaceFilter)GUILayout.Toolbar((int)placeFilter, PlaceFilterNames, EditorStyles.toolbarButton);
            EditorGUILayout.Space(2f);
        }

        // Деревни — в том же списке мест, ниже видов мест.
        private void DrawVillageList()
        {
            if (placeFilter == PlaceFilter.Places)
                return;
            database.villages ??= new List<ExplorationVillageEntry>();
            if (placeFilter == PlaceFilter.All && database.villages.Count > 0)
                EditorGUILayout.LabelField("Деревни", EditorStyles.boldLabel);
            for (int i = 0; i < database.villages.Count; i++)
            {
                ExplorationVillageEntry village = database.villages[i];
                if (village == null)
                    continue;
                string where = village.Template ? "шаблон безымянных деревень"
                    : village.WorldLocationIds.Count > 0 ? "мест на карте: " + village.WorldLocationIds.Count
                    : village.SettlementProfileIds.Count > 0 ? "профиль: " + string.Join(", ", village.SettlementProfileIds)
                    : "не назначена";
                GUIStyle style = new GUIStyle(i == selectedVillage ? EditorStyles.helpBox : GUI.skin.button)
                {
                    fixedHeight = 0f, alignment = TextAnchor.MiddleLeft, wordWrap = true, richText = false,
                    padding = new RectOffset(8, 6, 4, 4), fontSize = 11
                };
                if (GUILayout.Button("⌂ " + village.DisplayName + "\n" + where, style, GUILayout.Height(40f), GUILayout.ExpandWidth(true)))
                {
                    selectedVillage = i;
                    selectedScheme = -1;
                    selectedVillagePoint = -1;
                    GUI.FocusControl(null);
                }
            }
            EditorGUILayout.Space();
            if (GUILayout.Button("+ Деревня"))
            {
                Undo.RecordObject(database, "Деревня");
                database.villages.Add(new ExplorationVillageEntry { Id = "village." + System.Guid.NewGuid().ToString("N").Substring(0, 8) });
                EditorUtility.SetDirty(database);
                serialized.Update();
                selectedVillage = database.villages.Count - 1;
                selectedScheme = -1;
            }
            GUI.enabled = selectedVillage >= 0 && selectedVillage < database.villages.Count;
            if (GUILayout.Button("Удалить деревню") && GUI.enabled &&
                EditorUtility.DisplayDialog("Удалить деревню", "Удалить «" + database.villages[selectedVillage].DisplayName + "»?", "Удалить", "Отмена"))
            {
                Undo.RecordObject(database, "Удалить деревню");
                database.villages.RemoveAt(selectedVillage);
                EditorUtility.SetDirty(database);
                serialized.Update();
                selectedVillage = -1;
            }
            GUI.enabled = true;
        }

        private bool VillageSelected => selectedVillage >= 0 && database.villages != null && selectedVillage < database.villages.Count;

        private void DrawVillageEditor(ExplorationVillageEntry village)
        {
            EditorGUI.BeginChangeCheck();
            Undo.RecordObject(database, "Деревня");
            EditorGUILayout.LabelField("Деревня", EditorStyles.largeLabel);
            EditorGUILayout.LabelField("ID", village.Id, EditorStyles.miniLabel);
            village.DisplayName = EditorGUILayout.TextField("Название", village.DisplayName);
            village.Template = EditorGUILayout.Toggle(new GUIContent("Шаблон безымянных", "Действует для деревень без своей записи."), village.Template);
            village.SettlementProfileIds = IdList("Профили Базы поселений", village.SettlementProfileIds, "ID профилей через запятую (сюжетная деревня).");
            village.WorldLocationIds = IdList("Места карты", village.WorldLocationIds, "ID мест карты через запятую.");
            EditorGUILayout.HelpBox("Дела точек (торговля, корчма, доска…) — действия профиля Базы поселений. Торговцы, цены, корчма и доска правятся там.", MessageType.None);

            // Фон: поле или файл/ассет, брошенный на рисунок.
            EditorGUILayout.Space();
            Texture2D picked = (Texture2D)EditorGUILayout.ObjectField("Фон деревни", village.Background, typeof(Texture2D), false);
            if (picked != village.Background)
                village.Background = picked != null ? EnsureInResources(picked) : null;
            DrawVillagePreview(village);

            DrawVillagePoints(village);
            DrawVillageResidents(village);
            if (EditorGUI.EndChangeCheck())
                EditorUtility.SetDirty(database);
        }

        private static List<string> IdList(string label, List<string> ids, string tooltip)
        {
            string joined = string.Join(", ", ids ?? new List<string>());
            string edited = EditorGUILayout.TextField(new GUIContent(label, tooltip), joined);
            if (edited == joined)
                return ids ?? new List<string>();
            return edited.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).Distinct().ToList();
        }

        // Рисунок с точками: клик ставит выбранную точку, точки тащатся мышью.
        private void DrawVillagePreview(ExplorationVillageEntry village)
        {
            float width = Mathf.Min(position.width - 300f, 720f);
            float aspect = village.Background != null && village.Background.height > 0 ? (float)village.Background.width / village.Background.height : 1.6f;
            Rect rect = GUILayoutUtility.GetRect(width, width / aspect, GUILayout.ExpandWidth(false));
            Texture2D dropped = DropBackgroundFile(rect);
            if (dropped != null)
            {
                village.Background = dropped;
                EditorUtility.SetDirty(database);
            }
            if (village.Background != null)
                GUI.DrawTexture(rect, village.Background, ScaleMode.StretchToFill);
            else
            {
                EditorGUI.DrawRect(rect, new Color(0.16f, 0.15f, 0.13f));
                GUI.Label(rect, "Перетащите сюда картинку деревни (PNG/JPG/TGA/PSD или ассет)", new GUIStyle(EditorStyles.centeredGreyMiniLabel) { wordWrap = true });
            }
            Event e = Event.current;
            for (int i = 0; i < village.Points.Count; i++)
            {
                ExplorationVillagePoint point = village.Points[i];
                Vector2 at = new Vector2(rect.x + point.Position.x * rect.width, rect.y + point.Position.y * rect.height);
                Rect dot = new Rect(at.x - 7f, at.y - 7f, 14f, 14f);
                Color color = i == selectedVillagePoint ? new Color(1f, 0.85f, 0.3f) : string.IsNullOrEmpty(point.ActionId) ? new Color(0.6f, 0.85f, 1f) : new Color(0.95f, 0.95f, 0.9f);
                EditorGUI.DrawRect(dot, Color.black);
                EditorGUI.DrawRect(new Rect(dot.x + 2f, dot.y + 2f, 10f, 10f), color);
                GUI.Label(new Rect(at.x + 9f, at.y - 9f, 180f, 18f), point.Title, EditorStyles.whiteMiniLabel);
                if (e.type == EventType.MouseDown && e.button == 0 && dot.Contains(e.mousePosition))
                {
                    selectedVillagePoint = i;
                    draggingVillagePoint = i;
                    e.Use();
                }
            }
            if (draggingVillagePoint >= 0 && draggingVillagePoint < village.Points.Count && e.type == EventType.MouseDrag)
            {
                village.Points[draggingVillagePoint].Position = ToImage(rect, e.mousePosition);
                EditorUtility.SetDirty(database);
                e.Use();
            }
            if (e.type == EventType.MouseUp)
                draggingVillagePoint = -1;
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition) && selectedVillagePoint >= 0 && selectedVillagePoint < village.Points.Count)
            {
                village.Points[selectedVillagePoint].Position = ToImage(rect, e.mousePosition);
                EditorUtility.SetDirty(database);
                e.Use();
            }
            EditorGUILayout.LabelField("Выберите точку и щёлкните по рисунку, или тащите точку мышью.", EditorStyles.miniLabel);
        }

        private static Vector2 ToImage(Rect rect, Vector2 mouse) =>
            new Vector2(Mathf.Clamp01((mouse.x - rect.x) / rect.width), Mathf.Clamp01((mouse.y - rect.y) / rect.height));

        // Действия профилей деревни (для выбора дела точки).
        private static List<(string Id, string Label)> VillageActions(ExplorationVillageEntry village)
        {
            List<(string, string)> result = new List<(string, string)>();
            SettlementDatabaseAsset settlements = SettlementDatabaseRuntime.Load();
            if (settlements == null)
                return result;
            IEnumerable<SettlementProfileEntry> entries = settlements.profiles ?? new List<SettlementProfileEntry>();
            foreach (SettlementProfileEntry entry in entries)
            {
                if (entry?.Data?.Actions == null)
                    continue;
                bool own = village.SettlementProfileIds.Contains(entry.Data.Id);
                if (!own && !(village.Template && entry.Data.Kind == SettlementKind.Village))
                    continue;
                foreach (SettlementActionDefinition action in entry.Data.Actions)
                    if (action != null && !string.IsNullOrEmpty(action.Id) && !result.Any(r => r.Item1 == action.Id))
                        result.Add((action.Id, action.Label + "  (" + action.Id + ")"));
            }
            return result;
        }

        private void DrawVillagePoints(ExplorationVillageEntry village)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Точки", EditorStyles.boldLabel);
            List<(string Id, string Label)> actions = VillageActions(village);
            List<string> actionIds = new List<string> { string.Empty };
            List<string> actionNames = new List<string> { "— без дела (житель или место)" };
            foreach ((string id, string label) in actions)
            {
                actionIds.Add(id);
                actionNames.Add(label);
            }
            for (int i = 0; i < village.Points.Count; i++)
            {
                ExplorationVillagePoint point = village.Points[i];
                EditorGUILayout.BeginHorizontal(i == selectedVillagePoint ? EditorStyles.helpBox : GUIStyle.none);
                if (GUILayout.Toggle(i == selectedVillagePoint, GUIContent.none, GUILayout.Width(16f)) && i != selectedVillagePoint)
                    selectedVillagePoint = i;
                point.Title = EditorGUILayout.TextField(point.Title, GUILayout.Width(160f));
                int index = actionIds.IndexOf(point.ActionId ?? string.Empty);
                if (index < 0)
                {
                    actionIds.Add(point.ActionId);
                    actionNames.Add(point.ActionId + " (нет в профиле)");
                    index = actionIds.Count - 1;
                }
                point.ActionId = actionIds[EditorGUILayout.Popup(index, actionNames.ToArray())];
                EditorGUILayout.LabelField(point.Position.x.ToString("0.00") + " × " + point.Position.y.ToString("0.00"), GUILayout.Width(80f));
                if (GUILayout.Button("✕", GUILayout.Width(22f)))
                {
                    village.Points.RemoveAt(i);
                    selectedVillagePoint = -1;
                    GUIUtility.ExitGUI();
                }
                EditorGUILayout.EndHorizontal();
            }
            if (GUILayout.Button("+ Точка", GUILayout.Width(120f)))
            {
                village.Points.Add(new ExplorationVillagePoint { Id = "pt." + System.Guid.NewGuid().ToString("N").Substring(0, 6), Position = new Vector2(0.5f, 0.6f) });
                selectedVillagePoint = village.Points.Count - 1;
            }
        }

        private void DrawVillageResidents(ExplorationVillageEntry village)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Жители", EditorStyles.boldLabel);
            List<string> pointIds = new List<string> { string.Empty };
            List<string> pointNames = new List<string> { "— без точки" };
            foreach (ExplorationVillagePoint point in village.Points)
            {
                pointIds.Add(point.Id);
                pointNames.Add(point.Title);
            }
            for (int i = 0; i < village.Residents.Count; i++)
            {
                ExplorationVillageResident resident = village.Residents[i];
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                Rect portraitRect = GUILayoutUtility.GetRect(64f, 64f, GUILayout.Width(64f), GUILayout.Height(64f));
                Texture2D dropped = DropBackgroundFile(portraitRect);
                if (dropped != null)
                    resident.Portrait = dropped;
                if (resident.Portrait != null)
                    GUI.DrawTexture(portraitRect, resident.Portrait, ScaleMode.ScaleAndCrop);
                else
                {
                    EditorGUI.DrawRect(portraitRect, new Color(0.2f, 0.19f, 0.17f));
                    GUI.Label(portraitRect, "портрет\n(перетащить)", EditorStyles.centeredGreyMiniLabel);
                }
                EditorGUILayout.BeginVertical();
                resident.Name = EditorGUILayout.TextField("Имя", resident.Name);
                resident.Role = EditorGUILayout.TextField("Роль", resident.Role);
                Texture2D picked = (Texture2D)EditorGUILayout.ObjectField("Портрет", resident.Portrait, typeof(Texture2D), false);
                if (picked != resident.Portrait)
                    resident.Portrait = picked != null ? EnsureInResources(picked) : null;
                EditorGUILayout.EndVertical();
                if (GUILayout.Button("✕", GUILayout.Width(22f)))
                {
                    village.Residents.RemoveAt(i);
                    GUIUtility.ExitGUI();
                }
                EditorGUILayout.EndHorizontal();
                int pointIndex = Mathf.Max(0, pointIds.IndexOf(resident.PointId ?? string.Empty));
                resident.PointId = pointIds[EditorGUILayout.Popup("Точка", pointIndex, pointNames.ToArray())];
                resident.DialogueId = EditorGUILayout.TextField(new GUIContent("Разговор", "ID разговора Базы диалогов; пусто — приветствие."), resident.DialogueId);
                resident.MerchantId = EditorGUILayout.TextField(new GUIContent("Торговец", "ID торговца профиля Базы поселений; пусто — не торгует."), resident.MerchantId);
                EditorGUILayout.LabelField("Приветствие (если нет разговора)");
                resident.Greeting = EditorGUILayout.TextArea(resident.Greeting, GUILayout.MinHeight(36f));
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("+ Житель", GUILayout.Width(120f)))
                village.Residents.Add(new ExplorationVillageResident { Id = "res." + System.Guid.NewGuid().ToString("N").Substring(0, 6) });
        }
    }
}
