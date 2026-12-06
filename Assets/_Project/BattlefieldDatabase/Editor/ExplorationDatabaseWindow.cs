using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.DialogueDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.BattlefieldDatabase.Editor
{
    // Окно «Исследование места» (правки пользователя 30.11.2026): всё на
    // русском, служебные ID — в свёрнутом разделе «Служебное».
    //  • «Точки» — карточки событий из общих пулов. Справа — кадр, цепочка
    //    и правка выбранной точки.
    //  • «Виды мест» — «Старая шахта», «Брошенный лагерь» и другие: рисунок,
    //    места карты, к которым вид назначен, пулы, число точек; образец
    //    случайной схемы.
    //  • «Пулы и рассказчик» — общие пулы (шахты, пещеры, стоянки…) и имя и
    //    портрет окна рассказчика.
    public sealed partial class ExplorationDatabaseWindow : EditorWindow
    {
        private enum Tab { Points, Places, Pictures, Pools }
        private enum CombatFilter { All, Combat, NonCombat }

        private static readonly string[] TabNames = { "Точки", "Виды мест", "Картинки пулов", "Пулы и рассказчик" };
        private static readonly string[] CombatFilterNames = { "Все события", "Боевые", "Небоевые" };

        private ExplorationDatabaseAsset database;
        private SerializedObject serialized;
        private Tab tab;
        private string poolFilter = string.Empty;
        private string search = string.Empty;
        private CombatFilter combatFilter;
        private bool showDisabled = true;
        private int selectedRow = -1;
        private readonly HashSet<string> expandedChains = new HashSet<string>();
        private readonly HashSet<string> expandedBattleSteps = new HashSet<string>();
        private int selectedScheme = -1;
        private int previewSeed = 1;
        private bool showService;
        private Vector2 listScroll;
        private Vector2 detailScroll;
        private List<string> lastErrors = new List<string>();
        private DialogueDatabaseAsset dialogues;
        private List<(string Id, string Name)> mapPlaces;

        [MenuItem("Kingdom Survival/Исследование места (виды мест и точки)")]
        public static void OpenWindow() => Open(null);

        // Из Базы локаций: открыть вид места, у которого это поле боя или место карты.
        public static void Open(string locationId)
        {
            ExplorationDatabaseWindow window = GetWindow<ExplorationDatabaseWindow>();
            window.titleContent = new GUIContent("Исследование места");
            window.minSize = new Vector2(980f, 560f);
            window.LoadDatabase();
            if (!string.IsNullOrEmpty(locationId) && window.database != null)
            {
                int index = window.database.schemes.FindIndex(scheme => scheme != null &&
                    (scheme.Id == locationId || scheme.HasPlace(locationId)));
                if (index >= 0)
                {
                    window.selectedScheme = index;
                    window.tab = Tab.Places;
                }
            }
            window.Show();
        }

        private void OnEnable() => LoadDatabase();

        private void LoadDatabase()
        {
            database = AssetDatabase.LoadAssetAtPath<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.AssetPath);
            serialized = database != null ? new SerializedObject(database) : null;
            dialogues = Resources.Load<DialogueDatabaseAsset>(DialogueDatabaseAsset.ResourcesPath);
            mapPlaces = null;
            if (database != null && selectedScheme < 0 && database.schemes.Count > 0)
                selectedScheme = 0;
        }

        private void OnGUI()
        {
            if (database == null)
            {
                EditorGUILayout.HelpBox("База исследования не найдена. Она создаётся сама при загрузке редактора (модуль свободной игры).", MessageType.Warning);
                if (GUILayout.Button("Обновить"))
                    LoadDatabase();
                return;
            }
            serialized.Update();
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            tab = (Tab)GUILayout.Toolbar((int)tab, TabNames, EditorStyles.toolbarButton, GUILayout.Width(620f));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Проверить", EditorStyles.toolbarButton, GUILayout.Width(90f)))
                Validate();
            if (GUILayout.Button("Сохранить", EditorStyles.toolbarButton, GUILayout.Width(90f)))
            {
                EditorUtility.SetDirty(database);
                AssetDatabase.SaveAssetIfDirty(database);
            }
            EditorGUILayout.EndHorizontal();

            switch (tab)
            {
                case Tab.Points: DrawPoints(); break;
                case Tab.Places: DrawPlaces(); break;
                case Tab.Pictures: DrawPoolPictures(); break;
                default: DrawPools(); break;
            }
            DrawErrors();
            if (serialized.ApplyModifiedProperties())
                ExplorationDatabaseAsset.ApplyToCatalog();
        }

        // ------------------------------------------------------------------
        // Общее
        // ------------------------------------------------------------------

        private List<ExplorationPoolDefinition> Pools()
        {
            ExplorationPools.SetOverrides(database.pools);
            return ExplorationPools.All;
        }

        private string PoolName(string id) => Pools().Find(pool => pool.Id == id)?.Name ?? "без пула";

        private string DialogueTitle(string id)
        {
            if (string.IsNullOrEmpty(id))
                return string.Empty;
            DialogueDefinitionData dialogue = dialogues != null ? dialogues.FindDialogue(id) : null;
            return dialogue != null && !string.IsNullOrWhiteSpace(dialogue.Title) ? dialogue.Title : id;
        }

        // Места авторской карты: ID и подпись (пусто — ID).
        private List<(string Id, string Name)> MapPlaces()
        {
            if (mapPlaces != null)
                return mapPlaces;
            mapPlaces = new List<(string, string)>();
            Object map = AssetDatabase.LoadAssetAtPath<Object>("Assets/_Project/WorldMapVisual/Resources/WorldMapVisual/KingdomSurvivalAuthoredWorldMap.asset");
            SerializedProperty places = map != null ? new SerializedObject(map).FindProperty("data.Places") : null;
            if (places != null && places.isArray)
            {
                for (int i = 0; i < places.arraySize; i++)
                {
                    SerializedProperty place = places.GetArrayElementAtIndex(i);
                    string id = place.FindPropertyRelative("LocationId")?.stringValue;
                    string name = place.FindPropertyRelative("Name")?.stringValue;
                    if (!string.IsNullOrEmpty(id) && !mapPlaces.Exists(item => item.Item1 == id))
                        mapPlaces.Add((id, string.IsNullOrWhiteSpace(name) ? PlaceFallbackName(id) : name));
                }
            }
            return mapPlaces;
        }

        private string PlaceFallbackName(string id)
        {
            ExplorationSchemeDefinition scheme = database.schemes.Find(item => item != null && item.HasPlace(id));
            return scheme != null ? scheme.DisplayName + " (на карте)" : "Место карты «" + id + "»";
        }

        private string PlaceName(string id)
        {
            foreach ((string placeId, string name) in MapPlaces())
            {
                if (placeId == id)
                    return name;
            }
            return PlaceFallbackName(id);
        }

        private static void Section(string title)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        private static void TextArea(SerializedProperty property, string label, int lines = 3)
        {
            EditorGUILayout.LabelField(label);
            property.stringValue = EditorGUILayout.TextArea(property.stringValue, new GUIStyle(EditorStyles.textArea) { wordWrap = true },
                GUILayout.MinHeight(lines * 16f));
        }

        private static void Field(SerializedProperty property, string label, string tooltip = null) =>
            EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip), true);

        private void Validate()
        {
            ExplorationDatabaseAsset.ApplyToCatalog();
            LocalLocationDatabaseAsset.ApplyToCatalog();
            lastErrors = new List<string>();
            foreach (ExplorationSchemeDefinition scheme in database.schemes)
                lastErrors.AddRange(ExplorationValidator.Validate(scheme, database.situations, id => dialogues != null && dialogues.FindDialogue(id) != null));
            lastErrors.AddRange(ExplorationValidator.ValidateSituations(database.situations, id => dialogues != null && dialogues.FindDialogue(id) != null));
            lastErrors = lastErrors.Distinct().ToList();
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
        // Точки
        // ------------------------------------------------------------------

        private static string EffectName(ExplorationEffectKind effect)
        {
            switch (effect)
            {
                case ExplorationEffectKind.Money: return "деньги";
                case ExplorationEffectKind.Item: return "вещь";
                case ExplorationEffectKind.RandomItem: return "случайная вещь пула";
                case ExplorationEffectKind.Knowledge: return "сведение";
                case ExplorationEffectKind.Flag: return "отметка истории";
                case ExplorationEffectKind.PlaceFlag: return "отметка этого места";
                case ExplorationEffectKind.RevealStage: return "открыть другую точку";
                case ExplorationEffectKind.Chronicle: return "запись в Хронику";
                default: return "только находка в тексте";
            }
        }

        private static readonly ExplorationEffectKind[] EffectOrder =
        {
            ExplorationEffectKind.ProgressOnly, ExplorationEffectKind.Money, ExplorationEffectKind.RandomItem,
            ExplorationEffectKind.Item, ExplorationEffectKind.Knowledge, ExplorationEffectKind.Flag, ExplorationEffectKind.RevealStage,
            ExplorationEffectKind.Chronicle, ExplorationEffectKind.PlaceFlag
        };

        // Два числа в одной строке: «от» и «до».
        private static void DrawRangeRow(string label, SerializedProperty min, SerializedProperty max)
        {
            Rect rect = EditorGUILayout.GetControlRect();
            Rect field = EditorGUI.PrefixLabel(rect, new GUIContent(label));
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            float half = (field.width - 6f) * 0.5f;
            EditorGUI.PropertyField(new Rect(field.x, field.y, half, field.height), min, GUIContent.none);
            EditorGUI.PropertyField(new Rect(field.x + half + 6f, field.y, half, field.height), max, GUIContent.none);
            EditorGUI.indentLevel = indent;
        }

        private static string MoneyHint(ExplorationSituationDefinition row)
        {
            if (!row.HasAmountSpread)
                return "Коэффициент 1–1 — ровно сумма. Например, 0,5–1,5 при сумме 10 даст от 5 до 15 зол. (один бросок на партию).";
            int low = (int)System.Math.Round(row.Amount * row.FactorMin, System.MidpointRounding.AwayFromZero);
            int high = (int)System.Math.Round(row.Amount * row.FactorMax, System.MidpointRounding.AwayFromZero);
            return "Выпадет от " + low + " до " + high + " зол. (один бросок на партию).";
        }

        private static string CountNote(ExplorationSituationDefinition row) =>
            row.CountMax <= 1 ? string.Empty : row.CountMin == row.CountMax ? " ×" + row.CountMin : " ×" + row.CountMin + "–" + row.CountMax;

        private string Consequence(ExplorationSituationDefinition row)
        {
            switch (row.Effect)
            {
                case ExplorationEffectKind.Money:
                {
                    string money = (row.Amount > 0 ? "+" : string.Empty) + row.Amount + " зол.";
                    if (!row.HasAmountSpread)
                        return money;
                    int low = (int)System.Math.Round(row.Amount * row.FactorMin, System.MidpointRounding.AwayFromZero);
                    int high = (int)System.Math.Round(row.Amount * row.FactorMax, System.MidpointRounding.AwayFromZero);
                    return money + " × " + row.FactorMin.ToString("0.##") + "–" + row.FactorMax.ToString("0.##") + " (" + low + "–" + high + " зол.)";
                }
                case ExplorationEffectKind.Item:
                    return "вещь «" + (FindDatabaseItem(row.EffectParam)?.Name ?? row.EffectParam) + "»" + CountNote(row);
                case ExplorationEffectKind.RandomItem:
                    return "случайная вещь пула «" + PoolName(string.IsNullOrEmpty(row.EffectParam) ? row.LocationId : row.EffectParam) + "»" + CountNote(row);
                case ExplorationEffectKind.ProgressOnly: return "нет";
                default: return EffectName(row.Effect);
            }
        }

        private static string Short(string text, int limit = 160)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "—";
            text = text.Replace("\n", " ");
            return text.Length <= limit ? text : text.Substring(0, limit) + "…";
        }

        // Лениво: при восстановлении раскладки окно создаётся раньше, чем готовы
        // EditorStyles, и статическое поле падало с NullReferenceException.
        private static GUIStyle cardText;
        private static GUIStyle CardText => cardText ??= new GUIStyle(EditorStyles.wordWrappedMiniLabel) { richText = false };

        private sealed class PointChains
        {
            public readonly List<List<(int Index, int Depth)>> Groups = new List<List<(int Index, int Depth)>>();
            public readonly List<(int Index, int Depth)>[] GroupByRow;
            public readonly int[] Parents;
            public readonly string[] OpenedBy;

            public PointChains(List<ExplorationSituationDefinition> rows, DialogueDatabaseAsset dialogues)
            {
                var byId = new Dictionary<string, int>();
                Parents = new int[rows.Count];
                OpenedBy = new string[rows.Count];
                GroupByRow = new List<(int Index, int Depth)>[rows.Count];
                for (int i = 0; i < rows.Count; i++)
                {
                    if (!string.IsNullOrEmpty(rows[i]?.Id) && !byId.ContainsKey(rows[i].Id))
                        byId.Add(rows[i].Id, i);
                    Parents[i] = -1;
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    string parentId = rows[i]?.ParentId;
                    if (!string.IsNullOrEmpty(parentId) && byId.TryGetValue(parentId, out int parent))
                        Parents[i] = parent;
                }
                LinkRevealedPoints(rows, dialogues);

                var children = new List<int>[rows.Count];
                for (int i = 0; i < rows.Count; i++)
                {
                    if (Parents[i] >= 0)
                    {
                        children[Parents[i]] ??= new List<int>();
                        children[Parents[i]].Add(i);
                    }
                }

                for (int i = 0; i < rows.Count; i++)
                    if (rows[i] != null && Parents[i] < 0)
                        AddGroup(i, children);
                // Даже ошибочную кольцевую связь нужно показать, чтобы её можно было исправить.
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i] != null && GroupByRow[i] == null)
                    {
                        int first = i;
                        var seen = new HashSet<int>();
                        while (seen.Add(first))
                            first = Parents[first];
                        AddGroup(first, children);
                    }
            }

            // Рядом с явными связями показываем точку, которую открывает один
            // однозначный источник. Сами условия и ParentId в базе не меняются.
            private void LinkRevealedPoints(List<ExplorationSituationDefinition> rows, DialogueDatabaseAsset dialogues)
            {
                var effects = rows.SelectMany((row, i) => OpeningEffects(row, dialogues)
                    .Where(effect => !string.IsNullOrEmpty(effect.Id) &&
                        (effect.Kind == ExplorationEffectKind.PlaceFlag || effect.Kind == ExplorationEffectKind.RevealStage))
                    .Select(effect => (Effect: effect, Source: i)))
                    .ToLookup(entry => entry.Effect, entry => entry.Source);
                for (int i = 0; i < rows.Count; i++)
                {
                    ExplorationSituationDefinition row = rows[i];
                    if (row == null || !string.IsNullOrEmpty(row.ParentId))
                        continue;

                    var direct = effects[(ExplorationEffectKind.RevealStage, row.Id)];
                    var flags = row.RevealWhen?.Conditions?.Where(condition => condition != null && !condition.Negate &&
                        condition.Type == NarrativeConditionType.ExplorationFlagSet);
                    if (row.RevealWhen?.Combinator == NarrativeConditionCombinator.Any && row.RevealWhen.Conditions?.Count > 1)
                        flags = null;
                    IEnumerable<int> flagSources = flags?.SelectMany(condition => effects[(ExplorationEffectKind.PlaceFlag, condition.StringParam)])
                        ?? Enumerable.Empty<int>();
                    List<string> pools = row.AllPools();
                    int[] candidates = direct.Concat(flagSources).Distinct().Where(source => source != i &&
                        pools.Exists(rows[source].InPool) && CanSharePlace(row, rows[source])).Take(2).ToArray();
                    if (candidates.Length != 1 || !CanFollow(i, candidates[0]))
                        continue;
                    Parents[i] = candidates[0];
                    OpenedBy[i] = direct.Contains(candidates[0]) ? "Открывается по итогу" : "Открывается по отметке";
                }
            }

            private static bool CanSharePlace(ExplorationSituationDefinition first, ExplorationSituationDefinition second) =>
                first.PlaceIds == null || first.PlaceIds.Count == 0 || first.PlaceIds.Exists(second.AllowsPlace);

            private static IEnumerable<(ExplorationEffectKind Kind, string Id)> OpeningEffects(
                ExplorationSituationDefinition row, DialogueDatabaseAsset dialogues)
            {
                if (row == null)
                    yield break;
                yield return (row.Effect, row.EffectParam);
                var variants = (row.ResultVariants ?? Enumerable.Empty<ExplorationTextVariant>())
                    .Concat(new[] { row.SuccessResult, row.FailureResult });
                foreach (ExplorationTextVariant variant in variants)
                    if (variant?.OwnEffect == true)
                        yield return (variant.Effect, variant.EffectParam);

                DialogueDefinitionData dialogue = string.IsNullOrEmpty(row.DialogueId) ? null : dialogues?.FindDialogue(row.DialogueId);
                if (dialogue == null)
                    yield break;
                foreach (DialogueNodeData node in dialogue.Nodes)
                {
                    if (node == null)
                        continue;
                    var effects = node.TextBlocks.Where(block => block != null).SelectMany(block => block.OnRevealEffects)
                        .Concat(node.Choices.Where(choice => choice != null).SelectMany(choice => choice.SuccessEffects.Concat(choice.FailureEffects)));
                    foreach (NarrativeEffect effect in effects)
                        if (effect?.Type == NarrativeEffectType.SetExplorationFlag)
                            yield return (ExplorationEffectKind.PlaceFlag, effect.StringParam);
                }
            }

            private void AddGroup(int first, List<int>[] children)
            {
                var group = new List<(int Index, int Depth)>();
                var pending = new Stack<(int Index, int Depth)>();
                pending.Push((first, 0));
                while (pending.Count > 0)
                {
                    var step = pending.Pop();
                    if (GroupByRow[step.Index] != null)
                        continue;
                    GroupByRow[step.Index] = group;
                    group.Add(step);
                    List<int> next = children[step.Index];
                    if (next != null)
                        for (int i = next.Count - 1; i >= 0; i--)
                            pending.Push((next[i], step.Depth + 1));
                }
                Groups.Add(group);
            }

            public bool CanFollow(int row, int candidate)
            {
                for (int remaining = Parents.Length; candidate >= 0 && remaining > 0; remaining--)
                {
                    if (candidate == row)
                        return false;
                    candidate = Parents[candidate];
                }
                return candidate < 0;
            }
        }

        private void DrawPoints()
        {
            List<ExplorationPoolDefinition> pools = Pools();
            SerializedProperty rows = serialized.FindProperty("situations");
            var chains = new PointChains(database.situations, dialogues);

            EditorGUILayout.BeginHorizontal();
            List<string> poolIds = new List<string> { string.Empty };
            List<string> poolNames = new List<string> { "Все пулы" };
            foreach (ExplorationPoolDefinition pool in pools)
            {
                poolIds.Add(pool.Id);
                poolNames.Add(pool.Name + "  (" + chains.Groups.Count(group => GroupInPool(group, pool.Id)) + ")");
            }
            int poolIndex = Mathf.Max(0, poolIds.IndexOf(poolFilter));
            poolFilter = poolIds[EditorGUILayout.Popup(poolIndex, poolNames.ToArray(), GUILayout.Width(235f))];
            CombatFilter previousCombatFilter = combatFilter;
            combatFilter = (CombatFilter)EditorGUILayout.Popup((int)combatFilter, CombatFilterNames, GUILayout.Width(115f));
            search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.Width(165f));
            showDisabled = EditorGUILayout.ToggleLeft("Выключенные тоже", showDisabled, GUILayout.Width(140f));
            if (selectedRow >= 0 && selectedRow < rows.arraySize &&
                (chains.GroupByRow[selectedRow] == null || !GroupInPool(chains.GroupByRow[selectedRow], poolFilter) ||
                    (previousCombatFilter != combatFilter && !MatchesCombatFilter(chains.GroupByRow[selectedRow]))))
                selectedRow = -1;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+ Точка", GUILayout.Width(80f)))
            {
                AddRow(null);
                chains = new PointChains(database.situations, dialogues);
            }
            GUI.enabled = selectedRow >= 0 && selectedRow < rows.arraySize && database.situations[selectedRow] != null;
            if (GUILayout.Button("Копия", GUILayout.Width(70f)))
            {
                AddRow(database.situations[selectedRow]);
                chains = new PointChains(database.situations, dialogues);
            }
            if (GUILayout.Button("Удалить", GUILayout.Width(80f)) &&
                EditorUtility.DisplayDialog("Удалить точку", "Удалить «" + database.situations[selectedRow].Title + "»? Уже выданное партиям останется в их сохранениях.", "Удалить", "Отмена"))
            {
                Undo.RecordObject(database, "Удалить точку");
                database.situations.RemoveAt(selectedRow);
                EditorUtility.SetDirty(database);
                serialized.Update();
                selectedRow = -1;
                chains = new PointChains(database.situations, dialogues);
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            float listWidth = Mathf.Clamp(position.width * 0.3f, 260f, 380f);
            listScroll = EditorGUILayout.BeginScrollView(listScroll, GUILayout.Width(listWidth));
            foreach (var group in chains.Groups)
            {
                if (!MatchesCombatFilter(group) || !GroupInPool(group, poolFilter) ||
                    !group.Any(step => MatchesSearch(database.situations[step.Index])))
                    continue;
                DrawPointGroup(chains, group, listWidth);
            }
            EditorGUILayout.EndScrollView();

            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            if (selectedRow >= 0 && selectedRow < rows.arraySize && chains.GroupByRow[selectedRow] != null)
            {
                int current = selectedRow;
                ExplorationSituationDefinition row = database.situations[current];
                SerializedProperty property = rows.GetArrayElementAtIndex(current);
                DrawCardSummary(property, row, chains, current);
                if (IsAttachedBattle(chains, current))
                    DrawAttachedBattle(property);
                else
                    DrawRowEditor(property, row);
                foreach (var step in chains.GroupByRow[current])
                {
                    int index = step.Index;
                    if (chains.Parents[index] != current || !IsAttachedBattle(chains, index))
                        continue;
                    string battleId = database.situations[index].Id;
                    string label = ChainStepLabel(chains, index) + " · " + database.situations[index].Title;
                    if (EditorGUILayout.Foldout(expandedBattleSteps.Contains(battleId), label, true))
                    {
                        expandedBattleSteps.Add(battleId);
                        EditorGUI.indentLevel++;
                        DrawAttachedBattle(rows.GetArrayElementAtIndex(index));
                        EditorGUI.indentLevel--;
                    }
                    else
                        expandedBattleSteps.Remove(battleId);
                }
            }
            else
                EditorGUILayout.HelpBox("Выберите точку слева, чтобы изменить её.", MessageType.None);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndHorizontal();
        }

        private bool MatchesCombatFilter(List<(int Index, int Depth)> group) => combatFilter switch
        {
            CombatFilter.Combat => group.Any(step => ExplorationService.IsBattle(database.situations[step.Index])),
            CombatFilter.NonCombat => group.All(step => !ExplorationService.IsBattle(database.situations[step.Index])),
            _ => true
        };

        private bool GroupInPool(List<(int Index, int Depth)> group, string poolId) =>
            group.Any(step =>
            {
                ExplorationSituationDefinition row = database.situations[step.Index];
                return (showDisabled || row.Enabled) && (string.IsNullOrEmpty(poolId) || row.InPool(poolId));
            });

        private bool MatchesSearch(ExplorationSituationDefinition row) =>
            (showDisabled || row.Enabled) && (string.IsNullOrWhiteSpace(search) ||
                (row.Title + " " + row.Description + " " + row.ResultText + " " + row.ActionLabel)
                .IndexOf(search, System.StringComparison.OrdinalIgnoreCase) >= 0);

        private void DrawPointGroup(PointChains chains, List<(int Index, int Depth)> group, float listWidth)
        {
            int first = group[0].Index;
            ExplorationSituationDefinition root = database.situations[first];
            if (group.Count == 1)
            {
                if (DrawPointCard(root, string.Empty, selectedRow == first))
                    SelectPoint(chains, first);
                return;
            }

            bool expanded = expandedChains.Contains(root.Id);
            string mark = expanded ? "▼ " : "▶ ";
            IEnumerable<string> pools = group.SelectMany(step => database.situations[step.Index].AllPools()).Distinct();
            if (DrawPointCard(root, mark, group.Any(step => step.Index == selectedRow), group.Count, pools))
            {
                if (expanded)
                    expandedChains.Remove(root.Id);
                else
                    SelectPoint(chains, first);
            }

            if (expanded)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                foreach (var step in group)
                    if (showDisabled || database.situations[step.Index].Enabled)
                        DrawChainStep(chains, step.Index, step.Depth, listWidth - 28f);
                EditorGUILayout.EndVertical();
            }
        }

        private void SelectPoint(PointChains chains, int index)
        {
            selectedRow = index;
            detailScroll = Vector2.zero;
            expandedChains.Add(database.situations[chains.GroupByRow[index][0].Index].Id);
            GUI.FocusControl(null);
            Repaint();
        }

        private bool DrawPointCard(ExplorationSituationDefinition row, string mark, bool selected, int count = 1, IEnumerable<string> pools = null)
        {
            GUIStyle box = new GUIStyle(selected ? EditorStyles.helpBox : "box") { padding = new RectOffset(4, 6, 3, 3), margin = new RectOffset(2, 2, 1, 1) };
            EditorGUILayout.BeginHorizontal(box, GUILayout.Height(44f));
            Rect thumb = GUILayoutUtility.GetRect(58f, 38f, GUILayout.Width(58f), GUILayout.Height(38f));
            Texture2D picture = database.PictureOf(row.Id);
            HandlePictureDrop(thumb, row.Id);
            if (picture != null)
                GUI.DrawTexture(thumb, picture, ScaleMode.ScaleAndCrop);
            else
                EditorGUI.DrawRect(thumb, new Color(0.2f, 0.19f, 0.17f));
            EditorGUILayout.BeginVertical();
            GUIStyle title = new GUIStyle(EditorStyles.boldLabel);
            if (!row.Enabled)
                title.normal.textColor = Color.gray;
            EditorGUILayout.LabelField(new GUIContent(mark + row.Title, row.Title), title);
            string kind = count > 1 ? "точек в цепочке: " + count
                : row.Kind == ExplorationActionKind.Battle ? "схватка" : !string.IsNullOrEmpty(row.DialogueId) ? "сцена" : "рассказчик";
            EditorGUILayout.LabelField(string.Join(", ", (pools ?? row.AllPools()).Select(PoolName)) + " · " + kind +
                (row.Required ? " · обязательная" : string.Empty) + (!row.Enabled ? " · выключена" : string.Empty), EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
            Rect rect = GUILayoutUtility.GetLastRect();
            HandlePictureDrop(rect, row.Id);
            if (Event.current.type != EventType.MouseDown || Event.current.button != 0 || !rect.Contains(Event.current.mousePosition))
                return false;
            Event.current.Use();
            Repaint();
            return true;
        }

        private bool IsAttachedBattle(PointChains chains, int index) =>
            chains.Parents[index] >= 0 &&
            ExplorationService.IsBattleStepOf(database.situations[index], database.situations[chains.Parents[index]]);

        private string ChainStepLabel(PointChains chains, int index)
        {
            ExplorationSituationDefinition row = database.situations[index];
            int previous = chains.Parents[index];
            if (previous < 0)
                return string.IsNullOrEmpty(row.ParentId) ? "Начало" : "Предшественник не найден";
            if (chains.GroupByRow[index][0].Index == index)
                return "Кольцевая связь";
            if (chains.OpenedBy[index] != null)
                return chains.OpenedBy[index];

            ExplorationSituationDefinition parent = database.situations[previous];
            if (IsAttachedBattle(chains, index))
                return parent.FailureBattleId == row.Id ? "Схватка при провале" : "Схватка после диалога";
            string label = row.ParentOutcome switch
            {
                ExplorationParentOutcome.Completed when ExplorationService.IsBattle(parent) => "После победы",
                ExplorationParentOutcome.Completed => "После завершения",
                ExplorationParentOutcome.Succeeded => "После успеха",
                ExplorationParentOutcome.Failed => "После провала",
                _ => "После осмотра",
            };
            return row.AfterReturn ? label + " при возврате" : label;
        }

        private static GUIStyle chainStepStyle;
        private static GUIStyle currentChainStepStyle;

        private void DrawChainStep(PointChains chains, int index, int depth, float listWidth = 0f)
        {
            chainStepStyle ??= new GUIStyle(EditorStyles.miniButton)
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                fixedHeight = 0f,
                padding = new RectOffset(6, 6, 4, 4),
            };
            currentChainStepStyle ??= new GUIStyle(chainStepStyle) { fontStyle = FontStyle.Bold };
            ExplorationSituationDefinition row = database.situations[index];
            string label = ChainStepLabel(chains, index) + " · " + row.Title + (row.Enabled ? string.Empty : " · выключена");
            string tooltip = label;
            if (row.RevealWhen?.Conditions?.Count > 0)
                tooltip += "\nВидна, если " + DescribeConditions(row.RevealWhen);
            EditorGUILayout.BeginHorizontal();
            float indent = Mathf.Min(depth, 5) * 11f;
            GUILayout.Space(indent);
            var content = new GUIContent(label, tooltip);
            GUIStyle style = selectedRow == index ? currentChainStepStyle : chainStepStyle;
            float width = listWidth - indent;
            bool clicked = listWidth > 0f
                ? GUILayout.Button(content, style, GUILayout.Width(width), GUILayout.Height(Mathf.Max(24f, style.CalcHeight(content, width))))
                : GUILayout.Button(content, style, GUILayout.MinHeight(24f), GUILayout.ExpandWidth(true));
            if (clicked && selectedRow != index)
                SelectPoint(chains, index);
            EditorGUILayout.EndHorizontal();
        }

        private static readonly string[] ParentOutcomes = { "Осмотрена", "Завершена", "Успех", "Провал" };

        private void DrawChain(SerializedProperty property, PointChains chains, int index)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.ExpandWidth(true));
            bool attachedBattle = IsAttachedBattle(chains, index);
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 151f;
            Field(property.FindPropertyRelative("Enabled"), "Используется в игре",
                "Разрешает появление этой точки в обычной партии. Для проверки выключенной точки используйте «▶ Проверить в игре».");
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Цепочка событий", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(attachedBattle))
            {
                SerializedProperty parent = property.FindPropertyRelative("ParentId");
                DrawParentPopup(parent, chains, index);
                if (!string.IsNullOrEmpty(database.situations[index].ParentId))
                {
                    SerializedProperty outcome = property.FindPropertyRelative("ParentOutcome");
                    outcome.enumValueIndex = EditorGUILayout.Popup("Предыдущая точка", outcome.enumValueIndex, ParentOutcomes);
                    Field(property.FindPropertyRelative("AfterReturn"), "При следующем визите");
                }
                else
                    Field(property.FindPropertyRelative("AtEntrance"), "От входа");
            }
            EditorGUIUtility.labelWidth = labelWidth;
            if (attachedBattle)
                EditorGUILayout.LabelField("Связь со схваткой задаётся в исходной точке.", CardText);
            EditorGUILayout.Space(4f);
            foreach (var step in chains.GroupByRow[index])
                DrawChainStep(chains, step.Index, step.Depth);
            EditorGUILayout.EndVertical();
        }

        // Кадр рассказчика и порядок событий видны рядом.
        private void DrawCardSummary(SerializedProperty property, ExplorationSituationDefinition row, PointChains chains, int index)
        {
            if (GUILayout.Button(new GUIContent("▶ Проверить в игре", "Открыть ветку этой точки на полигоне вместе с необходимыми предшественниками и продолжениями."), GUILayout.Height(26f)))
                PlayPointTest(row);
            Texture2D picture = database.PictureOf(row.Id);
            ExplorationPictureEntry entry = database.PictureEntry(row.Id);
            Vector2 frameSize = NarratorFrameSize();
            float height = 340f;
            float width = height * frameSize.x / frameSize.y;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical(GUILayout.Width(width));
            EditorGUILayout.LabelField("Кадр в окне рассказчика", EditorStyles.boldLabel);
            Rect image = GUILayoutUtility.GetRect(width, height, GUILayout.Width(width), GUILayout.Height(height));
            if (picture != null && entry != null)
                DrawFramedPicture(image, entry);
            else
            {
                EditorGUI.DrawRect(image, new Color(0.18f, 0.17f, 0.15f));
                GUI.Label(image, "Перетащите сюда картинку — из проекта или из папки на диске", new GUIStyle(EditorStyles.centeredGreyMiniLabel) { alignment = TextAnchor.MiddleCenter, wordWrap = true });
            }
            HandlePictureDrop(image, row.Id);
            if (entry != null)
            {
                EditorGUILayout.LabelField("Тяните картинку мышью, колесо — приблизить. Рамка — как в игре.", EditorStyles.wordWrappedMiniLabel);
                EditorGUI.BeginChangeCheck();
                float zoom = EditorGUILayout.Slider("Приближение", entry.Zoom, 1f, 4f);
                if (EditorGUI.EndChangeCheck())
                    ChangeFrame(entry, entry.Focus, zoom);
                if (GUILayout.Button("По центру"))
                    ChangeFrame(entry, new Vector2(0.5f, 0.5f), 1f);
            }
            Texture2D next = (Texture2D)EditorGUILayout.ObjectField("Картинка точки", picture, typeof(Texture2D), false);
            if (next != picture)
            {
                Undo.RecordObject(database, "Картинка точки");
                database.SetPicture(row.Id, next);
                EditorUtility.SetDirty(database);
                serialized.Update();
            }
            EditorGUILayout.EndVertical();
            DrawChain(property, chains, index);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField(row.Title, new GUIStyle(EditorStyles.boldLabel) { fontSize = 14 });
            string where = "Пулы: " + string.Join(", ", row.AllPools().Select(PoolName));
            if (row.PlaceIds != null && row.PlaceIds.Count > 0)
                where += " · только у: " + string.Join(", ", row.PlaceIds.Select(PlaceName));
            where += row.Required ? " · обязательная" : " · вес " + row.Weight;
            if (row.PlaceMax > 1)
                where += " · в месте ×" + (row.PlaceMin == row.PlaceMax ? row.PlaceMin.ToString() : row.PlaceMin + "–" + row.PlaceMax);
            EditorGUILayout.LabelField(where, CardText);
            EditorGUILayout.LabelField("Описание: " + Short(row.Description, 400), CardText);
            EditorGUILayout.LabelField("Действие: " + ExplorationService.ActionLabel(row), CardText);
            string result = row.Kind == ExplorationActionKind.Battle
                ? "Победа: " + Short(row.VictoryText, 200) + "  Отход: " + Short(row.RetreatText, 200)
                : row.ResultVariants != null && row.ResultVariants.Count > 0
                    ? string.Join(" / ", row.ResultVariants.Select(variant => Short(variant.Text, 200)))
                    : Short(row.ResultText, 400);
            EditorGUILayout.LabelField("Итог: " + result, CardText);
            EditorGUILayout.LabelField("Последствие: " + Consequence(row), CardText);
            if (ExplorationService.UsesCheck(row) && row.SuccessResult != null && row.SuccessResult.OwnEffect)
                EditorGUILayout.LabelField("При успехе: " + Consequence(row.WithEffectOf(row.SuccessResult)), CardText);
            if (ExplorationService.UsesCheck(row) && row.FailureResult != null && row.FailureResult.OwnEffect)
                EditorGUILayout.LabelField("При провале: " + Consequence(row.WithEffectOf(row.FailureResult)), CardText);
            List<ExplorationTextVariant> equal = EqualVariants(row);
            if (equal.Count > 0)
            {
                int total = EqualTotal(row);
                List<string> parts = new List<string>();
                if (row.HasMainResult)
                    parts.Add("основной: " + Consequence(row) + " — " + Percent(Mathf.Max(1, row.ResultWeight), total));
                foreach (ExplorationTextVariant v in equal)
                    parts.Add((v.OwnEffect ? Consequence(row.WithEffectOf(v)) : Consequence(row)) + " — " + Percent(Mathf.Max(1, v.Weight), total));
                EditorGUILayout.LabelField("Итоги (случайно): " + string.Join(" / ", parts), CardText);
            }
            List<string> checks = new List<string>();
            if (ExplorationService.UsesCheck(row))
                checks.Add(ExplorationService.CheckName(row) + ", сложность " + row.CheckDifficulty + " (" + DifficultyName(row.CheckDifficulty) +
                           "); провал: " + Short(string.IsNullOrWhiteSpace(row.FailureText) ? "«Не вышло.»" : row.FailureText, 120));
            if (!string.IsNullOrEmpty(row.DialogueId))
                checks.Add("сцена «" + DialogueTitle(row.DialogueId) + "»");
            if (row.Conditions?.Conditions?.Count > 0)
                checks.Add("появляется, если " + DescribeConditions(row.Conditions));
            if (row.RevealWhen?.Conditions?.Count > 0)
                checks.Add("видна, если " + DescribeConditions(row.RevealWhen));
            if (!string.IsNullOrEmpty(row.RepeatUntilFlag))
                checks.Add("можно повторять, пока не получится");
            EditorGUILayout.LabelField("Проверки: " + (checks.Count > 0 ? string.Join("; ", checks) : "нет"), CardText);
            EditorGUILayout.EndVertical();
        }

        // Рамка рассказчика — размер портрета экрана «Диалог» UI Конструктора.
        private static Vector2 NarratorFrameSize()
        {
            Object layouts = AssetDatabase.LoadAssetAtPath<Object>("Assets/_Project/UILayout/Resources/UILayout/KingdomSurvivalUILayouts.asset");
            SerializedProperty screens = layouts != null ? new SerializedObject(layouts).FindProperty("screens") : null;
            if (screens != null && screens.isArray)
            {
                for (int i = 0; i < screens.arraySize; i++)
                {
                    SerializedProperty screen = screens.GetArrayElementAtIndex(i);
                    if (screen.FindPropertyRelative("id")?.stringValue != "narrative-dialogue")
                        continue;
                    SerializedProperty elements = screen.FindPropertyRelative("elements");
                    for (int j = 0; elements != null && j < elements.arraySize; j++)
                    {
                        SerializedProperty element = elements.GetArrayElementAtIndex(j);
                        if (element.FindPropertyRelative("id")?.stringValue != "portrait")
                            continue;
                        Rect rect = element.FindPropertyRelative("rect").rectValue;
                        if (rect.width > 1f && rect.height > 1f)
                            return rect.size;
                    }
                }
            }
            return new Vector2(250f, 350f);
        }

        // Пул названий: по строке на название; место получает случайное.
        private void DrawNamePool(SerializedProperty names)
        {
            List<string> lines = new List<string>();
            for (int i = 0; i < names.arraySize; i++)
                lines.Add(names.GetArrayElementAtIndex(i).stringValue);
            EditorGUILayout.LabelField("Названия мест (по одному в строке; место получает случайное)");
            string text = string.Join("\n", lines);
            string next = EditorGUILayout.TextArea(text, new GUIStyle(EditorStyles.textArea) { wordWrap = true }, GUILayout.MinHeight(70f));
            if (next == text)
                return;
            List<string> parsed = next.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
            names.arraySize = parsed.Count;
            for (int i = 0; i < parsed.Count; i++)
                names.GetArrayElementAtIndex(i).stringValue = parsed[i];
        }

        // Колонка рисунка в игре: от левого края до панели окна диалога.
        private static Vector2 BackgroundFrameSize()
        {
            Object layouts = AssetDatabase.LoadAssetAtPath<Object>("Assets/_Project/UILayout/Resources/UILayout/KingdomSurvivalUILayouts.asset");
            SerializedProperty screens = layouts != null ? new SerializedObject(layouts).FindProperty("screens") : null;
            for (int i = 0; screens != null && i < screens.arraySize; i++)
            {
                SerializedProperty screen = screens.GetArrayElementAtIndex(i);
                if (screen.FindPropertyRelative("id")?.stringValue != "narrative-dialogue")
                    continue;
                SerializedProperty elements = screen.FindPropertyRelative("elements");
                for (int j = 0; elements != null && j < elements.arraySize; j++)
                {
                    SerializedProperty element = elements.GetArrayElementAtIndex(j);
                    if (element.FindPropertyRelative("id")?.stringValue == "panel")
                    {
                        float x = element.FindPropertyRelative("rect").rectValue.x;
                        if (x > 100f)
                            return new Vector2(x, 1080f);
                    }
                }
            }
            return new Vector2(1360f, 1080f);
        }

        private void ChangeBackgroundFrame(ExplorationPictureEntry entry, Vector2 focus, float zoom)
        {
            Undo.RecordObject(database, "Кадр фона");
            entry.BackgroundFocus = focus;
            entry.BackgroundZoom = zoom;
            EditorUtility.SetDirty(database);
            serialized.Update();
            Repaint();
        }

        private void DrawFramedPicture(Rect frame, ExplorationPictureEntry entry, bool background = false)
        {
            Texture2D picture = entry.Picture;
            Vector2 entryFocus = background ? entry.BackgroundFocus : entry.Focus;
            float entryZoom = background ? entry.BackgroundZoom : entry.Zoom;
            Rect crop = ExplorationPictureEntry.Crop(frame.size, new Vector2(picture.width, picture.height), entryFocus, entryZoom);
            GUI.BeginClip(frame);
            GUI.DrawTexture(crop, picture, ScaleMode.StretchToFill);
            GUI.EndClip();
            Handles.BeginGUI();
            Handles.color = new Color(0.44f, 0.4f, 0.3f);
            Handles.DrawSolidRectangleWithOutline(frame, Color.clear, new Color(0.44f, 0.4f, 0.3f));
            Handles.EndGUI();

            Event current = Event.current;
            if (!frame.Contains(current.mousePosition))
                return;
            EditorGUIUtility.AddCursorRect(frame, MouseCursor.Pan);
            if (current.type == EventType.MouseDrag && current.button == 0)
            {
                // Сдвиг кадра: картинка едет за мышью.
                Vector2 focus = entryFocus - new Vector2(current.delta.x / crop.width, current.delta.y / crop.height);
                Vector2 clamped = new Vector2(Mathf.Clamp01(focus.x), Mathf.Clamp01(focus.y));
                if (background)
                    ChangeBackgroundFrame(entry, clamped, entryZoom);
                else
                    ChangeFrame(entry, clamped, entryZoom);
                current.Use();
            }
            else if (current.type == EventType.ScrollWheel)
            {
                float zoomed = Mathf.Clamp(entryZoom * (current.delta.y < 0f ? 1.08f : 1f / 1.08f), 1f, 4f);
                if (background)
                    ChangeBackgroundFrame(entry, entryFocus, zoomed);
                else
                    ChangeFrame(entry, entryFocus, zoomed);
                current.Use();
            }
        }

        // ------------------------------------------------------------------
        // Картинки пулов: одна и та же картинка — фон места и окно рассказчика
        // ------------------------------------------------------------------

        private string picturesPool = ExplorationPools.Mine;
        private int selectedPicture = -1;
        private Vector2 picturesScroll;

        private void DrawPoolPictures()
        {
            // Наборы картинок — отдельно от пулов встреч.
            List<(string Id, string Name)> sets = database.PictureSets();
            int index = Mathf.Max(0, sets.FindIndex(set => set.Id == picturesPool));
            EditorGUILayout.BeginHorizontal();
            int next = EditorGUILayout.Popup("Набор картинок", index, sets.Select(set => set.Name).ToArray(), GUILayout.Width(420f));
            if (sets.Count > 0 && sets[next].Id != picturesPool)
            {
                picturesPool = sets[next].Id;
                selectedPicture = -1;
            }
            string currentName = sets.Count > 0 ? sets[Mathf.Clamp(next, 0, sets.Count - 1)].Name : string.Empty;
            string renamed = EditorGUILayout.DelayedTextField(currentName, GUILayout.Width(200f));
            if (renamed != currentName && !string.IsNullOrWhiteSpace(renamed))
            {
                Undo.RecordObject(database, "Название набора");
                database.PoolPictures(picturesPool, true).Name = renamed;
                EditorUtility.SetDirty(database);
                serialized.Update();
            }
            if (GUILayout.Button("+ Набор", GUILayout.Width(80f)))
            {
                Undo.RecordObject(database, "Набор картинок");
                ExplorationPoolPictures added = database.PoolPictures("pics." + System.Guid.NewGuid().ToString("N").Substring(0, 8), true);
                added.Name = "Новый набор";
                picturesPool = added.PoolId;
                selectedPicture = -1;
                EditorUtility.SetDirty(database);
                serialized.Update();
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.HelpBox("Наборы картинок отдельны от пулов встреч: у пещер и нор пул встреч может быть общим, а картинки — свои. Какие наборы берёт вид места — вкладка «Виды мест». " +
                                    "Каждая картинка набора — фон места (рисунок со схемой, целиком, без искажения); у входа она же в окне рассказчика по кадру справа. В точки картинки пула не подмешиваются — у точки только её своя картинка. " +
                                    "Игра выбирает фон случайно для каждой партии.", MessageType.None);

            ExplorationPoolPictures pictures = database.PoolPictures(picturesPool);
            List<ExplorationPictureEntry> list = pictures?.Pictures ?? new List<ExplorationPictureEntry>();

            EditorGUILayout.BeginHorizontal();
            picturesScroll = EditorGUILayout.BeginScrollView(picturesScroll, GUILayout.Width(Mathf.Clamp(position.width * 0.45f, 320f, 560f)));
            Rect drop = GUILayoutUtility.GetRect(10f, 60f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(drop, new Color(0.18f, 0.17f, 0.15f));
            GUI.Label(drop, "Перетащите сюда картинки — из проекта или с диска (можно сразу несколько)",
                new GUIStyle(EditorStyles.centeredGreyMiniLabel) { alignment = TextAnchor.MiddleCenter, wordWrap = true });
            HandlePoolPicturesDrop(drop);

            const float thumbWidth = 150f;
            int columns = Mathf.Max(1, Mathf.FloorToInt((Mathf.Clamp(position.width * 0.45f, 320f, 560f) - 20f) / (thumbWidth + 6f)));
            for (int i = 0; i < list.Count; i += columns)
            {
                EditorGUILayout.BeginHorizontal();
                for (int j = i; j < Mathf.Min(list.Count, i + columns); j++)
                {
                    ExplorationPictureEntry entry = list[j];
                    EditorGUILayout.BeginVertical(j == selectedPicture ? EditorStyles.helpBox : GUIStyle.none, GUILayout.Width(thumbWidth));
                    Rect thumb = GUILayoutUtility.GetRect(thumbWidth, thumbWidth * 0.62f, GUILayout.Width(thumbWidth), GUILayout.Height(thumbWidth * 0.62f));
                    if (entry?.Picture != null)
                        GUI.DrawTexture(thumb, entry.Picture, ScaleMode.ScaleAndCrop);
                    if (Event.current.type == EventType.MouseDown && thumb.Contains(Event.current.mousePosition))
                    {
                        selectedPicture = j;
                        Event.current.Use();
                        Repaint();
                    }
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(entry?.Picture != null ? entry.Picture.name : "—", EditorStyles.miniLabel, GUILayout.Width(thumbWidth - 26f));
                    if (GUILayout.Button("×", GUILayout.Width(22f)))
                    {
                        Undo.RecordObject(database, "Убрать картинку");
                        list.RemoveAt(j);
                        EditorUtility.SetDirty(database);
                        serialized.Update();
                        selectedPicture = -1;
                        EditorGUILayout.EndHorizontal();
                        EditorGUILayout.EndVertical();
                        break;
                    }
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginVertical();
            if (selectedPicture >= 0 && selectedPicture < list.Count && list[selectedPicture]?.Picture != null)
            {
                ExplorationPictureEntry entry = list[selectedPicture];
                EditorGUILayout.LabelField("Окно рассказчика", EditorStyles.boldLabel);
                Vector2 frameSize = NarratorFrameSize();
                const float height = 340f;
                Rect frame = GUILayoutUtility.GetRect(height * frameSize.x / frameSize.y, height,
                    GUILayout.Width(height * frameSize.x / frameSize.y), GUILayout.Height(height));
                DrawFramedPicture(frame, entry);
                EditorGUILayout.LabelField("Тяните картинку мышью, колесо — приблизить.", EditorStyles.wordWrappedMiniLabel);
                EditorGUI.BeginChangeCheck();
                float zoom = EditorGUILayout.Slider("Приближение", entry.Zoom, 1f, 4f);
                if (EditorGUI.EndChangeCheck())
                    ChangeFrame(entry, entry.Focus, zoom);
                if (GUILayout.Button("По центру", GUILayout.Width(120f)))
                    ChangeFrame(entry, new Vector2(0.5f, 0.5f), 1f);
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("Фон места", EditorStyles.boldLabel);
                Vector2 backgroundSize = BackgroundFrameSize();
                const float backgroundHeight = 300f;
                Rect backgroundFrame = GUILayoutUtility.GetRect(backgroundHeight * backgroundSize.x / backgroundSize.y, backgroundHeight,
                    GUILayout.Width(backgroundHeight * backgroundSize.x / backgroundSize.y), GUILayout.Height(backgroundHeight));
                DrawFramedPicture(backgroundFrame, entry, true);
                EditorGUILayout.LabelField("Рамка — колонка рисунка до окна диалога. Тяните картинку мышью, колесо — приблизить.", EditorStyles.wordWrappedMiniLabel);
                EditorGUI.BeginChangeCheck();
                float backgroundZoom = EditorGUILayout.Slider("Приближение фона", entry.BackgroundZoom, 1f, 4f);
                if (EditorGUI.EndChangeCheck())
                    ChangeBackgroundFrame(entry, entry.BackgroundFocus, backgroundZoom);
                if (GUILayout.Button("Фон по центру", GUILayout.Width(120f)))
                    ChangeBackgroundFrame(entry, new Vector2(0.5f, 0.5f), 1f);
            }
            else
                EditorGUILayout.HelpBox("Выберите картинку слева, чтобы подогнать её кадр в окне рассказчика.", MessageType.None);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        private void HandlePoolPicturesDrop(Rect rect)
        {
            Event current = Event.current;
            if ((current.type != EventType.DragUpdated && current.type != EventType.DragPerform) || !rect.Contains(current.mousePosition))
                return;
            bool any = DragAndDrop.objectReferences.Any(item => item is Texture2D || item is Sprite) || DragAndDrop.paths.Any(IsImageFile);
            if (!any)
                return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                List<Texture2D> textures = new List<Texture2D>();
                foreach (Object dragged in DragAndDrop.objectReferences)
                {
                    if (dragged is Texture2D texture)
                        textures.Add(texture);
                    else if (dragged is Sprite sprite)
                        textures.Add(sprite.texture);
                }
                if (textures.Count == 0)
                {
                    foreach (string path in DragAndDrop.paths)
                    {
                        if (!IsImageFile(path))
                            continue;
                        string projectPath = path.Replace('\\', '/');
                        if (!projectPath.StartsWith("Assets/"))
                        {
                            System.IO.Directory.CreateDirectory(PictureFolder);
                            projectPath = AssetDatabase.GenerateUniqueAssetPath(PictureFolder + "/" + System.IO.Path.GetFileName(path));
                            System.IO.File.Copy(path, projectPath);
                            AssetDatabase.ImportAsset(projectPath, ImportAssetOptions.ForceSynchronousImport);
                        }
                        Texture2D imported = AssetDatabase.LoadAssetAtPath<Texture2D>(projectPath);
                        if (imported != null)
                            textures.Add(imported);
                    }
                }
                if (textures.Count > 0)
                {
                    Undo.RecordObject(database, "Картинки пула");
                    ExplorationPoolPictures pictures = database.PoolPictures(picturesPool, true);
                    foreach (Texture2D texture in textures)
                    {
                        if (!pictures.Pictures.Exists(entry => entry != null && entry.Picture == texture))
                            pictures.Pictures.Add(new ExplorationPictureEntry { SituationId = string.Empty, Picture = texture });
                    }
                    EditorUtility.SetDirty(database);
                    serialized.Update();
                    selectedPicture = pictures.Pictures.Count - 1;
                    Repaint();
                }
            }
            current.Use();
        }

        private void ChangeFrame(ExplorationPictureEntry entry, Vector2 focus, float zoom)
        {
            Undo.RecordObject(database, "Кадр картинки");
            entry.Focus = focus;
            entry.Zoom = zoom;
            EditorUtility.SetDirty(database);
            serialized.Update();
            Repaint();
        }

        // Ключ читает полигон (PrototypeUIController.ExplorationTestRowKey).
        private const string TestRowKey = "KingdomSurvival.ExplorationTestRow";
        private const string SandboxScenePath = "Assets/_Project/Scenes/ExplorationSandbox.unity";

        // Проверка ветки: сохранить базу и запустить игру в сцене полигона.
        private void PlayPointTest(ExplorationSituationDefinition row)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Проверка точки", "Сначала остановите игру (Play Mode), затем нажмите кнопку снова.", "Понятно");
                return;
            }
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssetIfDirty(database);
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            PlayerPrefs.SetString(TestRowKey, row.Id);
            PlayerPrefs.Save();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(SandboxScenePath);
            EditorApplication.EnterPlaymode();
        }

        // Картинка перетаскиванием: из окна проекта (текстура или спрайт) или
        // файлом с диска — тогда он копируется в проект и импортируется.
        private const string PictureFolder = "Assets/_Project/BattlefieldDatabase/ExplorationPictures";

        private void HandlePictureDrop(Rect rect, string rowId)
        {
            Event current = Event.current;
            if ((current.type != EventType.DragUpdated && current.type != EventType.DragPerform) || !rect.Contains(current.mousePosition))
                return;
            Texture2D texture = DraggedTexture(false);
            bool externalFile = texture == null && DragAndDrop.paths.Any(IsImageFile);
            if (texture == null && !externalFile)
                return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                texture = DraggedTexture(true);
                if (texture != null)
                {
                    Undo.RecordObject(database, "Картинка точки");
                    database.SetPicture(rowId, texture);
                    EditorUtility.SetDirty(database);
                    serialized.Update();
                    Repaint();
                }
            }
            current.Use();
        }

        private static Texture2D DraggedTexture(bool importFiles)
        {
            foreach (Object dragged in DragAndDrop.objectReferences)
            {
                if (dragged is Texture2D texture)
                    return texture;
                if (dragged is Sprite sprite)
                    return sprite.texture;
            }
            if (!importFiles)
                return null;
            foreach (string path in DragAndDrop.paths)
            {
                if (!IsImageFile(path))
                    continue;
                string projectPath = path.Replace('\\', '/');
                if (!projectPath.StartsWith("Assets/"))
                {
                    System.IO.Directory.CreateDirectory(PictureFolder);
                    projectPath = AssetDatabase.GenerateUniqueAssetPath(PictureFolder + "/" + System.IO.Path.GetFileName(path));
                    System.IO.File.Copy(path, projectPath);
                    AssetDatabase.ImportAsset(projectPath);
                }
                Texture2D imported = AssetDatabase.LoadAssetAtPath<Texture2D>(projectPath);
                if (imported != null)
                    return imported;
            }
            return null;
        }

        // Сложность — любое целое 5–23 (NarrativeDifficulty), шаг 1.
        private static readonly int[] DifficultyValues = Enumerable.Range(NarrativeDifficulty.MinDifficulty,
            NarrativeDifficulty.MaxDifficulty - NarrativeDifficulty.MinDifficulty + 1).ToArray();

        private static string DifficultyName(int value)
        {
            string label = NarrativeDifficultyLabels.GetLabel(value);
            return string.IsNullOrEmpty(label) ? "промежуточная" : label.ToLowerInvariant();
        }

        private static List<(string Id, string Name)> CompetencyChoices()
        {
            List<(string, string)> result = new List<(string, string)> { (string.Empty, "без компетенции") };
            foreach (System.Reflection.FieldInfo field in typeof(NarrativeCompetencyIds).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (field.IsLiteral && field.FieldType == typeof(string))
                {
                    string id = (string)field.GetRawConstantValue();
                    result.Add((id, NarrativeCompetencyLabels.GetLabel(id)));
                }
            }
            return result;
        }

        // Галочка «своё последствие» исхода проверки и его поля.
        private void DrawOutcomeEffect(SerializedProperty outcome, ExplorationTextVariant data, ExplorationSituationDefinition row, string label)
        {
            if (outcome == null)
                return;
            SerializedProperty own = outcome.FindPropertyRelative("OwnEffect");
            own.boolValue = EditorGUILayout.ToggleLeft(label, own.boolValue);
            if (!own.boolValue)
                return;
            EditorGUI.indentLevel++;
            DrawEffectFields(outcome, row.WithEffectOf(data), row, "Последствие");
            EditorGUI.indentLevel--;
        }

        private void DrawCheckEditor(SerializedProperty property, ExplorationSituationDefinition row)
        {
            Section("Проверка героя");
            if (row.Kind == ExplorationActionKind.Battle || !string.IsNullOrEmpty(row.DialogueId))
            {
                EditorGUILayout.HelpBox("У схватки и у точки со сценой проверку задаёт сама сцена или бой.", MessageType.None);
                return;
            }
            SerializedProperty has = property.FindPropertyRelative("HasCheck");
            has.boolValue = EditorGUILayout.ToggleLeft("Проверять героя при осмотре", has.boolValue);
            if (!has.boolValue)
                return;
            EditorGUI.indentLevel++;
            HeroQuality[] qualities = (HeroQuality[])System.Enum.GetValues(typeof(HeroQuality));
            SerializedProperty quality = property.FindPropertyRelative("CheckQuality");
            int qualityIndex = Mathf.Max(0, System.Array.IndexOf(qualities, row.CheckQuality));
            quality.enumValueIndex = (int)qualities[EditorGUILayout.Popup("Качество", qualityIndex, qualities.Select(NarrativeQualityLabels.GetLabel).ToArray())];

            List<(string Id, string Name)> competencies = CompetencyChoices();
            SerializedProperty competency = property.FindPropertyRelative("CheckCompetencyId");
            int competencyIndex = Mathf.Max(0, competencies.FindIndex(item => item.Id == competency.stringValue));
            competency.stringValue = competencies[EditorGUILayout.Popup("Компетенция", competencyIndex, competencies.Select(item => item.Name).ToArray())].Id;

            SerializedProperty difficulty = property.FindPropertyRelative("CheckDifficulty");
            int difficultyIndex = System.Array.IndexOf(DifficultyValues, NarrativeDifficulty.Clamp(difficulty.intValue));
            int chosen = DifficultyValues[EditorGUILayout.Popup("Сложность", difficultyIndex,
                DifficultyValues.Select(value => string.IsNullOrEmpty(NarrativeDifficultyLabels.GetLabel(value))
                    ? value.ToString() : value + " — " + DifficultyName(value)).ToArray())];
            if (chosen != difficulty.intValue)
                difficulty.intValue = chosen;
            EditorGUILayout.LabelField("После «Исследовать» игрок видит описание и выбирает: «" + ExplorationService.ActionLabel(row) +
                "» (проверка, на кнопке — шанс) или отказ. Успех: итог и последствие точки (и варианты итога). " +
                "Провал: свой итог и, по галочке, своё последствие.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.BeginVertical("box");
            TextArea(property.FindPropertyRelative("SuccessText"), "Итог при успехе (пусто — «Итог»; {gold}, {item})", 2);
            DrawOutcomeEffect(property.FindPropertyRelative("SuccessResult"), row.SuccessResult, row,
                "Последствие при успехе (иначе — последствие точки: " + Consequence(row) + ")");
            EditorGUILayout.EndVertical();
            EditorGUILayout.BeginVertical("box");
            TextArea(property.FindPropertyRelative("FailureText"), "Итог при провале ({gold}, {item})", 2);
            DrawOutcomeEffect(property.FindPropertyRelative("FailureResult"), row.FailureResult, row, "Последствие при провале (иначе — никакого)");
            EditorGUILayout.HelpBox("Деньги можно задать с минусом — отряд потеряет серебро.", MessageType.None);
            EditorGUILayout.EndVertical();
            Field(property.FindPropertyRelative("SkipLabel"), "Кнопка отказа");
            TextArea(property.FindPropertyRelative("SkipText"), "Итог отказа (пусто — «Вы не стали задерживаться…»)", 2);
            EditorGUI.indentLevel--;
        }

        private void AddRow(ExplorationSituationDefinition source)
        {
            Undo.RecordObject(database, "Точка исследования");
            ExplorationSituationDefinition row = source != null
                ? JsonUtility.FromJson<ExplorationSituationDefinition>(JsonUtility.ToJson(source))
                : new ExplorationSituationDefinition { Title = "Новая точка", ActionLabel = "Осмотреться", LocationId = string.IsNullOrEmpty(poolFilter) ? ExplorationPools.Mine : poolFilter };
            row.Id = "row." + System.Guid.NewGuid().ToString("N").Substring(0, 8);
            row.Enabled = false;
            if (source != null)
                row.Title += " (копия)";
            database.situations.Add(row);
            EditorUtility.SetDirty(database);
            serialized.Update();
            selectedRow = database.situations.Count - 1;
        }

        private void DrawRowEditor(SerializedProperty property, ExplorationSituationDefinition row)
        {
            Section("Что видит игрок");
            Field(property.FindPropertyRelative("Title"), "Название точки");
            TextArea(property.FindPropertyRelative("Description"), "Описание (после «Исследовать»)");
            Field(property.FindPropertyRelative("ActionLabel"), "Что делает отряд (кнопка и строка игрока)");
            EditorGUILayout.LabelField("Осмотр перед действием (необязательно): сначала кнопка осмотра и её текст, потом действие.", EditorStyles.wordWrappedMiniLabel);
            Field(property.FindPropertyRelative("InspectLabel"), "Кнопка осмотра (пусто — без осмотра)");
            if (!string.IsNullOrWhiteSpace(row.InspectLabel))
                TextArea(property.FindPropertyRelative("InspectText"), "Что видно при осмотре", 2);

            Section("Где встречается");
            List<ExplorationPoolDefinition> pools = Pools();
            // Точка может входить сразу в несколько пулов: первый отмеченный —
            // основной (LocationId), остальные — ExtraPoolIds.
            EditorGUILayout.LabelField("Пулы (можно несколько)");
            List<string> chosen = row.AllPools();
            bool poolsChanged = false;
            EditorGUI.indentLevel++;
            foreach (ExplorationPoolDefinition item in pools)
            {
                bool on = chosen.Contains(item.Id);
                bool nextOn = EditorGUILayout.ToggleLeft(item.Name, on);
                if (nextOn == on)
                    continue;
                poolsChanged = true;
                if (nextOn) chosen.Add(item.Id); else if (chosen.Count > 1) chosen.Remove(item.Id);
            }
            EditorGUI.indentLevel--;
            if (poolsChanged)
            {
                property.FindPropertyRelative("LocationId").stringValue = chosen[0];
                SerializedProperty extra = property.FindPropertyRelative("ExtraPoolIds");
                extra.arraySize = chosen.Count - 1;
                for (int i = 1; i < chosen.Count; i++)
                    extra.GetArrayElementAtIndex(i - 1).stringValue = chosen[i];
            }
            Field(property.FindPropertyRelative("Required"), "Обязательная", "Попадает в каждую партию, где подходит по месту и условиям.");
            if (!row.Required)
                Field(property.FindPropertyRelative("Weight"), "Вес (чаще — больше)");
            if (row.CanRepeatInPlace)
            {
                DrawRangeRow("Сколько раз в месте: от / до", property.FindPropertyRelative("PlaceCountMin"), property.FindPropertyRelative("PlaceCountMax"));
                if (row.PlaceMax > 1)
                    EditorGUILayout.HelpBox("Если точка попала в место, она встаёт туда " + (row.PlaceMin == row.PlaceMax ? row.PlaceMin.ToString() : row.PlaceMin + "–" + row.PlaceMax) +
                        " раз(а): каждая копия — отдельная точка на рисунке со своим итогом и находкой. Копии занимают места из общего числа точек вида.",
                        MessageType.None);
            }
            else
                EditorGUILayout.LabelField("Сколько раз в месте", "1 — схватка и сцена не повторяются");
            DrawPlaceList(property.FindPropertyRelative("PlaceIds"));
            DrawChoicePopup(property.FindPropertyRelative("OnlySchemeId"), "Только у вида места",
                new[] { (string.Empty, "Любой вид из выбранных пулов") }.Concat(
                    ExplorationCatalog.Schemes.Select(scheme => (scheme.Id, scheme.DisplayName))).ToArray());

            Section("Чем кончается");
            int kind = EditorGUILayout.Popup("Вид точки", (int)row.Kind, new[] { "Осмотр (рассказчик или сцена)", "Схватка" });
            property.FindPropertyRelative("Kind").enumValueIndex = kind;
            if (kind == (int)ExplorationActionKind.Battle)
            {
                // 03.12.2026: схватка целиком в строке — противники, поле, тексты.
                DrawBattleSettings(property);
                EditorGUILayout.HelpBox("Поле — генерируемая арена: одно и то же при каждом возвращении к этой точке. Под землёй — темнота " +
                                        "(−1 Атака, −1 дальность). Число противников выпадает один раз на партию; после отхода их раны остаются.", MessageType.None);
            }
            else
            {
                TextArea(property.FindPropertyRelative("ResultText"),
                    "Итог" + (row.Effect == ExplorationEffectKind.RandomItem ? " ({item} — название вещи)"
                        : row.Effect == ExplorationEffectKind.Money ? " ({gold} — сумма)" : string.Empty));
                DrawDialoguePopup(property.FindPropertyRelative("DialogueId"));
                if (!string.IsNullOrEmpty(row.DialogueId))
                {
                    Field(property.FindPropertyRelative("DialogueBattleId"), "Схватка после сцены (ID)",
                        "После сцены игрок читает итог и получает кнопку «К бою» в этой же ситуации. Ограничьте её появление последствием нужного ответа.");
                    EditorGUILayout.PropertyField(property.FindPropertyRelative("AlternateDialogueBattleIds"),
                        new GUIContent("Другие схватки после сцены"), true);
                }
                Field(property.FindPropertyRelative("RequiredItemId"), "Снаряжение для действия (ID вещи)");
                if (!string.IsNullOrEmpty(row.RequiredItemId))
                    Field(property.FindPropertyRelative("SpendRequiredItem"), "Расходует одну вещь");
                Field(property.FindPropertyRelative("DawnOnly"), "Только на рассвете");
                Field(property.FindPropertyRelative("OpensSecondaryExit"), "Открывает второй выход");
                DrawEffectFields(property, row, row, "Последствие");
                DrawVariants(property, row);
            }
            DrawCheckEditor(property, row);
            if (row.HasCheck)
                Field(property.FindPropertyRelative("FailureBattleId"), "Схватка при провале (ID)",
                    "После провала игрок видит текст результата и кнопку «К бою».");
            Section("Цена и учёт");
            Field(property.FindPropertyRelative("Minutes"), "Цена, мин (−1 — как у вида места)");
            Field(property.FindPropertyRelative("CountsForProgress"), "Входит в «Исследовано»");

            Section("Проверки");
            DrawConditions(property.FindPropertyRelative("Conditions"), "Попадает в партию, если");
            DrawConditions(property.FindPropertyRelative("RevealWhen"), "Видна, если");
            DrawConditions(property.FindPropertyRelative("CompletedWhen"), "Считается пройденной, если");

            EditorGUILayout.Space(6f);
            showService = EditorGUILayout.Foldout(showService, "Служебное", true);
            if (showService)
            {
                EditorGUI.indentLevel++;
                Field(property.FindPropertyRelative("Id"), "ID (на него ссылаются сохранения)");
                Field(property.FindPropertyRelative("RepeatUntilFlag"), "Повторять, пока нет отметки");
                if (row.Effect == ExplorationEffectKind.RandomItem)
                    Field(property.FindPropertyRelative("EffectParam"), "Другой пул вещей (пусто — свой)");
                TextArea(property.FindPropertyRelative("AuthorNote"), "Заметка автора", 2);
                EditorGUI.indentLevel--;
            }
        }

        private void DrawPlaceList(SerializedProperty list)
        {
            List<string> chosen = new List<string>();
            for (int i = 0; i < list.arraySize; i++)
                chosen.Add(list.GetArrayElementAtIndex(i).stringValue);
            bool only = EditorGUILayout.Toggle(new GUIContent("Только у отдельных мест карты", "Например, история конкретной шахты."), chosen.Count > 0);
            if (!only)
            {
                if (chosen.Count > 0)
                    list.arraySize = 0;
                return;
            }
            List<(string Id, string Name)> places = MapPlaces();
            if (places.Count == 0)
            {
                EditorGUILayout.HelpBox("Места карты не найдены.", MessageType.None);
                return;
            }
            EditorGUI.indentLevel++;
            bool changed = false;
            foreach ((string id, string name) in places)
            {
                bool on = chosen.Contains(id);
                bool next = EditorGUILayout.ToggleLeft(name, on);
                if (next == on)
                    continue;
                changed = true;
                if (next) chosen.Add(id); else chosen.Remove(id);
            }
            EditorGUI.indentLevel--;
            if (!changed && chosen.Count > 0)
                return;
            if (chosen.Count == 0 && places.Count > 0 && !changed)
                chosen.Add(places[0].Id);
            list.arraySize = chosen.Count;
            for (int i = 0; i < chosen.Count; i++)
                list.GetArrayElementAtIndex(i).stringValue = chosen[i];
        }

        private void DrawParentPopup(SerializedProperty parent, PointChains chains, int index)
        {
            ExplorationSituationDefinition row = database.situations[index];
            List<string> pools = row.AllPools();
            string noParent = chains.OpenedBy[index] == null ? "— без предшественника —" : "— по условию —";
            var choices = new List<(int Index, string Id, string Title)> { (-1, string.Empty, noParent) };
            for (int i = 0; i < database.situations.Count; i++)
            {
                ExplorationSituationDefinition candidate = database.situations[i];
                if (!string.IsNullOrEmpty(candidate?.Id) && pools.Exists(candidate.InPool) && chains.CanFollow(index, i))
                    choices.Add((i, candidate.Id, candidate.Title));
            }

            int current = choices.FindIndex(choice => choice.Id == parent.stringValue);
            if (current < 0)
            {
                int previous = chains.Parents[index];
                string title = previous >= 0 ? database.situations[previous].Title : "Точка не найдена";
                current = choices.Count;
                choices.Add((previous, parent.stringValue, title + " · проверьте связь"));
            }

            int next = EditorGUILayout.Popup("Идёт после точки", current, choices.Select(choice => choice.Title).ToArray());
            if (next == current)
                return;
            parent.stringValue = choices[next].Id;
            int root = choices[next].Index < 0 ? index : chains.GroupByRow[choices[next].Index][0].Index;
            expandedChains.Add(database.situations[root].Id);
            Repaint();
        }

        private void DrawRowPopup(SerializedProperty property, string label, ExplorationSituationDefinition row, string none = "—")
        {
            List<ExplorationSituationDefinition> same = database.situations.FindAll(item => item != null && item != row && row.AllPools().Exists(item.InPool));
            List<string> names = new List<string> { none };
            names.AddRange(same.Select(item => item.Title));
            int index = same.FindIndex(item => item.Id == property.stringValue) + 1;
            int next = EditorGUILayout.Popup(label, index, names.ToArray());
            property.stringValue = next == 0 ? string.Empty : same[next - 1].Id;
        }

        private void DrawDialoguePopup(SerializedProperty property, string label = "Сцена Базы диалогов")
        {
            List<DialogueDefinitionData> all = dialogues != null ? dialogues.Dialogues.Where(item => item != null).ToList() : new List<DialogueDefinitionData>();
            List<string> names = new List<string> { label == "Сцена Базы диалогов" ? "— текст рассказчика —" : "— нет —" };
            names.AddRange(all.Select(item => string.IsNullOrWhiteSpace(item.Title) ? item.Id : item.Title));
            int index = all.FindIndex(item => item.Id == property.stringValue) + 1;
            int next = EditorGUILayout.Popup(label, index, names.ToArray());
            property.stringValue = next == 0 ? string.Empty : all[next - 1].Id;
        }

        // Вещи — из «Базы предметов» (в редакторе ядро знает только исходные).
        private static List<ItemDefinition> DatabaseItems()
        {
            KingdomSurvival.ItemDatabase.ItemDatabaseAsset items = AssetDatabase.LoadAssetAtPath<KingdomSurvival.ItemDatabase.ItemDatabaseAsset>(
                KingdomSurvival.ItemDatabase.ItemDatabaseAsset.AssetPath);
            List<ItemDefinition> result = items != null
                ? items.items.Where(entry => entry?.Data != null && !string.IsNullOrWhiteSpace(entry.Data.Id)).Select(entry => entry.Data).ToList()
                : ItemCatalog.All.ToList();
            result.RemoveAll(item => item == null || item.IsSupplyResource);
            result.Sort((x, y) => string.Compare(x.Name, y.Name, System.StringComparison.CurrentCulture));
            return result;
        }

        private static ItemDefinition FindDatabaseItem(string id) => DatabaseItems().Find(item => item.Id == id);

        private void DrawItemPopup(SerializedProperty property)
        {
            List<ItemDefinition> items = DatabaseItems();
            if (items.Count == 0)
                return;
            int index = Mathf.Max(0, items.FindIndex(item => item.Id == property.stringValue));
            int next = EditorGUILayout.Popup("Вещь", index, items.Select(item => item.Name).ToArray());
            property.stringValue = items[next].Id;
        }

        private static void DrawChoicePopup(SerializedProperty property, string label, (string Id, string Label)[] choices)
        {
            if (property == null)
                return;
            int index = Mathf.Max(0, System.Array.FindIndex(choices, item => item.Id == (property.stringValue ?? string.Empty)));
            int next = EditorGUILayout.Popup(label, index, choices.Select(item => item.Label).ToArray());
            property.stringValue = choices[next].Id;
        }

        // Противники схватки: существо из Базы существ, уровень, сколько (от–до).
        private UnitDatabase.UnitDatabaseAsset units;

        private void DrawAttachedBattle(SerializedProperty property)
        {
            DrawBattleSettings(property, false);
            Field(property.FindPropertyRelative("Minutes"), "Цена, мин");
            DrawConditions(property.FindPropertyRelative("Conditions"), "Доступность в партии");
            DrawConditions(property.FindPropertyRelative("RevealWhen"), "Какой исход открывает схватку");
        }

        private void DrawBattleSettings(SerializedProperty property, bool standalone = true)
        {
            DrawBattleEnemies(property.FindPropertyRelative("Enemies"));
            DrawChoicePopup(property.FindPropertyRelative("ArenaTheme"), "Поле боя", PlaceArena.ThemeChoices);
            string theme = property.FindPropertyRelative("ArenaTheme").stringValue;
            if (string.IsNullOrEmpty(theme) || PlaceArena.IsUnderground(theme) || theme == PlaceArena.AnyRuins)
                DrawChoicePopup(property.FindPropertyRelative("ArenaForm"), "Форма подземного поля", PlaceArena.FormChoices);
            Field(property.FindPropertyRelative("AllowRetreat"), "Отход разрешён");
            if (standalone)
            {
                SerializedProperty bypass = property.FindPropertyRelative("AllowBattleBypass");
                Field(bypass, "Можно пройти мимо");
                if (bypass.boolValue)
                {
                    Field(property.FindPropertyRelative("SkipLabel"), "Действие обхода");
                    Field(property.FindPropertyRelative("BattleBypassMinutes"), "Цена обхода, мин");
                    TextArea(property.FindPropertyRelative("SkipText"), "Итог обхода", 2);
                }
            }
            DrawDialoguePopup(property.FindPropertyRelative("IntroDialogueId"), "Сцена перед боем");
            TextArea(property.FindPropertyRelative("ConfirmText"), "Предупреждение перед боем", 2);
            TextArea(property.FindPropertyRelative("VictoryText"), "Итог после победы", 2);
            TextArea(property.FindPropertyRelative("RetreatText"), "Итог после отхода", 2);
        }

        private void DrawBattleEnemies(SerializedProperty list)
        {
            if (list == null)
                return;
            units ??= Resources.Load<UnitDatabase.UnitDatabaseAsset>(UnitDatabase.UnitDatabaseAsset.ResourcesPath);
            List<UnitDatabase.UnitDefinitionData> creatures = units != null
                ? units.Units.Where(unit => unit != null && !string.IsNullOrWhiteSpace(unit.Id)).ToList()
                : new List<UnitDatabase.UnitDefinitionData>();
            string[] names = creatures.Select(unit => unit.DisplayLabel + " (" + unit.Id + ")").ToArray();
            EditorGUILayout.LabelField("Противники", EditorStyles.boldLabel);
            if (list.arraySize == 0)
                EditorGUILayout.HelpBox("Противников нет — схватка не начнётся.", MessageType.Warning);
            int remove = -1;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty enemy = list.GetArrayElementAtIndex(i);
                SerializedProperty type = enemy.FindPropertyRelative("UnitTypeId");
                SerializedProperty level = enemy.FindPropertyRelative("Level");
                SerializedProperty min = enemy.FindPropertyRelative("CountMin");
                SerializedProperty max = enemy.FindPropertyRelative("CountMax");
                EditorGUILayout.BeginHorizontal();
                int index = creatures.FindIndex(unit => unit.Id == type.stringValue);
                if (names.Length > 0)
                {
                    int next = EditorGUILayout.Popup(Mathf.Max(0, index), names, GUILayout.MinWidth(180f));
                    if (index < 0 && string.IsNullOrEmpty(type.stringValue) || next != index)
                        type.stringValue = creatures[next].Id;
                }
                else
                    type.stringValue = EditorGUILayout.TextField(type.stringValue);
                EditorGUILayout.LabelField("ур.", GUILayout.Width(22f));
                level.intValue = Mathf.Max(1, EditorGUILayout.IntField(level.intValue, GUILayout.Width(36f)));
                EditorGUILayout.LabelField("от", GUILayout.Width(18f));
                min.intValue = Mathf.Clamp(EditorGUILayout.IntField(min.intValue, GUILayout.Width(30f)), 1, ExplorationService.MaxBattleEnemies);
                EditorGUILayout.LabelField("до", GUILayout.Width(18f));
                max.intValue = Mathf.Clamp(EditorGUILayout.IntField(max.intValue, GUILayout.Width(30f)), min.intValue, ExplorationService.MaxBattleEnemies);
                if (GUILayout.Button("×", GUILayout.Width(22f)))
                    remove = i;
                EditorGUILayout.EndHorizontal();
            }
            if (remove >= 0)
                list.DeleteArrayElementAtIndex(remove);
            if (GUILayout.Button("+ Противник", GUILayout.Width(120f)))
            {
                list.InsertArrayElementAtIndex(list.arraySize);
                SerializedProperty added = list.GetArrayElementAtIndex(list.arraySize - 1);
                added.FindPropertyRelative("UnitTypeId").stringValue = creatures.Count > 0 ? creatures[0].Id : string.Empty;
                added.FindPropertyRelative("Level").intValue = 1;
                added.FindPropertyRelative("CountMin").intValue = 1;
                added.FindPropertyRelative("CountMax").intValue = 1;
            }
            int total = 0;
            for (int i = 0; i < list.arraySize; i++)
                total += list.GetArrayElementAtIndex(i).FindPropertyRelative("CountMax").intValue;
            if (total > ExplorationService.MaxBattleEnemies)
                EditorGUILayout.HelpBox("В бою не больше " + ExplorationService.MaxBattleEnemies + " противников — лишние не встанут.", MessageType.Warning);
        }

        // Равноценные варианты (без условия) — разыгрываются с основным итогом.
        private static List<ExplorationTextVariant> EqualVariants(ExplorationSituationDefinition row) =>
            row.ResultVariants == null ? new List<ExplorationTextVariant>()
                : row.ResultVariants.Where(v => v != null && !ExplorationService.HasCondition(v) && (!string.IsNullOrWhiteSpace(v.Text) || v.OwnEffect)).ToList();

        private static int EqualTotal(ExplorationSituationDefinition row) =>
            (row.HasMainResult ? Mathf.Max(1, row.ResultWeight) : 0) + EqualVariants(row).Sum(v => Mathf.Max(1, v.Weight));

        private static string Percent(int weight, int total) => total > 0 ? Mathf.RoundToInt(100f * weight / total) + "%" : "—";

        // Варианты итога равноценны основному итогу: варианты без условия
        // разыгрываются вместе с ним по весам (один раз на партию); вариант с
        // условием, когда оно выполнено, заменяет итог без розыгрыша.
        // «Вещь / золото / ничего» — основной итог и два варианта.
        private void DrawVariants(SerializedProperty property, ExplorationSituationDefinition row)
        {
            SerializedProperty variants = property.FindPropertyRelative("ResultVariants");
            int total = EqualTotal(row);
            bool hasEqual = EqualVariants(row).Count > 0;
            if (hasEqual)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Основной итог (выше): вес", GUILayout.Width(EditorGUIUtility.labelWidth));
                SerializedProperty mainWeight = property.FindPropertyRelative("ResultWeight");
                mainWeight.intValue = Mathf.Max(1, EditorGUILayout.IntField(mainWeight.intValue, GUILayout.Width(50f)));
                EditorGUILayout.LabelField(row.HasMainResult ? Percent(Mathf.Max(1, row.ResultWeight), total) : "пусто — не выпадает", GUILayout.Width(140f));
                EditorGUILayout.EndHorizontal();
            }
            Section("Варианты итога");
            EditorGUILayout.HelpBox("Вариант без условия равноценен основному итогу: выпадает один из них по весам, один раз на партию " +
                "(вес 1 у всех — поровну). Вариант с условием, когда оно выполнено, заменяет итог. " +
                "Пример «вещь / золото / ничего»: основной итог — ничего, вариант — случайная вещь пула, вариант — деньги.", MessageType.None);
            for (int i = 0; i < variants.arraySize; i++)
            {
                SerializedProperty variant = variants.GetArrayElementAtIndex(i);
                ExplorationTextVariant data = row.ResultVariants != null && i < row.ResultVariants.Count ? row.ResultVariants[i] : null;
                bool conditional = data != null && ExplorationService.HasCondition(data);
                EditorGUILayout.BeginVertical("box");
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Вариант " + (i + 1), EditorStyles.boldLabel, GUILayout.Width(90f));
                if (!conditional)
                {
                    SerializedProperty weight = variant.FindPropertyRelative("Weight");
                    EditorGUILayout.LabelField("вес", GUILayout.Width(28f));
                    weight.intValue = Mathf.Max(1, EditorGUILayout.IntField(weight.intValue, GUILayout.Width(50f)));
                    if (data != null)
                        EditorGUILayout.LabelField(Percent(Mathf.Max(1, data.Weight), total), GUILayout.Width(44f));
                }
                else
                    EditorGUILayout.LabelField("по условию — заменяет итог", GUILayout.Width(180f));
                GUILayout.FlexibleSpace();
                bool remove = GUILayout.Button("Убрать", GUILayout.Width(70f));
                EditorGUILayout.EndHorizontal();
                if (remove)
                {
                    variants.DeleteArrayElementAtIndex(i);
                    EditorGUILayout.EndVertical();
                    break;
                }
                DrawConditions(variant.FindPropertyRelative("When"), "Если");
                ExplorationSituationDefinition effective = row.WithEffectOf(data);
                TextArea(variant.FindPropertyRelative("Text"), "Описание" +
                    (effective.Effect == ExplorationEffectKind.RandomItem ? " ({item} — вещь)" : effective.Effect == ExplorationEffectKind.Money ? " ({gold} — сумма)" : string.Empty) +
                    " — пусто: «Итог»", 2);
                SerializedProperty own = variant.FindPropertyRelative("OwnEffect");
                own.boolValue = EditorGUILayout.ToggleLeft("Своё последствие (вместо последствия точки)", own.boolValue);
                if (own.boolValue)
                {
                    EditorGUI.indentLevel++;
                    DrawEffectFields(variant, effective, row, "Последствие");
                    EditorGUI.indentLevel--;
                }
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("+ Вариант итога", GUILayout.Width(150f)))
            {
                variants.arraySize++;
                // Новый вариант — чистый (Unity копирует предыдущий элемент).
                SerializedProperty added = variants.GetArrayElementAtIndex(variants.arraySize - 1);
                added.FindPropertyRelative("Text").stringValue = string.Empty;
                added.FindPropertyRelative("Weight").intValue = 1;
                added.FindPropertyRelative("OwnEffect").boolValue = true;
                added.FindPropertyRelative("Effect").enumValueIndex = (int)ExplorationEffectKind.ProgressOnly;
                added.FindPropertyRelative("Amount").intValue = 0;
                added.FindPropertyRelative("AmountFactorMin").floatValue = 1f;
                added.FindPropertyRelative("AmountFactorMax").floatValue = 1f;
                added.FindPropertyRelative("ItemCountMin").intValue = 1;
                added.FindPropertyRelative("ItemCountMax").intValue = 1;
                added.FindPropertyRelative("EffectParam").stringValue = string.Empty;
                added.FindPropertyRelative("When").FindPropertyRelative("Conditions").arraySize = 0;
            }
        }

        // Последствие и его поля — у точки и у варианта одинаковые имена полей.
        // effective — данные для подсказок (сумма, диапазон), owner — точка.
        private void DrawEffectFields(SerializedProperty property, ExplorationSituationDefinition effective, ExplorationSituationDefinition owner, string label)
        {
            int effectIndex = Mathf.Max(0, System.Array.IndexOf(EffectOrder, effective.Effect));
            int nextEffect = EditorGUILayout.Popup(label, effectIndex, EffectOrder.Select(EffectName).ToArray());
            property.FindPropertyRelative("Effect").enumValueIndex = (int)EffectOrder[nextEffect];
            switch (EffectOrder[nextEffect])
            {
                case ExplorationEffectKind.Money:
                    Field(property.FindPropertyRelative("Amount"), "Сумма, зол.");
                    DrawRangeRow("Коэффициент от / до", property.FindPropertyRelative("AmountFactorMin"), property.FindPropertyRelative("AmountFactorMax"));
                    EditorGUILayout.HelpBox(MoneyHint(effective), MessageType.None);
                    break;
                case ExplorationEffectKind.Item:
                    DrawItemPopup(property.FindPropertyRelative("EffectParam"));
                    DrawRangeRow("Количество от / до, шт.", property.FindPropertyRelative("ItemCountMin"), property.FindPropertyRelative("ItemCountMax"));
                    break;
                case ExplorationEffectKind.RandomItem:
                    DrawRangeRow("Количество от / до, шт.", property.FindPropertyRelative("ItemCountMin"), property.FindPropertyRelative("ItemCountMax"));
                    EditorGUILayout.HelpBox("Вещь выбирается из отмеченных галочкой этого пула в Базе предметов; при количестве больше 1 " +
                        "каждая штука выбирается отдельно (могут выпасть разные вещи). {item} в итоге — их перечень.", MessageType.None);
                    break;
                case ExplorationEffectKind.RevealStage:
                    DrawRowPopup(property.FindPropertyRelative("EffectParam"), "Открывает точку", owner);
                    break;
                case ExplorationEffectKind.Knowledge:
                    Field(property.FindPropertyRelative("EffectParam"), "Сведение");
                    break;
                case ExplorationEffectKind.Flag:
                    Field(property.FindPropertyRelative("EffectParam"), "Отметка истории");
                    break;
                case ExplorationEffectKind.PlaceFlag:
                    Field(property.FindPropertyRelative("EffectParam"), "Отметка этого места");
                    break;
            }
        }

        // ------------------------------------------------------------------
        // Условия — по-русски
        // ------------------------------------------------------------------

        private static readonly NarrativeConditionType[] ConditionTypes =
        {
            NarrativeConditionType.FlagSet, NarrativeConditionType.KnowledgeKnown, NarrativeConditionType.CompanionPresent,
            NarrativeConditionType.ItemPresent, NarrativeConditionType.CompetencyAtLeast, NarrativeConditionType.QualityAtLeast,
            NarrativeConditionType.TraitPresent, NarrativeConditionType.PartySizeAtLeast, NarrativeConditionType.PartySizeAtMost,
            NarrativeConditionType.CheckSucceeded, NarrativeConditionType.CheckFailed, NarrativeConditionType.CheckNotAttempted,
            NarrativeConditionType.RelationAtLeast, NarrativeConditionType.RelationAtMost, NarrativeConditionType.EffectApplied,
            NarrativeConditionType.InventoryItemPresent, NarrativeConditionType.ArmyGoldAtLeast, NarrativeConditionType.ExplorationFlagSet
        };

        private static string ConditionLabel(NarrativeConditionType type)
        {
            switch (type)
            {
                case NarrativeConditionType.FlagSet: return "Отметка истории есть";
                case NarrativeConditionType.KnowledgeKnown: return "Герой это знает";
                case NarrativeConditionType.CompanionPresent: return "Спутник рядом";
                case NarrativeConditionType.ItemPresent: return "Вещь у отряда";
                case NarrativeConditionType.CompetencyAtLeast: return "Компетенция не ниже";
                case NarrativeConditionType.QualityAtLeast: return "Качество не ниже";
                case NarrativeConditionType.TraitPresent: return "Особенность есть";
                case NarrativeConditionType.PartySizeAtLeast: return "В отряде не меньше";
                case NarrativeConditionType.PartySizeAtMost: return "В отряде не больше";
                case NarrativeConditionType.CheckSucceeded: return "Проверка удалась";
                case NarrativeConditionType.CheckFailed: return "Проверка провалена";
                case NarrativeConditionType.CheckNotAttempted: return "Проверки ещё не было";
                case NarrativeConditionType.RelationAtLeast: return "Отношение не ниже";
                case NarrativeConditionType.RelationAtMost: return "Отношение не выше";
                case NarrativeConditionType.EffectApplied: return "Последствие уже было";
                case NarrativeConditionType.InventoryItemPresent: return "Снаряжение в походе";
                case NarrativeConditionType.ArmyGoldAtLeast: return "Серебра в походе не меньше";
                case NarrativeConditionType.ExplorationFlagSet: return "Отметка этого места есть";
                default: return "Условие";
            }
        }

        private static string DescribeConditions(NarrativeConditionGroup group)
        {
            List<string> parts = new List<string>();
            foreach (NarrativeCondition condition in group.Conditions)
            {
                if (condition == null)
                    continue;
                string value = condition.Type == NarrativeConditionType.QualityAtLeast ? condition.QualityParam + " " + condition.IntParam
                    : condition.Type == NarrativeConditionType.PartySizeAtLeast || condition.Type == NarrativeConditionType.PartySizeAtMost ? condition.IntParam.ToString()
                    : "«" + condition.StringParam + "»" + (condition.IntParam != 0 ? " " + condition.IntParam : string.Empty);
                parts.Add((condition.Negate ? "НЕ " : string.Empty) + ConditionLabel(condition.Type).ToLowerInvariant() + " " + value);
            }
            return string.Join(group.Combinator == NarrativeConditionCombinator.Any ? " или " : " и ", parts);
        }

        private void DrawConditions(SerializedProperty group, string title)
        {
            SerializedProperty conditions = group.FindPropertyRelative("Conditions");
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(title + (conditions.arraySize == 0 ? ": всегда" : ":"));
            if (GUILayout.Button("+ условие", GUILayout.Width(90f)))
                conditions.arraySize++;
            EditorGUILayout.EndHorizontal();
            if (conditions.arraySize > 1)
            {
                SerializedProperty combinator = group.FindPropertyRelative("Combinator");
                combinator.enumValueIndex = EditorGUILayout.Popup("Нужно", combinator.enumValueIndex, new[] { "все условия", "любое из условий" });
            }
            EditorGUI.indentLevel++;
            for (int i = 0; i < conditions.arraySize; i++)
            {
                SerializedProperty condition = conditions.GetArrayElementAtIndex(i);
                SerializedProperty type = condition.FindPropertyRelative("Type");
                EditorGUILayout.BeginHorizontal();
                NarrativeConditionType current = (NarrativeConditionType)type.enumValueIndex;
                int index = Mathf.Max(0, System.Array.IndexOf(ConditionTypes, current));
                int next = EditorGUILayout.Popup(index, ConditionTypes.Select(ConditionLabel).ToArray());
                type.enumValueIndex = (int)ConditionTypes[next];
                SerializedProperty negate = condition.FindPropertyRelative("Negate");
                negate.boolValue = EditorGUILayout.ToggleLeft("не", negate.boolValue, GUILayout.Width(40f));
                bool remove = GUILayout.Button("×", GUILayout.Width(22f));
                EditorGUILayout.EndHorizontal();
                NarrativeConditionType chosen = ConditionTypes[next];
                if (chosen == NarrativeConditionType.QualityAtLeast)
                    EditorGUILayout.PropertyField(condition.FindPropertyRelative("QualityParam"), new GUIContent("Качество"));
                else if (chosen != NarrativeConditionType.PartySizeAtLeast && chosen != NarrativeConditionType.PartySizeAtMost &&
                         chosen != NarrativeConditionType.ArmyGoldAtLeast)
                    EditorGUILayout.PropertyField(condition.FindPropertyRelative("StringParam"), new GUIContent("Что именно"));
                if (chosen == NarrativeConditionType.QualityAtLeast || chosen == NarrativeConditionType.CompetencyAtLeast ||
                    chosen == NarrativeConditionType.PartySizeAtLeast || chosen == NarrativeConditionType.PartySizeAtMost ||
                    chosen == NarrativeConditionType.RelationAtLeast || chosen == NarrativeConditionType.RelationAtMost ||
                    chosen == NarrativeConditionType.ArmyGoldAtLeast)
                    EditorGUILayout.PropertyField(condition.FindPropertyRelative("IntParam"), new GUIContent("Значение"));
                if (remove)
                {
                    conditions.DeleteArrayElementAtIndex(i);
                    break;
                }
            }
            EditorGUI.indentLevel--;
        }

        // ------------------------------------------------------------------
        // Виды мест
        // ------------------------------------------------------------------

        private void DrawPlaces()
        {
            SerializedProperty schemes = serialized.FindProperty("schemes");
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical(GUILayout.Width(240f));
            DrawPlaceFilter();
            for (int i = 0; ShowPlaceSchemes && i < database.schemes.Count; i++)
            {
                ExplorationSchemeDefinition scheme = database.schemes[i];
                if (scheme == null)
                    continue;
                string places = scheme.SandboxOnly ? "не на карте (прямой вход)" : scheme.WorldLocationIds.Count == 0 ? "на карте не назначен" : "мест на карте: " + scheme.WorldLocationIds.Count;
                // Кнопка своей высоты: miniButton фиксирует 18 px и текст в две строки наезжал.
                GUIStyle style = new GUIStyle(i == selectedScheme ? EditorStyles.helpBox : GUI.skin.button)
                {
                    fixedHeight = 0f, alignment = TextAnchor.MiddleLeft, wordWrap = true, richText = false,
                    padding = new RectOffset(8, 6, 4, 4), fontSize = 11
                };
                if (GUILayout.Button(scheme.DisplayName + "\n" + places, style, GUILayout.Height(40f), GUILayout.ExpandWidth(true)))
                {
                    selectedScheme = i;
                    selectedVillage = -1;
                    GUI.FocusControl(null);
                }
            }
            EditorGUILayout.Space();
            if (ShowPlaceSchemes && GUILayout.Button("+ Вид места"))
            {
                Undo.RecordObject(database, "Вид места");
                database.schemes.Add(new ExplorationSchemeDefinition
                {
                    Id = "place." + System.Guid.NewGuid().ToString("N").Substring(0, 8),
                    DisplayName = "Новый вид места",
                    SharedPoolIds = new List<string> { ExplorationPools.Mine }
                });
                EditorUtility.SetDirty(database);
                serialized.Update();
                selectedScheme = database.schemes.Count - 1;
                selectedVillage = -1;
            }
            GUI.enabled = ShowPlaceSchemes && selectedScheme >= 0 && selectedScheme < database.schemes.Count;
            if (ShowPlaceSchemes && GUILayout.Button("Копия") && GUI.enabled)
            {
                Undo.RecordObject(database, "Вид места");
                ExplorationSchemeDefinition copy = JsonUtility.FromJson<ExplorationSchemeDefinition>(JsonUtility.ToJson(database.schemes[selectedScheme]));
                copy.Id = "place." + System.Guid.NewGuid().ToString("N").Substring(0, 8);
                copy.DisplayName += " (копия)";
                copy.WorldLocationIds = new List<string>();
                database.schemes.Add(copy);
                EditorUtility.SetDirty(database);
                serialized.Update();
                selectedScheme = database.schemes.Count - 1;
            }
            if (ShowPlaceSchemes && GUILayout.Button("Удалить") && GUI.enabled &&
                EditorUtility.DisplayDialog("Удалить вид места", "Удалить «" + database.schemes[selectedScheme].DisplayName + "»?", "Удалить", "Отмена"))
            {
                Undo.RecordObject(database, "Удалить вид места");
                database.schemes.RemoveAt(selectedScheme);
                EditorUtility.SetDirty(database);
                serialized.Update();
                selectedScheme = -1;
            }
            GUI.enabled = true;
            DrawVillageList();
            EditorGUILayout.EndVertical();

            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            if (VillageSelected)
                DrawVillageEditor(database.villages[selectedVillage]);
            else if (selectedScheme >= 0 && selectedScheme < schemes.arraySize)
                { float labelWidth = EditorGUIUtility.labelWidth; DrawSchemeEditor(schemes.GetArrayElementAtIndex(selectedScheme), database.schemes[selectedScheme]); EditorGUIUtility.labelWidth = labelWidth; }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndHorizontal();
        }

        // Рисунки видов мест, перетащенные файлом с диска или взятые из
        // проекта вне Resources, копируются сюда (игра грузит их из Resources).
        public const string BackgroundFolder = "Assets/_Project/BattlefieldDatabase/Resources/ExplorationArt";

        // Файл картинки из проводника, брошенный на поле: копия в BackgroundFolder.
        private Texture2D DropBackgroundFile(Rect rect)
        {
            Event e = Event.current;
            if (!rect.Contains(e.mousePosition) || (e.type != EventType.DragUpdated && e.type != EventType.DragPerform))
                return null;
            if (DragAndDrop.objectReferences != null && DragAndDrop.objectReferences.Length > 0)
                return null; // объекты проекта принимает само поле
            string file = (DragAndDrop.paths ?? new string[0]).FirstOrDefault(IsImageFile);
            if (file == null)
                return null;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            Texture2D texture = null;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                texture = CopyIntoBackgrounds(file);
                if (texture == null)
                    ShowNotification(new GUIContent("Не удалось загрузить картинку"));
            }
            e.Use();
            return texture;
        }

        private static bool IsImageFile(string path)
        {
            string extension = System.IO.Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
            return extension == ".png" || extension == ".jpg" || extension == ".jpeg" || extension == ".tga" || extension == ".psd";
        }

        // Рисунок вне Resources — копия в BackgroundFolder, иначе как есть.
        private static Texture2D EnsureInResources(Texture2D picked)
        {
            if (picked == null)
                return null;
            string path = AssetDatabase.GetAssetPath(picked);
            if (string.IsNullOrEmpty(path) || path.Contains("/Resources/"))
                return picked;
            System.IO.Directory.CreateDirectory(BackgroundFolder);
            string target = AssetDatabase.GenerateUniqueAssetPath(BackgroundFolder + "/" + System.IO.Path.GetFileName(path));
            return AssetDatabase.CopyAsset(path, target) ? AssetDatabase.LoadAssetAtPath<Texture2D>(target) : picked;
        }

        private static Texture2D CopyIntoBackgrounds(string file)
        {
            string full = System.IO.Path.GetFullPath(file).Replace('\\', '/');
            string assets = System.IO.Path.GetFullPath(Application.dataPath).Replace('\\', '/');
            if (full.StartsWith(assets + "/", System.StringComparison.OrdinalIgnoreCase))
                return AssetDatabase.LoadAssetAtPath<Texture2D>("Assets" + full.Substring(assets.Length));
            if (!System.IO.File.Exists(full))
                return null;
            System.IO.Directory.CreateDirectory(BackgroundFolder);
            string target = AssetDatabase.GenerateUniqueAssetPath(BackgroundFolder + "/" + System.IO.Path.GetFileName(full));
            System.IO.File.Copy(full, target);
            AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(target);
        }

        private void DrawSchemeEditor(SerializedProperty property, ExplorationSchemeDefinition scheme)
        {
            // Подписи полей шире — длинные названия не обрезаются.
            EditorGUIUtility.labelWidth = 240f;
            Section("Вид места");
            EditorGUILayout.LabelField("Общий вид места: настройки — для всех мест этого рода.", EditorStyles.wordWrappedMiniLabel);
            Field(property.FindPropertyRelative("DisplayName"), "Название вида");
            DrawNamePool(property.FindPropertyRelative("NamePool"));
            Field(property.FindPropertyRelative("SandboxOnly"), "Не на карте (прямой вход, как лагерь)");

            Texture2D current = ExplorationDatabaseAsset.LoadBackground(scheme);
            // Рисунки — перетаскиванием: из Project или файлом с диска.
            Rect pictureRect = EditorGUILayout.GetControlRect();
            Texture2D picked = DropBackgroundFile(pictureRect) ?? current;
            picked = (Texture2D)EditorGUI.ObjectField(pictureRect, "Рисунок", picked, typeof(Texture2D), false);
            EditorGUILayout.LabelField("Перетащите картинку на поле — из Project или файлом с диска.", EditorStyles.miniLabel);
            if (picked != current)
            {
                picked = EnsureInResources(picked);
                string path = picked != null ? AssetDatabase.GetAssetPath(picked) : string.Empty;
                int resources = path.IndexOf("/Resources/", System.StringComparison.Ordinal);
                if (picked != null && resources < 0)
                    EditorUtility.DisplayDialog("Рисунок", "Рисунок должен лежать в папке Resources.", "Понятно");
                else
                {
                    property.FindPropertyRelative("BackgroundResource").stringValue = picked == null ? string.Empty
                        : System.IO.Path.ChangeExtension(path.Substring(resources + "/Resources/".Length), null);
                    if (picked != null && picked.height > 0)
                        property.FindPropertyRelative("ImageAspect").floatValue = picked.width / (float)picked.height;
                }
            }

            Section("Где открывается");
            EditorGUILayout.LabelField("Места этого вида ставятся в «Редакторе карты» (палитра мест → «Вид места: …»); здесь — отдельно назначенные места карты.", EditorStyles.wordWrappedMiniLabel);
            if (!scheme.SandboxOnly)
            {
                SerializedProperty places = property.FindPropertyRelative("WorldLocationIds");
                List<string> chosen = new List<string>();
                for (int i = 0; i < places.arraySize; i++)
                    chosen.Add(places.GetArrayElementAtIndex(i).stringValue);
                bool changed = false;
                foreach ((string id, string name) in MapPlaces())
                {
                    ExplorationSchemeDefinition other = database.schemes.Find(item => item != null && item != scheme && item.HasPlace(id));
                    bool on = chosen.Contains(id);
                    bool next = EditorGUILayout.ToggleLeft(name + (other != null ? "   (сейчас: " + other.DisplayName + ")" : string.Empty), on);
                    if (next == on)
                        continue;
                    changed = true;
                    if (next) chosen.Add(id); else chosen.Remove(id);
                }
                if (changed)
                {
                    places.arraySize = chosen.Count;
                    for (int i = 0; i < chosen.Count; i++)
                        places.GetArrayElementAtIndex(i).stringValue = chosen[i];
                }
            }
            else
                EditorGUILayout.HelpBox("Вид открывается только в «Полигоне исследования».", MessageType.None);

            Section("Вход");
            Field(property.FindPropertyRelative("EntryTitle"), "Название входа");
            TextArea(property.FindPropertyRelative("EntryDescription"), "Слова рассказчика у входа");

            Section("Точки");
            SerializedProperty pools = property.FindPropertyRelative("SharedPoolIds");
            List<string> poolIds = new List<string>();
            for (int i = 0; i < pools.arraySize; i++)
                poolIds.Add(pools.GetArrayElementAtIndex(i).stringValue);
            bool poolsChanged = false;
            foreach (ExplorationPoolDefinition pool in Pools())
            {
                bool on = poolIds.Contains(pool.Id);
                int rows = database.situations.Count(row => row != null && row.Enabled && row.InPool(pool.Id));
                bool next = EditorGUILayout.ToggleLeft("Брать из пула «" + pool.Name + "» (" + rows + " точек)", on);
                if (next == on)
                    continue;
                poolsChanged = true;
                if (next) poolIds.Add(pool.Id); else poolIds.Remove(pool.Id);
            }
            if (poolsChanged)
            {
                pools.arraySize = poolIds.Count;
                for (int i = 0; i < poolIds.Count; i++)
                    pools.GetArrayElementAtIndex(i).stringValue = poolIds[i];
            }
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(property.FindPropertyRelative("PoolPointsMin"), new GUIContent("Точек от"));
            EditorGUILayout.PropertyField(property.FindPropertyRelative("PoolPointsMax"), new GUIContent("до"));
            EditorGUILayout.EndHorizontal();
            Section("Картинки фона");
            SerializedProperty picturePools = property.FindPropertyRelative("PicturePoolIds");
            List<string> pictureIds = new List<string>();
            for (int i = 0; i < picturePools.arraySize; i++)
                pictureIds.Add(picturePools.GetArrayElementAtIndex(i).stringValue);
            if (pictureIds.Count == 0)
                EditorGUILayout.LabelField("Не выбрано — берутся наборы с теми же ID, что пулы встреч.", EditorStyles.wordWrappedMiniLabel);
            bool picturesChanged = false;
            foreach ((string id, string name) in database.PictureSets())
            {
                bool on = pictureIds.Contains(id);
                int count = database.PoolPictures(id)?.Pictures.Count(entry => entry?.Picture != null) ?? 0;
                bool nextOn = EditorGUILayout.ToggleLeft("Набор «" + name + "» (" + count + " картинок)", on);
                if (nextOn == on)
                    continue;
                picturesChanged = true;
                if (nextOn) pictureIds.Add(id); else pictureIds.Remove(id);
            }
            if (picturesChanged)
            {
                picturePools.arraySize = pictureIds.Count;
                for (int i = 0; i < pictureIds.Count; i++)
                    picturePools.GetArrayElementAtIndex(i).stringValue = pictureIds[i];
            }
            Field(property.FindPropertyRelative("DefaultActionMinutes"), "Цена «Исследовать», мин");
            Field(property.FindPropertyRelative("EmptyResultText"), "Итог, если ничего не нашли");

            Section("Образец схемы");
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Каждая новая партия получает свою схему; вход — у правого края.", EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("Другая схема", GUILayout.Width(110f)))
                previewSeed++;
            EditorGUILayout.EndHorizontal();
            DrawPreview(scheme, current);

            // 03.12.2026: поле боя схваток вида — генерируемая арена.
            DrawChoicePopup(property.FindPropertyRelative("ArenaTheme"), "Поле боя схваток", PlaceArena.KindThemeChoices);
            Field(property.FindPropertyRelative("InteriorName"), "Название после входа");
            Field(property.FindPropertyRelative("SecondaryExitColumns"), "Выход: смещение по столбцам");
            Field(property.FindPropertyRelative("SecondaryExitRows"), "Выход: смещение по рядам");
            EditorGUILayout.LabelField("Строка-схватка может задать свою тему. Лагерь, стоянка, двор — обычное поле по местности.", EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space(6f);
            showService = EditorGUILayout.Foldout(showService, "Служебное", true);
            if (showService)
            {
                EditorGUI.indentLevel++;
                Field(property.FindPropertyRelative("Id"), "ID вида (ключ сохранений)");
                Field(property.FindPropertyRelative("MapKinds"), "Знаки карты, которые открывают этот вид (mine, cave, lair…)");
                Field(property.FindPropertyRelative("MapArtKind"), "Знак места этого вида на карте");
                Field(property.FindPropertyRelative("ModeId"), "Режим игры");
                Field(property.FindPropertyRelative("BackgroundResource"), "Путь рисунка в Resources");
                Field(property.FindPropertyRelative("ImageAspect"), "Пропорция рисунка");
                EditorGUI.indentLevel--;
            }
        }

        private void DrawPreview(ExplorationSchemeDefinition scheme, Texture2D background)
        {
            float aspect = scheme.ImageAspect > 0f ? scheme.ImageAspect : 1.5f;
            float width = Mathf.Min(position.width - 300f, 720f);
            Rect rect = GUILayoutUtility.GetRect(width, width / aspect, GUILayout.ExpandWidth(false));
            if (background != null)
                GUI.DrawTexture(rect, background, ScaleMode.StretchToFill);
            else
                EditorGUI.DrawRect(rect, new Color(0.16f, 0.15f, 0.13f));
            List<(string, string)> nodes = new List<(string, string)>();
            int count = Mathf.Max(1, scheme.PoolPointsMax);
            for (int i = 1; i <= count; i++)
                nodes.Add((ExplorationSchemeDefinition.SlotPrefix + i.ToString("00"), string.Empty));
            List<ExplorationLayoutPoint> layout = ExplorationLayout.Generate(previewSeed, aspect, ExplorationSchemeDefinition.EntryId, nodes);
            Vector2 Point(ExplorationLayoutPoint point) => new Vector2(rect.x + point.X * rect.width, rect.y + point.Y * rect.height);
            Handles.BeginGUI();
            foreach (ExplorationLayoutPoint point in layout)
            {
                ExplorationLayoutPoint parent = layout.Find(item => item.Id == point.ParentId);
                if (parent == null)
                    continue;
                Handles.color = new Color(0f, 0f, 0f, 0.6f);
                Handles.DrawAAPolyLine(5f, Point(parent), Point(point));
                Handles.color = new Color(0.92f, 0.82f, 0.58f, 0.9f);
                Handles.DrawAAPolyLine(2.5f, Point(parent), Point(point));
            }
            foreach (ExplorationLayoutPoint point in layout)
            {
                Handles.color = new Color(0.12f, 0.1f, 0.08f, 0.95f);
                Handles.DrawSolidDisc(Point(point), Vector3.forward, 7f);
                Handles.color = point.Id == ExplorationSchemeDefinition.EntryId ? new Color(0.98f, 0.93f, 0.78f) : new Color(0.87f, 0.7f, 0.38f);
                Handles.DrawWireDisc(Point(point), Vector3.forward, 7f, 2f);
            }
            Handles.EndGUI();
        }

        // ------------------------------------------------------------------
        // Пулы и рассказчик
        // ------------------------------------------------------------------

        private void DrawPools()
        {
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            Section("Рассказчик");
            Field(serialized.FindProperty("narratorName"), "Имя в окне");
            EditorGUILayout.PropertyField(serialized.FindProperty("narratorPortrait"), new GUIContent("Портрет", "Пусто — портрет рассказчика из Базы диалогов, если он есть."));

            Section("Общие пулы");
            EditorGUILayout.HelpBox("Пул — набор точек для мест одного рода. Вид места берёт точки из своих пулов; галочкой пула в Базе предметов отмечаются вещи, которые могут там попасться.", MessageType.None);
            SerializedProperty pools = serialized.FindProperty("pools");
            for (int i = 0; i < pools.arraySize; i++)
            {
                SerializedProperty pool = pools.GetArrayElementAtIndex(i);
                string id = pool.FindPropertyRelative("Id").stringValue;
                int rows = database.situations.Count(row => row != null && row.InPool(id));
                int used = database.schemes.Count(scheme => scheme != null && scheme.SharedPoolIds.Contains(id));
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(pool.FindPropertyRelative("Name"), GUIContent.none);
                EditorGUILayout.LabelField(rows + " точек · видов мест: " + used, GUILayout.Width(190f));
                if (GUILayout.Button("Точки", GUILayout.Width(60f)))
                {
                    poolFilter = id;
                    tab = Tab.Points;
                }
                EditorGUILayout.EndHorizontal();
            }
            if (GUILayout.Button("+ Пул", GUILayout.Width(100f)))
            {
                pools.arraySize++;
                SerializedProperty added = pools.GetArrayElementAtIndex(pools.arraySize - 1);
                added.FindPropertyRelative("Id").stringValue = "pool." + System.Guid.NewGuid().ToString("N").Substring(0, 8);
                added.FindPropertyRelative("Name").stringValue = "Новый пул";
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
