using System;
using System.Collections.Generic;

// Текстовое исследование места (бриф 30.11.2026, канон §9.6, §28.3–28.8;
// правки пользователя 30.11.2026).
//
// «Вид места» (схема) — не конкретная локация, а образец для похожих мест:
// «Старая шахта», «Брошенный лагерь». У вида — рисунок, места карты, к
// которым он назначен, подключённые общие пулы и сколько точек получает
// партия. Отдельных веток и точек у вида нет: каждая новая партия сама
// выбирает строки пулов и случайно раскладывает их деревом от входа
// (ExplorationLayout). Видны только вход и точки рядом с исследованными;
// новая точка — «?», пока её не исследуют.
//
// Строка пула («ситуация») — одна точка: что видит игрок, что он делает,
// чем кончается (текст, сцена Базы диалогов, эффект) или схватка места.
// Правится в окне «Исследование места»; значения по умолчанию регистрирует
// модуль содержания. Тексты и числа — [РАБОЧЕЕ].

public enum ExplorationActionKind
{
    // Осмотр: текст рассказчика, сцена или эффект.
    Situation = 0,
    // Схватка исследуемого места (LocalEncounterDefinition вида).
    Battle = 1
}

// Сохранено для старых данных базы; все строки теперь из пулов.
public enum ExplorationSituationMode
{
    Fixed = 0,
    Pool = 1
}

// Эффект ситуации — только через существующие сервисы игры.
public enum ExplorationEffectKind
{
    ProgressOnly = 0,
    // Деньги похода (ArmyGold) на Amount — NarrativeEffect.ChangeArmyGold.
    Money = 1,
    // Вещь Базы предметов (EffectParam) — ItemService.GrantOnce.
    Item = 2,
    // Сведение (EffectParam) — NarrativeEffect.AddKnowledge.
    Knowledge = 3,
    // Флаг истории (EffectParam) — NarrativeEffect.SetFlag.
    Flag = 4,
    // Открыть точку с этой строкой (EffectParam — ID строки) без исследования соседней.
    RevealStage = 5,
    // Запись Хроники: заголовок — название строки, текст — итог.
    Chronicle = 6,
    // Случайная вещь из отмеченных в Базе предметов для пула (EffectParam —
    // ID пула; пусто — первый пул вида). В итоге {item} — название вещи;
    // подходящей вещи нет — пустой осмотр.
    RandomItem = 7,
    PlaceFlag = 8
}

public enum ExplorationRepeatPolicy
{
    OncePerLocation = 0,
    OncePerStage = 1
}

public enum ExplorationParentOutcome
{
    Explored,
    Completed,
    Succeeded,
    Failed
}

// Противник схватки точки: существо из Базы существ, уровень и сколько их
// (случайно от CountMin до CountMax, один раз на точку в партии).
[Serializable]
public sealed class ExplorationEnemyEntry
{
    public string UnitTypeId = string.Empty;
    public int Level = 1;
    public int CountMin = 1;
    public int CountMax = 1;
}

// Текст итога по условию.
[Serializable]
public sealed class ExplorationTextVariant
{
    public NarrativeConditionGroup When = new NarrativeConditionGroup();
    // Описание итога этого варианта ({item} — вещь, {gold} — сумма).
    public string Text = string.Empty;
    // Вес в розыгрыше с основным итогом (только у варианта без условия;
    // чаще — больше; меньше 1 — как 1).
    public int Weight = 1;
    // Своё последствие варианта вместо последствия точки. Поля — как у точки.
    public bool OwnEffect;
    public ExplorationEffectKind Effect = ExplorationEffectKind.ProgressOnly;
    public int Amount;
    public float AmountFactorMin = 1f;
    public float AmountFactorMax = 1f;
    public int ItemCountMin = 1;
    public int ItemCountMax = 1;
    public string EffectParam = string.Empty;
}

// Общий пул: виды мест берут из него точки. Галочкой того же пула
// отмечаются вещи Базы предметов, которые могут там попасться.
[Serializable]
public sealed class ExplorationPoolDefinition
{
    public string Id = string.Empty;
    public string Name = string.Empty;
}

public static class ExplorationPools
{
    // Отдельный пул встреч у каждого рода места; одну точку можно включить
    // сразу в несколько пулов (ExtraPoolIds у строки).
    public const string Mine = "pool.mine";
    public const string Cave = "pool.cave";
    public const string Burrow = "pool.burrow";
    public const string Camp = "pool.camp";
    public const string Bivouac = "pool.bivouac";
    public const string Ruins = "pool.ruins";
    public const string Yard = "pool.yard";

    public static readonly (string Id, string Name)[] Known =
    {
        (Mine, "Шахты"),
        (Cave, "Пещеры"),
        (Burrow, "Норы"),
        (Camp, "Стоянки"),
        (Bivouac, "Лагеря"),
        (Ruins, "Руины"),
        (Yard, "Брошенные дворы")
    };

    private static List<ExplorationPoolDefinition> overrides;

    // Пулы из базы (добавленные и переименованные автором); null — только известные.
    public static void SetOverrides(IEnumerable<ExplorationPoolDefinition> pools) =>
        overrides = pools != null ? new List<ExplorationPoolDefinition>(pools) : null;

    public static List<ExplorationPoolDefinition> All
    {
        get
        {
            List<ExplorationPoolDefinition> result = new List<ExplorationPoolDefinition>();
            foreach ((string id, string name) in Known)
                result.Add(new ExplorationPoolDefinition { Id = id, Name = name });
            if (overrides == null)
                return result;
            foreach (ExplorationPoolDefinition pool in overrides)
            {
                if (pool == null || string.IsNullOrWhiteSpace(pool.Id))
                    continue;
                ExplorationPoolDefinition existing = result.Find(item => item.Id == pool.Id);
                if (existing != null)
                    existing.Name = string.IsNullOrWhiteSpace(pool.Name) ? existing.Name : pool.Name;
                else
                    result.Add(new ExplorationPoolDefinition { Id = pool.Id, Name = pool.Name });
            }
            return result;
        }
    }

    public static string NameOf(string id)
    {
        ExplorationPoolDefinition pool = All.Find(item => item.Id == id);
        return pool != null && !string.IsNullOrWhiteSpace(pool.Name) ? pool.Name : id;
    }
}

// Точка схемы партии: вход или место под строку пула. Создаётся видом места
// (не сериализуется): координаты, связь и строку хранит состояние партии.
public sealed class ExplorationStageDefinition
{
    public string Id = string.Empty;
    public string Title = string.Empty;
    // Вход — запасное положение до раскладки (доли рисунка, Y вниз).
    public float X = 0.85f;
    public float Y = 0.86f;
    public bool PoolSlot;
}

[Serializable]
public sealed class ExplorationSchemeDefinition
{
    public const string EntryId = "entry";
    public const string SlotPrefix = "p";

    // ID вида (ключ состояния вместе с местом карты).
    public string Id = string.Empty;
    public string DisplayName = string.Empty;
    public string InteriorName = string.Empty;
    // Режим кампании; пусто — во всех.
    public string ModeId = string.Empty;
    // Места глобальной карты, у входа в которые открывается этот вид.
    public List<string> WorldLocationIds = new List<string>();
    // Пример только для «Полигона исследования».
    public bool SandboxOnly;
    // Рисунок: путь в Resources (растр в Git не хранится). Нет — сплошной фон.
    public string BackgroundResource = string.Empty;
    public float ImageAspect = 1.5f;
    // Вход: подпись и текст рассказчика.
    public string EntryTitle = "Вход";
    public string EntryDescription = string.Empty;
    // Цена «Исследовать» в игровых минутах (у строки может быть своя).
    public int DefaultActionMinutes = 15;
    // Итог осмотра, если строка ничего не дала.
    public string EmptyResultText = "Вы ничего не нашли.";
    // Пулы, из которых партия набирает точки.
    public List<string> SharedPoolIds = new List<string>();
    // Сколько точек (без входа) получает партия: обязательные строки
    // входят в это число, остальное — случайно.
    public int PoolPointsMin = 6;
    public int PoolPointsMax = 8;
    // Знаки глобальной карты (PlaceKind: mine, cave, lair, ruins…), места с
    // которыми открывают этот вид; и знак, которым на карте рисуется место,
    // поставленное автором как «Вид места».
    public List<string> MapKinds = new List<string>();
    public string MapArtKind = string.Empty;
    // 01.12.2026: тема поля боя схваток вида по умолчанию (PlaceArena); пусто —
    // обычная арена по местности (лагерь, стоянка, двор).
    public string ArenaTheme = string.Empty;
    // Устье отдельного выхода: смещение от входа в ширинах клетки и шагах ряда.
    public float SecondaryExitColumns;
    public float SecondaryExitRows;
    // Пул названий: конкретное место вида получает случайное название
    // (устойчиво для партии и места); пусто — название вида.
    public List<string> NamePool = new List<string>();
    // Наборы картинок фона (отдельно от пулов встреч); пусто — наборы с ID пулов.
    public List<string> PicturePoolIds = new List<string>();
    // Только для проверки из редактора: партия получает ровно эти строки.
    public List<string> ForcedRowIds = new List<string>();

    [NonSerialized] private List<ExplorationStageDefinition> stages;
    [NonSerialized] private int stagesFor = -1;

    public int PoolExtraSlots = 8;
    public int SlotCount => Math.Max(0, PoolPointsMax) + Math.Max(8, PoolExtraSlots);

    // Вход и места под строки (столько, сколько может понадобиться партии).
    public List<ExplorationStageDefinition> Stages
    {
        get
        {
            if (stages != null && stagesFor == SlotCount)
                return stages;
            stages = new List<ExplorationStageDefinition>
            {
                new ExplorationStageDefinition { Id = EntryId, Title = string.IsNullOrWhiteSpace(EntryTitle) ? "Вход" : EntryTitle }
            };
            for (int i = 1; i <= SlotCount; i++)
                stages.Add(new ExplorationStageDefinition { Id = SlotPrefix + i.ToString("00"), Title = "Неизвестное место", PoolSlot = true });
            stagesFor = SlotCount;
            return stages;
        }
    }

    public string EntryStageId => EntryId;
    public ExplorationStageDefinition EntryStage => Stages[0];
    internal const string BattleStepPrefix = "battle-step.";

    public ExplorationStageDefinition FindStage(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        if (id.StartsWith(BattleStepPrefix, StringComparison.Ordinal))
            return new ExplorationStageDefinition { Id = id };
        return Stages.Find(stage => stage.Id == id);
    }
    public bool HasPlace(string worldLocationId) => WorldLocationIds != null && WorldLocationIds.Contains(worldLocationId);
}

// Строка пула — одна точка.
[Serializable]
public sealed class ExplorationSituationDefinition
{
    // Сохранения ссылаются на ID; название можно править безопасно.
    public string Id = string.Empty;
    public string Title = string.Empty;
    public bool Enabled = true;
    // Основной пул (ExplorationPools) и, по желанию, ещё пулы: одна и та же
    // точка может встречаться в шахтах и пещерах сразу.
    public string LocationId = string.Empty;
    public List<string> ExtraPoolIds = new List<string>();
    // Обязательная: попадает в каждую партию, где подходит по местам и условиям.
    public bool Required;
    // Только у этих мест карты (пусто — у любого места с этим пулом).
    public List<string> PlaceIds = new List<string>();
    // Идёт за точкой с этой строкой (видна после неё); пусто — где выпадет.
    public string ParentId = string.Empty;
    public ExplorationParentOutcome ParentOutcome;
    public bool AtEntrance;
    public bool AfterReturn;
    // Видна, только когда выполнено условие (например, после победы).
    public NarrativeConditionGroup RevealWhen = new NarrativeConditionGroup();
    // Попадает в партию, только когда выполнено условие; вес — среди подходящих.
    public NarrativeConditionGroup Conditions = new NarrativeConditionGroup();
    public int Weight = 1;
    // Сколько раз точка встаёт в одно место, если попала в него: случайно из
    // [от; до]. Копии — отдельные точки со своим итогом и выдачей. Схватку и
    // точку со сценой не повторять (их последствия разовые). 0 и меньше — 1.
    public int PlaceCountMin = 1;
    public int PlaceCountMax = 1;

    public bool CanRepeatInPlace => Kind != ExplorationActionKind.Battle && string.IsNullOrEmpty(DialogueId);
    public int PlaceMin => CanRepeatInPlace ? Math.Max(1, PlaceCountMin) : 1;
    public int PlaceMax => CanRepeatInPlace ? Math.Max(PlaceMin, PlaceCountMax) : 1;
    public ExplorationActionKind Kind = ExplorationActionKind.Situation;
    // Что видит игрок: описание после исследования, его действие и итог.
    public string Description = string.Empty;
    public string ActionLabel = string.Empty;
    public string ResultText = string.Empty;
    public List<ExplorationTextVariant> ResultVariants = new List<ExplorationTextVariant>();
    // Проверка героя при осмотре (одна попытка, обычная математика проверок:
    // 2к6 + качество + компетенция против сложности). Успех — итог и
    // последствие строки; провал — свой итог без последствия.
    public bool HasCheck;
    public HeroQuality CheckQuality = HeroQuality.Judgment;
    public string CheckCompetencyId = string.Empty;
    public int CheckDifficulty = NarrativeDifficulty.Ordinary;
    public string FailureText = string.Empty;
    // Провал открывает указанную схватку в этой же ситуации.
    public string FailureBattleId = string.Empty;
    // Последствие при провале проверки (по галочке OwnEffect; поля — как у
    // точки; деньги могут быть и с минусом). Текст провала — FailureText.
    public ExplorationTextVariant FailureResult = new ExplorationTextVariant();
    // Последствие при успехе проверки (по галочке OwnEffect) — вместо
    // последствия точки; вариант итога со своим последствием главнее.
    public ExplorationTextVariant SuccessResult = new ExplorationTextVariant();
    // Итог при успехе проверки (пусто — «Итог» / итог по условию).
    public string SuccessText = string.Empty;
    // Необязательный первый шаг: «Осмотреть узел» и что видно. Попытка
    // (ActionLabel, проверка) открывается только после него.
    public string InspectLabel = string.Empty;
    public string InspectText = string.Empty;
    // Выбор перед проверкой: после «Исследовать» игрок видит описание и
    // решает — попробовать (ActionLabel, проверка) или пойти дальше.
    public string SkipLabel = "Пойти дальше";
    public string SkipText = string.Empty;
    // Снаряжение проверяется при выборе действия; расходуется одна вещь из похода.
    public string RequiredItemId = string.Empty;
    public bool SpendRequiredItem;
    public bool DawnOnly;
    public bool OpensSecondaryExit;
    // Сцена Базы диалогов вместо текста рассказчика; итог — после неё.
    public string DialogueId = string.Empty;
    // После сцены схватка открывается в этой же ситуации, если выполнены её условия.
    public string DialogueBattleId = string.Empty;
    public List<string> AlternateDialogueBattleIds = new List<string>();
    // -1 — цена вида.
    public int Minutes = -1;
    public ExplorationEffectKind Effect = ExplorationEffectKind.ProgressOnly;
    public int Amount;
    // Разброс денег: выпадает Amount × случайный коэффициент из [от; до],
    // с округлением; бросок один на партию и точку. 0 и меньше — как 1.
    public float AmountFactorMin = 1f;
    public float AmountFactorMax = 1f;
    // Сколько вещей даёт «вещь» / «случайная вещь пула»: случайно из [от; до].
    // У случайной каждая штука выбирается отдельно. 0 и меньше — как 1.
    public int ItemCountMin = 1;
    public int ItemCountMax = 1;
    // Вес основного итога («Итог» + «Последствие») в розыгрыше с вариантами
    // итога без условия. Варианты с условием, когда оно выполнено, заменяют
    // итог без розыгрыша. Меньше 1 — как 1.
    public int ResultWeight = 1;

    // Основной итог участвует в розыгрыше, только если в нём что-то есть.
    public bool HasMainResult =>
        !string.IsNullOrWhiteSpace(ResultText) || !string.IsNullOrWhiteSpace(SuccessText) || Effect != ExplorationEffectKind.ProgressOnly;
    public string EffectParam = string.Empty;

    public float FactorMin => AmountFactorMin > 0f ? AmountFactorMin : 1f;
    public float FactorMax => Math.Max(FactorMin, AmountFactorMax > 0f ? AmountFactorMax : 1f);
    public int CountMin => Math.Max(1, ItemCountMin);
    public int CountMax => Math.Max(CountMin, ItemCountMax);
    public bool HasAmountSpread => Math.Abs(FactorMax - FactorMin) > 0.0001f || Math.Abs(FactorMin - 1f) > 0.0001f;
    // Схватка (03.12.2026): противники, поле боя и тексты — прямо в строке.
    // Поле — генерируемая арена: тема (PlaceArena; пусто — по виду места) и
    // форма подземного поля (пусто — случайно, постоянно для точки).
    public List<ExplorationEnemyEntry> Enemies = new List<ExplorationEnemyEntry>();
    public string ArenaTheme = string.Empty;
    public string ArenaForm = string.Empty;
    public bool AllowRetreat = true;
    // У схватки с обходом используются SkipLabel и SkipText. Обход расходует
    // время, оставляет противников на месте и доступен один раз за партию.
    public bool AllowBattleBypass;
    public int BattleBypassMinutes;
    // Уточняет вид места, если он делит пул с другим видом.
    public string OnlySchemeId = string.Empty;
    // Сцена перед боем (диалог); пусто — бой сразу после подтверждения.
    public string IntroDialogueId = string.Empty;
    public string ConfirmText = string.Empty;
    public string VictoryText = string.Empty;
    public string RetreatText = string.Empty;
    // Действие можно повторять, пока флаг не поставлен (вклад — один раз).
    public string RepeatUntilFlag = string.Empty;
    // Точка уже пройдена по состоянию мира (прежние партии).
    public NarrativeConditionGroup CompletedWhen = new NarrativeConditionGroup();
    public bool CountsForProgress = true;
    // Служебное, игроку не показывается.
    public string Teaser = string.Empty;
    public string AuthorNote = string.Empty;
    // Совместимость со старыми данными базы.
    public ExplorationSituationMode Mode = ExplorationSituationMode.Pool;
    public ExplorationRepeatPolicy Repeat = ExplorationRepeatPolicy.OncePerLocation;

    // Точка с последствием варианта: копия строки, где последствие и его
    // поля взяты из варианта (если у варианта своё последствие).
    public ExplorationSituationDefinition WithEffectOf(ExplorationTextVariant variant)
    {
        if (variant == null || !variant.OwnEffect)
            return this;
        ExplorationSituationDefinition copy = (ExplorationSituationDefinition)MemberwiseClone();
        copy.Effect = variant.Effect;
        copy.Amount = variant.Amount;
        copy.AmountFactorMin = variant.AmountFactorMin;
        copy.AmountFactorMax = variant.AmountFactorMax;
        copy.ItemCountMin = variant.ItemCountMin;
        copy.ItemCountMax = variant.ItemCountMax;
        copy.EffectParam = variant.EffectParam ?? string.Empty;
        return copy;
    }

    public bool AllowsScheme(string schemeId) => string.IsNullOrEmpty(OnlySchemeId) || OnlySchemeId == schemeId;

    public bool InPool(string poolId) =>
        !string.IsNullOrEmpty(poolId) && (LocationId == poolId || (ExtraPoolIds != null && ExtraPoolIds.Contains(poolId)));

    public List<string> AllPools()
    {
        List<string> result = new List<string>();
        if (!string.IsNullOrEmpty(LocationId))
            result.Add(LocationId);
        foreach (string id in ExtraPoolIds ?? new List<string>())
        {
            if (!string.IsNullOrEmpty(id) && !result.Contains(id))
                result.Add(id);
        }
        return result;
    }

    public bool AllowsPlace(string placeId) => PlaceIds == null || PlaceIds.Count == 0 || PlaceIds.Contains(placeId);
}

// Каталог видов и строк: значения по умолчанию модуля содержания, поверх —
// правленые записи базы с теми же ID.
public static class ExplorationCatalog
{
    public static string CurrentSchemeId(string id)
    {
        switch (id)
        {
            case "place.underground.water":
            case "place.underground.trader":
                return "place.cave";
            case "place.combat.woods":
                return "place.bivouac";
            // 05.12.2026: смешанные виды разделены (Брод / Болото, Башня /
            // Сторожевой двор); старые места сохранений — ближайшим новым видом.
            case "place.combat.water":
                return "place.combat.ford";
            case "place.combat.outpost":
                return "place.combat.watchyard";
            default:
                return id;
        }
    }

    private static readonly List<ExplorationSchemeDefinition> DefaultSchemes = new List<ExplorationSchemeDefinition>();
    private static readonly List<ExplorationSituationDefinition> DefaultSituations = new List<ExplorationSituationDefinition>();
    private static List<ExplorationSchemeDefinition> schemeOverrides;
    private static List<ExplorationSituationDefinition> situationOverrides;

    public static IReadOnlyList<ExplorationSchemeDefinition> RegisteredSchemes => DefaultSchemes;
    public static IReadOnlyList<ExplorationSituationDefinition> RegisteredSituations => DefaultSituations;

    public static void RegisterDefault(ExplorationSchemeDefinition scheme, IEnumerable<ExplorationSituationDefinition> situations = null)
    {
        if (scheme != null && !string.IsNullOrEmpty(scheme.Id))
        {
            DefaultSchemes.RemoveAll(existing => existing.Id == scheme.Id);
            DefaultSchemes.Add(scheme);
        }
        RegisterDefaultSituations(situations);
    }

    public static void RegisterDefaultSituations(IEnumerable<ExplorationSituationDefinition> situations)
    {
        foreach (ExplorationSituationDefinition situation in situations ?? new List<ExplorationSituationDefinition>())
        {
            if (situation == null || string.IsNullOrEmpty(situation.Id))
                continue;
            DefaultSituations.RemoveAll(existing => existing.Id == situation.Id);
            DefaultSituations.Add(situation);
        }
    }

    // Правленые записи базы; null — только значения по умолчанию. Если в базе
    // есть хоть одна строка пула, строки этого пула по умолчанию не
    // подмешиваются: выключенная или удалённая автором строка не вернётся.
    public static void SetOverrides(IEnumerable<ExplorationSchemeDefinition> schemes, IEnumerable<ExplorationSituationDefinition> situations)
    {
        schemeOverrides = schemes != null ? new List<ExplorationSchemeDefinition>(schemes) : null;
        situationOverrides = situations != null ? new List<ExplorationSituationDefinition>(situations) : null;
    }

    public static IReadOnlyList<ExplorationSchemeDefinition> Schemes
    {
        get
        {
            if (schemeOverrides == null || schemeOverrides.Count == 0)
                return DefaultSchemes;
            List<ExplorationSchemeDefinition> merged = new List<ExplorationSchemeDefinition>();
            foreach (ExplorationSchemeDefinition scheme in DefaultSchemes)
                merged.Add(schemeOverrides.Find(item => item != null && item.Id == scheme.Id) ?? scheme);
            foreach (ExplorationSchemeDefinition scheme in schemeOverrides)
            {
                if (scheme != null && !string.IsNullOrEmpty(scheme.Id) && !merged.Exists(item => item.Id == scheme.Id))
                    merged.Add(scheme);
            }
            return merged;
        }
    }

    public static IReadOnlyList<ExplorationSituationDefinition> Situations
    {
        get
        {
            if (situationOverrides == null || situationOverrides.Count == 0)
                return DefaultSituations;
            List<ExplorationSituationDefinition> merged = new List<ExplorationSituationDefinition>();
            foreach (ExplorationSituationDefinition situation in situationOverrides)
            {
                if (situation != null && !string.IsNullOrEmpty(situation.Id))
                    merged.Add(situation);
            }
            foreach (ExplorationSituationDefinition situation in DefaultSituations)
            {
                bool poolEdited = situationOverrides.Exists(item => item != null && item.LocationId == situation.LocationId);
                if (!poolEdited && !merged.Exists(item => item.Id == situation.Id))
                    merged.Add(situation);
            }
            return merged;
        }
    }

    public static ExplorationSchemeDefinition FindScheme(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        foreach (ExplorationSchemeDefinition scheme in Schemes)
        {
            if (scheme != null && scheme.Id == id)
                return scheme;
        }
        return null;
    }

    public static ExplorationSituationDefinition FindSituation(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        foreach (ExplorationSituationDefinition situation in Situations)
        {
            if (situation != null && situation.Id == id)
                return situation;
        }
        return null;
    }

    public static List<ExplorationSituationDefinition> SituationsInPool(string poolId)
    {
        List<ExplorationSituationDefinition> result = new List<ExplorationSituationDefinition>();
        foreach (ExplorationSituationDefinition situation in Situations)
        {
            if (situation != null && situation.InPool(poolId))
                result.Add(situation);
        }
        return result;
    }

    private static bool InMode(GameState state, ExplorationSchemeDefinition scheme)
    {
        string modeId = state?.Configuration != null ? state.Configuration.CrisisId : string.Empty;
        return string.IsNullOrEmpty(scheme.ModeId) || scheme.ModeId == modeId;
    }

    // Вид места у места глобальной карты в режиме этой партии: назначенное
    // место, вид места автора карты или знак карты; null — у места его нет,
    // работает прежний маршрут открытия.
    public static ExplorationSchemeDefinition ForWorldLocation(GameState state, string worldLocationId)
    {
        if (string.IsNullOrEmpty(worldLocationId))
            return null;
        foreach (ExplorationSchemeDefinition scheme in Schemes)
        {
            if (scheme != null && !scheme.SandboxOnly && scheme.HasPlace(worldLocationId) && InMode(state, scheme))
                return scheme;
        }
        LocationData location = state?.FindLocation(worldLocationId);
        if (location == null)
            return null;
        ExplorationSchemeDefinition kind = FindScheme(CurrentSchemeId(location.ExplorationKindId));
        if (kind != null && !kind.SandboxOnly && InMode(state, kind))
            return kind;
        return ForMapKind(state, location.PlaceKind);
    }

    public static ExplorationSchemeDefinition ForMapKind(GameState state, string placeKind)
    {
        if (string.IsNullOrEmpty(placeKind))
            return null;
        foreach (ExplorationSchemeDefinition scheme in Schemes)
        {
            if (scheme != null && !scheme.SandboxOnly && scheme.MapKinds != null && scheme.MapKinds.Contains(placeKind) && InMode(state, scheme))
                return scheme;
        }
        return null;
    }

    // Случайное название из пула вида (устойчиво по ключу); пусто — название вида.
    public static string NameFromPool(ExplorationSchemeDefinition scheme, string key)
    {
        List<string> names = scheme?.NamePool?.FindAll(name => !string.IsNullOrWhiteSpace(name));
        if (names == null || names.Count == 0)
            return scheme?.DisplayName ?? string.Empty;
        return names[(int)(SettlementService.StableHash(key) % (uint)names.Count)];
    }
}
