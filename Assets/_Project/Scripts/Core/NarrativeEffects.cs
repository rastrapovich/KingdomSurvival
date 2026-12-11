using System;
using System.Collections.Generic;

// Первая версия эффектов из §10 инструкции, расширенная минимальным
// Gameplay Effects слоем для Encounter-системы (§63/§106): предметы и
// ресурсы. AdvanceTime сознательно не добавлен — игровые часы живут во
// внутреннем RuntimeState ContinuousSimulationSystem, а не в GameState,
// и трогать этот приватный рантайм-класс вслепую отсюда рискованно;
// изменение локаций/карты/временных состояний по-прежнему подключается
// позже отдельными обработчиками. Новые значения — строго в конец enum,
// существующие уже сериализованы по всей базе диалогов.
public enum NarrativeEffectType
{
    SetFlag,
    ClearFlag,
    AddKnowledge,
    ChangeRelation,
    UnlockCheck,
    GrantTrait,
    RemoveTrait,
    GrantItem,
    RemoveItem,
    // Канон v1.59: «Изменить еду Дома» удалено вместе с Домом. Значение
    // сохранено, чтобы следующие типы не сдвинулись; не переиспользовать.
    RemovedChangeFood,
    ChangeSupplies,

    // Продвигает ExpeditionData.RouteIndex на N клеток вперёд (та же
    // WorldMapNavigation.AdvanceRouteByCells, которой legacy
    // ExpeditionIncidentSystem/ExpeditionDecisionSystem уже пользуются
    // напрямую) — чистая мутация GameState.ActiveExpedition, не трогает
    // внутренний RuntimeState симуляции. Только сокращение пути (IntParam >
    // 0 клеток вперёд); задержка/остановка (Road Stop activity) сюда
    // сознательно не добавлена — это отдельный, более рискованный путь
    // (ActiveActivity пересекается с паузой/модальной очередью).
    ShortcutRouteCells,

    // Канон v1.48 §27.4: общий опыт за уникально пережитое — IntParam
    // каждому, кто был рядом (герой и бойцы похода). Источник — ID эффекта.
    GrantExperience,

    // §27.6: практика компетенции героя (StringParam) на IntParam очков.
    GrantCompetencyPractice,

    // §27.6: наставник/новое знание — потолок практики компетенции героя
    // (StringParam) поднимается до IntParam (4–5).
    TeachCompetency,

    // 12Т: изменить деньги похода (ArmyGold) на IntParam — находка в тайнике,
    // награда за поручение. Не ниже нуля.
    ChangeArmyGold,
    GrantInventoryItem,
    SpendInventoryItem,
    SetExplorationFlag
}

[Serializable]
public sealed class NarrativeEffect
{
    // Стабильный ID применения. Обязателен для каждого эффекта: повторный
    // рендер текста не должен применить эффект второй раз (см. §10).
    public string EffectExecutionId = string.Empty;

    public NarrativeEffectType Type;

    // Смысл зависит от Type: ID флага/знания/особенности либо ID субъекта
    // отношения; для UnlockCheck — ID блокируемой проверки.
    public string StringParam = string.Empty;

    // Используется только ChangeRelation (дельта отношения).
    public int IntParam;
    public bool OncePerExplorationPlace;

    public void Apply(NarrativeEvaluationContext context, FindReward reward = null)
    {
        if (context == null)
            throw new ArgumentNullException(nameof(context));
        if (string.IsNullOrWhiteSpace(EffectExecutionId))
            throw new InvalidOperationException("Narrative effect must have a stable EffectExecutionId.");

        GameState game = context.GameState;
        bool exploring = ExplorationService.IsActive(game);
        string placeKey = exploring && (OncePerExplorationPlace || Type == NarrativeEffectType.SetExplorationFlag)
            ? ExplorationService.PlaceKey(game, ExplorationService.ActiveScheme(game)) + ":"
            : string.Empty;
        string executionKey = OncePerExplorationPlace ? placeKey + EffectExecutionId : EffectExecutionId;
        if (context.State.HasEffectApplied(executionKey))
            return;

        // Бриф исправлений п. 9: сколько фактически выдано — для уведомления
        // и Хроники (после применения, не по обещанию).
        int actualAmount = 0;
        switch (Type)
        {
            case NarrativeEffectType.SetFlag:
                context.State.SetFlag(StringParam);
                break;
            case NarrativeEffectType.ClearFlag:
                context.State.ClearFlag(StringParam);
                break;
            case NarrativeEffectType.AddKnowledge:
            {
                bool isNew = !context.State.HasKnowledge(StringParam);
                context.State.AddKnowledge(StringParam);
                // 12Е-5: новое сведение — событие для особенностей (Вторая версия).
                CommanderData commander = context.GameState?.GetSelectedCommander();
                if (isNew && commander != null && ReferenceEquals(commander.HeroProfile, context.Hero))
                {
                    FeatureDispatcher.Raise(new FeatureEvent
                    {
                        Trigger = FeatureTrigger.KnowledgeGained,
                        State = context.GameState,
                        PersonId = commander.Id,
                        EventKey = "knowledge:" + StringParam,
                        Narrative = context.State
                    });
                }
                break;
            }
            case NarrativeEffectType.ChangeRelation:
                context.State.ChangeRelation(StringParam, IntParam);
                break;
            case NarrativeEffectType.UnlockCheck:
                context.State.UnlockCheck(StringParam);
                break;
            case NarrativeEffectType.GrantTrait:
                context.Hero.GrantTrait(StringParam);
                break;
            case NarrativeEffectType.RemoveTrait:
                context.Hero.RemoveTrait(StringParam);
                break;
            case NarrativeEffectType.GrantItem:
                context.State.GrantItem(StringParam);
                break;
            case NarrativeEffectType.RemoveItem:
                context.State.RemoveItem(StringParam);
                break;
            case NarrativeEffectType.GrantInventoryItem:
            {
                ItemDefinition definition = ItemCatalog.Find(StringParam);
                ItemInstanceData granted = game != null && definition != null
                    ? ItemService.GrantOnce(game, executionKey, StringParam, game.GetSelectedCommander()?.Id)
                    : null;
                if (granted != null)
                {
                    reward?.AddItem(executionKey, granted);
                    RewardEntryData entry = RewardFeed.Add(game, "Получено: " + definition.Name + ".", context.SceneId);
                    reward?.IncludeToast(entry);
                }
                break;
            }
            case NarrativeEffectType.SpendInventoryItem:
                if (!ItemService.Detach(game, ItemService.FindReachable(game, StringParam)))
                    return;
                break;
            case NarrativeEffectType.SetExplorationFlag:
                if (!exploring)
                    return;
                context.State.SetFlag(placeKey + StringParam);
                break;
            case NarrativeEffectType.RemovedChangeFood:
                break;
            case NarrativeEffectType.ChangeSupplies:
                if (context.GameState != null)
                {
                    int before = context.GameState.ArmySupply;
                    context.GameState.ArmySupply = Math.Max(0, context.GameState.ArmySupply + IntParam);
                    actualAmount = context.GameState.ArmySupply - before;
                }
                break;
            case NarrativeEffectType.ShortcutRouteCells:
                if (context.GameState?.ActiveExpedition != null && IntParam > 0)
                    WorldMapNavigation.AdvanceRouteByCells(context.GameState.ActiveExpedition, IntParam);
                break;
            case NarrativeEffectType.GrantExperience:
                if (context.GameState != null)
                {
                    List<ExperienceGain> gains = CharacterProgressionService.AwardShared(context.GameState, EffectExecutionId, IntParam,
                        CharacterProgressionService.PartyPersonIds(context.GameState));
                    foreach (ExperienceGain gain in gains)
                        actualAmount = Math.Max(actualAmount, gain.Amount);
                    reward?.AddExperience(gains);
                }
                break;
            case NarrativeEffectType.GrantCompetencyPractice:
                // Канон v1.77: шкалы практики нет — старый эффект ничего не делает.
                break;
            case NarrativeEffectType.TeachCompetency:
                // Канон v1.77 §27.12.2: авторская награда осваивает компетенцию Командира.
                if (context.GameState?.GetSelectedCommander() != null &&
                    CharacterProgressionService.MasterCompetency(context.GameState, context.GameState.GetSelectedCommander().Id, StringParam))
                    actualAmount = 1;
                break;
            case NarrativeEffectType.ChangeArmyGold:
                if (context.GameState != null)
                {
                    int before = context.GameState.ArmyGold;
                    context.GameState.ArmyGold = Math.Max(0, context.GameState.ArmyGold + IntParam);
                    actualAmount = context.GameState.ArmyGold - before;
                    reward?.AddGold(executionKey, actualAmount);
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(Type), Type, null);
        }

        context.State.MarkEffectApplied(executionKey);
        RewardFeed.OnEffectApplied(context, this, actualAmount, reward);
    }
}

public static class NarrativeEffectApplier
{
    public static void ApplyAll(IEnumerable<NarrativeEffect> effects, NarrativeEvaluationContext context, FindReward reward = null)
    {
        if (effects == null)
            return;

        // Бриф правок п. 21: выбор, завершающий поручение не в поселении
        // выдачи, не применяется целиком (ни флага, ни награды, ни вещи).
        List<NarrativeEffect> list = new List<NarrativeEffect>(effects);
        if (ErrandClaims.BlocksEffects(context?.GameState, list))
            return;
        foreach (NarrativeEffect effect in list)
            effect?.Apply(context, reward);
    }
}
