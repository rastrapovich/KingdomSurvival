using System;
using System.Collections.Generic;

// Текстовое исследование места (бриф 30.11.2026, канон §9.6, §28.3–28.8).
// Слева — иллюстрация места с круглыми этапами и линиями маршрутов, справа —
// тексты, решения, диалоги и последствия. Схема читается снизу вверх: вход
// внизу, продолжения выше своих предшественников.
//
// Здесь — неизменяемые авторские данные: схема места (этапы, связи,
// координаты, действия) и строки таблицы «Ситуации исследования» (что
// именно происходит при осмотре). Правятся в Unity (окно «Исследование
// места»), значения по умолчанию регистрирует модуль содержания. Состояние
// партии — LocalLocationStateData (ExplorationRecords), правила —
// ExplorationService. Цены, тексты и числа — [РАБОЧЕЕ].

public enum ExplorationActionKind
{
    // Осмотр: фиксированная ситуация по ссылке или выбор из пула этапа.
    Situation = 0,
    // Явный запуск схватки исследуемого места (LocalEncounterDefinition).
    Battle = 1
}

public enum ExplorationSituationMode
{
    // Сцена закреплена за этапом: на неё ссылается действие по ID.
    Fixed = 0,
    // Вариант пула: выбирается среди подходящих строк при осмотре.
    Pool = 1
}

// Эффект ситуации — только через существующие сервисы игры.
public enum ExplorationEffectKind
{
    // Только вклад в прогресс исследования.
    ProgressOnly = 0,
    // Деньги похода (ArmyGold) на Amount — NarrativeEffect.ChangeArmyGold.
    Money = 1,
    // Вещь Базы предметов (EffectParam) — ItemService.GrantOnce.
    Item = 2,
    // Сведение (EffectParam) — NarrativeEffect.AddKnowledge.
    Knowledge = 3,
    // Флаг истории (EffectParam) — NarrativeEffect.SetFlag.
    Flag = 4,
    // Раскрыть этап схемы (EffectParam — ID этапа).
    RevealStage = 5,
    // Запись Хроники: заголовок — Title ситуации, текст — ResultText.
    Chronicle = 6
}

public enum ExplorationRepeatPolicy
{
    // Вариант выдаётся один раз на экземпляр места: соседний этап его не получит.
    OncePerLocation = 0,
    // Один раз на каждом этапе, где он допустим.
    OncePerStage = 1
}

// Текст итога по условию (например, «нашли железо» / «рассыпалось ржавчиной»).
[Serializable]
public sealed class ExplorationTextVariant
{
    public NarrativeConditionGroup When = new NarrativeConditionGroup();
    public string Text = string.Empty;
}

[Serializable]
public sealed class ExplorationActionDefinition
{
    public string Id = string.Empty;
    public string Label = string.Empty;
    public ExplorationActionKind Kind = ExplorationActionKind.Situation;
    // Situation: фиксированная строка таблицы; пусто — выбор из пула этапа.
    public string SituationId = string.Empty;
    // Battle: столкновение исследуемого места (LocalLocationId схемы).
    public string EncounterId = string.Empty;
    // Цена в игровых минутах; -1 — цена ситуации, затем цена места.
    public int Minutes = -1;
    // Действие показывается, пока условие истинно (пусто — всегда).
    public NarrativeConditionGroup AvailableWhen = new NarrativeConditionGroup();
    // Пусто — однократно. Иначе действие остаётся, пока флаг не поставлен
    // (крепь: чтение клейма с подходящей подготовкой).
    public string RepeatUntilFlag = string.Empty;
    // Состоявшееся действие засчитывает этап (вклад в прогресс один раз).
    public bool CompletesStage = true;
    // Прежняя однократная запись локальной карты (DoneInteractionIds).
    public string LegacyInteractionId = string.Empty;
    // Предупреждение перед подтверждением (бой): игрок видит риск до решения.
    public string ConfirmText = string.Empty;
    // Итоги схватки на схеме.
    public string VictoryText = string.Empty;
    public string RetreatText = string.Empty;
}

[Serializable]
public sealed class ExplorationStageDefinition
{
    public string Id = string.Empty;
    public string Title = string.Empty;
    // Короткое имя при наведении и в подписи кружка.
    public string ShortName = string.Empty;
    // Значок кружка (символ); пусто — по состоянию.
    public string Icon = string.Empty;
    // Центр кружка в долях изображения (0…1, Y вниз): вход — внизу.
    public float X = 0.5f;
    public float Y = 0.5f;
    // Предшественники: линия маршрута идёт от каждого к этому этапу.
    public List<string> LinkedFrom = new List<string>();
    // Вход и чисто описательные точки вклада не дают.
    public bool CountsForProgress = true;
    // Скрыт до раскрытия: условием (RevealWhen) или эффектом ситуации.
    public bool HiddenAtStart;
    public NarrativeConditionGroup RevealWhen = new NarrativeConditionGroup();
    // Этап завершён по состоянию мира (флаги прежних партий); пусто — только
    // по записи исследования.
    public NarrativeConditionGroup CompletedWhen = new NarrativeConditionGroup();
    public string Description = string.Empty;
    // Признаки риска и известные ограничения (без спойлеров вариантов).
    public string RiskText = string.Empty;
    public string LimitText = string.Empty;
    // Итог завершённого этапа, если запись исследования его не хранит
    // (прежняя партия): первый подходящий вариант.
    public List<ExplorationTextVariant> CompletedTexts = new List<ExplorationTextVariant>();
    public List<ExplorationActionDefinition> Actions = new List<ExplorationActionDefinition>();

    public ExplorationActionDefinition FindAction(string id) => Actions.Find(action => action != null && action.Id == id);
    public string DisplayShortName => string.IsNullOrWhiteSpace(ShortName) ? Title : ShortName;
}

[Serializable]
public sealed class ExplorationSchemeDefinition
{
    // ID состояния места в партии. У места с локальной картой (бой на месте)
    // совпадает с её ID — общие записи DoneInteractionIds/ResolvedEncounterIds.
    public string Id = string.Empty;
    public string DisplayName = string.Empty;
    // Режим кампании; пусто — во всех.
    public string ModeId = string.Empty;
    // Место глобальной карты, у которого вход; пусто — только полигон.
    public string WorldLocationId = string.Empty;
    // Исследуемое место со столкновениями и полем боя (LocalLocationCatalog).
    public string LocalLocationId = string.Empty;
    // Пример только для «Полигона исследования».
    public bool SandboxOnly;
    // Рисунок места: путь в Resources (растр в Git не хранится). Не найден —
    // сменяемый технический фон. Координаты этапов — доли этого рисунка.
    public string BackgroundResource = string.Empty;
    // Пропорция изображения (ширина / высота): по ней кружки стоят на своих
    // участках и без загруженного рисунка.
    public float ImageAspect = 1.5f;
    // Фон — технический (рисунка ещё нет).
    public bool PlaceholderArt = true;
    public string EntryStageId = string.Empty;
    // Цена обычного осмотра в игровых минутах.
    public int DefaultActionMinutes = 15;
    // Безопасный итог осмотра, если в пуле нет подходящих вариантов.
    public string EmptyResultText = "Вы ничего не нашли.";
    // Общие пулы ситуаций, явно подключённые к месту (LocationId строк).
    public List<string> SharedPoolIds = new List<string>();
    public List<ExplorationStageDefinition> Stages = new List<ExplorationStageDefinition>();

    public ExplorationStageDefinition FindStage(string id) => Stages.Find(stage => stage != null && stage.Id == id);
    public ExplorationStageDefinition EntryStage => FindStage(EntryStageId) ?? (Stages.Count > 0 ? Stages[0] : null);
}

// Строка таблицы «Ситуации исследования».
[Serializable]
public sealed class ExplorationSituationDefinition
{
    // Сохранения ссылаются на ID; название можно править безопасно.
    public string Id = string.Empty;
    public string Title = string.Empty;
    public bool Enabled = true;
    // Схема (место) и, при необходимости, этап. Пустой этап — допустимые
    // точки задаёт AllowedStageIds (пусто — любой этап места).
    public string LocationId = string.Empty;
    public string StageId = string.Empty;
    public List<string> AllowedStageIds = new List<string>();
    public ExplorationSituationMode Mode = ExplorationSituationMode.Fixed;
    // Условия и вес: вес работает только среди подходящих строк пула.
    public NarrativeConditionGroup Conditions = new NarrativeConditionGroup();
    public int Weight = 1;
    // Короткий анонс (без спойлера варианта), описание и итог.
    public string Teaser = string.Empty;
    public string Description = string.Empty;
    public string ResultText = string.Empty;
    public List<ExplorationTextVariant> ResultVariants = new List<ExplorationTextVariant>();
    // Существующая сцена Базы диалогов; итог — после её завершения.
    public string DialogueId = string.Empty;
    // -1 — цена действия или места.
    public int Minutes = -1;
    public ExplorationEffectKind Effect = ExplorationEffectKind.ProgressOnly;
    public int Amount;
    public string EffectParam = string.Empty;
    public ExplorationRepeatPolicy Repeat = ExplorationRepeatPolicy.OncePerLocation;
    // Служебное пояснение, игроку не показывается.
    public string AuthorNote = string.Empty;

    public bool AllowsStage(string stageId)
    {
        if (!string.IsNullOrEmpty(StageId))
            return StageId == stageId;
        return AllowedStageIds == null || AllowedStageIds.Count == 0 || AllowedStageIds.Contains(stageId);
    }
}

// Каталог схем и ситуаций: значения по умолчанию от модуля содержания,
// поверх — правленые записи базы с теми же ID (как LocalLocationCatalog).
public static class ExplorationCatalog
{
    private static readonly List<ExplorationSchemeDefinition> DefaultSchemes = new List<ExplorationSchemeDefinition>();
    private static readonly List<ExplorationSituationDefinition> DefaultSituations = new List<ExplorationSituationDefinition>();
    private static List<ExplorationSchemeDefinition> schemeOverrides;
    private static List<ExplorationSituationDefinition> situationOverrides;

    public static IReadOnlyList<ExplorationSchemeDefinition> RegisteredSchemes => DefaultSchemes;
    public static IReadOnlyList<ExplorationSituationDefinition> RegisteredSituations => DefaultSituations;

    public static void RegisterDefault(ExplorationSchemeDefinition scheme, IEnumerable<ExplorationSituationDefinition> situations)
    {
        if (scheme == null || string.IsNullOrEmpty(scheme.Id))
            return;
        DefaultSchemes.RemoveAll(existing => existing.Id == scheme.Id);
        DefaultSchemes.Add(scheme);
        foreach (ExplorationSituationDefinition situation in situations ?? new List<ExplorationSituationDefinition>())
        {
            if (situation == null || string.IsNullOrEmpty(situation.Id))
                continue;
            DefaultSituations.RemoveAll(existing => existing.Id == situation.Id);
            DefaultSituations.Add(situation);
        }
    }

    // Правленые записи базы; null — только значения по умолчанию. Если в базе
    // есть хоть одна строка ситуаций места, его строки по умолчанию не
    // подмешиваются: выключенная или удалённая в таблице строка не вернётся.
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
                bool locationEdited = situationOverrides.Exists(item => item != null && item.LocationId == situation.LocationId);
                if (!locationEdited && !merged.Exists(item => item.Id == situation.Id))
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

    // Строки места (и подключённых общих пулов) — для отбора и таблицы.
    public static List<ExplorationSituationDefinition> SituationsFor(string locationId, bool includeShared = false)
    {
        List<ExplorationSituationDefinition> result = new List<ExplorationSituationDefinition>();
        ExplorationSchemeDefinition scheme = FindScheme(locationId);
        foreach (ExplorationSituationDefinition situation in Situations)
        {
            if (situation == null)
                continue;
            if (situation.LocationId == locationId ||
                (includeShared && scheme?.SharedPoolIds != null && scheme.SharedPoolIds.Contains(situation.LocationId)))
                result.Add(situation);
        }
        return result;
    }

    // Текстовая схема у места глобальной карты в режиме этой партии; null —
    // у места её нет, работает прежний маршрут открытия.
    public static ExplorationSchemeDefinition ForWorldLocation(GameState state, string worldLocationId)
    {
        if (string.IsNullOrEmpty(worldLocationId))
            return null;
        string modeId = state?.Configuration != null ? state.Configuration.CrisisId : string.Empty;
        foreach (ExplorationSchemeDefinition scheme in Schemes)
        {
            if (scheme != null && !scheme.SandboxOnly && scheme.WorldLocationId == worldLocationId &&
                (string.IsNullOrEmpty(scheme.ModeId) || scheme.ModeId == modeId))
                return scheme;
        }
        return null;
    }
}
