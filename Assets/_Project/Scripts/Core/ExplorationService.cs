using System;
using System.Collections.Generic;

public enum ExplorationStageStatus
{
    Hidden,
    // Виден, но сейчас действовать нечем (условие, подготовка).
    Locked,
    Available,
    Completed
}

// Что получилось у действия: итог для правой панели, цена для часов и
// строки для донесений. Минуты применяет UI обычным ходом часов.
public sealed class ExplorationOutcome
{
    public string StageId = string.Empty;
    public string ActionId = string.Empty;
    public string SituationId = string.Empty;
    public string ResultText = string.Empty;
    public int Minutes;
    public bool StageCompletedNow;
    public List<string> Reports = new List<string>();
}

// Подтверждённое действие: сцена, которую нужно проиграть, и цена.
public sealed class ExplorationActionPlan
{
    public string StageId = string.Empty;
    public string ActionId = string.Empty;
    public ExplorationSituationDefinition Situation;
    public string DialogueId = string.Empty;
    public int Minutes;
}

// Текстовое исследование места: правила без Unity. Владелец состояния —
// GameState.LocalExploration (сессия) и LocalLocationStateData места
// (ExplorationRecords); UI только показывает и передаёт команды.
//
// Однократность: ситуация выбирается и сохраняется при подтверждении,
// эффект применяется по стабильному ключу (повтор, загрузка и выход его не
// повторяют), вклад этапа — по записи этапа. Прежние партии шахты
// читаются из флагов и DoneInteractionIds/ResolvedEncounterIds.
public static class ExplorationService
{
    public const string RecordKeyPrefix = "explore.";

    // ------------------------------------------------------------------
    // Сессия
    // ------------------------------------------------------------------

    public static bool IsActive(GameState state) => !string.IsNullOrEmpty(state?.LocalExploration?.TextLocationId);

    // Отряд внутри места — текстового или с локальной картой.
    public static bool IsInsidePlace(GameState state) => IsActive(state) || LocalExplorationService.IsActive(state);

    public static ExplorationSchemeDefinition ActiveScheme(GameState state) =>
        IsActive(state) ? ExplorationCatalog.FindScheme(state.LocalExploration.TextLocationId) : null;

    public static bool CanEnter(GameState state, ExplorationSchemeDefinition scheme, out string reason, bool sandbox = false)
    {
        reason = string.Empty;
        if (state == null || scheme == null)
        {
            reason = "Места нет.";
            return false;
        }
        if (scheme.EntryStage == null)
        {
            reason = "У места нет входа.";
            return false;
        }
        if (!state.HasActiveExpedition)
        {
            reason = "Войти можно только в походе.";
            return false;
        }
        ExpeditionData expedition = state.ActiveExpedition;
        if (expedition.Phase != CommanderState.AtLocation || (!sandbox && expedition.LocationId != scheme.WorldLocationId))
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
        data.TextSelectedStageId = scheme.EntryStage.Id;
        data.TextPendingStageId = string.Empty;
        data.TextPendingActionId = string.Empty;
        data.TextBattleStageId = string.Empty;
        data.TextBattleActionId = string.Empty;
        LocalExplorationService.GetOrCreate(state, scheme.Id).Visited = true;
        return true;
    }

    public static void Exit(GameState state)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        if (data == null)
            return;
        data.TextLocationId = string.Empty;
        data.TextSelectedStageId = string.Empty;
        data.TextPendingStageId = string.Empty;
        data.TextPendingActionId = string.Empty;
        data.TextBattleStageId = string.Empty;
        data.TextBattleActionId = string.Empty;
    }

    // После загрузки или возврата: места больше нет — отряд у входа; сцена,
    // прерванная сохранением, не засчитывается (её эффекты идемпотентны,
    // действие можно повторить); незавершённый бой возвращает на схему.
    public static void NormalizeAfterLoad(GameState state, bool sandbox = false)
    {
        if (!IsActive(state))
            return;
        LocalExplorationStateData data = state.LocalExploration;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        bool atEntrance = scheme != null && state.HasActiveExpedition &&
                          state.ActiveExpedition.Phase == CommanderState.AtLocation &&
                          (sandbox || scheme.SandboxOnly || state.ActiveExpedition.LocationId == scheme.WorldLocationId);
        if (scheme == null || !atEntrance)
        {
            string name = scheme != null ? scheme.DisplayName : "исследуемое место";
            Exit(state);
            data.PendingNotice = "Место «" + name + "» сейчас недоступно — отряд снаружи, у входа.";
            return;
        }
        data.TextPendingStageId = string.Empty;
        data.TextPendingActionId = string.Empty;
        if (!string.IsNullOrEmpty(data.TextBattleStageId) && LocalExplorationService.IsActive(state))
            LocalExplorationService.Exit(state);
        data.TextBattleStageId = string.Empty;
        data.TextBattleActionId = string.Empty;
        if (scheme.FindStage(data.TextSelectedStageId) == null || !IsStageVisible(state, scheme, scheme.FindStage(data.TextSelectedStageId)))
            data.TextSelectedStageId = scheme.EntryStage.Id;
    }

    public static bool Select(GameState state, string stageId)
    {
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        if (stage == null || !IsStageVisible(state, scheme, stage) || HasPending(state))
            return false;
        state.LocalExploration.TextSelectedStageId = stage.Id;
        return true;
    }

    public static bool HasPending(GameState state)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        return data != null && (!string.IsNullOrEmpty(data.TextPendingActionId) || !string.IsNullOrEmpty(data.TextBattleActionId));
    }

    // ------------------------------------------------------------------
    // Этапы
    // ------------------------------------------------------------------

    public static NarrativeEvaluationContext Context(GameState state) => SettlementService.Context(state);

    private static bool HasConditions(NarrativeConditionGroup group) => group?.Conditions != null && group.Conditions.Count > 0;

    private static bool Check(GameState state, NarrativeConditionGroup group) =>
        !HasConditions(group) || (state != null && group.Evaluate(Context(state)));

    public static ExplorationRecordData FindRecord(GameState state, string locationId, string stageId, string actionId = "")
    {
        LocalLocationStateData location = LocalExplorationService.Find(state, locationId);
        return location?.ExplorationRecords?.Find(record => record != null && record.StageId == stageId &&
                                                            record.ActionId == (actionId ?? string.Empty));
    }

    private static ExplorationRecordData Record(GameState state, string locationId, string stageId, string actionId = "")
    {
        ExplorationRecordData record = FindRecord(state, locationId, stageId, actionId);
        if (record != null)
            return record;
        LocalLocationStateData location = LocalExplorationService.GetOrCreate(state, locationId);
        if (location.ExplorationRecords == null)
            location.ExplorationRecords = new List<ExplorationRecordData>();
        record = new ExplorationRecordData { StageId = stageId ?? string.Empty, ActionId = actionId ?? string.Empty };
        location.ExplorationRecords.Add(record);
        return record;
    }

    public static bool IsEntry(ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage) =>
        scheme != null && stage != null && scheme.EntryStage == stage;

    public static bool IsStageVisible(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (scheme == null || stage == null)
            return false;
        if (!stage.HiddenAtStart || IsEntry(scheme, stage))
            return true;
        ExplorationRecordData record = FindRecord(state, scheme.Id, stage.Id);
        if (record != null && (record.Revealed || record.Completed))
            return true;
        return HasConditions(stage.RevealWhen) && Check(state, stage.RevealWhen);
    }

    public static bool IsStageCompleted(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (scheme == null || stage == null)
            return false;
        ExplorationRecordData record = FindRecord(state, scheme.Id, stage.Id);
        if (record != null && record.Completed)
            return true;
        return HasConditions(stage.CompletedWhen) && Check(state, stage.CompletedWhen);
    }

    public static ExplorationStageStatus StageStatus(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (!IsStageVisible(state, scheme, stage))
            return ExplorationStageStatus.Hidden;
        if (IsEntry(scheme, stage))
            return ExplorationStageStatus.Available;
        if (IsStageCompleted(state, scheme, stage))
            return ExplorationStageStatus.Completed;
        return VisibleActions(state, scheme, stage).Exists(action => IsActionAvailable(state, scheme, stage, action, out _))
            ? ExplorationStageStatus.Available
            : ExplorationStageStatus.Locked;
    }

    // Видимые этапы и связи между ними (линия к скрытой точке появляется с ней).
    public static List<ExplorationStageDefinition> VisibleStages(GameState state, ExplorationSchemeDefinition scheme)
    {
        List<ExplorationStageDefinition> result = new List<ExplorationStageDefinition>();
        if (scheme == null)
            return result;
        foreach (ExplorationStageDefinition stage in scheme.Stages)
        {
            if (stage != null && IsStageVisible(state, scheme, stage))
                result.Add(stage);
        }
        return result;
    }

    // Итог этапа для правой панели: записанный, иначе — по состоянию мира.
    public static string StageResultText(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        if (scheme == null || stage == null)
            return string.Empty;
        List<string> lines = new List<string>();
        foreach (ExplorationActionDefinition action in stage.Actions)
        {
            ExplorationRecordData record = action != null ? FindRecord(state, scheme.Id, stage.Id, action.Id) : null;
            if (record != null && !string.IsNullOrWhiteSpace(record.ResultText) && !lines.Contains(record.ResultText))
                lines.Add(record.ResultText);
        }
        if (lines.Count == 0 && IsStageCompleted(state, scheme, stage))
        {
            string text = FirstVariant(state, stage.CompletedTexts);
            if (!string.IsNullOrWhiteSpace(text))
                lines.Add(text);
        }
        return string.Join("\n\n", lines);
    }

    private static string FirstVariant(GameState state, List<ExplorationTextVariant> variants)
    {
        if (variants == null)
            return string.Empty;
        foreach (ExplorationTextVariant variant in variants)
        {
            if (variant != null && !string.IsNullOrWhiteSpace(variant.Text) && Check(state, variant.When))
                return variant.Text;
        }
        return string.Empty;
    }

    // Полоса «Исследовано»: доля завершённых учитываемых этапов (скрытые
    // учитываются в объёме, но их число интерфейс не показывает).
    public static float Progress(GameState state, ExplorationSchemeDefinition scheme)
    {
        if (scheme == null)
            return 0f;
        int total = 0;
        int done = 0;
        foreach (ExplorationStageDefinition stage in scheme.Stages)
        {
            if (stage == null || !stage.CountsForProgress || IsEntry(scheme, stage))
                continue;
            total++;
            if (IsStageCompleted(state, scheme, stage))
                done++;
        }
        return total == 0 ? 0f : done / (float)total;
    }

    public static bool IsFullyExplored(GameState state, ExplorationSchemeDefinition scheme) => Progress(state, scheme) >= 0.999f;

    // ------------------------------------------------------------------
    // Действия
    // ------------------------------------------------------------------

    public static List<ExplorationActionDefinition> VisibleActions(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        List<ExplorationActionDefinition> result = new List<ExplorationActionDefinition>();
        if (stage == null)
            return result;
        foreach (ExplorationActionDefinition action in stage.Actions)
        {
            if (action != null && Check(state, action.AvailableWhen))
                result.Add(action);
        }
        return result;
    }

    public static bool IsActionDone(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage, ExplorationActionDefinition action)
    {
        if (scheme == null || stage == null || action == null)
            return false;
        if (!string.IsNullOrEmpty(action.RepeatUntilFlag))
            return state?.Narrative != null && state.Narrative.HasFlag(action.RepeatUntilFlag);
        ExplorationRecordData record = FindRecord(state, scheme.Id, stage.Id, action.Id);
        if (record != null && record.Completed)
            return true;
        if (!string.IsNullOrEmpty(action.LegacyInteractionId))
        {
            LocalLocationStateData location = LocalExplorationService.Find(state, LegacyLocationId(scheme));
            if (location != null && location.DoneInteractionIds.Contains(action.LegacyInteractionId))
                return true;
        }
        // Прежняя партия: этап уже засчитан по состоянию мира — однократное
        // действие, которое его засчитывает, не повторяется.
        if (action.CompletesStage && action.Kind == ExplorationActionKind.Situation && IsStageCompleted(state, scheme, stage))
            return true;
        return false;
    }

    private static string LegacyLocationId(ExplorationSchemeDefinition scheme) =>
        string.IsNullOrEmpty(scheme.LocalLocationId) ? scheme.Id : scheme.LocalLocationId;

    public static bool IsActionAvailable(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage,
        ExplorationActionDefinition action, out string reason)
    {
        reason = string.Empty;
        if (action == null || !Check(state, action.AvailableWhen))
        {
            reason = "Сейчас недоступно.";
            return false;
        }
        if (action.Kind == ExplorationActionKind.Battle)
        {
            if (!IsEncounterActive(state, scheme, action, out LocalLocationDefinition _, out LocalEncounterDefinition _))
            {
                reason = "Здесь больше не с кем сражаться.";
                return false;
            }
            return true;
        }
        if (IsActionDone(state, scheme, stage, action))
        {
            reason = "Уже сделано.";
            return false;
        }
        return true;
    }

    public static bool IsEncounterActive(GameState state, ExplorationSchemeDefinition scheme, ExplorationActionDefinition action,
        out LocalLocationDefinition location, out LocalEncounterDefinition encounter)
    {
        location = scheme != null ? LocalLocationCatalog.Find(scheme.LocalLocationId) : null;
        encounter = location?.FindEncounter(action?.EncounterId);
        if (location == null || encounter == null)
            return false;
        LocalExplorationService.EnsureEnemies(state, location);
        return LocalExplorationService.IsEncounterActive(state, location, encounter);
    }

    // Показанная цена = проведённая: действие → ситуация → место.
    public static int ActionMinutes(ExplorationSchemeDefinition scheme, ExplorationActionDefinition action, ExplorationSituationDefinition situation)
    {
        if (action != null && action.Minutes >= 0)
            return action.Minutes;
        if (situation != null && situation.Minutes >= 0)
            return situation.Minutes;
        return Math.Max(0, scheme?.DefaultActionMinutes ?? 0);
    }

    // Цена до подтверждения: у пула ещё нет выбранной строки — цена действия
    // или места (строки пула с собственной ценой валидатор не допускает).
    public static int DisplayedMinutes(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage, ExplorationActionDefinition action)
    {
        ExplorationSituationDefinition situation = action != null && !string.IsNullOrEmpty(action.SituationId)
            ? ExplorationCatalog.FindSituation(action.SituationId)
            : null;
        return ActionMinutes(scheme, action, situation);
    }

    // ------------------------------------------------------------------
    // Выбор ситуации
    // ------------------------------------------------------------------

    public static List<ExplorationSituationDefinition> PoolCandidates(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage)
    {
        List<ExplorationSituationDefinition> local = new List<ExplorationSituationDefinition>();
        List<ExplorationSituationDefinition> shared = new List<ExplorationSituationDefinition>();
        if (scheme == null || stage == null)
            return local;
        foreach (ExplorationSituationDefinition situation in ExplorationCatalog.SituationsFor(scheme.Id, true))
        {
            if (situation == null || !situation.Enabled || situation.Mode != ExplorationSituationMode.Pool || situation.Weight <= 0 ||
                !situation.AllowsStage(stage.Id) || !Check(state, situation.Conditions) || IsUsedElsewhere(state, scheme, stage, situation))
                continue;
            (situation.LocationId == scheme.Id ? local : shared).Add(situation);
        }
        // Приоритет у локальных записей; общий пул — только если своих нет.
        return local.Count > 0 ? local : shared;
    }

    private static bool IsUsedElsewhere(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage, ExplorationSituationDefinition situation)
    {
        LocalLocationStateData location = LocalExplorationService.Find(state, scheme.Id);
        if (location?.ExplorationRecords == null)
            return false;
        foreach (ExplorationRecordData record in location.ExplorationRecords)
        {
            if (record == null || record.SituationId != situation.Id || string.IsNullOrEmpty(record.ActionId))
                continue;
            if (situation.Repeat == ExplorationRepeatPolicy.OncePerLocation || record.StageId == stage.Id)
                return true;
        }
        return false;
    }

    // Детерминированно по seed партии и устойчивым ID места, этапа и
    // действия: повторное открытие, загрузка и соседние точки выбор не
    // перебрасывают (выбранный ID к тому же сохраняется сразу).
    public static ExplorationSituationDefinition PickFromPool(GameState state, ExplorationSchemeDefinition scheme,
        ExplorationStageDefinition stage, ExplorationActionDefinition action)
    {
        List<ExplorationSituationDefinition> candidates = PoolCandidates(state, scheme, stage);
        int total = 0;
        foreach (ExplorationSituationDefinition candidate in candidates)
            total += candidate.Weight;
        if (total <= 0)
            return null;
        uint hash = SettlementService.StableHash((state?.WorldSeed ?? 0) + ":" + scheme.Id + ":" + stage.Id + ":" + action.Id);
        int roll = (int)(hash % (uint)total);
        foreach (ExplorationSituationDefinition candidate in candidates)
        {
            roll -= candidate.Weight;
            if (roll < 0)
                return candidate;
        }
        return candidates[candidates.Count - 1];
    }

    // Ситуация действия: фиксированная по ссылке; пул — уже выбранная
    // (записанная) или новая. commit — сохранить выбор сразу.
    public static ExplorationSituationDefinition ResolveSituation(GameState state, ExplorationSchemeDefinition scheme,
        ExplorationStageDefinition stage, ExplorationActionDefinition action, bool commit)
    {
        if (action == null || action.Kind != ExplorationActionKind.Situation)
            return null;
        if (!string.IsNullOrEmpty(action.SituationId))
        {
            ExplorationSituationDefinition fixedSituation = ExplorationCatalog.FindSituation(action.SituationId);
            return fixedSituation != null && fixedSituation.Enabled ? fixedSituation : null;
        }
        ExplorationRecordData record = FindRecord(state, scheme.Id, stage.Id, action.Id);
        if (record != null && !string.IsNullOrEmpty(record.SituationId))
            return ExplorationCatalog.FindSituation(record.SituationId);
        ExplorationSituationDefinition picked = PickFromPool(state, scheme, stage, action);
        if (commit && picked != null)
            Record(state, scheme.Id, stage.Id, action.Id).SituationId = picked.Id;
        return picked;
    }

    // ------------------------------------------------------------------
    // Подтверждение и завершение действия
    // ------------------------------------------------------------------

    public static bool BeginAction(GameState state, string stageId, string actionId, out ExplorationActionPlan plan, out string reason)
    {
        plan = null;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        ExplorationActionDefinition action = stage?.FindAction(actionId);
        if (stage == null || action == null || !IsStageVisible(state, scheme, stage))
        {
            reason = "Действия нет.";
            return false;
        }
        if (HasPending(state))
        {
            reason = "Сначала закончите начатое.";
            return false;
        }
        if (action.Kind != ExplorationActionKind.Situation)
        {
            reason = "Это не осмотр.";
            return false;
        }
        if (!IsActionAvailable(state, scheme, stage, action, out reason))
            return false;

        ExplorationSituationDefinition situation = ResolveSituation(state, scheme, stage, action, true);
        LocalExplorationStateData data = state.LocalExploration;
        data.TextSelectedStageId = stage.Id;
        data.TextPendingStageId = stage.Id;
        data.TextPendingActionId = action.Id;
        plan = new ExplorationActionPlan
        {
            StageId = stage.Id,
            ActionId = action.Id,
            Situation = situation,
            DialogueId = situation?.DialogueId ?? string.Empty,
            Minutes = ActionMinutes(scheme, action, situation)
        };
        return true;
    }

    public static void CancelPending(GameState state)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        if (data == null)
            return;
        data.TextPendingStageId = string.Empty;
        data.TextPendingActionId = string.Empty;
    }

    // Сцена закончилась: если это сцена подтверждённого действия — итог.
    public static ExplorationOutcome OnDialogueCompleted(GameState state, string dialogueId)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        if (!IsActive(state) || string.IsNullOrEmpty(data.TextPendingActionId))
            return null;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(data.TextPendingStageId);
        ExplorationActionDefinition action = stage?.FindAction(data.TextPendingActionId);
        ExplorationSituationDefinition situation = ResolveSituation(state, scheme, stage, action, false);
        if (situation == null || situation.DialogueId != dialogueId)
            return null;
        return CompletePending(state);
    }

    // Итог подтверждённого действия — ровно один раз.
    public static ExplorationOutcome CompletePending(GameState state)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(data?.TextPendingStageId);
        ExplorationActionDefinition action = stage?.FindAction(data?.TextPendingActionId);
        CancelPending(state);
        if (action == null)
            return null;

        ExplorationSituationDefinition situation = ResolveSituation(state, scheme, stage, action, true);
        ExplorationOutcome outcome = new ExplorationOutcome
        {
            StageId = stage.Id,
            ActionId = action.Id,
            SituationId = situation?.Id ?? string.Empty,
            Minutes = ActionMinutes(scheme, action, situation)
        };

        // Вклад — по записи этапа: сцена могла уже поставить флаг прежней
        // истории, по которому этап засчитывается у старых партий.
        bool wasCompleted = FindRecord(state, scheme.Id, stage.Id)?.Completed ?? false;
        ApplyEffect(state, scheme, stage, situation, outcome);
        string text = situation != null ? FirstVariant(state, situation.ResultVariants) : string.Empty;
        if (string.IsNullOrWhiteSpace(text))
            text = situation != null ? situation.ResultText : string.Empty;
        if (string.IsNullOrWhiteSpace(text) && situation == null)
            text = scheme.EmptyResultText;
        if (string.IsNullOrWhiteSpace(text))
            text = FirstVariant(state, stage.CompletedTexts);
        outcome.ResultText = text ?? string.Empty;

        ExplorationRecordData record = Record(state, scheme.Id, stage.Id, action.Id);
        record.Count++;
        record.Completed = true;
        if (!string.IsNullOrWhiteSpace(outcome.ResultText))
            record.ResultText = outcome.ResultText;
        if (situation != null)
            record.SituationId = situation.Id;
        if (action.CompletesStage && !wasCompleted)
        {
            Record(state, scheme.Id, stage.Id).Completed = true;
            outcome.StageCompletedNow = true;
        }
        return outcome;
    }

    public static string EffectKey(ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage, ExplorationSituationDefinition situation) =>
        RecordKeyPrefix + scheme.Id + "." + situation.Id + (situation.Repeat == ExplorationRepeatPolicy.OncePerStage ? "." + stage.Id : string.Empty);

    private static void ApplyEffect(GameState state, ExplorationSchemeDefinition scheme, ExplorationStageDefinition stage,
        ExplorationSituationDefinition situation, ExplorationOutcome outcome)
    {
        if (situation == null || state == null)
            return;
        string key = EffectKey(scheme, stage, situation);
        NarrativeEvaluationContext context = Context(state);
        context.SceneId = key;
        switch (situation.Effect)
        {
            case ExplorationEffectKind.Money:
            {
                int before = state.ArmyGold;
                new NarrativeEffect { EffectExecutionId = key, Type = NarrativeEffectType.ChangeArmyGold, IntParam = situation.Amount }.Apply(context);
                int gained = state.ArmyGold - before;
                if (gained != 0)
                    outcome.Reports.Add(CurrencyLine(gained));
                break;
            }
            case ExplorationEffectKind.Item:
            {
                ItemInstanceData item = ItemService.GrantOnce(state, key, situation.EffectParam, state.GetSelectedCommander()?.Id);
                if (item != null)
                {
                    ItemDefinition definition = ItemCatalog.Find(situation.EffectParam);
                    outcome.Reports.Add("Находка: " + (definition != null ? definition.Name : situation.EffectParam) + ".");
                }
                break;
            }
            case ExplorationEffectKind.Knowledge:
                new NarrativeEffect { EffectExecutionId = key, Type = NarrativeEffectType.AddKnowledge, StringParam = situation.EffectParam }.Apply(context);
                break;
            case ExplorationEffectKind.Flag:
                new NarrativeEffect { EffectExecutionId = key, Type = NarrativeEffectType.SetFlag, StringParam = situation.EffectParam }.Apply(context);
                break;
            case ExplorationEffectKind.RevealStage:
            {
                ExplorationStageDefinition revealed = scheme.FindStage(situation.EffectParam);
                if (revealed != null)
                {
                    ExplorationRecordData record = Record(state, scheme.Id, revealed.Id);
                    if (!record.Revealed)
                    {
                        record.Revealed = true;
                        outcome.Reports.Add("Открылась новая точка: " + revealed.DisplayShortName + ".");
                    }
                }
                break;
            }
            case ExplorationEffectKind.Chronicle:
                Chronicle.Record(state, key, string.IsNullOrWhiteSpace(situation.Title) ? scheme.DisplayName : situation.Title,
                    situation.ResultText, scheme.WorldLocationId);
                break;
        }
    }

    // Валюта — как в интерфейсе партии («Золото: N», «+N зол.»).
    public const string CurrencyShort = "зол.";

    public static string CurrencyLine(int amount) => (amount > 0 ? "+" : string.Empty) + amount + " " + CurrencyShort;

    // ------------------------------------------------------------------
    // Схватка
    // ------------------------------------------------------------------

    // Подтверждённый вход в бой: схватка отмечается до показа боя — закрытие
    // диалога и итог боя не продвигают этап дважды.
    public static bool BeginBattle(GameState state, string stageId, string actionId, out LocalLocationDefinition location,
        out LocalEncounterDefinition encounter, out int minutes, out string reason)
    {
        location = null;
        encounter = null;
        minutes = 0;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(stageId);
        ExplorationActionDefinition action = stage?.FindAction(actionId);
        if (action == null || action.Kind != ExplorationActionKind.Battle)
        {
            reason = "Схватки нет.";
            return false;
        }
        if (HasPending(state))
        {
            reason = "Сначала закончите начатое.";
            return false;
        }
        if (!IsActionAvailable(state, scheme, stage, action, out reason))
            return false;
        IsEncounterActive(state, scheme, action, out location, out encounter);
        minutes = ActionMinutes(scheme, action, null);
        state.LocalExploration.TextSelectedStageId = stage.Id;
        state.LocalExploration.TextBattleStageId = stage.Id;
        state.LocalExploration.TextBattleActionId = action.Id;
        return true;
    }

    public static void CancelBattle(GameState state)
    {
        if (state?.LocalExploration == null)
            return;
        state.LocalExploration.TextBattleStageId = string.Empty;
        state.LocalExploration.TextBattleActionId = string.Empty;
    }

    // Итог схватки на схему (после однократного применения боя к месту).
    public static ExplorationOutcome ApplyBattleOutcome(GameState state, CampaignBattleResult result)
    {
        LocalExplorationStateData data = state?.LocalExploration;
        if (!IsActive(state) || result == null || string.IsNullOrEmpty(data.TextBattleActionId))
            return null;
        ExplorationSchemeDefinition scheme = ActiveScheme(state);
        ExplorationStageDefinition stage = scheme?.FindStage(data.TextBattleStageId);
        ExplorationActionDefinition action = stage?.FindAction(data.TextBattleActionId);
        CancelBattle(state);
        if (action == null)
            return null;

        bool victory = result.Outcome == CampaignBattleOutcome.Victory;
        ExplorationOutcome outcome = new ExplorationOutcome
        {
            StageId = stage.Id,
            ActionId = action.Id,
            ResultText = victory ? action.VictoryText : action.RetreatText
        };
        ExplorationRecordData record = Record(state, scheme.Id, stage.Id, action.Id);
        record.Count++;
        if (!string.IsNullOrWhiteSpace(outcome.ResultText))
            record.ResultText = outcome.ResultText;
        if (victory)
        {
            record.Completed = true;
            bool wasCompleted = FindRecord(state, scheme.Id, stage.Id)?.Completed ?? false;
            if (action.CompletesStage && !wasCompleted)
            {
                Record(state, scheme.Id, stage.Id).Completed = true;
                outcome.StageCompletedNow = true;
            }
        }
        data.TextSelectedStageId = stage.Id;
        return outcome;
    }
}
