using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingdomSurvival.AnimationDatabase;
using KingdomSurvival.AnimationDatabase.Editor;
using KingdomSurvival.WorldMapVisual;
using UnityEditor;
using UnityEngine;

// Окно «Группы на карте» (29.11.2026): всё, что само передвигается по
// глобальной карте, — группы сторон (дозор, обоз, мастер, ватага) и пресеты
// живого населения (звери, банды, существа).
// - «Группы»: имя, включение, состав, поведение, тексты и фигура на карте.
//   Данные — в ассете генератора карты (те же, что в «Генераторе карты»).
// - «Фигуры и перекрас»: анимированные наборы раздела «Глобальная карта»
//   Базы анимаций; перекрас фигуры героя в облик другой группы (меняется
//   только цвет ткани, кадры, альфа и тайминг — исходные).
// - «В игре» (Play Mode): группы текущей партии — где, что делают; показать
//   на карте или снять с карты.
// Числа, составы и облики — рабочие настройки прототипа, не канон.
public sealed class WorldMapGroupsWindow : EditorWindow
{
    private const string MenuPath = "Kingdom Survival/Группы на карте";
    private static readonly string[] Tabs = { "Группы", "Фигуры и перекрас", "В игре" };

    private int tab;
    private Vector2 listScroll;
    private Vector2 detailScroll;
    private string selectedKey = string.Empty; // "rule:<id>" или "preset:<id>"
    private bool showDestroyed;
    private string liveFilter = string.Empty;

    private List<WorldMapRecolorRecipe> recipes;
    private int recipeIndex;
    private string recolorSourceId = string.Empty;
    private Texture2D recolorPreview;
    private Texture2D recolorOriginal;
    private string recolorPreviewKey = string.Empty;
    private readonly Dictionary<string, Texture2D> atlasCache = new Dictionary<string, Texture2D>();

    [MenuItem(MenuPath, priority = 41)]
    public static void Open()
    {
        WorldMapGroupsWindow window = GetWindow<WorldMapGroupsWindow>();
        window.titleContent = new GUIContent("Группы на карте");
        window.minSize = new Vector2(760f, 480f);
        window.Show();
    }

    private void OnEnable()
    {
        recipes ??= WorldMapFigureRecolor.DefaultRecipes().ToList();
        EditorApplication.update += Animate;
    }

    private void OnDisable()
    {
        EditorApplication.update -= Animate;
        DestroyPreview();
        foreach (Texture2D texture in atlasCache.Values)
            if (texture != null)
                DestroyImmediate(texture);
        atlasCache.Clear();
    }

    private double lastRepaint;

    // Превью фигур живое: перерисовка ~15 раз в секунду.
    private void Animate()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now - lastRepaint < 1.0 / 15.0)
            return;
        lastRepaint = now;
        Repaint();
    }

    private void OnGUI()
    {
        tab = GUILayout.Toolbar(tab, Tabs, GUILayout.Height(24f));
        EditorGUILayout.Space(4f);
        switch (tab)
        {
            case 0: DrawGroupsTab(); break;
            case 1: DrawFiguresTab(); break;
            default: DrawLiveTab(); break;
        }
    }

    // ==================================================================
    // Данные
    // ==================================================================

    private static WorldMapGeneratorAsset Generator => WorldMapVisualRuntime.LoadGenerator();

    private static WorldMapAnimationDatabaseAsset Animations =>
        AssetDatabase.LoadAssetAtPath<WorldMapAnimationDatabaseAsset>(WorldMapAnimationDatabaseAsset.AssetPath);

    private static string[] SetIds(WorldMapAnimationDatabaseAsset database) =>
        database == null ? Array.Empty<string>() : database.Sets.Where(s => s != null && !string.IsNullOrEmpty(s.Id)).Select(s => s.Id).ToArray();

    private static string SetTitle(WorldMapAnimationDatabaseAsset database, string setId)
    {
        WorldMapAnimationSetData set = database?.FindSet(setId);
        return set == null ? setId : set.DisplayName + " (" + set.Id + ")";
    }

    // ==================================================================
    // Вкладка «Группы»
    // ==================================================================

    private void DrawGroupsTab()
    {
        WorldMapGeneratorAsset generator = Generator;
        if (generator == null)
        {
            EditorGUILayout.HelpBox("Нет ассета генератора карты (База карты → Генератор).", MessageType.Warning);
            return;
        }
        EditorGUILayout.HelpBox("[РАБОЧЕЕ — ПРОТОТИП] Здесь все, кто сам ходит по глобальной карте. Изменения действуют на новую партию " +
                                "(группы раскладываются при сборке карты); фигура на карте — сразу, и в уже идущей игре.", MessageType.None);
        SerializedObject so = new SerializedObject(generator);
        so.Update();
        SerializedProperty rules = so.FindProperty("settings.Groups");
        SerializedProperty presets = so.FindProperty("settings.Population.Presets");
        if (rules == null || presets == null)
        {
            EditorGUILayout.HelpBox("В ассете генератора нет групп или населения — откройте и сохраните «Генератор карты».", MessageType.Warning);
            return;
        }

        EditorGUILayout.BeginHorizontal();
        DrawGroupList(rules, presets);
        EditorGUILayout.BeginVertical();
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
        DrawGroupDetails(so, rules, presets);
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
        EditorGUILayout.EndHorizontal();

        if (so.ApplyModifiedProperties())
            EditorUtility.SetDirty(generator);
    }

    private void DrawGroupList(SerializedProperty rules, SerializedProperty presets)
    {
        WorldMapAnimationDatabaseAsset animations = Animations;
        EditorGUILayout.BeginVertical(GUILayout.Width(270f));
        listScroll = EditorGUILayout.BeginScrollView(listScroll, EditorStyles.helpBox);

        EditorGUILayout.LabelField("Группы сторон", EditorStyles.boldLabel);
        for (int i = 0; i < rules.arraySize; i++)
        {
            SerializedProperty rule = rules.GetArrayElementAtIndex(i);
            string id = rule.FindPropertyRelative("Id").stringValue;
            DrawListRow("rule:" + id, rule.FindPropertyRelative("Name").stringValue, id,
                rule.FindPropertyRelative("Enabled").boolValue, animations?.GroupFigureSetId(id));
        }
        if (GUILayout.Button("+ Группа стороны"))
        {
            rules.arraySize++;
            SerializedProperty added = rules.GetArrayElementAtIndex(rules.arraySize - 1);
            string id = UniqueId(rules, "group");
            added.FindPropertyRelative("Id").stringValue = id;
            added.FindPropertyRelative("Name").stringValue = "Новая группа";
            added.FindPropertyRelative("Enabled").boolValue = true;
            added.FindPropertyRelative("Count").intValue = 1;
            selectedKey = "rule:" + id;
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Население: звери, банды, существа", EditorStyles.boldLabel);
        for (int i = 0; i < presets.arraySize; i++)
        {
            SerializedProperty preset = presets.GetArrayElementAtIndex(i);
            string id = preset.FindPropertyRelative("Id").stringValue;
            DrawListRow("preset:" + id, preset.FindPropertyRelative("Name").stringValue,
                BehaviorTitle(preset.FindPropertyRelative("Behavior").stringValue),
                preset.FindPropertyRelative("Enabled").boolValue, animations?.GroupFigureSetId(id));
        }
        if (GUILayout.Button("+ Пресет населения"))
        {
            presets.arraySize++;
            SerializedProperty added = presets.GetArrayElementAtIndex(presets.arraySize - 1);
            string id = UniqueId(presets, "preset");
            added.FindPropertyRelative("Id").stringValue = id;
            added.FindPropertyRelative("Name").stringValue = "Новая группа";
            added.FindPropertyRelative("Enabled").boolValue = true;
            selectedKey = "preset:" + id;
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawListRow(string key, string name, string note, bool enabled, string figureSetId)
    {
        bool selected = key == selectedKey;
        string figure = string.IsNullOrEmpty(figureSetId) ? "" : "  ▶";
        string label = (enabled ? "" : "◌ ") + (string.IsNullOrEmpty(name) ? "(без имени)" : name) + figure + "\n" + note;
        GUIStyle style = new GUIStyle(selected ? EditorStyles.helpBox : EditorStyles.label) { richText = false, wordWrap = false, fontSize = 11 };
        style.normal.textColor = enabled ? EditorStyles.label.normal.textColor : Color.gray;
        if (GUILayout.Button(label, style, GUILayout.Height(32f)))
        {
            selectedKey = key;
            GUI.FocusControl(null);
        }
    }

    private static string UniqueId(SerializedProperty list, string seed)
    {
        HashSet<string> taken = new HashSet<string>();
        for (int i = 0; i < list.arraySize; i++)
            taken.Add(list.GetArrayElementAtIndex(i).FindPropertyRelative("Id").stringValue);
        int n = 1;
        while (taken.Contains(seed + "-" + n))
            n++;
        return seed + "-" + n;
    }

    private static int IndexOf(SerializedProperty list, string id)
    {
        for (int i = 0; i < list.arraySize; i++)
            if (list.GetArrayElementAtIndex(i).FindPropertyRelative("Id").stringValue == id)
                return i;
        return -1;
    }

    private void DrawGroupDetails(SerializedObject so, SerializedProperty rules, SerializedProperty presets)
    {
        bool isRule = selectedKey.StartsWith("rule:", StringComparison.Ordinal);
        bool isPreset = selectedKey.StartsWith("preset:", StringComparison.Ordinal);
        string id = isRule ? selectedKey.Substring(5) : isPreset ? selectedKey.Substring(7) : string.Empty;
        SerializedProperty list = isRule ? rules : presets;
        int index = isRule || isPreset ? IndexOf(list, id) : -1;
        if (index < 0)
        {
            EditorGUILayout.HelpBox("Выберите группу слева.", MessageType.Info);
            return;
        }
        SerializedProperty item = list.GetArrayElementAtIndex(index);

        EditorGUILayout.LabelField(isRule ? "Группа стороны" : "Пресет населения", EditorStyles.boldLabel);
        string oldId = item.FindPropertyRelative("Id").stringValue;
        EditorGUI.BeginChangeCheck();
        string newId = EditorGUILayout.DelayedTextField("ID", oldId);
        if (EditorGUI.EndChangeCheck() && !string.IsNullOrWhiteSpace(newId) && newId != oldId && IndexOf(list, newId) < 0)
        {
            item.FindPropertyRelative("Id").stringValue = newId.Trim();
            RebindFigure(oldId, newId.Trim());
            selectedKey = (isRule ? "rule:" : "preset:") + newId.Trim();
            id = newId.Trim();
        }
        Field(item, "Enabled", "Включена");
        Field(item, "Name", "Название");

        DrawFigureBinding(id, item.FindPropertyRelative("FigureSet").stringValue);

        EditorGUILayout.Space(6f);
        if (isRule)
            DrawRule(so, item);
        else
            DrawPreset(item);

        EditorGUILayout.Space(10f);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Дублировать", GUILayout.Width(120f)))
        {
            list.InsertArrayElementAtIndex(index);
            SerializedProperty copy = list.GetArrayElementAtIndex(index + 1);
            string copyId = UniqueId(list, id);
            copy.FindPropertyRelative("Id").stringValue = copyId;
            copy.FindPropertyRelative("Name").stringValue = item.FindPropertyRelative("Name").stringValue + " (копия)";
            selectedKey = (isRule ? "rule:" : "preset:") + copyId;
        }
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Удалить", GUILayout.Width(100f)) &&
            EditorUtility.DisplayDialog("Удалить группу", "Удалить «" + item.FindPropertyRelative("Name").stringValue + "» из генератора карты?", "Удалить", "Отмена"))
        {
            list.DeleteArrayElementAtIndex(index);
            RebindFigure(id, null);
            selectedKey = string.Empty;
        }
        EditorGUILayout.EndHorizontal();
    }

    private static void Field(SerializedProperty item, string name, string label)
    {
        SerializedProperty p = item.FindPropertyRelative(name);
        if (p != null)
            EditorGUILayout.PropertyField(p, new GUIContent(label), true);
    }

    private static void TextArea(SerializedProperty item, string name, string label)
    {
        SerializedProperty p = item.FindPropertyRelative(name);
        if (p == null)
            return;
        EditorGUILayout.LabelField(label);
        p.stringValue = EditorGUILayout.TextArea(p.stringValue, EditorStyles.textArea, GUILayout.MinHeight(36f));
    }

    private static void Popup(SerializedProperty item, string name, string label, string[] values, Func<string, string> title)
    {
        SerializedProperty p = item.FindPropertyRelative(name);
        if (p == null)
            return;
        int current = Array.IndexOf(values, p.stringValue);
        string[] shown = values.Select(title).ToArray();
        if (current < 0)
        {
            shown = shown.Concat(new[] { p.stringValue + " (нет в списке)" }).ToArray();
            current = shown.Length - 1;
        }
        int picked = EditorGUILayout.Popup(label, current, shown);
        if (picked != current && picked < values.Length)
            p.stringValue = values[picked];
    }

    private static readonly string[] Roles =
    {
        WorldMapGroupRule.Patrol, WorldMapGroupRule.Caravan, WorldMapGroupRule.Master,
        WorldMapGroupRule.Band, WorldMapGroupRule.Beast, WorldMapGroupRule.Creature
    };

    private static string RoleTitle(string role)
    {
        switch (role)
        {
            case WorldMapGroupRule.Patrol: return "Дозор";
            case WorldMapGroupRule.Caravan: return "Обоз";
            case WorldMapGroupRule.Master: return "Мастер";
            case WorldMapGroupRule.Band: return "Банда";
            case WorldMapGroupRule.Beast: return "Зверь";
            case WorldMapGroupRule.Creature: return "Существо";
            default: return role;
        }
    }

    private static string BehaviorTitle(string behavior)
    {
        switch (behavior)
        {
            case WorldPopulationBehavior.Peaceful: return "мирное движение";
            case WorldPopulationBehavior.Patrol: return "дозор";
            case WorldPopulationBehavior.Bandit: return "банда";
            case WorldPopulationBehavior.Predator: return "хищник (стая)";
            case WorldPopulationBehavior.Territorial: return "территориальный";
            case WorldPopulationBehavior.Shy: return "скрытный";
            default: return behavior;
        }
    }

    private static string BiomeTitle(string biome)
    {
        switch (biome)
        {
            case WorldPopulationBiome.Road: return "дороги";
            case WorldPopulationBiome.ForestEdge: return "лес у края";
            case WorldPopulationBiome.Underbrush: return "подлесок";
            case WorldPopulationBiome.DeepForest: return "глубина леса";
            case WorldPopulationBiome.Shore: return "берег";
            case WorldPopulationBiome.Swamp: return "топь";
            case WorldPopulationBiome.Rocky: return "камни";
            case WorldPopulationBiome.Ruins: return "у руин";
            default: return biome;
        }
    }

    private static readonly string[] Budgets =
    {
        WorldPopulationPreset.Peaceful, WorldPopulationPreset.Ordinary, WorldPopulationPreset.Strong, WorldPopulationPreset.Creature
    };

    private static string BudgetTitle(string budget)
    {
        switch (budget)
        {
            case WorldPopulationPreset.Peaceful: return "мирное движение";
            case WorldPopulationPreset.Ordinary: return "обычная угроза";
            case WorldPopulationPreset.Strong: return "сильная угроза";
            case WorldPopulationPreset.Creature: return "необычный обитатель";
            default: return budget;
        }
    }

    private void DrawRule(SerializedObject so, SerializedProperty item)
    {
        Popup(item, "Role", "Роль", Roles, RoleTitle);
        SerializedProperty factions = so.FindProperty("settings.Factions");
        if (factions != null)
        {
            List<string> ids = new List<string>();
            List<string> names = new List<string>();
            for (int i = 0; i < factions.arraySize; i++)
            {
                SerializedProperty f = factions.GetArrayElementAtIndex(i);
                ids.Add(f.FindPropertyRelative("Id").stringValue);
                names.Add(f.FindPropertyRelative("Name").stringValue);
            }
            Popup(item, "FactionId", "Сторона", ids.ToArray(), fid =>
            {
                int k = ids.IndexOf(fid);
                return k >= 0 && !string.IsNullOrEmpty(names[k]) ? names[k] : fid;
            });
        }
        Field(item, "Count", "Сколько на карте");
        Field(item, "FigureSet", "Прежняя фишка (MapLab)");
        TextArea(item, "Description", "Описание (карточка на карте)");
    }

    private void DrawPreset(SerializedProperty item)
    {
        Popup(item, "Role", "Роль", Roles, RoleTitle);
        Popup(item, "Behavior", "Поведение", WorldPopulationBehavior.All, BehaviorTitle);
        Popup(item, "Budget", "Класс бюджета", Budgets, BudgetTitle);
        Popup(item, "Biome", "Где живёт", WorldPopulationBiome.All, BiomeTitle);
        Field(item, "Weight", "Вес выбора");
        Field(item, "MaxPerMap", "На карте, не больше");
        Field(item, "Reserve", "Резерв после гибели");
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Радиусы (клетки) и время", EditorStyles.miniBoldLabel);
        Field(item, "TerritoryRadiusHexes", "Территория");
        Field(item, "DetectHexes", "Замечает отряд с");
        Field(item, "WarnHexes", "Предупреждает с");
        Field(item, "ChaseHexes", "Преследует до");
        Field(item, "RestHours", "Стоянка, ч");
        Field(item, "AppeaseSupply", "Откуп припасами");
        Field(item, "RetreatSupplyCost", "Отход стоит припасов");
        EditorGUILayout.Space(4f);
        Field(item, "Members", "Состав (ID Базы существ)");
        Field(item, "FigureSet", "Прежняя фишка (MapLab)");
        EditorGUILayout.Space(4f);
        TextArea(item, "Signs", "Признаки");
        TextArea(item, "WarningText", "Предупреждение");
        TextArea(item, "AttackText", "Нападение");
        TextArea(item, "Description", "Описание");
    }

    private static void RebindFigure(string oldKey, string newKey)
    {
        WorldMapAnimationDatabaseAsset animations = Animations;
        if (animations == null)
            return;
        string setId = animations.GroupFigureSetId(oldKey);
        if (string.IsNullOrEmpty(setId))
            return;
        Undo.RecordObject(animations, "Фигура группы");
        animations.SetGroupFigure(oldKey, null);
        if (!string.IsNullOrEmpty(newKey))
            animations.SetGroupFigure(newKey, setId);
        EditorUtility.SetDirty(animations);
        AssetDatabase.SaveAssetIfDirty(animations);
    }

    // Фигура на карте: набор анимаций раздела «Глобальная карта» (по ID
    // группы) и живой предпросмотр ходьбы по кругу ракурсов.
    private void DrawFigureBinding(string key, string legacyFigure)
    {
        WorldMapAnimationDatabaseAsset animations = Animations;
        EditorGUILayout.Space(4f);
        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        EditorGUILayout.BeginVertical();
        EditorGUILayout.LabelField("Фигура на карте", EditorStyles.boldLabel);
        if (animations == null)
        {
            EditorGUILayout.HelpBox("Нет раздела «Глобальная карта» Базы анимаций.", MessageType.Warning);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
            return;
        }
        string[] ids = SetIds(animations);
        string current = animations.GroupFigureSetId(key);
        if (string.IsNullOrEmpty(current) && !string.IsNullOrEmpty(legacyFigure))
            current = animations.GroupFigureSetId(legacyFigure);
        string[] options = new[] { "— прежняя фишка —" }.Concat(ids.Select(i => SetTitle(animations, i))).ToArray();
        int index = Array.IndexOf(ids, current) + 1;
        int picked = EditorGUILayout.Popup("Анимация", index, options);
        if (picked != index)
        {
            Undo.RecordObject(animations, "Фигура группы");
            animations.SetGroupFigure(key, picked == 0 ? null : ids[picked - 1]);
            if (!string.IsNullOrEmpty(legacyFigure))
                animations.SetGroupFigure(legacyFigure, null);
            EditorUtility.SetDirty(animations);
            AssetDatabase.SaveAssetIfDirty(animations);
            current = picked == 0 ? string.Empty : ids[picked - 1];
        }
        WorldMapAnimationSetData set = animations.FindSet(current);
        if (set == null)
            EditorGUILayout.LabelField("Без анимации — статичная фишка MapLab или рисунок из Базы существ.", EditorStyles.wordWrappedMiniLabel);
        else if (!set.HasWalk)
            EditorGUILayout.HelpBox("В наборе нет кадров «Ходьбы» — на карте останется прежняя фишка.", MessageType.Warning);
        else
            EditorGUILayout.LabelField("Ходит по карте этой анимацией; рост — " + set.HeightInHexes.ToString("0.##") + " клетки.", EditorStyles.wordWrappedMiniLabel);
        if (GUILayout.Button("Открыть «Фигуры и перекрас»", GUILayout.Width(220f)))
            tab = 1;
        EditorGUILayout.EndVertical();
        Rect preview = GUILayoutUtility.GetRect(110f, 110f, GUILayout.Width(110f), GUILayout.Height(110f));
        DrawFigurePreview(preview, set);
        EditorGUILayout.EndHorizontal();
    }

    // Кадр «Ходьбы»; ракурс меняется по кругу раз в 1,5 секунды.
    private static void DrawFigurePreview(Rect rect, WorldMapAnimationSetData set)
    {
        EditorGUI.DrawRect(rect, new Color(0.83f, 0.78f, 0.66f));
        if (set == null)
            return;
        double t = EditorApplication.timeSinceStartup;
        CreatureAnimationDirection[] directions = CreatureAnimationLabels.Directions;
        CreatureAnimationDirection direction = directions[(int)(t / 1.5) % directions.Length];
        CreatureAnimationFrames frames = set.Animation.FindFrames(CreatureAnimationAction.Walk, direction);
        if (frames == null || frames.FrameCount == 0)
            frames = set.Animation.FindClip(CreatureAnimationAction.Walk)?.Directions.FirstOrDefault(d => d != null && d.FrameCount > 0);
        if (frames == null || frames.FrameCount == 0)
            return;
        CreatureAnimationClipData clip = set.Animation.FindClip(CreatureAnimationAction.Walk);
        float fps = clip != null ? clip.FramesPerSecond : 12f;
        Sprite sprite = frames.Frames[(int)(t * fps) % frames.FrameCount];
        DrawSprite(rect, sprite);
    }

    private static void DrawSprite(Rect rect, Sprite sprite)
    {
        if (sprite == null || sprite.texture == null)
            return;
        Rect r = sprite.rect;
        Texture texture = sprite.texture;
        Rect uv = new Rect(r.x / texture.width, r.y / texture.height, r.width / texture.width, r.height / texture.height);
        float aspect = r.width / Mathf.Max(1f, r.height);
        Rect fit = rect;
        if (aspect > 1f)
            fit.height = rect.width / aspect;
        else
            fit.width = rect.height * aspect;
        fit.center = rect.center;
        GUI.DrawTextureWithTexCoords(fit, texture, uv, true);
    }

    // ==================================================================
    // Вкладка «Фигуры и перекрас»
    // ==================================================================

    private void DrawFiguresTab()
    {
        WorldMapAnimationDatabaseAsset animations = Animations;
        if (animations == null)
        {
            EditorGUILayout.HelpBox("Нет раздела «Глобальная карта» Базы анимаций (" + WorldMapAnimationDatabaseAsset.AssetPath + ").", MessageType.Warning);
            return;
        }
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);

        EditorGUILayout.LabelField("Наборы карты", EditorStyles.boldLabel);
        Dictionary<string, List<string>> users = new Dictionary<string, List<string>>();
        foreach (WorldMapGroupFigureBinding binding in animations.GroupFigures)
        {
            if (binding == null || string.IsNullOrEmpty(binding.SetId))
                continue;
            if (!users.TryGetValue(binding.SetId, out List<string> keys))
                users[binding.SetId] = keys = new List<string>();
            keys.Add(GroupTitle(binding.Key));
        }
        EditorGUILayout.BeginHorizontal();
        int column = 0;
        foreach (WorldMapAnimationSetData set in animations.Sets)
        {
            if (set == null)
                continue;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(150f));
            Rect preview = GUILayoutUtility.GetRect(130f, 130f, GUILayout.Width(130f), GUILayout.Height(130f));
            DrawFigurePreview(preview, set);
            bool hero = set.Id == animations.HeroSetId;
            EditorGUILayout.LabelField(set.DisplayName + (hero ? " · герой" : ""), EditorStyles.boldLabel);
            string usedBy = users.TryGetValue(set.Id, out List<string> list) ? string.Join(", ", list) : hero ? "фигура героя" : "не привязан";
            EditorGUILayout.LabelField(usedBy, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndVertical();
            if (++column % 4 == 0)
            {
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
            }
        }
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        if (GUILayout.Button("Открыть Базу анимаций", GUILayout.Width(200f)))
            EditorApplication.ExecuteMenuItem(CreatureAnimationEditorData.AnimationWindowMenu);

        EditorGUILayout.Space(10f);
        DrawRecolor(animations);
        EditorGUILayout.EndScrollView();
    }

    private string GroupTitle(string key)
    {
        WorldMapGenerationSettings settings = Generator != null ? Generator.Settings : null;
        WorldMapGroupRule rule = settings?.Groups?.FirstOrDefault(g => g != null && g.Id == key);
        if (rule != null)
            return rule.Name;
        WorldPopulationPreset preset = settings?.Population?.Find(key);
        return preset != null ? preset.Name : key;
    }

    private void DrawRecolor(WorldMapAnimationDatabaseAsset animations)
    {
        EditorGUILayout.LabelField("Перекрас фигуры", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Перекрас берёт кадры исходного набора (обычно героя) и меняет только цвет ткани: плащ с капюшоном — " +
                                "основной цвет, жёлтая поддёвка — второй. Кожа, обувь, контур, альфа, холст, кадры и тайминг остаются исходными. " +
                                "Новые атласы — в Art/Animations/WorldMap/<ID>, в git попадают только .meta. Облик — рабочий.", MessageType.None);

        string[] ids = SetIds(animations);
        if (ids.Length == 0)
        {
            EditorGUILayout.HelpBox("Нет наборов карты.", MessageType.Warning);
            return;
        }
        if (string.IsNullOrEmpty(recolorSourceId) || animations.FindSet(recolorSourceId) == null)
            recolorSourceId = animations.FindSet(animations.HeroSetId) != null ? animations.HeroSetId : ids[0];
        int sourceIndex = EditorGUILayout.Popup("Исходный набор", Array.IndexOf(ids, recolorSourceId), ids.Select(i => SetTitle(animations, i)).ToArray());
        if (sourceIndex >= 0)
            recolorSourceId = ids[sourceIndex];
        WorldMapAnimationSetData source = animations.FindSet(recolorSourceId);

        EditorGUILayout.BeginHorizontal();
        recipeIndex = Mathf.Clamp(recipeIndex, 0, Mathf.Max(0, recipes.Count - 1));
        recipeIndex = GUILayout.Toolbar(recipeIndex, recipes.Select(r => r.DisplayName).ToArray());
        if (GUILayout.Button("+", GUILayout.Width(26f)))
        {
            recipes.Add(new WorldMapRecolorRecipe { SetId = "figure_new", DisplayName = "Новый облик", Cloak = new Color(0.45f, 0.4f, 0.35f), Under = new Color(0.8f, 0.74f, 0.6f), HueVariation = 0.4f });
            recipeIndex = recipes.Count - 1;
        }
        EditorGUILayout.EndHorizontal();
        WorldMapRecolorRecipe recipe = recipes[recipeIndex];

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.BeginVertical();
        recipe.DisplayName = EditorGUILayout.TextField("Название набора", recipe.DisplayName);
        recipe.SetId = EditorGUILayout.TextField("ID набора", recipe.SetId);
        recipe.Cloak = EditorGUILayout.ColorField("Плащ и капюшон", recipe.Cloak);
        recipe.Under = EditorGUILayout.ColorField("Поддёвка", recipe.Under);
        recipe.HueVariation = EditorGUILayout.Slider("Игра оттенка", recipe.HueVariation, 0f, 1f);
        string keys = EditorGUILayout.TextField("Привязать к группам (ID через запятую)", string.Join(", ", recipe.GroupKeys ?? Array.Empty<string>()));
        recipe.GroupKeys = keys.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(k => k.Trim()).Where(k => k.Length > 0).ToArray();
        bool exists = animations.FindSet(recipe.SetId) != null;
        if (exists)
            EditorGUILayout.HelpBox("Набор «" + recipe.SetId + "» уже есть — перекрас заменит его кадры (ссылки и привязки сохранятся).", MessageType.Info);
        EditorGUILayout.Space(4f);
        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(source == null || Application.isPlaying))
        {
            if (GUILayout.Button(exists ? "Перекрасить заново" : "Создать перекрашенный набор", GUILayout.Height(26f)))
                RunRecolor(animations, source, new[] { recipe });
            if (GUILayout.Button("Все облики разом", GUILayout.Height(26f), GUILayout.Width(150f)))
                RunRecolor(animations, source, recipes.ToArray());
        }
        if (GUILayout.Button("Сбросить рецепты", GUILayout.Height(26f), GUILayout.Width(130f)))
        {
            recipes = WorldMapFigureRecolor.DefaultRecipes().ToList();
            recipeIndex = 0;
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();

        Rect before = GUILayoutUtility.GetRect(150f, 150f, GUILayout.Width(150f), GUILayout.Height(150f));
        Rect after = GUILayoutUtility.GetRect(150f, 150f, GUILayout.Width(150f), GUILayout.Height(150f));
        DrawRecolorPreview(before, after, source, recipe);
        EditorGUILayout.EndHorizontal();
    }

    private void RunRecolor(WorldMapAnimationDatabaseAsset animations, WorldMapAnimationSetData source, WorldMapRecolorRecipe[] batch)
    {
        try
        {
            for (int i = 0; i < batch.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Перекрас фигуры", batch[i].DisplayName, i / (float)batch.Length);
                WorldMapFigureRecolor.CreateRecoloredSet(animations, source, batch[i], true);
            }
            AssetDatabase.SaveAssets();
        }
        catch (Exception e)
        {
            EditorUtility.DisplayDialog("Перекрас фигуры", e.Message, "Понятно");
            Debug.LogException(e);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        recolorPreviewKey = string.Empty;
    }

    // До/после на первом кадре «Ходьбы» вперёд; пересчёт — при смене цветов.
    private void DrawRecolorPreview(Rect before, Rect after, WorldMapAnimationSetData source, WorldMapRecolorRecipe recipe)
    {
        EditorGUI.DrawRect(before, new Color(0.83f, 0.78f, 0.66f));
        EditorGUI.DrawRect(after, new Color(0.83f, 0.78f, 0.66f));
        Sprite frame = source?.Animation.FindFrames(CreatureAnimationAction.Walk, CreatureAnimationDirection.Front)?.Frames.FirstOrDefault(f => f != null)
                       ?? source?.Animation.FindFirstFrame();
        if (frame == null)
            return;
        string key = AssetDatabase.GetAssetPath(frame) + "|" + frame.name + "|" + ColorUtility.ToHtmlStringRGB(recipe.Cloak) + ColorUtility.ToHtmlStringRGB(recipe.Under) + recipe.HueVariation.ToString("0.00");
        if (key != recolorPreviewKey || recolorPreview == null)
        {
            DestroyPreview();
            recolorPreviewKey = key;
            Texture2D atlas = ReadableAtlas(AssetDatabase.GetAssetPath(frame));
            if (atlas != null)
            {
                Rect r = frame.rect;
                int x = Mathf.Clamp((int)r.x, 0, atlas.width - 1), y = Mathf.Clamp((int)r.y, 0, atlas.height - 1);
                int w = Mathf.Clamp((int)r.width, 1, atlas.width - x), h = Mathf.Clamp((int)r.height, 1, atlas.height - y);
                Color32[] pixels = atlas.GetPixels(x, y, w, h).Select(c => (Color32)c).ToArray();
                recolorOriginal = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                recolorOriginal.SetPixels32(pixels);
                recolorOriginal.Apply();
                WorldMapFigureRecolor.RecolorPixels(pixels, w, recipe);
                recolorPreview = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                recolorPreview.SetPixels32(pixels);
                recolorPreview.Apply();
            }
        }
        if (recolorOriginal != null)
            GUI.DrawTexture(before, recolorOriginal, ScaleMode.ScaleToFit, true);
        if (recolorPreview != null)
            GUI.DrawTexture(after, recolorPreview, ScaleMode.ScaleToFit, true);
        GUI.Label(new Rect(before.x + 4f, before.yMax - 18f, before.width, 16f), "было", EditorStyles.miniLabel);
        GUI.Label(new Rect(after.x + 4f, after.yMax - 18f, after.width, 16f), "станет", EditorStyles.miniLabel);
    }

    private Texture2D ReadableAtlas(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return null;
        if (atlasCache.TryGetValue(path, out Texture2D cached) && cached != null)
            return cached;
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        if (!texture.LoadImage(File.ReadAllBytes(path), false))
        {
            DestroyImmediate(texture);
            return null;
        }
        atlasCache[path] = texture;
        return texture;
    }

    private void DestroyPreview()
    {
        if (recolorPreview != null)
            DestroyImmediate(recolorPreview);
        if (recolorOriginal != null)
            DestroyImmediate(recolorOriginal);
        recolorPreview = null;
        recolorOriginal = null;
    }

    // ==================================================================
    // Вкладка «В игре»
    // ==================================================================

    private void DrawLiveTab()
    {
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Запустите игру (Play Mode) и начните партию — здесь появятся группы, которые сейчас ходят по карте.", MessageType.Info);
            return;
        }
        PrototypeUIController controller = FindAnyObjectByType<PrototypeUIController>();
        GameState state = controller != null ? controller.EditorGameState : null;
        if (state == null || !state.HasGeneratedMap)
        {
            EditorGUILayout.HelpBox("Партия с картой ещё не начата.", MessageType.Info);
            return;
        }
        double hour = ContinuousSimulationSystem.GetAbsoluteHours(state);
        WorldPopulationStateData population = WorldPopulationService.EnsureState(state, hour);
        if (population == null)
        {
            EditorGUILayout.HelpBox("Слой населения выключен.", MessageType.Info);
            return;
        }
        WorldMapHexGrid grid = state.GeneratedMap.CreateGrid();
        ExpeditionData expedition = state.ActiveExpedition;
        float heroX = expedition != null ? expedition.CurrentMapXPercent : WorldMapNavigation.CapitalXPercent;
        float heroY = expedition != null ? expedition.CurrentMapYPercent : WorldMapNavigation.CapitalYPercent;
        WorldMapAnimationDatabaseAsset animations = WorldMapAnimationDatabaseAsset.Current;

        EditorGUILayout.BeginHorizontal();
        liveFilter = EditorGUILayout.TextField("Поиск", liveFilter);
        showDestroyed = EditorGUILayout.ToggleLeft("Показывать уничтоженные", showDestroyed, GUILayout.Width(190f));
        EditorGUILayout.EndHorizontal();

        List<PopulationGroupState> groups = population.Groups
            .Where(g => g != null && (showDestroyed || g.IsActive))
            .Where(g => string.IsNullOrEmpty(liveFilter) || (g.Name ?? string.Empty).IndexOf(liveFilter, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();
        EditorGUILayout.LabelField("Групп: " + groups.Count + " (активных " + population.Groups.Count(g => g != null && g.IsActive) + ")", EditorStyles.miniLabel);

        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
        foreach (PopulationGroupState group in groups.OrderBy(g => g.IsActive ? 0 : 1).ThenBy(g => g.Name))
        {
            GeneratedMapActor actor = WorldPopulationService.DefinitionOf(state, group);
            MapPointData at = group.IsActive
                ? WorldPopulationService.GroupPosition(state, group, hour, grid, out _, out _, out _)
                : new MapPointData(group.X, group.Y);
            double distance = grid.DistanceHexes(heroX, heroY, at.XPercent, at.YPercent);
            string figure = animations?.FindGroupSet(group.PresetId, actor?.PresetId, actor?.RuleId, actor?.FigureSet)?.DisplayName;

            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.BeginVertical();
            EditorGUILayout.LabelField((group.IsActive ? "" : "✕ ") + group.Name + "  ·  " + BehaviorTitle(group.Behavior), EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Занятие: " + ActivityTitle(group.Activity) +
                (string.IsNullOrEmpty(group.TargetId) ? "" : " → " + (group.TargetId == WorldPopulationService.HeroTarget ? "отряд героя" : group.TargetId)) +
                "   ·   до героя " + distance.ToString("0.#") + " кл." +
                "   ·   участников " + group.Members.Count(m => m != null && m.Alive) + "/" + group.Members.Count +
                "   ·   фигура: " + (figure ?? "фишка"),
                EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndVertical();
            if (GUILayout.Button("Показать", GUILayout.Width(80f)))
                controller.EditorFocusWorldMap(at.XPercent, at.YPercent);
            using (new EditorGUI.DisabledScope(!group.IsActive))
            {
                if (GUILayout.Button("Убрать", GUILayout.Width(70f)))
                    WorldPopulationService.RemoveByAuthor(state, group.GroupId, hour);
            }
            if (GUILayout.Button("Настроить", GUILayout.Width(80f)))
            {
                string key = !string.IsNullOrEmpty(group.PresetId) ? "preset:" + group.PresetId : actor != null && !string.IsNullOrEmpty(actor.RuleId) ? "rule:" + actor.RuleId : string.Empty;
                if (key.Length > 0)
                {
                    selectedKey = key;
                    tab = 0;
                }
            }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();
    }

    private static string ActivityTitle(string activity)
    {
        switch (activity)
        {
            case PopulationGroupState.Route: return "в пути";
            case PopulationGroupState.Wait: return "стоянка";
            case PopulationGroupState.Observe: return "наблюдает";
            case PopulationGroupState.Chase: return "преследует";
            case PopulationGroupState.Avoid: return "уходит";
            case PopulationGroupState.Return: return "возвращается";
            case PopulationGroupState.Conflict: return "стычка";
            default: return string.IsNullOrEmpty(activity) ? "—" : activity;
        }
    }
}
