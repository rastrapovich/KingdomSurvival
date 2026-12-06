using System;
using System.Collections.Generic;

public static partial class ContinuousSimulationSystem
{
    private static bool ProcessDueRandomChecks(
        GameState state,
        RuntimeState runtime,
        ContinuousSimulationBatch batch)
    {
        bool processed = false;
        batch.ReportDay = state.Day;
        batch.EventHour = runtime.HourOfDay;

        if (!runtime.ExpeditionIncidentChecked &&
            runtime.HourOfDay + Epsilon >= runtime.ExpeditionIncidentCheckHour)
        {
            runtime.ExpeditionIncidentChecked = true;
            processed = true;
            bool expeditionIsBusy =
                state.HasActiveExpedition &&
                state.ActiveExpedition.HasTimedActivity;

            if (expeditionIsBusy)
                return processed;

            bool hadExpedition = state.HasActiveExpedition;
            ExpeditionIncidentSystem.ResolveAtScheduledCheck(
                state,
                state.Day,
                batch.Result);

            EnsureRouteTracking(state, runtime);

            if (ConsumeQueuedTravelPoints(state, runtime, batch))
                batch.RequestAutoPause = true;

            if (!batch.RequestAutoPause &&
                hadExpedition &&
                state.HasActiveExpedition &&
                state.ActiveExpedition.Phase == CommanderState.AtLocation)
            {
                AddContinuousArrivalNotice(state, batch);
            }
        }

        if (batch.RequestAutoPause)
            return processed;

        if (!runtime.ExpeditionDecisionChecked &&
            runtime.HourOfDay + Epsilon >= runtime.ExpeditionDecisionCheckHour)
        {
            runtime.ExpeditionDecisionChecked = true;
            processed = true;
            bool expeditionIsBusy =
                state.HasActiveExpedition &&
                state.ActiveExpedition.HasTimedActivity;

            if (expeditionIsBusy)
                return processed;

            bool hadPending = state.HasPendingExpeditionDecision;

            ExpeditionDecisionSystem.ResolveAtScheduledCheck(
                state,
                state.Day,
                batch.Result);

            if (!hadPending && state.HasPendingExpeditionDecision)
            {
                batch.RequestAutoPause = true;
                batch.Result.HadNotableOccurrence = true;
            }
        }

        return processed;
    }

    private static double AdvanceOngoingActivities(
        GameState state,
        RuntimeState runtime,
        double gameHours,
        ContinuousSimulationBatch batch)
    {
        double elapsedHours;
        double movementHours = AdvanceTimedActivity(
            state,
            gameHours,
            batch,
            out elapsedHours);

        if (batch.RequestAutoPause)
            return elapsedHours;

        double nonMovementHours = Math.Max(0.0, gameHours - movementHours);
        double movementElapsedHours = AdvanceExpeditionMovement(
            state,
            runtime,
            movementHours,
            batch);

        if (batch.RequestAutoPause)
            return Math.Min(gameHours, nonMovementHours + movementElapsedHours);

        return gameHours;
    }

    private static double AdvanceTimedActivity(
        GameState state,
        double gameHours,
        ContinuousSimulationBatch batch,
        out double elapsedHours)
    {
        elapsedHours = gameHours;

        if (!state.HasActiveExpedition ||
            !state.ActiveExpedition.HasTimedActivity)
        {
            return gameHours;
        }

        ExpeditionData expedition = state.ActiveExpedition;
        ExpeditionActivityData activity = expedition.ActiveActivity;

        if (state.HasPendingExpeditionDecision)
            return 0.0;

        double usedHours = Math.Min(
            gameHours,
            Math.Max(0.0, activity.RemainingHours));
        activity.RemainingHours = Math.Max(
            0.0,
            activity.RemainingHours - usedHours);

        if (activity.RemainingHours > Epsilon)
            return 0.0;

        expedition.ActiveActivity = null;

        // ПР-09: утро после ночлега — итог стоянки вместо отчёта о добыче.
        if (activity.Id == CampRest.RestActivityId)
        {
            CampRest.CompleteRest(state, batch.Result.Messages);
            batch.Result.HadNotableOccurrence = true;
            batch.ReportDay = state.Day;
            return Math.Max(0.0, gameHours - usedHours);
        }

        if (activity.Kind == ExpeditionActivityKind.RoadStop)
        {
            state.ArmyGold += Math.Max(0, activity.RewardArmyGold);
            state.ArmySupply += Math.Max(0, activity.RewardArmySupply);

            List<string> roadRewards = BuildActivityRewards(activity);
            batch.Result.Messages.Add(
                "Действие «" + activity.DisplayName + "» завершено. " +
                (roadRewards.Count > 0
                    ? "Добыча отряда: " + string.Join(", ", roadRewards) + "."
                    : "Отряд продолжил маршрут."));
            batch.Result.HadNotableOccurrence = true;
            batch.ReportDay = state.Day;
            return Math.Max(0.0, gameHours - usedHours);
        }

        LocationData location = state.FindLocation(activity.LocationId);
        if (location == null || location.IsWaypoint)
            return 0.0;

        location.IsExplored = true;

        state.ArmyGold += Math.Max(0, activity.RewardArmyGold);
        state.ArmySupply += Math.Max(0, activity.RewardArmySupply);
        // Бриф исправлений п. 9: найденное — зелёным уведомлением.
        if (activity.RewardArmyGold > 0)
            RewardFeed.Add(state, "Серебро +" + activity.RewardArmyGold);
        if (activity.RewardArmySupply > 0)
            RewardFeed.Add(state, "Припасы +" + activity.RewardArmySupply);

        List<string> rewards = BuildActivityRewards(activity);

        string rewardText = rewards.Count > 0
            ? string.Join(", ", rewards)
            : "добычи нет";

        batch.Result.Messages.Add(
            "Локация «" + location.Name +
            "» исследована. Добыча отряда: " + rewardText + ".");

        // Канон v1.48 §27.4: впервые исследованное место — пережитое заново.
        List<ExperienceGain> explorationGains = CharacterProgressionService.AwardShared(state, "explore." + location.Id,
            CharacterProgression.ExplorationExperience, CharacterProgressionService.PartyPersonIds(state));
        if (explorationGains.Count > 0)
            RewardFeed.Add(state, "Опыт +" + explorationGains[0].Amount);
        string experience = CharacterProgressionService.DescribeShared("Опыт исследования", explorationGains);
        if (experience.Length > 0)
            batch.Result.Messages.Add(experience);
        // ПР-09 (ТЗ §6): карточка итога — что увидели и что получили.
        batch.Result.ResearchNotice = new StrategicModalNotice
        {
            Title = "ИССЛЕДОВАНИЕ ЗАВЕРШЕНО",
            Description = string.IsNullOrWhiteSpace(location.ResearchResultText)
                ? "Место «" + location.Name + "» осмотрено."
                : location.ResearchResultText,
            Consequence = "Получено: " + rewardText + ". Добытое остаётся у отряда."
        };
        batch.Result.HadNotableOccurrence = true;
        batch.RequestAutoPause = true;
        batch.ReportDay = state.Day;
        elapsedHours = usedHours;
        return 0.0;
    }

    private static List<string> BuildActivityRewards(
        ExpeditionActivityData activity)
    {
        List<string> rewards = new List<string>();

        if (activity.RewardArmyGold > 0)
            rewards.Add("серебро +" + activity.RewardArmyGold);
        if (activity.RewardArmySupply > 0)
            rewards.Add("припасы +" + activity.RewardArmySupply);

        return rewards;
    }

    private static double AdvanceExpeditionMovement(
        GameState state,
        RuntimeState runtime,
        double gameHours,
        ContinuousSimulationBatch batch)
    {
        if (!state.HasActiveExpedition ||
            state.HasPendingExpeditionDecision)
        {
            return gameHours;
        }

        ExpeditionData expedition = state.ActiveExpedition;

        if (expedition.HasTimedActivity ||
            (expedition.Phase != CommanderState.TravellingToLocation &&
             expedition.Phase != CommanderState.ReturningToCastle))
        {
            return gameHours;
        }

        EnsureRouteTracking(state, runtime);

        // До фактического старта подготовленный командир остаётся дома.
        // При начале движения состояние синхронизируется с фазой экспедиции.
        CommanderData movingCommander = state.FindCommander(expedition.CommanderId);
        if (movingCommander != null)
            movingCommander.State = expedition.Phase;

        double movementHours = ConsumeTravelDelay(
            expedition,
            runtime,
            gameHours);
        double delayHoursUsed = Math.Max(0.0, gameHours - movementHours);

        if (movementHours <= Epsilon)
        {
            UpdateRemainingRouteCells(expedition, runtime);
            return gameHours;
        }

        // 12И (канон v1.50 §9): герой непрерывно идёт по сглаженному пути.
        // Бюджет — игровые часы; часы на клетку берутся из местности прямо
        // под героем, поэтому лес, дорога и болото меняют темп по ходу пути.
        // Шаг не длиннее четверти клетки — находки и смена местности не
        // проскакиваются.
        double hoursRemaining = movementHours;
        double hoursUsedByMovement = 0.0;
        WorldMapMovementRules rules = WorldMapMovementRules.Current;

        while (hoursRemaining > Epsilon && state.HasActiveExpedition)
        {
            EnsureRouteTracking(state, runtime);

            if (expedition.Route == null ||
                expedition.Route.Count == 0 ||
                expedition.RouteIndex >= expedition.Route.Count - 1)
            {
                ResolveRouteArrival(state, runtime, batch);
                break;
            }

            if (expedition.LastTravelPoints.Count == 0)
            {
                expedition.LastTravelStartedPhase = expedition.Phase;
                expedition.LastTravelTargetLocationId = expedition.LocationId;
                expedition.LastTravelTargetXPercent = expedition.TargetMapXPercent;
                expedition.LastTravelTargetYPercent = expedition.TargetMapYPercent;
            }

            MapPointData from = expedition.Route[expedition.RouteIndex];
            MapPointData to = expedition.Route[expedition.RouteIndex + 1];
            double segmentHexes = WorldMapNavigation.DistanceHexes(from, to);

            if (segmentHexes > MovementEpsilonHexes)
            {
                WorldMapGameplayTerrainType terrain = WorldMapNavigation.GetTerrainAtPercent(
                    expedition.CurrentMapXPercent,
                    expedition.CurrentMapYPercent);
                if (!rules.IsTraversable(terrain))
                    terrain = WorldMapGameplayTerrainType.OpenGround;
                double hoursPerHex = rules.HoursPerHex(terrain);

                double remainingHexes = segmentHexes * (1.0 - runtime.SegmentProgress);
                double stepHexes = Math.Min(
                    Math.Min(remainingHexes, MovementSubstepHexes),
                    hoursRemaining / hoursPerHex);
                double stepHours = stepHexes * hoursPerHex;

                runtime.SegmentProgress = Math.Min(1.0, runtime.SegmentProgress + stepHexes / segmentHexes);
                hoursRemaining -= stepHours;
                hoursUsedByMovement += stepHours;

                float t = (float)runtime.SegmentProgress;
                expedition.CurrentMapXPercent = Lerp(from.XPercent, to.XPercent, t);
                expedition.CurrentMapYPercent = Lerp(from.YPercent, to.YPercent, t);
                expedition.LastTravelPoints.Add(
                    new MapPointData(expedition.CurrentMapXPercent, expedition.CurrentMapYPercent));
                // Бриф правок (19 пунктов) п. 1: путь открывает туман.
                WorldMapFog.RevealAround(state, expedition.CurrentMapXPercent, expedition.CurrentMapYPercent);

                if (TryResolveDiscovery(state, runtime, batch))
                    break;

                expedition.LastTravelPoints.Clear();
            }
            else
            {
                runtime.SegmentProgress = 1.0;
            }

            if (runtime.SegmentProgress < 1.0 - Epsilon)
                continue;

            expedition.RouteIndex++;
            runtime.TrackedRouteIndex = expedition.RouteIndex;
            runtime.SegmentProgress = 0.0;
            expedition.CurrentMapXPercent = to.XPercent;
            expedition.CurrentMapYPercent = to.YPercent;

            if (expedition.RouteIndex >= expedition.Route.Count - 1)
            {
                ResolveRouteArrival(state, runtime, batch);
                break;
            }
        }

        if (state.HasActiveExpedition)
            UpdateRemainingRouteCells(state.ActiveExpedition, runtime);

        if (batch.RequestAutoPause)
            return Math.Min(gameHours, delayHoursUsed + hoursUsedByMovement);

        return gameHours;
    }

    // 12И: шаг движения и порог «точки совпали», в клетках пути.
    private const double MovementSubstepHexes = 0.25;
    private const double MovementEpsilonHexes = 0.0001;

    private static double ConsumeTravelDelay(
        ExpeditionData expedition,
        RuntimeState runtime,
        double gameHours)
    {
        if (expedition.RouteDelayHoursRemaining <= Epsilon)
            return gameHours;

        double usedDelay = Math.Min(
            gameHours,
            expedition.RouteDelayHoursRemaining);
        expedition.RouteDelayHoursRemaining = Math.Max(
            0.0,
            expedition.RouteDelayHoursRemaining - usedDelay);

        return Math.Max(0.0, gameHours - usedDelay);
    }

    private static bool TryResolveDiscovery(
        GameState state,
        RuntimeState runtime,
        ContinuousSimulationBatch batch)
    {
        LocationData location = state.FindFirstHiddenLocationAlongLastTravel();

        if (location == null)
            return false;

        string stopMessage;
        if (!state.StopAtDiscoveredLocation(location, out stopMessage))
            return false;

        ExpeditionData expedition = state.ActiveExpedition;
        expedition.PendingDecision = new ExpeditionDecisionOccurrence
        {
            Id = nextContinuousDecisionId++,
            Day = state.Day,
            DefinitionId = "location_discovered",
            Title = "Обнаружена локация «" + location.Name + "»",
            Description =
                "Вы обнаружили локацию «" + location.Name +
                "». Отряд немедленно остановился у неё.",
            OptionA = new ExpeditionDecisionOptionView
            {
                Id = "investigate_discovered_location",
                Label = "Исследовать",
                ConsequencePreview = location.ExplorationHours > 0
                    ? "Начать исследование локации"
                    : "Осмотреть найденное место"
            },
            OptionB = new ExpeditionDecisionOptionView
            {
                Id = "continue_interrupted_route",
                Label = "Продолжить маршрут",
                ConsequencePreview = "Вернуться к прерванной цели"
            }
        };

        batch.Result.Messages.Add(
            stopMessage + " Требуется приказ: исследовать находку " +
            "или продолжить прежний маршрут.");
        batch.Result.HadNotableOccurrence = true;
        batch.RequestAutoPause = true;
        batch.ReportDay = state.Day;
        ResetRouteTracking(runtime, expedition);
        return true;
    }

    private static bool ConsumeQueuedTravelPoints(
        GameState state,
        RuntimeState runtime,
        ContinuousSimulationBatch batch)
    {
        if (!state.HasActiveExpedition ||
            state.ActiveExpedition.LastTravelPoints == null ||
            state.ActiveExpedition.LastTravelPoints.Count == 0)
        {
            return false;
        }

        if (TryResolveDiscovery(state, runtime, batch))
            return true;

        state.ActiveExpedition.LastTravelPoints.Clear();
        EnsureRouteTracking(state, runtime);
        return false;
    }

    private static void ResolveRouteArrival(
        GameState state,
        RuntimeState runtime,
        ContinuousSimulationBatch batch)
    {
        if (!state.HasActiveExpedition)
            return;

        ExpeditionData expedition = state.ActiveExpedition;
        CommanderData commander = state.FindCommander(expedition.CommanderId);

        if (commander == null)
            return;

        expedition.RemainingRouteCells = 0;
        expedition.RouteLengthCells = 0;
        expedition.RouteDelayHoursRemaining = 0.0;

        if (expedition.Phase == CommanderState.ReturningToCastle)
        {
            int fighterCount = expedition.FighterIds.Count;
            string commanderName = commander.Name;
            string delivered = state.CompleteExpeditionReturn();

            // ПР-08: отдельной сводки «Экспедиция вернулась» больше нет —
            // только строка в донесениях.
            batch.Result.Messages.Add(
                commanderName + " и " + fighterCount +
                " бойцов вернулись на стоянку. " + delivered);
            batch.Result.HadNotableOccurrence = true;
            ResetRouteTracking(runtime, null);
            return;
        }

        expedition.Phase = CommanderState.AtLocation;
        commander.State = CommanderState.AtLocation;
        LocationData location = state.FindLocation(expedition.LocationId);
        // 22.11.2026: место открывается, только если герой дошёл до точки
        // приказа вплотную; недостижимая цель — остановка рядом без входа.
        if (location != null && !location.IsWaypoint && expedition.HasOrderTarget &&
            expedition.OrderTargetLocationId == location.Id &&
            !WorldMapNavigation.ReachedOrderPoint(
                expedition.CurrentMapXPercent, expedition.CurrentMapYPercent,
                expedition.OrderTargetXPercent, expedition.OrderTargetYPercent))
        {
            state.StopShortOfOrderTarget();
            batch.Result.Messages.Add("Ближе к «" + location.Name + "» отсюда не подойти.");
            location = null;
        }
        if (location != null && !location.IsWaypoint)
        {
            FeatureDispatcher.Raise(new FeatureEvent
            {
                Trigger = FeatureTrigger.LocationEntered,
                State = state,
                LocationId = location.Id,
                EventKey = "arrival:" + CharacterProgressionService.EnsureState(state).ExpeditionEpoch + ":" + location.Id
            });
        }

        if (location != null && !location.IsWaypoint)
        {
            location.IsVisibleOnMap = true;
            location.IsDiscovered = true;
            string arrival =
                commander.Name + " прибыл в локацию «" + location.Name + "».";
            batch.Result.Messages.Add(arrival);
            batch.MandatoryNotice = new StrategicModalNotice
            {
                Title = "ОТРЯД ПРИБЫЛ",
                Description = arrival,
                Consequence = location.ExplorationHours > 0 && !location.IsExplored
                    ? "Можно начать исследование, изменить маршрут или приказать возвращаться."
                    : "Можно изменить маршрут или приказать возвращаться."
            };
        }
        else
        {
            // 12И: остановка в свободной точке — обычная часть бега по
            // карте, без донесения и без окна.
            ResetRouteTracking(runtime, expedition);
            return;
        }

        batch.Result.HadNotableOccurrence = true;
        batch.RequestAutoPause = true;
        ResetRouteTracking(runtime, expedition);
    }

    private static void AddContinuousArrivalNotice(
        GameState state,
        ContinuousSimulationBatch batch)
    {
        if (state == null || !state.HasActiveExpedition)
            return;

        ExpeditionData expedition = state.ActiveExpedition;
        CommanderData commander = state.FindCommander(expedition.CommanderId);
        LocationData location = state.FindLocation(expedition.LocationId);

        if (commander == null)
            return;

        string description;
        string consequence;

        if (location != null && !location.IsWaypoint)
        {
            location.IsVisibleOnMap = true;
            location.IsDiscovered = true;
            description = commander.Name + " прибыл в локацию «" + location.Name + "».";
            consequence = location.ExplorationHours > 0 && !location.IsExplored
                ? "Можно начать исследование, изменить маршрут или приказать возвращаться."
                : "Можно изменить маршрут или приказать возвращаться.";
        }
        else
        {
            return;
        }

        batch.Result.Messages.Add(description);
        batch.MandatoryNotice = new StrategicModalNotice
        {
            Title = location != null && !location.IsWaypoint
                ? "ОТРЯД ПРИБЫЛ"
                : "ТОЧКА МАРШРУТА ДОСТИГНУТА",
            Description = description,
            Consequence = consequence
        };
        batch.Result.HadNotableOccurrence = true;
        batch.RequestAutoPause = true;
        batch.ReportDay = state.Day;
    }
}
