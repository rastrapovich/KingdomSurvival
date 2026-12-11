using System;
using System.Collections.Generic;

public enum ExplorationStageStatus
{
    Hidden,
    // Исследована, но сейчас делать нечего (схватка не готова).
    Locked,
    // Исследована, и здесь ещё есть действие (повтор, схватка).
    Available,
    Completed,
    // Видна как «?»: ещё не исследована.
    Unknown
}

// Итог действия: текст для окна рассказчика, цена для часов, донесения.
public sealed class ExplorationOutcome
{
    public string StageId = string.Empty;
    public string SituationId = string.Empty;
    public string ResultText = string.Empty;
    public int Minutes;
    public bool StageCompletedNow;
    // Случайная находка (RandomItem): название вещи для текста итога.
    public string ItemName = string.Empty;
    // Сколько золота выпало (для {gold} в итоге).
    public int GoldFound;
    // Проверка героя: строка для окна и её исход.
    public string CheckText = string.Empty;
    public bool CheckFailed;
    // Для показа броска D12 (канон v1.77 §27.12.5); null — проверки не было.
    public NarrativeCheckPresentationData CheckPresentation;
    public string ReadyBattleStageId = string.Empty;
    public List<string> Reports = new List<string>();
    public readonly FindReward Reward = new FindReward();
    public readonly List<string> RewardReports = new List<string>();
    public string GeneratedFindText;
}

// «Исследовать»: что показать (сцену или сразу итог) и сколько это стоит.
public sealed class ExplorationActionPlan
{
    public string StageId = string.Empty;
    public ExplorationSituationDefinition Situation;
    public string DialogueId = string.Empty;
    public int Minutes;
    // Точка схватки: только открыта, бой — отдельной кнопкой после предупреждения.
    public bool RevealOnly;
}

// Текстовое исследование места: правила без Unity. Состояние вида у места
// карты — LocalLocationStateData с ключом «вид@место» (ExplorationRecords:
// выбранная строка, положение, связь, «исследовано», итог); сессия —
// GameState.LocalExploration. UI только показывает и передаёт команды.
//
// Каждая партия при первом входе выбирает строки пулов вида и раскладывает
// их случайным деревом (EnsurePlace). Видны вход и точки, чья предыдущая
// точка исследована. Эффект строки применяется по стабильному ключу —
// повтор, загрузка и выход его не повторяют.
public static class ExplorationService
{
    public const string RecordKeyPrefix = "explore.";
    public const string SandboxPlaceId = "sandbox";

    // ------------------------------------------------------------------
    // Сессия
    // ------------------------------------------------------------------

    public static bool IsActive(GameState state) => !string.IsNullOrEmpty(state?.LocalExploration?.TextLocationId);

    // Отряд внутри места — текстового или с локальной картой.
    public static bool IsInsidePlace(GameState state) => IsActive(state) || LocalExplorationService.IsActive(state);

    public static ExplorationSchemeDefinition ActiveScheme(GameState state) =>
        IsActive(state) ? ExplorationCatalog.FindScheme(ExplorationCatalog.CurrentSchemeId(state.LocalExploration.TextLocationId)) : null;

    // Место карты, у которого открыт вид: активная сессия, иначе первое назначенное.
    public static string PlaceIdFor(GameState state, ExplorationSchemeDefinition scheme)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        if (data != null && scheme != null && ExplorationCatalog.CurrentSchemeId(data.TextLocationId) == scheme.Id &&
            !string.IsNullOrEmpty(data.TextPlaceId))
            return data.TextPlaceId;
        if (scheme == null || scheme.SandboxOnly || scheme.WorldLocationIds == null || scheme.WorldLocationIds.Count == 0)
            return SandboxPlaceId;
        return scheme.WorldLocationIds[0];
    }

    // Название конкретного места: случайное из пула названий вида.
    public static string PlaceName(GameState state, ExplorationSchemeDefinition scheme)
    {
        if (scheme == null)
            return string.Empty;
        if (!string.IsNullOrEmpty(scheme.InteriorName))
            return scheme.InteriorName;
        // Место глобальной карты — то же название, что на карте.
        LocationData location = state?.FindLocation(PlaceIdFor(state, scheme));
        if (location != null && !string.IsNullOrWhiteSpace(location.Name))
            return location.Name;
        return ExplorationCatalog.NameFromPool(scheme, (state?.WorldSeed ?? 0) + ":" + PlaceKey(state, scheme) + ":name");
    }

    public static string PlaceKey(GameState state, ExplorationSchemeDefinition scheme)
    {
        if (scheme == null)
            return string.Empty;
        return PlaceKeyAt(state, scheme, PlaceIdFor(state, scheme));
    }

    // Ключ состояния вида у конкретного места карты: у каждого места
    // одного вида — своя запись (набор точек, посещение, флаги).
    public static string PlaceKeyAt(GameState state, ExplorationSchemeDefinition scheme, string placeId)
    {
        if (scheme == null)
            return string.Empty;
        string oldKind = state?.FindLocation(placeId)?.ExplorationKindId;
        // У старой партии применённые последствия, местные флаги и раскладка
        // уже привязаны к прежнему ключу. Общий вид пользуется этой записью.
        if (!string.IsNullOrEmpty(oldKind) && oldKind != scheme.Id && ExplorationCatalog.CurrentSchemeId(oldKind) == scheme.Id)
        {
            string oldKey = oldKind + "@" + placeId;
            if (LocalExplorationService.Find(state, oldKey) != null)
                return oldKey;
        }
        return scheme.Id + "@" + placeId;
    }

    private static string EntrancePlace(GameState state, ExplorationSchemeDefinition scheme, bool sandbox)
    {
        string at = state.ActiveExpedition?.LocationId ?? string.Empty;
        if (scheme.HasPlace(at) || (!scheme.SandboxOnly && ExplorationCatalog.ForWorldLocation(state, at) == scheme))
            return at;
        return sandbox ? SandboxPlaceId : null;
    }

    public static bool CanEnter(GameState state, ExplorationSchemeDefinition scheme, out string reason, bool sandbox = false)
    {
        reason = string.Empty;
        if (state == null || scheme == null)
        {
            reason = "Места нет.";
            return false;
        }
        if (!state.HasActiveExpedition)
        {
            reason = "Войти можно только в походе.";
            return false;
        }
        ExpeditionData expedition = state.ActiveExpedition;
        if (expedition.Phase != CommanderState.AtLocation || EntrancePlace(state, scheme, sandbox) == null)
        {
            reason = "Сначала дойдите до входа.";
            return false;
        }
        if (expedition.HasTimedActivity || state.HasPendingExpeditionDecision)
        {
            reason = "Отряд занят.";
            return false;
        }
        return true;
    }

    public static bool Enter(GameState state, ExplorationSchemeDefinition scheme, out string reason, bool sandbox = false)
    {
        if (!CanEnter(state, scheme, out reason, sandbox))
            return false;
        LocalExplorationStateData data = LocalExplorationService.Data(state);
        data.TextLocationId = scheme.Id;
        data.TextPlaceId = EntrancePlace(state, scheme, sandbox);
        data.TextSelectedStageId = scheme.EntryStageId;
        ClearPending(data);
        LocalLocationStateData location = LocalExplorationService.GetOrCreate(state, PlaceKey(state, scheme));
        location.Visited = true;
        location.ExplorationVisits++;
        EnsurePlace(state, scheme);
        ExplorationStageDefinition requiredBattle = RequiredBattleAfterFailedCheck(state);
        if (requiredBattle != null)
            data.TextSelectedStageId = MapStage(state, scheme, requiredBattle).Id;
        return true;
    }

    private static void ClearPending(LocalExplorationStateData data)
    {
        data.TextPendingStageId = string.Empty;
        data.TextPendingActionId = string.Empty;
        data.TextBattleStageId = string.Empty;
        data.TextBattleActionId = string.Empty;
    }

    public static void Exit(GameState state)
    {
        if (state?.LocalExploration != null && RequiredBattleAfterFailedCheck(state) == null)
            ClearPlace(state.LocalExploration);
    }

    private static void ClearPlace(LocalExplorationStateData data)
    {
        data.TextLocationId = string.Empty;
        data.TextPlaceId = string.Empty;
        data.TextSelectedStageId = string.Empty;
        ClearPending(data);
    }

    public static bool CanUseSecondaryExit(GameState state, string stageId) =>
        TryGetSecondaryExit(state, stageId, out _, out _);

    private static bool TryGetSecondaryExit(GameState state, string stageId, out float x, out float y)
    {
        x = y = 0f;
        if (!IsActive(state) || !state.HasActiveExpedition || HasPending(state) || RequiredBattleAfterFailedCheck(state) != null)
            return false;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        if (stage == null || RowAt(state, scheme, stage)?.OpensSecondaryExit != true ||
            !IsStageCompleted(state, scheme, stage) || (scheme.SecondaryExitColumns == 0f && scheme.SecondaryExitRows == 0f))
            return false;
        LocationData entrance = state.FindLocation(PlaceIdFor(state, scheme));
        if (entrance == null)
            return false;

        WorldMapHexGrid grid = WorldMapNavigation.Grid;
        x = grid.PixelToPercentX(grid.PercentToPixelX(entrance.MapXPercent) + scheme.SecondaryExitColumns * grid.HexWidth);
        y = grid.PixelToPercentY(grid.PercentToPixelY(entrance.MapYPercent) + scheme.SecondaryExitRows * grid.RowStep);
        return x > 0f && x < 100f && y > 0f && y < 100f && WorldMapNavigation.IsTraversableAtPercent(x, y);
    }

    public static bool ExitThroughSecondaryPassage(GameState state, string stageId)
    {
        if (!TryGetSecondaryExit(state, stageId, out float x, out float y))
            return false;

        ExpeditionData expedition = state.ActiveExpedition;
        expedition.CurrentMapXPercent = expedition.TargetMapXPercent = x;
        expedition.CurrentMapYPercent = expedition.TargetMapYPercent = y;
        expedition.Route = new List<MapPointData> { new MapPointData(x, y) };
        expedition.LastTravelPoints.Clear();
        expedition.RouteIndex = expedition.RemainingRouteCells = expedition.RouteLengthCells = 0;
        expedition.RouteDelayHoursRemaining = 0.0;
        expedition.HasInterruptedRoute = false;
        state.StopShortOfOrderTarget();
        Exit(state);
        return true;
    }

    // После загрузки или возврата: места больше нет — отряд у входа; сцена,
    // прерванная сохранением, не засчитывается (её эффекты идемпотентны, точку
    // можно исследовать снова); незавершённый бой возвращает на схему.
    public static void NormalizeAfterLoad(GameState state, bool sandbox = false)
    {
        if (!IsActive(state))
            return;
        LocalExplorationStateData data = state.LocalExploration;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        bool atEntrance = scheme != null && state.HasActiveExpedition &&
                          state.ActiveExpedition.Phase == CommanderState.AtLocation &&
                          (sandbox || scheme.SandboxOnly || data.TextPlaceId == SandboxPlaceId || data.TextPlaceId == state.ActiveExpedition.LocationId ||
                           (string.IsNullOrEmpty(data.TextPlaceId) && scheme.HasPlace(state.ActiveExpedition.LocationId)));
        if (scheme == null || !atEntrance)
        {
            string name = scheme != null ? scheme.DisplayName : "исследуемое место";
            ClearPlace(data);
            data.PendingNotice = "Место «" + name + "» сейчас недоступно — отряд снаружи, у входа.";
            return;
        }
        if (string.IsNullOrEmpty(data.TextPlaceId))
            data.TextPlaceId = EntrancePlace(state, scheme, true);
        data.TextLocationId = scheme.Id;
        EnsurePlace(state, scheme);
        if (!string.IsNullOrEmpty(data.TextBattleStageId) && LocalExplorationService.IsActive(state))
            LocalExplorationService.Exit(state);
        ClearPending(data);
        ExplorationStageDefinition selected = MapStage(state, scheme,
            RequiredBattleAfterFailedCheck(state) ?? scheme.FindStage(data.TextSelectedStageId));
        if (selected == null || !IsStageVisible(state, scheme, selected))
            data.TextSelectedStageId = scheme.EntryStageId;
        else
            data.TextSelectedStageId = selected.Id;
    }

    public static bool Select(GameState state, string stageId)
    {
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = MapStage(state, scheme, scheme?.FindStage(stageId));
        if (stage == null || !IsStageVisible(state, scheme, stage) || HasPending(state))
            return false;
        ExplorationStageDefinition requiredBattle = RequiredBattleAfterFailedCheck(state);
        if (requiredBattle != null && stage.Id != MapStage(state, scheme, requiredBattle).Id)
            return false;
        state.LocalExploration.TextSelectedStageId = stage.Id;
        return true;
    }

    public static bool HasPending(GameState state)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        return data != null && (!string.IsNullOrEmpty(data.TextPendingStageId) || !string.IsNullOrEmpty(data.TextBattleStageId));
    }

    // ------------------------------------------------------------------
    // Записи
    // ------------------------------------------------------------------

    public static NarrativeEvaluationContext Context(GameState state) => SettlementService.Context(state);

    private static bool HasConditions(NarrativeConditionGroup group) => group?.Conditions != null && group.Conditions.Count > 0;

    private static bool Check(GameState state, NarrativeConditionGroup group) =>
        !HasConditions(group) || (state != null && group.Evaluate(Context(state)));

    public static ExplorationRecordData FindRecord(GameState state, ExplorationSchemeDefinition scheme, string stageId)
    {
        if (scheme == null)
            return null;
        LocalLocationStateData location = LocalExplorationService.Find(state, PlaceKey(state, scheme));
        return location?.ExplorationRecords?.Find(record => record != null && record.StageId == stageId && string.IsNullOrEmpty(record.ActionId));
    }

    private static ExplorationRecordData Record(GameState state, ExplorationSchemeDefinition scheme, string stageId)
    {
        ExplorationRecordData record = FindRecord(state, scheme, stageId);
        if (record != null)
            return record;
        LocalLocationStateData location = LocalExplorationService.GetOrCreate(state, PlaceKey(state, scheme));
        if (location.ExplorationRecords == null)
            location.ExplorationRecords = new List<ExplorationRecordData>();
        record = new ExplorationRecordData { StageId = stageId ?? string.Empty };
        location.ExplorationRecords.Add(record);
        return record;
    }

    // ------------------------------------------------------------------
    // Точки партии: выбор строк и случайная раскладка
    // ------------------------------------------------------------------

    private static bool IsSituationEnabled(ExplorationSchemeDefinition scheme, ExplorationSituationDefinition row)
    {
        // Явная проверка ветки включает выбранные точки только на полигоне.
        if (scheme.SandboxOnly && scheme.ForcedRowIds?.Contains(row.Id) == true)
            return true;
        if (!row.Enabled || string.IsNullOrEmpty(row.ParentId))
            return row.Enabled;

        var visited = new HashSet<string> { row.Id };
        while (!string.IsNullOrEmpty(row.ParentId))
        {
            row = ExplorationCatalog.FindSituation(row.ParentId);
            if (row == null)
                return true;
            if (!row.Enabled || !visited.Add(row.Id))
                return false;
        }
        return true;
    }

    // Строки пулов вида, подходящие этому месту и состоянию мира.
    public static List<ExplorationSituationDefinition> Candidates(GameState state, ExplorationSchemeDefinition scheme, string placeId)
    {
        List<ExplorationSituationDefinition> result = new List<ExplorationSituationDefinition>();
        if (scheme?.SharedPoolIds == null)
            return result;
        foreach (ExplorationSituationDefinition row in ExplorationCatalog.Situations)
        {
            if (row == null || !IsSituationEnabled(scheme, row) || !row.AllowsScheme(scheme.Id) ||
                (!row.Required && row.Weight <= 0) || !scheme.SharedPoolIds.Exists(row.InPool) ||
                !row.AllowsPlace(placeId) || !Check(state, row.Conditions))
                continue;
            result.Add(row);
        }
        result.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return result;
    }

    // Однократно на место в партии: сколько точек, какие строки и где они
    // на рисунке. Новая партия — новый набор и новая схема; загрузка и
    // повторный вход их не меняют (всё записано в состояние места).
    public static void EnsurePlace(GameState state, ExplorationSchemeDefinition scheme)
    {
        if (state == null || scheme == null)
            return;
        LocalLocationStateData location = LocalExplorationService.GetOrCreate(state, PlaceKey(state, scheme));
        if (location.ExplorationPoolGenerated)
        {
            RestoreMissingBattleSteps(state, scheme);
            return;
        }
        string placeId = PlaceIdFor(state, scheme);
        string seed = state.WorldSeed + ":" + PlaceKey(state, scheme);
        Random random = new Random(unchecked((int)SettlementService.StableHash(seed + ":pool")));
        List<ExplorationSituationDefinition> candidates = Candidates(state, scheme, placeId);
        if (candidates.Count == 0 && (scheme.ForcedRowIds == null || scheme.ForcedRowIds.Count == 0))
        {
            // Если сейчас всё выключено, при следующем визите можно разложить включённые точки.
            Record(state, scheme, scheme.EntryStageId).Explored = true;
            return;
        }
        location.ExplorationPoolGenerated = true;

        int slots = scheme.Stages.Count - 1;
        int min = Math.Max(0, Math.Min(scheme.PoolPointsMin, slots));
        int max = Math.Max(min, Math.Min(scheme.PoolPointsMax, slots));
        int total = min + random.Next(max - min + 1);

        List<ExplorationSituationDefinition> picked = new List<ExplorationSituationDefinition>();
        HashSet<ExplorationSituationDefinition> battleSteps = new HashSet<ExplorationSituationDefinition>();
        int pointCount = 0;
        void AddWithFollowers(ExplorationSituationDefinition row)
        {
            bool battleStep = !string.IsNullOrEmpty(row.ParentId) &&
                IsBattleStepOf(row, candidates.Find(parent => parent.Id == row.ParentId));
            if (picked.Contains(row) || (!battleStep && pointCount >= slots))
                return;
            picked.Add(row);
            if (battleStep)
                battleSteps.Add(row);
            else
                pointCount++;
            foreach (ExplorationSituationDefinition follower in candidates.FindAll(item => item.ParentId == row.Id))
                AddWithFollowers(follower);
            if (battleStep)
                return;
            // Повторы точки в месте (без продолжений — они идут за первой).
            // Бросок только при разбросе: у точек 1–1 раскладка прежняя.
            int copies = row.PlaceMin + (row.PlaceMax > row.PlaceMin ? random.Next(row.PlaceMax - row.PlaceMin + 1) : 0);
            for (int c = 1; c < copies && pointCount < Math.Max(total, 1) && pointCount < slots; c++, pointCount++)
                picked.Add(row);
        }

        // Проверка одной точки из редактора: ровно заданные строки.
        if (scheme.ForcedRowIds != null && scheme.ForcedRowIds.Count > 0)
        {
            candidates = new List<ExplorationSituationDefinition>();
            foreach (string id in scheme.ForcedRowIds)
            {
                ExplorationSituationDefinition forced = ExplorationCatalog.FindSituation(id);
                if (forced != null && IsSituationEnabled(scheme, forced))
                    candidates.Add(forced);
            }
            total = candidates.Count;
        }
        List<ExplorationSituationDefinition> roots = candidates.FindAll(row => string.IsNullOrEmpty(row.ParentId) ||
            (!candidates.Exists(item => item.Id == row.ParentId) && !IsBattleStepOf(row, ExplorationCatalog.FindSituation(row.ParentId))));
        List<ExplorationSituationDefinition> required = roots.FindAll(row => row.Required);
        Shuffle(random, required);
        foreach (ExplorationSituationDefinition row in required)
            AddWithFollowers(row);
        List<ExplorationSituationDefinition> optional = roots.FindAll(row => !row.Required);
        while (pointCount < total && optional.Count > 0)
        {
            int weights = 0;
            foreach (ExplorationSituationDefinition row in optional)
                weights += Math.Max(1, row.Weight);
            int roll = random.Next(Math.Max(1, weights));
            int index = optional.Count - 1;
            for (int i = 0; i < optional.Count; i++)
            {
                roll -= Math.Max(1, optional[i].Weight);
                if (roll < 0)
                {
                    index = i;
                    break;
                }
            }
            ExplorationSituationDefinition chosen = optional[index];
            optional.RemoveAt(index);
            AddWithFollowers(chosen);
        }

        Dictionary<string, string> slotOfRow = new Dictionary<string, string>();
        Dictionary<string, string> mapParentOfBattle = new Dictionary<string, string>();
        List<(string Id, string ParentId)> nodes = new List<(string, string)>();
        int nextSlot = 1;
        foreach (ExplorationSituationDefinition row in picked)
        {
            string parentSlot = !string.IsNullOrEmpty(row.ParentId) && slotOfRow.TryGetValue(row.ParentId, out string p)
                ? p
                : row.AtEntrance ? scheme.EntryStageId : string.Empty;
            bool battleStep = battleSteps.Contains(row);
            string slotId = battleStep ? BattleStepId(parentSlot, row.Id) : scheme.Stages[nextSlot++].Id;
            // Продолжения идут за первой копией точки.
            if (!slotOfRow.ContainsKey(row.Id))
                slotOfRow[row.Id] = slotId;
            ExplorationRecordData record = Record(state, scheme, slotId);
            record.PoolPicked = true;
            record.SituationId = row.Id;
            record.ParentId = parentSlot;
            string mapParent = mapParentOfBattle.TryGetValue(parentSlot, out string mapSlot) ? mapSlot : parentSlot;
            if (battleStep)
                mapParentOfBattle[slotId] = mapParent;
            else
                nodes.Add((slotId, mapParent));
        }
        List<ExplorationLayoutPoint> layout = ExplorationLayout.Generate(unchecked((int)SettlementService.StableHash(seed + ":layout")),
            scheme.ImageAspect, scheme.EntryStageId, nodes);
        foreach (ExplorationLayoutPoint point in layout)
        {
            ExplorationRecordData record = Record(state, scheme, point.Id);
            record.Placed = true;
            record.X = point.X;
            record.Y = point.Y;
            if (string.IsNullOrEmpty(record.ParentId))
                record.ParentId = point.ParentId ?? string.Empty;
        }
        Record(state, scheme, scheme.EntryStageId).Explored = true;
    }

    private static string BattleStepId(string parentStageId, string rowId) =>
        ExplorationSchemeDefinition.BattleStepPrefix + parentStageId + "/" + rowId;

    // У некоторых уже разложенных мест схватка не поместилась в оставшиеся
    // слоты. Добавляем её к исходной точке, сохраняя прежнюю схему и записи.
    private static void RestoreMissingBattleSteps(GameState state, ExplorationSchemeDefinition scheme)
    {
        foreach (ExplorationStageDefinition stage in scheme.Stages)
        {
            ExplorationSituationDefinition row = RowAt(state, scheme, stage);
            if (row == null)
                continue;
            ExplorationRecordData owner = FindRecord(state, scheme, stage.Id);
            ExplorationStageDefinition oldParent = scheme.FindStage(owner.ParentId);
            ExplorationStageDefinition mapParent = MapStage(state, scheme, oldParent);
            // Случайная связь старой схемы могла вести через точку боя.
            // Авторские продолжения по-прежнему проверяют результат боя.
            if (oldParent != null && mapParent.Id != oldParent.Id &&
                row.ParentId != RowAt(state, scheme, oldParent)?.Id)
                owner.ParentId = mapParent.Id;
            if (IsBattle(row))
                continue;
            foreach (string rowId in BattleStepIds(row))
            {
                if (StageOfRow(state, scheme, rowId) != null ||
                    EnsureBattleStep(state, scheme, stage, rowId) is not ExplorationStageDefinition battle)
                    continue;
                if (owner.Completed && (rowId != row.FailureBattleId || owner.CheckFailed) &&
                    IsStageVisible(state, scheme, battle))
                    Record(state, scheme, battle.Id).Explored = true;
            }
        }
    }

    private static ExplorationStageDefinition EnsureBattleStep(GameState state, ExplorationSchemeDefinition scheme,
        ExplorationStageDefinition parent, string rowId)
    {
        ExplorationSituationDefinition battle = ExplorationCatalog.FindSituation(rowId);
        if (!IsBattleStepOf(battle, RowAt(state, scheme, parent)) || !IsSituationEnabled(scheme, battle) ||
            !battle.AllowsPlace(PlaceIdFor(state, scheme)) || !scheme.SharedPoolIds.Exists(battle.InPool) || !Check(state, battle.Conditions))
            return null;
        ExplorationRecordData record = Record(state, scheme, BattleStepId(parent.Id, rowId));
        record.PoolPicked = true;
        record.SituationId = rowId;
        record.ParentId = parent.Id;
        return scheme.FindStage(record.StageId);
    }

    private static void Shuffle<T>(Random random, List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // ------------------------------------------------------------------
    // Состояние точек
    // ------------------------------------------------------------------

    public static bool IsEntry(ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage) =>
        scheme != null && stage != null && stage.Id == scheme.EntryStageId;

    public static bool IsPicked(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (IsEntry(scheme, stage))
            return true;
        ExplorationRecordData record = FindRecord(state, scheme, stage?.Id);
        if (record?.PoolPicked != true)
            return false;
        ExplorationSituationDefinition row = ExplorationCatalog.FindSituation(record.SituationId);
        return row == null || IsSituationEnabled(scheme, row);
    }

    // Строка, которая наполнила точку в этой партии; у входа — null.
    public static ExplorationSituationDefinition RowAt(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (stage == null || IsEntry(scheme, stage))
            return null;
        ExplorationRecordData record = FindRecord(state, scheme, stage.Id);
        ExplorationSituationDefinition row = record?.PoolPicked == true ? ExplorationCatalog.FindSituation(record.SituationId) : null;
        return row != null && IsSituationEnabled(scheme, row) ? row : null;
    }

    public static ExplorationStageDefinition StageOfRow(GameState state, ExplorationSchemeDefinition scheme, string rowId)
    {
        if (scheme == null || string.IsNullOrEmpty(rowId))
            return null;
        LocalLocationStateData place = LocalExplorationService.Find(state, PlaceKey(state, scheme));
        if (place?.ExplorationRecords == null)
            return null;
        foreach (ExplorationRecordData record in place.ExplorationRecords)
        {
            if (record == null || !record.PoolPicked || !string.IsNullOrEmpty(record.ActionId) || record.SituationId != rowId)
                continue;
            ExplorationStageDefinition stage = scheme.FindStage(record.StageId);
            if (stage != null)
                return stage;
        }
        return null;
    }

    // Положение в долях рисунка (раскладка партии).
    public static (float X, float Y) Position(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationRecordData record = FindRecord(state, scheme, stage?.Id);
        return record != null && record.Placed ? (record.X, record.Y) : (stage?.X ?? 0.85f, stage?.Y ?? 0.86f);
    }

    public static ExplorationStageDefinition ParentOf(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (IsEntry(scheme, stage))
            return null;
        ExplorationRecordData record = FindRecord(state, scheme, stage?.Id);
        return scheme?.FindStage(record != null && !string.IsNullOrEmpty(record.ParentId) ? record.ParentId : scheme.EntryStageId);
    }

    public static bool IsStageCompleted(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (!IsPicked(state, scheme, stage) || IsEntry(scheme, stage))
            return false;
        ExplorationRecordData record = FindRecord(state, scheme, stage.Id);
        if (record != null && record.Completed)
            return true;
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (row == null)
            return false;
        if (HasConditions(row.CompletedWhen) && Check(state, row.CompletedWhen))
            return true;
        return false;
    }

    public static bool IsExplored(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (IsEntry(scheme, stage))
            return true;
        ExplorationRecordData record = FindRecord(state, scheme, stage?.Id);
        return (record != null && record.Explored) || IsStageCompleted(state, scheme, stage);
    }

    // Видна: вход; точка, у которой исследована предыдущая (и выполнено её
    // условие появления); точка, открытая эффектом; пройденная точка.
    public static bool IsStageVisible(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (scheme == null || stage == null)
            return false;
        if (IsEntry(scheme, stage))
            return true;
        if (!IsPicked(state, scheme, stage))
            return false;
        ExplorationRecordData record = FindRecord(state, scheme, stage.Id);
        if ((record != null && (record.Revealed || record.Explored)) || IsStageCompleted(state, scheme, stage))
            return true;
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (row != null && !Check(state, row.RevealWhen))
            return false;
        ExplorationStageDefinition parent = ParentOf(state, scheme, stage);
        if (parent == null || !IsExplored(state, scheme, parent))
            return false;
        ExplorationRecordData parentRecord = FindRecord(state, scheme, parent.Id);
        if (row?.AfterReturn == true && (parentRecord == null || !parentRecord.Completed ||
            parentRecord.CompletedOnVisit >= LocalExplorationService.GetOrCreate(state, PlaceKey(state, scheme)).ExplorationVisits))
            return false;
        if (row == null || row.ParentOutcome == ExplorationParentOutcome.Explored)
            return true;
        if (!IsStageCompleted(state, scheme, parent))
            return false;
        if (row.ParentOutcome == ExplorationParentOutcome.Completed)
            return true;
        bool failed = parentRecord?.CheckFailed ?? false;
        return row.ParentOutcome == ExplorationParentOutcome.Failed ? failed : !failed;
    }

    public static bool IsBattle(ExplorationSituationDefinition row) => row != null && row.Kind == ExplorationActionKind.Battle;

    public static IEnumerable<string> BattleStepIds(ExplorationSituationDefinition row)
    {
        if (!string.IsNullOrEmpty(row.FailureBattleId))
            yield return row.FailureBattleId;
        if (!string.IsNullOrEmpty(row.DialogueBattleId) && row.DialogueBattleId != row.FailureBattleId)
            yield return row.DialogueBattleId;
        if (row.AlternateDialogueBattleIds != null)
            foreach (string battleId in row.AlternateDialogueBattleIds)
                if (!string.IsNullOrEmpty(battleId) && battleId != row.DialogueBattleId && battleId != row.FailureBattleId)
                    yield return battleId;
    }

    public static bool IsBattleStepOf(ExplorationSituationDefinition battle, ExplorationSituationDefinition parent) =>
        IsBattle(battle) && parent != null && battle.ParentId == parent.Id && !string.IsNullOrEmpty(battle.Id) &&
        (parent.FailureBattleId == battle.Id || parent.DialogueBattleId == battle.Id ||
            (parent.AlternateDialogueBattleIds?.Contains(battle.Id) ?? false));

    public static ExplorationStageDefinition MapStage(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (stage == null)
            return null;
        ExplorationStageDefinition parent = ParentOf(state, scheme, stage);
        return IsBattleStepOf(RowAt(state, scheme, stage), RowAt(state, scheme, parent)) ? parent : stage;
    }

    public static string BattleStepResult(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (row == null || IsBattle(row))
            return string.Empty;
        foreach (string id in BattleStepIds(row))
        {
            ExplorationStageDefinition battle = StageOfRow(state, scheme, id);
            ExplorationRecordData record = FindRecord(state, scheme, battle?.Id);
            if (record?.ParentId == stage.Id && record.Count > 0 && !string.IsNullOrWhiteSpace(record.ResultText))
                return record.ResultText;
        }
        return string.Empty;
    }

    public static bool CanRepeat(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        return row != null && !IsBattle(row) && !string.IsNullOrEmpty(row.RepeatUntilFlag) && IsExplored(state, scheme, stage) &&
               (state?.Narrative == null || !state.Narrative.HasFlag(row.RepeatUntilFlag));
    }

    public static bool IsBattleAvailable(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        return IsBattle(row) && IsExplored(state, scheme, stage) && !IsStageCompleted(state, scheme, stage) &&
               HasLivingEnemies(state, scheme, stage);
    }

    public static bool CanBypassBattle(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        return row?.AllowBattleBypass == true && IsBattleAvailable(state, scheme, stage) &&
            FindRecord(state, scheme, stage.Id)?.Skipped != true;
    }

    // Итог действия уже открыл схватку. Кнопку можно восстановить по записи
    // места, в том числе после возврата к точке или загрузки партии.
    public static ExplorationStageDefinition ReadyBattleAfterAction(GameState state, ExplorationSchemeDefinition scheme,
        ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        ExplorationRecordData record = FindRecord(state, scheme, stage?.Id);
        if (row == null || record?.Completed != true)
            return null;

        if (record.CheckFailed)
            return Ready(row.FailureBattleId);
        if (string.IsNullOrEmpty(row.DialogueId))
            return null;

        ExplorationStageDefinition battle = Ready(row.DialogueBattleId);
        if (battle != null || row.AlternateDialogueBattleIds == null)
            return battle;
        foreach (string battleId in row.AlternateDialogueBattleIds)
        {
            battle = Ready(battleId);
            if (battle != null)
                return battle;
        }
        return null;

        ExplorationStageDefinition Ready(string rowId)
        {
            ExplorationStageDefinition candidate = StageOfRow(state, scheme, rowId);
            return candidate != null && ParentOf(state, scheme, candidate)?.Id == stage.Id &&
                IsBattleAvailable(state, scheme, candidate) ? candidate : null;
        }
    }

    // Провал уже привёл к схватке. Записи места действуют и после загрузки.
    // Завершённая попытка, в том числе разрешённый отход, снимает блокировку.
    public static ExplorationStageDefinition RequiredBattleAfterFailedCheck(GameState state)
    {
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        if (scheme == null)
            return null;
        LocalLocationStateData location = LocalExplorationService.Find(state, PlaceKey(state, scheme));
        if (location?.ExplorationRecords == null)
            return null;
        foreach (ExplorationRecordData record in location.ExplorationRecords)
        {
            if (record?.CheckFailed != true || !record.Completed || !string.IsNullOrEmpty(record.ActionId))
                continue;
            ExplorationStageDefinition battle = ReadyBattleAfterAction(state, scheme, scheme.FindStage(record.StageId));
            if (battle != null && RowAt(state, scheme, battle)?.AllowBattleBypass == false &&
                !(FindRecord(state, scheme, battle.Id)?.Count > 0))
                return battle;
        }
        return null;
    }

    public static ExplorationStageStatus StageStatus(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (!IsStageVisible(state, scheme, stage))
            return ExplorationStageStatus.Hidden;
        if (IsEntry(scheme, stage))
            return ExplorationStageStatus.Available;
        if (!IsExplored(state, scheme, stage))
            return ExplorationStageStatus.Unknown;
        if (CanRepeat(state, scheme, stage) || IsBattleAvailable(state, scheme, stage) || CanAttempt(state, scheme, stage))
            return ExplorationStageStatus.Available;
        return IsStageCompleted(state, scheme, stage) ? ExplorationStageStatus.Completed : ExplorationStageStatus.Locked;
    }

    public static List<ExplorationStageDefinition> VisibleStages(GameState state, ExplorationSchemeDefinition scheme)
    {
        List<ExplorationStageDefinition> result = new List<ExplorationStageDefinition>();
        if (scheme == null)
            return result;
        foreach (ExplorationStageDefinition stage in scheme.Stages)
        {
            if (MapStage(state, scheme, stage).Id == stage.Id && IsStageVisible(state, scheme, stage))
                result.Add(stage);
        }
        return result;
    }

    // ------------------------------------------------------------------
    // Тексты точки
    // ------------------------------------------------------------------

    public const string UnknownTitle = "Неизвестное место";
    public const string UnknownText = "Отсюда не разглядеть, что там. Чтобы узнать, нужно подойти и осмотреться.";

    public static string StageTitle(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (IsEntry(scheme, stage))
            return string.IsNullOrWhiteSpace(scheme.EntryTitle) ? "Вход" : scheme.EntryTitle;
        if (!IsExplored(state, scheme, stage))
            return UnknownTitle;
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        return row != null && !string.IsNullOrWhiteSpace(row.Title) ? row.Title : UnknownTitle;
    }

    public static string StageDescription(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (IsEntry(scheme, stage))
            return scheme.EntryDescription;
        if (!IsExplored(state, scheme, stage))
            return UnknownText;
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (row?.AllowBattleBypass == true && IsBattle(row) && IsStageCompleted(state, scheme, stage))
            return string.Empty;
        return row?.Description ?? string.Empty;
    }

    public static string ActionLabel(ExplorationSituationDefinition row)
    {
        if (row == null)
            return "Исследовать";
        if (!string.IsNullOrWhiteSpace(row.ActionLabel))
            return row.ActionLabel;
        return IsBattle(row) ? "Вступить в бой" : "Осмотреться";
    }

    // Записанный итог точки, иначе — по состоянию мира (прежние партии).
    public static string StageResultText(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationRecordData record = FindRecord(state, scheme, stage?.Id);
        if (record != null && !string.IsNullOrWhiteSpace(record.ResultText))
            return record.ResultText;
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (row == null || !IsStageCompleted(state, scheme, stage))
            return string.Empty;
        if (IsBattle(row))
            return row.VictoryText;
        string text = PickVariant(state, EffectKey(state, scheme, row, stage), row)?.Text;
        return string.IsNullOrWhiteSpace(text) ? row.ResultText : text;
    }

    // Выбор итога точки. null — основной итог («Итог» + «Последствие»).
    // 1) Вариант с условием, чьё условие выполнено (первый по порядку),
    //    заменяет итог. 2) Иначе — розыгрыш по весам между основным итогом
    //    (если в нём что-то есть) и вариантами без условия; бросок по seed
    //    партии и ключу точки — загрузка не перебрасывает.
    public static ExplorationTextVariant PickVariant(GameState state, string key, ExplorationSituationDefinition row)
    {
        if (row?.ResultVariants == null)
            return null;
        List<ExplorationTextVariant> pool = new List<ExplorationTextVariant>();
        foreach (ExplorationTextVariant variant in row.ResultVariants)
        {
            if (variant == null || (string.IsNullOrWhiteSpace(variant.Text) && !variant.OwnEffect))
                continue;
            if (HasCondition(variant))
            {
                if (Check(state, variant.When))
                    return variant;
                continue;
            }
            pool.Add(variant);
        }
        int mainWeight = row.HasMainResult ? Math.Max(1, row.ResultWeight) : 0;
        int total = mainWeight;
        foreach (ExplorationTextVariant variant in pool)
            total += Math.Max(1, variant.Weight);
        if (pool.Count == 0 || total <= 0)
            return null;
        int roll = (int)(SettlementService.StableHash((state?.WorldSeed ?? 0) + ":variant:" + key) % (uint)total);
        if (roll < mainWeight)
            return null;
        roll -= mainWeight;
        foreach (ExplorationTextVariant variant in pool)
        {
            roll -= Math.Max(1, variant.Weight);
            if (roll < 0)
                return variant;
        }
        return pool[pool.Count - 1];
    }

    public static bool HasCondition(ExplorationTextVariant variant) =>
        variant?.When?.Conditions != null && variant.When.Conditions.Count > 0;

    // Игрок уже действовал здесь (для строки «что сделал игрок»).
    public static bool HasActed(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationRecordData record = FindRecord(state, scheme, stage?.Id);
        return (record != null && record.Count > 0) || IsStageCompleted(state, scheme, stage);
    }

    // Полоса «Исследовано»: доля пройденных точек этой партии.
    public static float Progress(GameState state, ExplorationSchemeDefinition scheme)
    {
        if (scheme == null)
            return 0f;
        int total = 0;
        int done = 0;
        foreach (ExplorationStageDefinition stage in scheme.Stages)
        {
            ExplorationSituationDefinition row = RowAt(state, scheme, stage);
            if (row == null || !row.CountsForProgress)
                continue;
            total++;
            if (IsStageCompleted(state, scheme, stage))
                done++;
        }
        return total == 0 ? 0f : done / (float)total;
    }

    public static bool IsFullyExplored(GameState state, ExplorationSchemeDefinition scheme) => Progress(state, scheme) >= 0.999f;

    // ------------------------------------------------------------------
    // «Исследовать»
    // ------------------------------------------------------------------

    public static int Minutes(ExplorationSchemeDefinition scheme, ExplorationSituationDefinition row) =>
        row != null && row.Minutes >= 0 ? row.Minutes : Math.Max(0, scheme?.DefaultActionMinutes ?? 0);

    // Цена кнопки до решения: «?» — цена вида (строку игрок ещё не знает),
    // исследованная — цена строки.
    public static int DisplayedMinutes(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (IsBattle(row))
            return IsExplored(state, scheme, stage) ? Math.Max(0, row.Minutes) : Math.Max(0, scheme.DefaultActionMinutes);
        // «Исследовать» стоит цену вида; действие после него — своя цена
        // строки (по умолчанию без времени), повтор (крепь) — полная цена.
        if (!IsExplored(state, scheme, stage))
            return Math.Max(0, scheme.DefaultActionMinutes);
        if (IsStageCompleted(state, scheme, stage))
            return Minutes(scheme, row);
        return Math.Max(0, row?.Minutes ?? 0);
    }

    // Исследовать «?» или повторить действие (крепь). Осмотр: сцена или итог
    // сразу (CompletePending). Схватка: точка открывается с предупреждением.
    public static bool Explore(GameState state, string stageId, out ExplorationActionPlan plan, out string reason)
    {
        plan = null;
        reason = string.Empty;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (row == null || !IsStageVisible(state, scheme, stage))
        {
            reason = "Здесь нечего исследовать.";
            return false;
        }
        if (HasPending(state) || RequiredBattleAfterFailedCheck(state) != null)
        {
            reason = "Сначала закончите начатое.";
            return false;
        }
        if (IsExplored(state, scheme, stage))
        {
            reason = "Точка уже открыта — выберите действие.";
            return false;
        }
        // «Исследовать» только открывает точку: описание и выбор. Действие
        // (осмотр, сцена, проверка, бой) — следующей кнопкой, по решению игрока.
        ExplorationRecordData record = Record(state, scheme, stage.Id);
        state.LocalExploration.TextSelectedStageId = stage.Id;
        record.Explored = true;
        plan = new ExplorationActionPlan { StageId = stage.Id, Situation = row, Minutes = Math.Max(0, scheme.DefaultActionMinutes), RevealOnly = true };
        return true;
    }

    // Точка открыта, решение ещё не принято (действие или «Пойти дальше»).
    public static bool CanAttempt(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        return row != null && !IsBattle(row) && IsExplored(state, scheme, stage) && !IsStageCompleted(state, scheme, stage);
    }

    public static string ActionBlockedReason(GameState state, ExplorationSituationDefinition row)
    {
        if (row == null || state == null)
            return string.Empty;
        if (!string.IsNullOrEmpty(row.RequiredItemId) && ItemService.FindReachable(state, row.RequiredItemId) == null)
        {
            string itemName = ItemCatalog.Current.Find(row.RequiredItemId)?.Name ?? row.RequiredItemId;
            return "В походе нужно снаряжение: " + itemName + ".";
        }
        if (row.DawnOnly && DayNightCycle.GetPhase(ContinuousSimulationSystem.GetClock(state).HourOfDay) != DayPhase.Dawn)
            return "Вернитесь на рассвете.";
        return string.Empty;
    }

    // Первый шаг «Осмотреть» ещё не сделан.
    public static bool CanInspect(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        return row != null && !string.IsNullOrWhiteSpace(row.InspectLabel) && CanAttempt(state, scheme, stage) &&
               !(FindRecord(state, scheme, stage.Id)?.Inspected ?? false);
    }

    // «Осмотреть»: только текст осмотра, без времени и последствий.
    public static bool Inspect(GameState state, string stageId)
    {
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        if (!CanInspect(state, scheme, stage) || HasPending(state) || RequiredBattleAfterFailedCheck(state) != null)
            return false;
        Record(state, scheme, stage.Id).Inspected = true;
        return true;
    }

    // Шанс успеха до решения (та же формула, что у проверок в диалогах).
    public static double CheckChance(GameState state, ExplorationSchemeDefinition scheme, ExplorationSituationDefinition row)
    {
        if (!UsesCheck(row) || state == null)
            return 0.0;
        if (state.Narrative == null)
            state.Narrative = new NarrativeStateData();
        return NarrativeCheckResolver.GetActiveSuccessProbability(CheckSpec(state, scheme, row), Context(state));
    }

    // «Попробовать»: проверка и итог — CompletePending.
    // Действие точки по выбору игрока: сцена (DialogueId) или сразу итог
    // (CompletePending, с проверкой героя, если она задана). Также повтор (крепь).
    public static bool Attempt(GameState state, string stageId, out ExplorationActionPlan plan, out string reason)
    {
        plan = null;
        reason = string.Empty;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        if (!(CanAttempt(state, scheme, stage) || CanRepeat(state, scheme, stage)) || HasPending(state) ||
            CanInspect(state, scheme, stage) || RequiredBattleAfterFailedCheck(state) != null)
        {
            reason = "Сейчас не получится.";
            return false;
        }
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        reason = ActionBlockedReason(state, row);
        if (!string.IsNullOrEmpty(reason))
            return false;
        int minutes = DisplayedMinutes(state, scheme, stage);
        state.LocalExploration.TextSelectedStageId = stage.Id;
        state.LocalExploration.TextPendingStageId = stage.Id;
        state.LocalExploration.TextPendingActionId = row.Id;
        plan = new ExplorationActionPlan { StageId = stage.Id, Situation = row, DialogueId = row.DialogueId ?? string.Empty, Minutes = minutes };
        return true;
    }

    // Отказ или обход сохраняет точку для возвращения. У обхода схватки
    // может быть своя цена, но он не меняет состав и состояние противников.
    public static ExplorationOutcome Skip(GameState state, string stageId)
    {
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        bool bypass = CanBypassBattle(state, scheme, stage);
        if ((!bypass && !CanAttempt(state, scheme, stage)) || HasPending(state) || RequiredBattleAfterFailedCheck(state) != null)
            return null;
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        ExplorationRecordData record = Record(state, scheme, stage.Id);
        record.Skipped = true;
        record.Count++;
        record.ResultText = string.IsNullOrWhiteSpace(row.SkipText) ? "Вы не стали задерживаться и пошли дальше." : row.SkipText;
        return new ExplorationOutcome
        {
            StageId = stage.Id, SituationId = row.Id, ResultText = record.ResultText,
            Minutes = bypass ? Math.Max(0, row.BattleBypassMinutes) : 0
        };
    }

    public static void CancelPending(GameState state)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        if (data == null)
            return;
        data.TextPendingStageId = string.Empty;
        data.TextPendingActionId = string.Empty;
    }

    // Сцена закончилась: если это сцена начатого осмотра — итог.
    public static ExplorationOutcome OnDialogueCompleted(GameState state, string dialogueId)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        if (!IsActive(state) || string.IsNullOrEmpty(data.TextPendingStageId))
            return null;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationSituationDefinition row = RowAt(state, scheme, scheme?.FindStage(data.TextPendingStageId));
        if (row == null || row.DialogueId != dialogueId)
            return null;
        ExplorationOutcome outcome = CompletePending(state);
        if (outcome?.StageCompletedNow == true)
        {
            PrepareFollowUpBattle(state, scheme, row.DialogueBattleId, outcome);
            if (row.AlternateDialogueBattleIds != null)
            {
                foreach (string battleId in row.AlternateDialogueBattleIds)
                {
                    if (!string.IsNullOrEmpty(outcome.ReadyBattleStageId))
                        break;
                    PrepareFollowUpBattle(state, scheme, battleId, outcome);
                }
            }
        }
        return outcome;
    }

    // Итог начатого осмотра — ровно один раз.
    public static ExplorationOutcome CompletePending(GameState state)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(data?.TextPendingStageId);
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (data != null)
        {
            data.TextPendingStageId = string.Empty;
            data.TextPendingActionId = string.Empty;
        }
        if (row == null)
            return null;

        ExplorationRecordData record = Record(state, scheme, stage.Id);
        if (row.SpendRequiredItem && !ItemService.Detach(state, ItemService.FindReachable(state, row.RequiredItemId)))
            return null;
        bool wasCompleted = record.Completed;
        ExplorationOutcome outcome = new ExplorationOutcome
        {
            StageId = stage.Id,
            SituationId = row.Id,
            Minutes = record.Completed ? Minutes(scheme, row) : Math.Max(0, row.Minutes)
        };
        bool success = ResolveCheck(state, scheme, stage, row, outcome);
        string text;
        if (success)
        {
            // Вариант итога выбирается до последствия: у него может быть своё.
            ExplorationTextVariant variant = PickVariant(state, EffectKey(state, scheme, row, stage), row);
            // Последствие: варианта (если своё) → успеха проверки (если своё) → точки.
            ExplorationSituationDefinition effective = variant != null && variant.OwnEffect ? row.WithEffectOf(variant)
                : UsesCheck(row) && row.SuccessResult != null && row.SuccessResult.OwnEffect ? row.WithEffectOf(row.SuccessResult)
                : row;
            ApplyEffect(state, scheme, stage, effective, outcome);
            text = variant?.Text;
            if (string.IsNullOrWhiteSpace(text) && variant != null && variant.OwnEffect && effective.Effect == ExplorationEffectKind.ProgressOnly)
                text = scheme.EmptyResultText;
            if (string.IsNullOrWhiteSpace(text) && UsesCheck(row))
                text = row.SuccessText;
            if (string.IsNullOrWhiteSpace(text))
                text = row.ResultText;
            if (effective.Effect == ExplorationEffectKind.RandomItem)
                text = string.IsNullOrEmpty(outcome.ItemName) ? scheme.EmptyResultText
                    : string.IsNullOrWhiteSpace(text) ? FoundText(outcome) : text.Replace("{item}", outcome.ItemName);
            if (!string.IsNullOrEmpty(text))
                text = text.Replace("{gold}", outcome.GoldFound.ToString());
        }
        else
        {
            text = string.IsNullOrWhiteSpace(row.FailureText) ? "Не вышло." : row.FailureText;
            // Своё последствие провала (одна попытка на точку — ключ общий с успехом).
            if (row.FailureResult != null && row.FailureResult.OwnEffect)
            {
                ExplorationSituationDefinition failure = row.WithEffectOf(row.FailureResult);
                ApplyEffect(state, scheme, stage, failure, outcome);
                if (failure.Effect == ExplorationEffectKind.RandomItem && !string.IsNullOrEmpty(outcome.ItemName))
                    text = text.Replace("{item}", outcome.ItemName);
                text = text.Replace("{gold}", Math.Abs(outcome.GoldFound).ToString());
            }
        }
        // Описания нет: если что-то выдано — сама находка («Находка: …»), а
        // «ничего не нашли» — только для действительно пустого исхода.
        if (string.IsNullOrWhiteSpace(text))
            text = FoundText(outcome) ?? scheme.EmptyResultText;
        outcome.ResultText = text ?? string.Empty;

        record.Explored = true;
        record.Count++;
        record.Completed = true;
        record.CompletedOnVisit = LocalExplorationService.GetOrCreate(state, PlaceKey(state, scheme)).ExplorationVisits;
        record.Skipped = false;
        record.ResultText = outcome.ResultText;
        record.CheckText = outcome.CheckText;
        record.CheckFailed = outcome.CheckFailed;
        outcome.StageCompletedNow = !wasCompleted;
        if (outcome.CheckFailed)
            PrepareFollowUpBattle(state, scheme, row.FailureBattleId, outcome);
        return outcome;
    }

    private static void PrepareFollowUpBattle(GameState state, ExplorationSchemeDefinition scheme, string rowId, ExplorationOutcome outcome)
    {
        if (string.IsNullOrEmpty(rowId))
            return;
        ExplorationStageDefinition battle = StageOfRow(state, scheme, rowId) ??
            EnsureBattleStep(state, scheme, scheme.FindStage(outcome.StageId), rowId);
        if (battle == null || ParentOf(state, scheme, battle)?.Id != outcome.StageId ||
            !IsBattle(RowAt(state, scheme, battle)) || !IsStageVisible(state, scheme, battle) ||
            IsStageCompleted(state, scheme, battle) || !HasLivingEnemies(state, scheme, battle))
            return;

        Record(state, scheme, battle.Id).Explored = true;
        outcome.ReadyBattleStageId = battle.Id;
    }

    public static bool UsesCheck(ExplorationSituationDefinition row) =>
        row != null && row.HasCheck && !IsBattle(row) && string.IsNullOrEmpty(row.DialogueId);

    // Ключ проверки — по точке: у повторов строки в месте своя попытка.
    public static NarrativeCheckSpec CheckSpec(GameState state, ExplorationSchemeDefinition scheme, ExplorationSituationDefinition row,
        ExplorationStageDefinition stage = null) =>
        new NarrativeCheckSpec
        {
            CheckId = EffectKey(state, scheme, row, stage) + ".check",
            Kind = NarrativeCheckKind.ActiveDecisive,
            Quality = row.CheckQuality,
            CompetencyId = row.CheckCompetencyId ?? string.Empty,
            Difficulty = row.CheckDifficulty
        };

    // Проверка героя той же математикой, что в диалогах (одна попытка на
    // точку: повтор, загрузка и выход её не перебрасывают). Нет проверки —
    // успех.
    private static bool ResolveCheck(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage,
        ExplorationSituationDefinition row, ExplorationOutcome outcome)
    {
        if (!UsesCheck(row) || state == null)
            return true;
        if (state.Narrative == null)
            state.Narrative = new NarrativeStateData();
        NarrativeCheckSpec spec = CheckSpec(state, scheme, row, stage);
        NarrativeCheckAttempt attempt = NarrativeCheckResolver.TryResolveActive(spec, Context(state), state.WorldSeed);
        NarrativeCheckResult result = attempt?.Result;
        if (result == null)
            return true;
        outcome.CheckText = CheckLine(row, result);
        outcome.CheckPresentation = NarrativeCheckPresentationBuilder.Build(spec, result);
        outcome.CheckFailed = !result.Success;
        return result.Success;
    }

    public static string CheckName(ExplorationSituationDefinition row)
    {
        string name = NarrativeQualityLabels.GetLabel(row.CheckQuality);
        if (!string.IsNullOrEmpty(row.CheckCompetencyId))
            name += " + " + NarrativeCompetencyLabels.GetLabel(row.CheckCompetencyId);
        return name;
    }

    public static string CheckLine(ExplorationSituationDefinition row, NarrativeCheckResult result) =>
        "Проверка: " + CheckName(row) + " — " + DiceText(result) + ", итог " + result.Total +
        " против " + result.Difficulty + ": " + (result.Success ? "успех" : "провал") + ".";

    // D12 (канон v1.77 §27.12.4): один кубик или пара с выбранным.
    private static string DiceText(NarrativeCheckResult result) =>
        result.HasSecondDie
            ? "на D12 " + result.DieOne + " и " + result.DieTwo + ", взят " + result.KeptDie
            : "на D12 " + result.DieOne;

    public static string EffectKey(GameState state, ExplorationSchemeDefinition scheme, ExplorationSituationDefinition row) =>
        RecordKeyPrefix + PlaceKey(state, scheme) + "." + row.Id;

    // Ключ конкретной точки: первая копия строки в месте — прежний ключ
    // (старые сохранения), повторы — со своим местом схемы (своя выдача и бросок).
    public static string EffectKey(GameState state, ExplorationSchemeDefinition scheme, ExplorationSituationDefinition row, ExplorationStageDefinition stage)
    {
        string key = EffectKey(state, scheme, row);
        if (stage == null)
            return key;
        ExplorationStageDefinition first = StageOfRow(state, scheme, row.Id);
        return first == null || first.Id == stage.Id ? key : key + "@" + stage.Id;
    }

    private static void ApplyEffect(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage,
        ExplorationSituationDefinition row, ExplorationOutcome outcome)
    {
        if (row == null || state == null)
            return;
        string key = EffectKey(state, scheme, row, stage);
        NarrativeEvaluationContext context = Context(state);
        context.SceneId = key;
        switch (row.Effect)
        {
            case ExplorationEffectKind.Money:
                outcome.GoldFound = GrantMoney(state, key, row, context, outcome);
                break;
            case ExplorationEffectKind.Item:
            {
                ItemDefinition definition = ItemCatalog.Find(row.EffectParam);
                string name = definition != null ? definition.Name : row.EffectParam;
                List<string> found = new List<string>();
                int count = RolledItemCount(state, key, row);
                for (int i = 0; i < count; i++)
                {
                    string grant = ItemGrantKey(key, i);
                    ItemInstanceData granted = ItemService.GrantOnce(state, grant,
                        row.EffectParam, state.GetSelectedCommander()?.Id);
                    if (granted != null)
                    {
                        found.Add(name);
                        outcome.Reward.AddItem(grant, granted);
                    }
                }
                if (found.Count > 0)
                {
                    outcome.ItemName = FoundList(found);
                    AddRewardReport(outcome, FoundPrefix + FoundList(found) + ".");
                }
                break;
            }
            case ExplorationEffectKind.RandomItem:
                GrantPoolItems(state, scheme, key, row, outcome);
                break;
            case ExplorationEffectKind.Knowledge:
                new NarrativeEffect { EffectExecutionId = key, Type = NarrativeEffectType.AddKnowledge, StringParam = row.EffectParam }.Apply(context);
                break;
            case ExplorationEffectKind.Flag:
                new NarrativeEffect { EffectExecutionId = key, Type = NarrativeEffectType.SetFlag, StringParam = row.EffectParam }.Apply(context);
                break;
            case ExplorationEffectKind.PlaceFlag:
                new NarrativeEffect { EffectExecutionId = key, Type = NarrativeEffectType.SetExplorationFlag, StringParam = row.EffectParam }.Apply(context);
                break;
            case ExplorationEffectKind.RevealStage:
            {
                ExplorationStageDefinition revealed = StageOfRow(state, scheme, row.EffectParam);
                if (revealed != null)
                {
                    ExplorationRecordData record = Record(state, scheme, revealed.Id);
                    if (!record.Revealed)
                    {
                        record.Revealed = true;
                        outcome.Reports.Add("Открылась новая точка.");
                    }
                }
                break;
            }
            case ExplorationEffectKind.Chronicle:
                Chronicle.Record(state, key, string.IsNullOrWhiteSpace(row.Title) ? scheme.DisplayName : row.Title,
                    row.ResultText, PlaceIdFor(state, scheme));
                break;
        }
    }

    // Деньги точки (с разбросом), однократно по ключу; возвращает полученное.
    private static int GrantMoney(GameState state, string key, ExplorationSituationDefinition row,
        NarrativeEvaluationContext context, ExplorationOutcome outcome)
    {
        int before = state.ArmyGold;
        new NarrativeEffect { EffectExecutionId = key, Type = NarrativeEffectType.ChangeArmyGold, IntParam = RolledAmount(state, key, row) }
            .Apply(context, outcome.Reward);
        int gained = state.ArmyGold - before;
        if (gained > 0)
            AddRewardReport(outcome, CurrencyLine(gained));
        else if (gained < 0)
            outcome.Reports.Add(CurrencyLine(gained));
        return gained != 0 ? gained : RolledAmount(state, key, row);
    }

    // Вещи пула (EffectParam — пул; пусто — пул строки или первый пул вида).
    // Каждая штука — свой выбор: могут выпасть разные вещи.
    private static void GrantPoolItems(GameState state, ExplorationSchemeDefinition scheme, string key,
        ExplorationSituationDefinition row, ExplorationOutcome outcome)
    {
        string poolId = !string.IsNullOrEmpty(row.EffectParam) ? row.EffectParam
            : !string.IsNullOrEmpty(row.LocationId) ? row.LocationId
            : scheme.SharedPoolIds != null && scheme.SharedPoolIds.Count > 0 ? scheme.SharedPoolIds[0] : string.Empty;
        List<string> picked = new List<string>();
        List<string> found = new List<string>();
        int count = RolledItemCount(state, key, row);
        for (int i = 0; i < count; i++)
        {
            string grant = ItemGrantKey(key, i);
            ItemDefinition definition = PickPoolItem(state, poolId, grant);
            if (definition == null)
                continue;
            picked.Add(definition.Name);
            ItemInstanceData granted = ItemService.GrantOnce(state, grant, definition.Id, state.GetSelectedCommander()?.Id);
            if (granted != null)
            {
                found.Add(definition.Name);
                outcome.Reward.AddItem(grant, granted);
            }
        }
        if (picked.Count == 0)
            return;
        outcome.ItemName = FoundList(picked);
        if (found.Count > 0)
            AddRewardReport(outcome, FoundPrefix + FoundList(found) + ".");
    }

    private static void AddRewardReport(ExplorationOutcome outcome, string line)
    {
        outcome.Reports.Add(line);
        outcome.RewardReports.Add(line);
    }

    public const string FoundPrefix = "Находка: ";

    // Запасной текст итога без описания: сама находка («Находка: Топор, 3
    // зол.»), а её строки донесения убираются — надпись одна. Ничего не
    // выдано — null (тогда — пустой текст вида).
    private static string FoundText(ExplorationOutcome outcome)
    {
        outcome.Reports.RemoveAll(line => line.StartsWith(FoundPrefix) || (outcome.GoldFound != 0 && line == CurrencyLine(outcome.GoldFound)));
        List<string> parts = new List<string>();
        if (!string.IsNullOrEmpty(outcome.ItemName))
            parts.Add(outcome.ItemName);
        if (outcome.GoldFound > 0)
            parts.Add(outcome.GoldFound + " " + CurrencyShort);
        if (parts.Count > 0)
        {
            outcome.GeneratedFindText = FoundPrefix + string.Join(", ", parts) + ".";
            return outcome.GeneratedFindText;
        }
        if (outcome.GoldFound < 0)
            return "Потеряли " + (-outcome.GoldFound) + " " + CurrencyShort + ".";
        return null;
    }

    // Первая штука — прежний ключ выдачи (старые сохранения не получат вещь
    // повторно), следующие — с номером.
    public static string ItemGrantKey(string key, int index) => index == 0 ? key : key + "#" + (index + 1);

    // Сумма денег точки с разбросом: бросок по seed партии и ключу точки —
    // загрузка и повтор не перебрасывают.
    public static int RolledAmount(GameState state, string key, ExplorationSituationDefinition row)
    {
        if (row == null)
            return 0;
        if (!row.HasAmountSpread)
            return row.Amount;
        double t = Roll01(state, key + ":gold");
        double factor = row.FactorMin + (row.FactorMax - row.FactorMin) * t;
        return (int)Math.Round(row.Amount * factor, MidpointRounding.AwayFromZero);
    }

    public static int RolledItemCount(GameState state, string key, ExplorationSituationDefinition row)
    {
        if (row == null)
            return 0;
        int span = row.CountMax - row.CountMin;
        if (span <= 0)
            return row.CountMin;
        return row.CountMin + (int)(SettlementService.StableHash((state?.WorldSeed ?? 0) + ":count:" + key) % (uint)(span + 1));
    }

    private static double Roll01(GameState state, string salt) =>
        SettlementService.StableHash((state?.WorldSeed ?? 0) + ":" + salt) % 10001u / 10000.0;

    // «Кайло, Верёвка ×2» — одинаковые вещи сводятся в одну запись с числом.
    public static string FoundList(List<string> names)
    {
        List<string> order = new List<string>();
        Dictionary<string, int> counts = new Dictionary<string, int>();
        foreach (string name in names)
        {
            if (!counts.ContainsKey(name))
            {
                counts[name] = 0;
                order.Add(name);
            }
            counts[name]++;
        }
        List<string> parts = new List<string>();
        foreach (string name in order)
            parts.Add(counts[name] > 1 ? name + " ×" + counts[name] : name);
        return string.Join(", ", parts);
    }

    // Случайная вещь пула: отмеченные в Базе предметов, по seed партии и месту.
    public static ItemDefinition PickPoolItem(GameState state, string poolId, string salt)
    {
        if (string.IsNullOrEmpty(poolId))
            return null;
        List<ItemDefinition> candidates = new List<ItemDefinition>();
        foreach (ItemDefinition item in ItemCatalog.All)
        {
            if (item == null || item.IsStory || item.IsSupplyResource || item.ExplorationPools == null ||
                Array.IndexOf(item.ExplorationPools, poolId) < 0)
                continue;
            candidates.Add(item);
        }
        if (candidates.Count == 0)
            return null;
        candidates.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        uint hash = SettlementService.StableHash((state?.WorldSeed ?? 0) + ":item:" + salt);
        return candidates[(int)(hash % (uint)candidates.Count)];
    }

    // Валюта — как в интерфейсе партии («Золото: N», «+N зол.»).
    public const string CurrencyShort = "серебра";

    public static string CurrencyLine(int amount) => (amount > 0 ? "+" : string.Empty) + amount + " " + CurrencyShort;

    // ------------------------------------------------------------------
    // Схватка
    // ------------------------------------------------------------------

    // 03.12.2026: схватка задана строкой точки — противники, поле и тексты;
    // «Базы локаций» и её столкновений исследование больше не использует.

    // Противники точки: при первом обращении заводятся по строке (число —
    // устойчиво случайное от мира партии, места и точки).
    public static List<ExplorationEnemyState> EnsureEnemies(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (!IsBattle(row))
            return new List<ExplorationEnemyState>();
        ExplorationRecordData record = Record(state, scheme, stage.Id);
        record.Enemies ??= new List<ExplorationEnemyState>();
        if (record.EnemiesCreated)
            return record.Enemies;
        record.EnemiesCreated = true;
        string key = PlaceKey(state, scheme) + "|" + stage.Id;
        int index = 0;
        foreach (ExplorationEnemyEntry entry in row.Enemies ?? new List<ExplorationEnemyEntry>())
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.UnitTypeId))
                continue;
            int min = Math.Max(1, entry.CountMin), max = Math.Max(min, entry.CountMax);
            int count = min + (int)(SettlementService.StableHash((state?.WorldSeed ?? 0) + ":enemies:" + key + ":" + index) % (uint)(max - min + 1));
            for (int i = 0; i < count && record.Enemies.Count < MaxBattleEnemies; i++)
                record.Enemies.Add(new ExplorationEnemyState
                {
                    InstanceId = "explore." + stage.Id + "." + record.Enemies.Count,
                    UnitTypeId = entry.UnitTypeId.Trim(),
                    Level = Math.Max(1, entry.Level)
                });
            index++;
        }
        return record.Enemies;
    }

    // Не больше, чем вмещает бой (SandboxRoster.MaxEnemies).
    public const int MaxBattleEnemies = 8;

    public static bool HasLivingEnemies(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        ExplorationRecordData record = FindRecord(state, scheme, stage?.Id);
        if (record == null || !record.EnemiesCreated)
        {
            ExplorationSituationDefinition row = RowAt(state, scheme, stage);
            return row?.Enemies != null && row.Enemies.Exists(entry => entry != null && !string.IsNullOrWhiteSpace(entry.UnitTypeId));
        }
        return record.Enemies != null && record.Enemies.Exists(enemy => !enemy.Defeated);
    }

    // Подтверждённый вход в бой: схватка отмечается до показа боя — закрытие
    // диалога и итог боя не продвигают точку дважды.
    public static bool BeginBattle(GameState state, string stageId, out int minutes, out string reason)
    {
        minutes = 0;
        reason = string.Empty;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (!IsBattle(row))
        {
            reason = "Схватки нет.";
            return false;
        }
        ExplorationStageDefinition requiredBattle = RequiredBattleAfterFailedCheck(state);
        if (requiredBattle != null && stageId != requiredBattle.Id)
        {
            reason = "Сначала вступите в начавшуюся схватку.";
            return false;
        }
        if (HasPending(state))
        {
            reason = "Сначала закончите начатое.";
            return false;
        }
        if (!IsBattleAvailable(state, scheme, stage))
        {
            reason = "Здесь больше не с кем сражаться.";
            return false;
        }
        minutes = Math.Max(0, row.Minutes);
        state.LocalExploration.TextSelectedStageId = MapStage(state, scheme, stage).Id;
        state.LocalExploration.TextBattleStageId = stage.Id;
        state.LocalExploration.TextBattleActionId = row.Id;
        return true;
    }

    // Запрос боя схватки: генерируемая арена (тема — строка, затем вид места;
    // форма — строка, иначе случайно), seed постоянный для места и точки.
    // В бой идут присутствующие боеспособные; противники — живые точки.
    public static CampaignBattleRequest BuildBattleRequest(GameState state)
    {
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(state?.LocalExploration?.TextBattleStageId);
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        if (!IsBattle(row))
            return null;
        ExplorationRecordData record = Record(state, scheme, stage.Id);
        List<ExplorationEnemyState> enemies = EnsureEnemies(state, scheme, stage);
        string placeKey = PlaceKey(state, scheme);
        string battleId;
        do
            battleId = "explore." + placeKey + "." + stage.Id + "." + (++record.BattleAttempts);
        while (CampaignBattleBridge.IsApplied(state, battleId));

        CampaignBattleRequest request = CampaignBattleBridge.CreateRequestFor(
            state, battleId, PartyPresence.BattleCandidateIds(state), CampaignBattleSourceKind.Local);
        request.SourceId = row.Id;
        request.EncounterId = stage.Id;
        request.AllowRetreat = row.AllowRetreat;
        int seed = (int)(SettlementService.StableHash((state.WorldSeed) + "|arena|" + placeKey + "|" + stage.Id) & 0x7fffffffu);
        request.Seed = seed;
        request.ArenaTheme = PlaceArena.ResolveTheme(row.ArenaTheme, scheme, seed);
        request.ArenaForm = string.IsNullOrEmpty(row.ArenaForm) ? "random" : row.ArenaForm;
        request.ArenaThemeSource = !string.IsNullOrEmpty(row.ArenaTheme) ? "строка точки" : "вид места";
        foreach (ExplorationEnemyState enemy in enemies)
        {
            if (enemy.Defeated)
                continue;
            request.Enemies.Add(new CampaignBattleEnemy
            {
                UnitTypeId = enemy.UnitTypeId,
                Level = Math.Max(1, enemy.Level),
                Count = 1,
                InstanceId = enemy.InstanceId,
                CurrentHitPoints = enemy.HitPoints
            });
        }
        return request;
    }

    public static void CancelBattle(GameState state)
    {
        if (state?.LocalExploration == null)
            return;
        state.LocalExploration.TextBattleStageId = string.Empty;
        state.LocalExploration.TextBattleActionId = string.Empty;
    }

    public static ExplorationSituationDefinition PendingBattleRow(GameState state)
    {
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        return RowAt(state, scheme, scheme?.FindStage(state?.LocalExploration?.TextBattleStageId));
    }

    // Итог схватки на схему (после однократного применения боя к кампании):
    // раны и гибель противников по InstanceId; победа завершает точку.
    public static ExplorationOutcome ApplyBattleOutcome(GameState state, CampaignBattleResult result)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        if (!IsActive(state) || result == null || string.IsNullOrEmpty(data.TextBattleStageId))
            return null;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(data.TextBattleStageId);
        ExplorationSituationDefinition row = RowAt(state, scheme, stage);
        CancelBattle(state);
        if (row == null)
            return null;

        ExplorationRecordData record = Record(state, scheme, stage.Id);
        foreach (CampaignBattleEnemyRecord enemyRecord in result.Enemies ?? new List<CampaignBattleEnemyRecord>())
        {
            ExplorationEnemyState enemy = record.Enemies?.Find(item => item.InstanceId == enemyRecord?.InstanceId);
            if (enemy == null)
                continue;
            enemy.Defeated = enemyRecord.Defeated;
            enemy.HitPoints = enemyRecord.Defeated ? 0 : Math.Max(1, enemyRecord.HitPoints);
        }

        bool victory = result.Outcome == CampaignBattleOutcome.Victory;
        ExplorationOutcome outcome = new ExplorationOutcome
        {
            StageId = stage.Id,
            SituationId = row.Id,
            ResultText = victory ? row.VictoryText : row.RetreatText
        };
        record.Explored = true;
        record.Count++;
        if (!string.IsNullOrWhiteSpace(outcome.ResultText))
            record.ResultText = outcome.ResultText;
        if (victory && !record.Completed)
        {
            record.Completed = true;
            record.CompletedOnVisit = LocalExplorationService.GetOrCreate(state, PlaceKey(state, scheme)).ExplorationVisits;
            outcome.StageCompletedNow = true;
        }
        data.TextSelectedStageId = MapStage(state, scheme, stage).Id;
        return outcome;
    }
}
