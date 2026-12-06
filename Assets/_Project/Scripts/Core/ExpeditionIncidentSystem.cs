using System;
using System.Collections.Generic;

public enum ExpeditionIncidentTone
{
    Positive,
    Negative,
    Mixed
}

[Serializable]
public class ExpeditionIncidentOccurrence
{
    public int Id;
    public int Day;
    public string Title;
    public string Description;
    public string ConsequenceText;
    public ExpeditionIncidentTone Tone;
}

public static class ExpeditionIncidentSystem
{
    private enum IncidentEffectKind
    {
        Supply,
        Route,
        SupplyAndRoute
    }

    private class IncidentDefinition
    {
        public string Id;
        public string Title;
        public string Description;
        public ExpeditionIncidentTone Tone;
        public IncidentEffectKind EffectKind;
        public int SupplyDelta;
        public int RouteAdjustment;

        public IncidentDefinition(
            string id,
            string title,
            string description,
            ExpeditionIncidentTone tone,
            IncidentEffectKind effectKind,
            int supplyDelta,
            int routeAdjustment)
        {
            Id = id;
            Title = title;
            Description = description;
            Tone = tone;
            EffectKind = effectKind;
            SupplyDelta = supplyDelta;
            RouteAdjustment = routeAdjustment;
        }
    }

    private const string RoadPredatorEncounterId = "road_predator";

    private static readonly Random Random = new Random();
    private static int nextOccurrenceId = 1;

    // §92-93 переноса в Encounter-систему: 10 обычных происшествий
    // (rats/hunt/bad_water/cache/washed_road/short_path/cold_rain/
    // torn_bags/fishing/good_crossing) перенесены в общую Encounter Database
    // как ROAD_*_01 (см. Encounters/Editor/EncounterLegacyRoadEventsSeedData.cs)
    // и удалены отсюда, чтобы не дублироваться с новой системой. road_predator
    // остаётся здесь — он завязан на NarrativeCheckResolver и не переносился.
    private static readonly List<IncidentDefinition> Definitions =
        new List<IncidentDefinition>
        {
            // Единственный дорожный Encounter, подключённый к общему
            // NarrativeCheckResolver (§15, §21 инструкции по качествам и
            // проверкам) — вертикальный тест связки. Остальные происшествия
            // выше сознательно не переписаны. SupplyDelta/RouteAdjustment
            // здесь не используются: ApplyIncident разрешает это событие
            // отдельным методом ApplyRoadPredatorEncounter.
            new IncidentDefinition(
                RoadPredatorEncounterId,
                "Хищник у тропы",
                "Тропа сужается между камней, и Чутьё подсказывает: здесь недавно кто-то был.",
                ExpeditionIncidentTone.Mixed,
                IncidentEffectKind.Route,
                0,
                0)
        };

    // Правка 29.10.2026 (бриф исправлений, п. 1): дорожные донесения без
    // диалога («Хищник у тропы» и др.) временно выключены — они прерывали
    // путь. Дорожные встречи с диалогом (Encounter) по-прежнему возможны:
    // проверка уступает им тот же слот. Включается обратно этим флагом.
    public static bool ClassicRoadReportsEnabled;

    public static void ResolveAtScheduledCheck(
        GameState state,
        int finishedDay,
        StrategicSimulationResult result)
    {
        if (!state.HasActiveExpedition ||
            state.ActiveExpedition.HasTimedActivity)
            return;

        if (!ClassicRoadReportsEnabled)
        {
            SurfaceRoadEncounterOpportunity(state, finishedDay, result);
            return;
        }

        int requestedIncidentCount = Random.Next(0, 3);

        if (requestedIncidentCount == 0)
        {
            SurfaceRoadEncounterOpportunity(state, finishedDay, result);
            return;
        }

        List<string> usedDefinitionIds = new List<string>();
        List<ExpeditionIncidentOccurrence> created =
            new List<ExpeditionIncidentOccurrence>();

        for (int i = 0; i < requestedIncidentCount; i++)
        {
            List<IncidentDefinition> eligible =
                GetEligibleDefinitions(state, usedDefinitionIds);

            if (eligible.Count == 0)
                break;

            IncidentDefinition definition =
                eligible[Random.Next(0, eligible.Count)];

            usedDefinitionIds.Add(definition.Id);

            ExpeditionIncidentOccurrence occurrence =
                ApplyIncident(state, definition, finishedDay);

            created.Add(occurrence);
            result.NewExpeditionIncidents.Add(occurrence);

            // У экспедиции может быть только одно активное действие. Если
            // происшествие запустило остановку с таймером, остальные проверки
            // этого пакета откладываются до следующего игрового дня.
            if (state.HasActiveExpedition &&
                state.ActiveExpedition.HasTimedActivity)
                break;
        }

        if (created.Count == 0)
        {
            SurfaceRoadEncounterOpportunity(state, finishedDay, result);
            return;
        }

        List<string> summaryLines = new List<string>();

        foreach (ExpeditionIncidentOccurrence occurrence in created)
        {
            summaryLines.Add(
                "• " + occurrence.Title + " — " + occurrence.ConsequenceText);
        }

        result.Messages.Add(
            "Экспедиция: " + created.Count +
            GetIncidentWord(created.Count) +
            "\n" +
            string.Join("\n", summaryLines));
    }

    // Сигнализирует UI-слою, что сейчас теоретически может произойти
    // Encounter из общей базы (Encounters/Runtime) — только когда этот же
    // scheduled-check не занял экспедицию классическим происшествием выше
    // (§56: одна проверка не должна одновременно претендовать на внимание
    // игрока двумя системами). Сам выбор и открытие диалога Core не делает —
    // StrategicSimulationResult не может ссылаться на типы модуля Encounters
    // (Core ни на что не реферит). См. PrototypeUIController.Encounters.cs.
    private static void SurfaceRoadEncounterOpportunity(
        GameState state,
        int finishedDay,
        StrategicSimulationResult result)
    {
        if (!state.HasActiveExpedition || state.ActiveExpedition.HasTimedActivity)
            return;

        string commanderId = state.ActiveExpedition.CommanderId;
        if (string.IsNullOrWhiteSpace(commanderId))
            return;

        // Бриф «Живое население» §13: атмосферный дорожный эпизод не
        // накладывается на контакт с реальной группой и на передышку после
        // боя; дорожный контент при этом не удаляется.
        if (WorldPopulationService.SuppressesRoadEpisodes(state, finishedDay * 24.0))
            return;

        // 12У-H: «врагов мало» — дорога предлагает встречу не каждый день.
        // Выбор дня детерминирован от партии и дня (загрузка его не меняет).
        double share = state.Configuration?.MapOptions?.RoadEncounterShare ?? 1.0;
        if (share < 1.0)
        {
            uint h = (uint)(state.WorldSeed * 73856093) ^ (uint)(finishedDay * 19349663);
            h ^= h >> 13;
            h *= 0x5bd1e995;
            h ^= h >> 15;
            if ((h % 1000) / 1000.0 >= share)
                return;
        }

        result.HasRoadEncounterOpportunity = true;
        result.RoadEncounterOpportunityId = "road_" + commanderId + "_day" + finishedDay;
        result.RoadEncounterWorldHour = finishedDay * 24.0;

        // "road" зеркалит KingdomSurvival.Encounters.RoadEncounterIds.FirstRegionId —
        // Core не может реферить Encounters (у Core нет зависимостей), поэтому
        // строка продублирована намеренно. Изменять оба места одновременно.
        result.RoadEncounterRegionId = "road";
    }

    private static List<IncidentDefinition> GetEligibleDefinitions(
        GameState state,
        List<string> usedDefinitionIds)
    {
        List<IncidentDefinition> eligible = new List<IncidentDefinition>();

        if (!state.HasActiveExpedition)
            return eligible;

        ExpeditionData expedition = state.ActiveExpedition;

        bool canChangeTravel =
            expedition != null &&
            expedition.RemainingRouteCells > 0 &&
            (expedition.Phase == CommanderState.TravellingToLocation ||
             expedition.Phase == CommanderState.ReturningToCastle);

        foreach (IncidentDefinition definition in Definitions)
        {
            if (usedDefinitionIds.Contains(definition.Id))
                continue;

            bool needsTravel =
                definition.EffectKind == IncidentEffectKind.Route ||
                definition.EffectKind == IncidentEffectKind.SupplyAndRoute;

            if (needsTravel && !canChangeTravel)
                continue;

            eligible.Add(definition);
        }

        return eligible;
    }

    private static ExpeditionIncidentOccurrence ApplyIncident(
        GameState state,
        IncidentDefinition definition,
        int finishedDay)
    {
        if (definition.Id == RoadPredatorEncounterId)
            return ApplyRoadPredatorEncounter(state, definition, finishedDay);

        List<string> consequences = new List<string>();
        // 12Е-5: особенности похода (Запас на чёрный день, Запасной путь).
        List<string> featureNotes = new List<string>();

        if (definition.EffectKind == IncidentEffectKind.Supply ||
            definition.EffectKind == IncidentEffectKind.SupplyAndRoute)
        {
            int supplyDelta = definition.SupplyDelta < 0
                ? -FeatureEffects.ReduceEventSupplyLoss(state, -definition.SupplyDelta, featureNotes)
                : definition.SupplyDelta;
            int actualSupplyDelta = ApplySupplyDelta(state, supplyDelta);
            consequences.Add(FormatSupplyConsequence(actualSupplyDelta));
        }

        if (definition.EffectKind == IncidentEffectKind.Route ||
            definition.EffectKind == IncidentEffectKind.SupplyAndRoute)
        {
            string arrivalText;
            int actualRouteAdjustment =
                ApplyRouteAdjustment(
                    state,
                    definition.Id,
                    definition.Title,
                    definition.RouteAdjustment > 0
                        ? FeatureEffects.ReduceRoadDelay(state, definition.RouteAdjustment, featureNotes)
                        : definition.RouteAdjustment,
                    out arrivalText);

            consequences.Add(
                FormatRouteConsequence(actualRouteAdjustment));

            if (!string.IsNullOrWhiteSpace(arrivalText))
                consequences.Add(arrivalText);
        }

        ExpeditionIncidentOccurrence occurrence =
            new ExpeditionIncidentOccurrence
            {
                Id = nextOccurrenceId++,
                Day = finishedDay,
                Title = definition.Title,
                Description = definition.Description,
                ConsequenceText = JoinConsequences(consequences, featureNotes),
                Tone = definition.Tone
            };

        return occurrence;
    }

    // Единственное значимое отличие входа в этот Encounter (§15). Публичный
    // и не зависящий от GameState/IncidentDefinition — легко тестируется
    // напрямую, без обхода приватных типов через reflection.
    public enum RoadPredatorEntryState
    {
        Unaware,
        Aware,
        Prepared
    }

    public static NarrativeCheckSpec BuildRoadPredatorDetectionCheck(string checkId)
    {
        return new NarrativeCheckSpec
        {
            CheckId = checkId ?? string.Empty,
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            CompetencyId = NarrativeCompetencyIds.Fieldcraft,
            Difficulty = NarrativeDifficulty.Ordinary
        };
    }

    // Чутьё+Следопытство решает, каким состоянием начинается Encounter, а
    // не появится ли он и не насколько он выгоден (§15): успех не гарантирует
    // хороший исход, knows_the_way не гарантирует финальный успех, а
    // naturalistBonus — это только дополнительное наблюдение в тексте,
    // не механическое преимущество.
    public static RoadPredatorEntryState ResolveRoadPredatorEntryState(
        HeroProfileData hero,
        NarrativeStateData narrativeState,
        string checkId,
        out bool naturalistBonus,
        bool partyKnowsTheWay = false)
    {
        NarrativeEvaluationContext context = new NarrativeEvaluationContext(hero, narrativeState);
        NarrativeCheckSpec detectionCheck = BuildRoadPredatorDetectionCheck(checkId);
        NarrativeCheckMathBreakdown breakdown = NarrativeCheckResolver.ComputeBreakdown(detectionCheck, context);
        bool detected = NarrativeCheckMath.PassiveBaseFor(breakdown.Edge) + breakdown.Bonus >= detectionCheck.Difficulty;
        naturalistBonus = detected && hero.HasTrait(NarrativeTraitIds.Naturalist);

        if (!detected)
            return RoadPredatorEntryState.Unaware;

        // «Знающий дорогу» (каталог Н-47, «оба»): достаточно, чтобы
        // особенность была у Командира или у бойца в этом походе.
        return hero.HasTrait(NarrativeTraitIds.KnowsTheWay) || partyKnowsTheWay
            ? RoadPredatorEntryState.Prepared
            : RoadPredatorEntryState.Aware;
    }

    private static bool PartyHasFeature(GameState state, string featureId)
    {
        foreach (string personId in CharacterProgressionService.PartyPersonIds(state))
        {
            if (CharacterFeatureService.Has(state, personId, featureId))
                return true;
        }
        return false;
    }

    private static ExpeditionIncidentOccurrence ApplyRoadPredatorEncounter(
        GameState state,
        IncidentDefinition definition,
        int finishedDay)
    {
        int occurrenceId = nextOccurrenceId++;

        CommanderData commander = state.ActiveExpedition != null
            ? state.FindCommander(state.ActiveExpedition.CommanderId)
            : null;
        HeroProfileData hero = commander != null && commander.HeroProfile != null
            ? commander.HeroProfile
            : new HeroProfileData();
        NarrativeStateData narrativeState = state.Narrative ?? new NarrativeStateData();

        bool naturalistBonus;
        RoadPredatorEntryState entryState = ResolveRoadPredatorEntryState(
            hero,
            narrativeState,
            "road_predator_detection_" + finishedDay + "_" + occurrenceId,
            out naturalistBonus,
            PartyHasFeature(state, NarrativeTraitIds.KnowsTheWay));
        if (entryState != RoadPredatorEntryState.Unaware)
        {
            FeatureDispatcher.Raise(new FeatureEvent
            {
                Trigger = FeatureTrigger.RoadEncounterDetected,
                State = state,
                EventKey = "road:" + definition.Id + ":" + finishedDay + ":" + occurrenceId,
                LocationId = state.ActiveExpedition != null ? state.ActiveExpedition.LocationId : string.Empty
            });
        }

        List<string> consequences = new List<string>();
        // 12Е-7: строки сработавших особенностей — отдельными строками.
        List<string> featureNotes = new List<string>();
        ExpeditionIncidentTone tone;

        if (entryState == RoadPredatorEntryState.Unaware)
        {
            int supplyLoss = ApplySupplyDelta(state, -FeatureEffects.ReduceEventSupplyLoss(state, 3, featureNotes));
            string arrivalText;
            int routeDelay = ApplyRouteAdjustment(state, definition.Id + "_unaware", definition.Title, 1, out arrivalText);
            consequences.Add(FormatSupplyConsequence(supplyLoss));
            if (routeDelay != 0)
                consequences.Add(FormatRouteConsequence(routeDelay));
            if (!string.IsNullOrWhiteSpace(arrivalText))
                consequences.Add(arrivalText);
            consequences.Add("Хищник бросается из зарослей раньше, чем отряд успевает понять, что не так.");
            tone = ExpeditionIncidentTone.Negative;
        }
        else if (entryState == RoadPredatorEntryState.Prepared)
        {
            int supplyGain = ApplySupplyDelta(state, 2);
            consequences.Add(FormatSupplyConsequence(supplyGain));
            consequences.Add(
                "Знание местных троп подсказывает, где зверь предпочитает выжидать — отряд обходит опасное место заранее и подбирает то, что хищник бросил у прежней добычи.");
            tone = ExpeditionIncidentTone.Positive;
        }
        else
        {
            consequences.Add(
                "Ты замечаешь примятую траву и запах зверя — отряд успевает перестроиться и отогнать хищника, не потеряв припасов.");
            tone = ExpeditionIncidentTone.Mixed;
        }

        if (naturalistBonus)
        {
            consequences.Add(
                "Натуралист в тебе успевает разглядеть больше: судя по следам, зверь молод и держится этих мест недавно — вряд ли он местный старожил.");
        }

        return new ExpeditionIncidentOccurrence
        {
            Id = occurrenceId,
            Day = finishedDay,
            Title = definition.Title,
            Description = definition.Description,
            ConsequenceText = JoinConsequences(consequences, featureNotes),
            Tone = tone
        };
    }

    // 12Е-7: последствия одной фразой, сработавшие особенности — отдельными
    // строками под ней.
    private static string JoinConsequences(List<string> consequences, List<string> featureNotes)
    {
        string text = string.Join(" ", consequences);
        return featureNotes.Count == 0 ? text : text + "\n" + string.Join("\n", featureNotes);
    }

    private static int ApplySupplyDelta(GameState state, int requestedDelta)
    {
        if (requestedDelta >= 0)
        {
            state.ArmySupply += requestedDelta;
            return requestedDelta;
        }

        int requestedLoss = -requestedDelta;
        int actualLoss = Math.Min(state.ArmySupply, requestedLoss);
        state.ArmySupply -= actualLoss;
        return -actualLoss;
    }

    private static int ApplyRouteAdjustment(
        GameState state,
        string incidentId,
        string incidentTitle,
        int requestedDelta,
        out string arrivalText)
    {
        arrivalText = string.Empty;
        ExpeditionData expedition = state.ActiveExpedition;

        if (expedition == null || expedition.RemainingRouteCells <= 0)
            return 0;

        if (requestedDelta >= 0)
        {
            string activityMessage;
            bool started = state.TryStartRoadActivity(
                "incident:" + incidentId,
                incidentTitle.ToUpperInvariant(),
                requestedDelta,
                0,
                0,
                out activityMessage);
            return started ? requestedDelta : 0;
        }

        int requestedReduction = -requestedDelta;
        int actualReduction = Math.Min(
            expedition.RemainingRouteCells,
            requestedReduction);

        WorldMapNavigation.AdvanceRouteByCells(expedition, actualReduction);

        if (actualReduction > 0 && expedition.RemainingRouteCells == 0)
            arrivalText = ResolveArrivalAfterShortcut(state, expedition);

        return -actualReduction;
    }

    private static string ResolveArrivalAfterShortcut(
        GameState state,
        ExpeditionData expedition)
    {
        CommanderData commander = state.FindCommander(expedition.CommanderId);

        if (commander == null)
            return string.Empty;

        if (expedition.Phase == CommanderState.TravellingToLocation)
        {
            expedition.Phase = CommanderState.AtLocation;
            commander.State = CommanderState.AtLocation;
            return "Экспедиция достигла цели.";
        }

        if (expedition.Phase == CommanderState.ReturningToCastle)
        {
            string deliveredResources = state.CompleteExpeditionReturn();
            return "Отряд вернулся на стоянку. " + deliveredResources;
        }

        return string.Empty;
    }

    private static string FormatSupplyConsequence(int delta)
    {
        if (delta > 0)
            return "Припасы +" + delta + ".";

        if (delta < 0)
            return "Припасы " + delta + ".";

        return "Припасы не изменились: запас уже пуст.";
    }

    private static string FormatRouteConsequence(int adjustment)
    {
        if (adjustment > 0)
            return "Остановка в пути: " +
                ContinuousExpeditionCommands.FormatHours(adjustment) + ".";

        if (adjustment < 0)
            return "Маршрут сокращён на " + (-adjustment) + " клетку.";

        return "Длина пути не изменилась.";
    }

    private static string GetIncidentWord(int count)
    {
        return count == 1 ? " происшествие" : " происшествия";
    }
}
