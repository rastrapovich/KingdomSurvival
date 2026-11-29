using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.DialogueDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.BattlefieldDatabase.Editor
{
    // Окно «Исследование места» (бриф 30.11.2026, §6–7): таблица «Ситуации
    // исследования» с фильтром по локации и этапу и схема места (этапы,
    // связи, точки на рисунке — перетаскиванием). Правки — с Undo, проверка —
    // ExplorationValidator. Композицию экрана правит UI Конструктор; здесь —
    // содержание. Открывается из Базы локаций или меню.
    public sealed class ExplorationDatabaseWindow : EditorWindow
    {
        private enum Tab { Situations, Scheme }

        private ExplorationDatabaseAsset database;
        private SerializedObject serialized;
        private Tab tab;
        private string locationId = string.Empty;
        private string stageFilter = string.Empty;
        private bool showDisabled = true;
        private int selectedSituation = -1;
        private int selectedStage = -1;
        private Vector2 listScroll;
        private Vector2 detailScroll;
        private Vector2 schemeScroll;
        private List<string> lastErrors = new List<string>();
        private int draggingStage = -1;

        [MenuItem("Kingdom Survival/Исследование места (схемы и ситуации)")]
        public static void OpenWindow() => Open(null);

        public static void Open(string localLocationId)
        {
            ExplorationDatabaseWindow window = GetWindow<ExplorationDatabaseWindow>();
            window.titleContent = new GUIContent("Исследование места");
            window.minSize = new Vector2(900f, 520f);
            window.LoadDatabase();
            if (!string.IsNullOrEmpty(localLocationId))
                window.locationId = localLocationId;
            window.Show();
        }

        private void OnEnable() => LoadDatabase();

        private void LoadDatabase()
        {
            database = AssetDatabase.LoadAssetAtPath<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.AssetPath);
            serialized = database != null ? new SerializedObject(database) : null;
            if (database != null && string.IsNullOrEmpty(locationId) && database.schemes.Count > 0)
                locationId = database.schemes[0].Id;
        }

        private void OnGUI()
        {
            if (database == null)
            {
                EditorGUILayout.HelpBox("База исследования не найдена: " + ExplorationDatabaseAsset.AssetPath +
                                        ". Она создаётся сама при загрузке редактора (модуль свободной игры).", MessageType.Warning);
                if (GUILayout.Button("Обновить"))
                    LoadDatabase();
                return;
            }
            serialized.Update();
            DrawToolbar();
            if (tab == Tab.Situations)
                DrawSituations();
            else
                DrawScheme();
            DrawErrors();
            if (serialized.ApplyModifiedProperties())
                ExplorationDatabaseAsset.ApplyToCatalog();
        }

        // ------------------------------------------------------------------

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            tab = (Tab)GUILayout.Toolbar((int)tab, new[] { "Ситуации исследования", "Схема места" }, EditorStyles.toolbarButton, GUILayout.Width(320f));
            GUILayout.Space(12f);
            List<string> ids = database.schemes.Where(item => item != null).Select(item => item.Id).ToList();
            List<string> names = database.schemes.Where(item => item != null).Select(item => item.DisplayName + "  (" + item.Id + ")").ToList();
            int index = Mathf.Max(0, ids.IndexOf(locationId));
            if (ids.Count > 0)
            {
                int picked = EditorGUILayout.Popup(index, names.ToArray(), EditorStyles.toolbarPopup, GUILayout.Width(300f));
                if (picked != index || locationId != ids[picked])
                {
                    locationId = ids[picked];
                    selectedSituation = -1;
                    selectedStage = -1;
                    stageFilter = string.Empty;
                }
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Проверить", EditorStyles.toolbarButton, GUILayout.Width(90f)))
                Validate();
            EditorGUILayout.EndHorizontal();
        }

        private ExplorationSchemeDefinition Scheme => database.FindScheme(locationId);

        private void Validate()
        {
            DialogueDatabaseAsset dialogues = Resources.Load<DialogueDatabaseAsset>(DialogueDatabaseAsset.ResourcesPath);
            LocalLocationDatabaseAsset.ApplyToCatalog();
            lastErrors = new List<string>();
            foreach (ExplorationSchemeDefinition scheme in database.schemes)
                lastErrors.AddRange(ExplorationValidator.Validate(scheme, database.situations, id => dialogues != null && dialogues.FindDialogue(id) != null));
            HashSet<string> seen = new HashSet<string>();
            foreach (ExplorationSituationDefinition situation in database.situations)
            {
                if (situation != null && !string.IsNullOrEmpty(situation.Id) && !seen.Add(situation.Id))
                    lastErrors.Add("Ситуация " + situation.Id + ": дубль ID в таблице.");
                if (situation != null && database.FindScheme(situation.LocationId) == null)
                    lastErrors.Add("Ситуация " + situation.Id + ": неверная ссылка на локацию " + situation.LocationId + ".");
            }
            if (lastErrors.Count == 0)
                lastErrors.Add("Ошибок нет.");
        }

        private void DrawErrors()
        {
            if (lastErrors.Count == 0)
                return;
            bool ok = lastErrors.Count == 1 && lastErrors[0] == "Ошибок нет.";
            EditorGUILayout.HelpBox(string.Join("\n", lastErrors), ok ? MessageType.Info : MessageType.Error);
        }

        // ------------------------------------------------------------------
        // Ситуации
        // ------------------------------------------------------------------

        private void DrawSituations()
        {
            SerializedProperty rows = serialized.FindProperty("situations");
            ExplorationSchemeDefinition scheme = Scheme;
            EditorGUILayout.BeginHorizontal();
            List<string> stages = new List<string> { "(все этапы)" };
            if (scheme != null)
                stages.AddRange(scheme.Stages.Where(item => item != null).Select(item => item.Id));
            int stageIndex = Mathf.Max(0, stages.IndexOf(stageFilter));
            stageIndex = EditorGUILayout.Popup("Этап", stageIndex, stages.ToArray(), GUILayout.Width(360f));
            stageFilter = stageIndex == 0 ? string.Empty : stages[stageIndex];
            showDisabled = EditorGUILayout.ToggleLeft("Показывать выключенные", showDisabled, GUILayout.Width(180f));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+ Строка", GUILayout.Width(90f)))
                AddSituation(rows, null);
            GUI.enabled = selectedSituation >= 0 && selectedSituation < rows.arraySize;
            if (GUILayout.Button("Дублировать", GUILayout.Width(100f)))
                AddSituation(rows, database.situations[selectedSituation]);
            if (GUILayout.Button("Удалить", GUILayout.Width(80f)) &&
                EditorUtility.DisplayDialog("Удалить строку", "Удалить строку? Уже выданный партиям итог останется в их сохранениях.", "Удалить", "Отмена"))
            {
                rows.DeleteArrayElementAtIndex(selectedSituation);
                selectedSituation = -1;
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            listScroll = EditorGUILayout.BeginScrollView(listScroll, GUILayout.Width(Mathf.Max(380f, position.width * 0.45f)));
            for (int i = 0; i < database.situations.Count; i++)
            {
                ExplorationSituationDefinition row = database.situations[i];
                if (row == null || row.LocationId != locationId || (!showDisabled && !row.Enabled))
                    continue;
                if (!string.IsNullOrEmpty(stageFilter) && !row.AllowsStage(stageFilter))
                    continue;
                string stage = string.IsNullOrEmpty(row.StageId) ? "любой" : row.StageId;
                string label = (row.Enabled ? "● " : "○ ") + row.Id + "  ·  " + row.Title + "\n   " + stage + " · " +
                               (row.Mode == ExplorationSituationMode.Fixed ? "фиксированная" : "пул, вес " + row.Weight) + " · " + EffectName(row.Effect) +
                               (row.Minutes >= 0 ? " · " + row.Minutes + " мин" : string.Empty);
                GUIStyle style = new GUIStyle(i == selectedSituation ? EditorStyles.helpBox : EditorStyles.label) { wordWrap = true, richText = false };
                if (GUILayout.Button(label, style))
                {
                    selectedSituation = i;
                    GUI.FocusControl(null);
                }
            }
            EditorGUILayout.EndScrollView();

            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            if (selectedSituation >= 0 && selectedSituation < rows.arraySize)
            {
                SerializedProperty row = rows.GetArrayElementAtIndex(selectedSituation);
                foreach (string field in new[]
                         {
                             "Id", "Title", "Enabled", "LocationId", "StageId", "AllowedStageIds", "Mode", "Conditions", "Weight",
                             "Teaser", "Description", "ResultText", "ResultVariants", "DialogueId", "Minutes", "Effect", "Amount",
                             "EffectParam", "Repeat", "AuthorNote"
                         })
                {
                    SerializedProperty property = row.FindPropertyRelative(field);
                    if (property == null)
                        continue;
                    if (property.propertyType == SerializedPropertyType.String && (field == "Description" || field == "ResultText" || field == "AuthorNote"))
                    {
                        EditorGUILayout.LabelField(FieldLabel(field));
                        property.stringValue = EditorGUILayout.TextArea(property.stringValue, GUILayout.MinHeight(44f));
                    }
                    else
                        EditorGUILayout.PropertyField(property, new GUIContent(FieldLabel(field)), true);
                }
            }
            else
                EditorGUILayout.HelpBox("Выберите строку слева. Строки фильтруются по выбранной локации и этапу.", MessageType.None);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndHorizontal();
        }

        private void AddSituation(SerializedProperty rows, ExplorationSituationDefinition source)
        {
            Undo.RecordObject(database, "Строка ситуации");
            ExplorationSituationDefinition copy = source != null
                ? JsonUtility.FromJson<ExplorationSituationDefinition>(JsonUtility.ToJson(source))
                : new ExplorationSituationDefinition { LocationId = locationId, StageId = stageFilter, Title = "Новая ситуация" };
            string baseId = (source != null ? source.Id : locationId + ".situation") + ".";
            int n = 1;
            while (database.situations.Exists(item => item != null && item.Id == baseId + n))
                n++;
            copy.Id = baseId + n;
            database.situations.Add(copy);
            EditorUtility.SetDirty(database);
            serialized.Update();
            selectedSituation = database.situations.Count - 1;
        }

        private static string EffectName(ExplorationEffectKind kind)
        {
            switch (kind)
            {
                case ExplorationEffectKind.Money: return "деньги";
                case ExplorationEffectKind.Item: return "предмет";
                case ExplorationEffectKind.Knowledge: return "знание";
                case ExplorationEffectKind.Flag: return "флаг";
                case ExplorationEffectKind.RevealStage: return "раскрытие этапа";
                case ExplorationEffectKind.Chronicle: return "Хроника";
                default: return "только прогресс";
            }
        }

        private static string FieldLabel(string field)
        {
            switch (field)
            {
                case "Id": return "Устойчивый ID";
                case "Title": return "Название";
                case "Enabled": return "Включено";
                case "LocationId": return "Локация (схема)";
                case "StageId": return "Этап (пусто — по списку ниже)";
                case "AllowedStageIds": return "Допустимые этапы";
                case "Mode": return "Способ назначения";
                case "Conditions": return "Условия";
                case "Weight": return "Вес в пуле";
                case "Teaser": return "Анонс (без спойлера)";
                case "Description": return "Описание";
                case "ResultText": return "Итог";
                case "ResultVariants": return "Итог по условию";
                case "DialogueId": return "Сцена (Dialogue ID)";
                case "Minutes": return "Цена, мин (-1 — действие/место)";
                case "Effect": return "Эффект";
                case "Amount": return "Сумма";
                case "EffectParam": return "Параметр эффекта";
                case "Repeat": return "Политика повторов";
                case "AuthorNote": return "Заметка автора";
                default: return field;
            }
        }

        // ------------------------------------------------------------------
        // Схема
        // ------------------------------------------------------------------

        private void DrawScheme()
        {
            SerializedProperty schemes = serialized.FindProperty("schemes");
            int schemeIndex = database.schemes.FindIndex(item => item != null && item.Id == locationId);
            if (schemeIndex < 0)
            {
                EditorGUILayout.HelpBox("Схема не выбрана.", MessageType.None);
                return;
            }
            ExplorationSchemeDefinition scheme = database.schemes[schemeIndex];
            SerializedProperty schemeProperty = schemes.GetArrayElementAtIndex(schemeIndex);

            EditorGUILayout.BeginHorizontal();
            schemeScroll = EditorGUILayout.BeginScrollView(schemeScroll, GUILayout.Width(Mathf.Max(380f, position.width * 0.42f)));
            foreach (string field in new[]
                     {
                         "DisplayName", "WorldLocationId", "LocalLocationId", "SandboxOnly", "BackgroundResource", "ImageAspect",
                         "PlaceholderArt", "EntryStageId", "DefaultActionMinutes", "EmptyResultText", "SharedPoolIds"
                     })
            {
                SerializedProperty property = schemeProperty.FindPropertyRelative(field);
                if (property != null)
                    EditorGUILayout.PropertyField(property, true);
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Этапы", EditorStyles.boldLabel);
            SerializedProperty stages = schemeProperty.FindPropertyRelative("Stages");
            for (int i = 0; i < stages.arraySize; i++)
            {
                ExplorationStageDefinition stage = scheme.Stages[i];
                if (GUILayout.Button((i == selectedStage ? "▶ " : "   ") + stage.Id + " — " + stage.Title, EditorStyles.label))
                    selectedStage = i;
            }
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Этап"))
            {
                Undo.RecordObject(database, "Этап");
                scheme.Stages.Add(new ExplorationStageDefinition
                {
                    Id = scheme.Id + ".stage" + (scheme.Stages.Count + 1),
                    Title = "Новый этап",
                    LinkedFrom = new List<string> { scheme.EntryStageId }
                });
                EditorUtility.SetDirty(database);
                serialized.Update();
                selectedStage = scheme.Stages.Count - 1;
            }
            GUI.enabled = selectedStage >= 0 && selectedStage < stages.arraySize;
            if (GUILayout.Button("Удалить этап") && EditorUtility.DisplayDialog("Удалить этап", "Удалить этап со всеми действиями?", "Удалить", "Отмена"))
            {
                stages.DeleteArrayElementAtIndex(selectedStage);
                selectedStage = -1;
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
            if (selectedStage >= 0 && selectedStage < stages.arraySize)
            {
                EditorGUILayout.Space();
                SerializedProperty stage = stages.GetArrayElementAtIndex(selectedStage);
                SerializedProperty iterator = stage.Copy();
                SerializedProperty end = stage.GetEndProperty();
                iterator.NextVisible(true);
                while (!SerializedProperty.EqualContents(iterator, end))
                {
                    EditorGUILayout.PropertyField(iterator, true);
                    if (!iterator.NextVisible(false))
                        break;
                }
            }
            EditorGUILayout.EndScrollView();

            DrawSchemePreview(scheme);
            EditorGUILayout.EndHorizontal();
        }

        // Предпросмотр: рисунок места, связи и кружки; кружок можно тащить.
        private void DrawSchemePreview(ExplorationSchemeDefinition scheme)
        {
            Rect host = GUILayoutUtility.GetRect(200f, 10000f, 200f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            Texture2D background = ExplorationDatabaseAsset.LoadBackground(scheme);
            float aspect = background != null && background.height > 0 ? background.width / (float)background.height : Mathf.Max(0.1f, scheme.ImageAspect);
            float width = Mathf.Min(host.width - 12f, (host.height - 12f) * aspect);
            Rect image = new Rect(host.x + (host.width - width) / 2f, host.y + 6f, width, width / aspect);
            EditorGUI.DrawRect(image, new Color(0.12f, 0.12f, 0.11f));
            if (background != null)
                GUI.DrawTexture(image, background, ScaleMode.StretchToFill);
            else
                GUI.Label(new Rect(image.x + 6f, image.yMax - 20f, image.width, 18f), "технический фон — рисунок не найден по пути Resources", EditorStyles.miniLabel);

            Handles.BeginGUI();
            Handles.color = new Color(0.95f, 0.85f, 0.6f, 0.9f);
            foreach (ExplorationStageDefinition stage in scheme.Stages)
            {
                foreach (string fromId in stage.LinkedFrom)
                {
                    ExplorationStageDefinition from = scheme.FindStage(fromId);
                    if (from != null)
                        Handles.DrawAAPolyLine(3f, Point(image, from), Point(image, stage));
                }
            }
            Handles.EndGUI();

            Event current = Event.current;
            for (int i = 0; i < scheme.Stages.Count; i++)
            {
                ExplorationStageDefinition stage = scheme.Stages[i];
                Vector2 center = Point(image, stage);
                Rect circle = new Rect(center.x - 13f, center.y - 13f, 26f, 26f);
                Color fill = stage.Id == scheme.EntryStageId ? new Color(0.35f, 0.3f, 0.2f)
                    : stage.HiddenAtStart ? new Color(0.25f, 0.25f, 0.28f)
                    : new Color(0.55f, 0.42f, 0.2f);
                EditorGUI.DrawRect(circle, i == selectedStage ? new Color(1f, 0.95f, 0.8f) : fill);
                GUI.Label(new Rect(center.x + 15f, center.y - 9f, 200f, 18f), stage.DisplayShortName + (stage.HiddenAtStart ? " (скрыт)" : string.Empty), EditorStyles.whiteMiniLabel);
                if (current.type == EventType.MouseDown && circle.Contains(current.mousePosition))
                {
                    draggingStage = i;
                    selectedStage = i;
                    current.Use();
                }
            }
            if (draggingStage >= 0 && draggingStage < scheme.Stages.Count && current.type == EventType.MouseDrag)
            {
                Undo.RecordObject(database, "Точка этапа");
                ExplorationStageDefinition stage = scheme.Stages[draggingStage];
                stage.X = Mathf.Clamp01((current.mousePosition.x - image.x) / image.width);
                stage.Y = Mathf.Clamp01((current.mousePosition.y - image.y) / image.height);
                EditorUtility.SetDirty(database);
                serialized.Update();
                current.Use();
                Repaint();
            }
            if (current.type == EventType.MouseUp)
                draggingStage = -1;
        }

        private static Vector2 Point(Rect image, ExplorationStageDefinition stage) =>
            new Vector2(image.x + stage.X * image.width, image.y + stage.Y * image.height);
    }
}
