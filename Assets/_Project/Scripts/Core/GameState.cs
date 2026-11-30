using System;
using System.Collections.Generic;

public enum CommanderState
{
    InCastle,
    TravellingToLocation,
    AtLocation,
    ReturningToCastle
}

public enum ExpeditionActivityKind
{
    LocationResearch,
    RoadStop
}

[Serializable]
public class ExpeditionActivityData
{
    public string Id;
    public string DisplayName;
    public ExpeditionActivityKind Kind;
    public string LocationId;
    public double TotalHours;
    public double RemainingHours;
    public int RewardArmyGold;
    public int RewardArmySupply;

    public double Progress01 =>
        TotalHours <= 0.0
            ? 1.0
            : Math.Max(0.0, Math.Min(1.0, 1.0 - RemainingHours / TotalHours));
}

[Serializable]
public class FighterData
{
    public string Id;
    public string Name;
    public string Role;
    public int Level;
    public int DefensePower;

    // Id записи в UnitDatabase (например "guard", "archer"), по которому
    // GameState.UnitStatsProvider ищет реальные боевые характеристики.
    // Пусто — значит моста для этого бойца ещё нет, используется DefensePower.
    public string UnitTypeId;

    public FighterData(
        string id,
        string name,
        string role,
        int level,
        int defensePower,
        string unitTypeId = null)
    {
        Id = id;
        Name = name;
        Role = role;
        Level = level;
        DefensePower = defensePower;
        UnitTypeId = unitTypeId;
    }
}

[Serializable]
public class CommanderData : FighterData
{
    public CommanderState State;

    // Качества, компетенции и особенности героя — см. производственную
    // инструкцию "качества, проверки и реактивный текст" §8.
    public HeroProfileData HeroProfile;

    public CommanderData(
        string id,
        string name,
        string role = "Командир",
        int level = 1,
        int defensePower = 0)
        : base(id, name, role, level, defensePower)
    {
        State = CommanderState.InCastle;
        HeroProfile = new HeroProfileData();
    }
}

[Serializable]
public class LocationData
{
    public string Id;
    public string Name;
    public string RegionId;
    public string RegionName;
    public int MapSlotIndex;
    public float MapXPercent;
    public float MapYPercent;
    public double TravelHoursFromCapital;
    public string Threat;
    public double ExplorationHours;
    public int RewardArmyGold;
    public int RewardArmySupply;
    public bool IsDiscovered;
    public bool IsExplored;
    public bool IsVisibleOnMap;
    public bool IsWaypoint;

    // ПР-12К (канон v1.53 §28.9): населённое место — у входа можно разбить
    // временный лагерь и войти с выбранной группой.
    public bool IsSettlement;

    // Канон v1.58 §9.9.1: тип места сгенерированной карты (ID правила
    // генератора: cave, grove, village…) — по нему берётся иконка метки.
    // Пусто — место не из генератора.
    public string PlaceKind = string.Empty;
    // Вид места исследования (Шахта, Пещера, Стоянка…): у входа — его
    // текстовое исследование. Пусто — по месту карты или знаку (PlaceKind).
    public string ExplorationKindId = string.Empty;
    // 12Ф-4: профиль поселения, выбранный автором карты (пусто — по весам).
    public string SettlementProfileHint = string.Empty;

    // Бриф правок (19 пунктов) п. 1: место, известное только по виду —
    // становится известным, когда туман над его клеткой открыт (WorldMapFog).
    // Слух, поручение или история делают место известным сами
    // (IsVisibleOnMap), без открытия окрестностей.
    public bool RevealedByFog;

    // Литературный текст для Location Interaction (presentation-слой, не
    // Dialogue Database — локация не NPC). Пусто по умолчанию: старые/
    // технические локации без описания получают нейтральный fallback-текст
    // в UI, а не пустой экран.
    public string InteractionDescription = string.Empty;

    // ПР-09: что увидели при исследовании — строка карточки итога.
    public string ResearchResultText = string.Empty;

    public string TravelTargetName =>
        IsWaypoint ? "точка маршрута" :
        IsDiscovered ? Name : RegionName;

    public LocationData(
        string id,
        string name,
        double travelHoursFromCapital,
        string threat,
        double explorationHours = 0.0,
        int rewardArmyGold = 0,
        int rewardArmySupply = 0)
    {
        Id = id;
        Name = name;
        TravelHoursFromCapital = travelHoursFromCapital;
        Threat = threat;
        ExplorationHours = explorationHours;
        RewardArmyGold = rewardArmyGold;
        RewardArmySupply = rewardArmySupply;
        IsDiscovered = true;
        IsExplored = false;
        IsVisibleOnMap = true;
        IsWaypoint = false;
    }

    public void AssignToRegion(
        string regionId,
        string regionName,
        int mapSlotIndex,
        float mapXPercent,
        float mapYPercent,
        double travelHoursFromCapital)
    {
        RegionId = regionId;
        RegionName = regionName;
        MapSlotIndex = mapSlotIndex;
        MapXPercent = mapXPercent;
        MapYPercent = mapYPercent;
        TravelHoursFromCapital = travelHoursFromCapital;
        IsDiscovered = false;
        IsVisibleOnMap = false;
        IsWaypoint = false;
    }
}

[Serializable]
public class ExpeditionData
{
    public bool IsActive;
    public string CommanderId;
    public string LocationId;
    public List<string> FighterIds = new List<string>();
    // ПР-06А: свита — 0–1 небоевой специалист; в бой не идёт, ест из
    // припасов похода, дома его функции на время похода выключаются.
    public List<string> RetinueIds = new List<string>();
    public CommanderState Phase;
    public int RemainingRouteCells;
    public int RouteLengthCells;
    public float CurrentMapXPercent;
    public float CurrentMapYPercent;
    public float TargetMapXPercent;
    public float TargetMapYPercent;
    public bool IsScoutingTarget;
    public int RouteIndex;
    public double RouteDelayHoursRemaining;
    public List<MapPointData> Route = new List<MapPointData>();
    public ExpeditionActivityData ActiveActivity;

    // ПР-09: выбранные на эту ночь действия стоянки (CampRest).
    public CampNightData CampNight = new CampNightData();

    public bool HasTimedActivity => ActiveActivity != null;
    public bool IsLocationResearchInProgress =>
        ActiveActivity != null &&
        ActiveActivity.Kind == ExpeditionActivityKind.LocationResearch;
    public bool IsRoadStopInProgress =>
        ActiveActivity != null &&
        ActiveActivity.Kind == ExpeditionActivityKind.RoadStop;

    // Значимое происшествие не меняет канонические состояния командира.
    // Это отдельное состояние экспедиции: она ждёт решения игрока.
    public ExpeditionDecisionOccurrence PendingDecision;
    public List<string> UsedDecisionIds = new List<string>();

    public List<MapPointData> LastTravelPoints = new List<MapPointData>();
    public CommanderState LastTravelStartedPhase;
    public string LastTravelTargetLocationId;
    public float LastTravelTargetXPercent;
    public float LastTravelTargetYPercent;

    public bool HasInterruptedRoute;
    public CommanderState InterruptedPhase;
    public string InterruptedTargetLocationId;
    public float InterruptedTargetXPercent;
    public float InterruptedTargetYPercent;

    // 22.11.2026: точка, куда игрок приказал идти, и место приказа. Прибытие
    // в место засчитывается, только если герой дошёл до точки вплотную
    // (WorldMapNavigation.ReachedOrderPoint); иначе — остановка рядом.
    public bool HasOrderTarget;
    public string OrderTargetLocationId;
    public float OrderTargetXPercent;
    public float OrderTargetYPercent;

    public void SetOrderTarget(string locationId, float xPercent, float yPercent)
    {
        HasOrderTarget = true;
        OrderTargetLocationId = locationId;
        OrderTargetXPercent = WorldMapNavigation.ClampMapX(xPercent);
        OrderTargetYPercent = WorldMapNavigation.ClampMapY(yPercent);
    }
}

[Serializable]
public class GameState
{
    private const string RouteWaypointId = "__route_waypoint";
    public const int ExpeditionFighterSlots = 4;

    // Внешний мост к реальным боевым характеристикам (UnitDatabase/BattleSandbox).
    // Основная игра назначает его при старте; без назначения все расчёты
    // защиты остаются на legacy-поле FighterData.DefensePower.
    public static IUnitStatsProvider UnitStatsProvider { get; set; }

    public int WorldSeed;
    public int Day;
    public int ConsecutiveExpeditionSupplyShortageDays;

    public int ArmySupply;
    public int ArmyGold;

    public string SelectedCommanderId;
    public List<CommanderData> Commanders;
    public List<FighterData> Fighters;
    public List<LocationData> Locations;
    public ExpeditionData ActiveExpedition;

    // Флаги, знания, отношения и история проверок диалогов/Encounter —
    // см. §8, §18 производственной инструкции по качествам и проверкам.
    public NarrativeStateData Narrative;

    // Сколько раз каждый Encounter стартовал/завершился и когда — отдельно
    // от Narrative.Flags: это счётчики появления сцены, а не состояние мира.
    // См. EncounterRuntimeState.cs, §18, §64 инструкции по Encounter-системе.
    public EncounterRuntimeStateData Encounters;

    // ПР-05: что выбрано при старте (режим, командир, начальное состояние,
    // версия контента, seed). Фиксируется CampaignSetup и сохраняется вместе
    // с кампанией.
    public CampaignConfiguration Configuration;

    // ПР-06А: люди партии (PeopleService) — герой, бойцы, свита, наёмники.
    public PeopleState People;

    // ПР-07А-1: подготовленный состав похода (ExpeditionPreparation) —
    // один выбор для экрана героя и карты; переживает save/load.
    public ExpeditionPreparationData Preparation = new ExpeditionPreparationData();

    // ПР-08: вещи с владельцем (ItemService).
    public InventoryData Inventory = new InventoryData();

    // ПР-11: история значимых событий (Chronicle).
    public ChronicleData Chronicle = new ChronicleData();

    // Канон v1.48 §27: уровень, опыт, практика компетенций и выборы развития
    // Командира и постоянных бойцов (CharacterProgressionService).
    public ProgressionStateData Progression = new ProgressionStateData();

    // ПР-12К (канон v1.53 §28.9): временный лагерь у поселения. null — лагеря
    // нет (в сохранении наличие отмечает CampaignSaveData.HasSettlementCamp).
    public SettlementCampData SettlementCamp;

    // ПР-12К (канон v1.53 §28.3): исследуемые места — изменения каждого места
    // и текущий слой исследования.
    public LocalExplorationStateData LocalExploration = new LocalExplorationStateData();

    // 12Т: посещаемые поселения — выбранный профиль каждого места, кошельки
    // и остатки торговцев, предложения корчмы, доски и поручения
    // (SettlementService).
    public SettlementsStateData Settlements = new SettlementsStateData();
    // Бриф правок (19 пунктов) п. 13: накопленные часы голода до следующей
    // потери HP героя (Hunger).
    public double HungerHours;

    // Бриф исправлений п. 6, 9: фактически выданные награды (RewardFeed).
    public RewardLogData Rewards = new RewardLogData();

    // Канон v1.58 §9.9: карта «Свободной игры», сгенерированная для этой
    // партии. Пусто (или поддельный объект JsonUtility) — авторский мир.
    public GeneratedWorldMap GeneratedMap;

    public bool HasGeneratedMap => GeneratedMap != null && GeneratedMap.IsValid;

    // Бриф правок (19 пунктов) п. 1: исследованная местность (туман войны) —
    // отдельно от известных объектов (WorldMapFog).
    public WorldMapFogData Fog;

    // Бриф «Живое население» (19.11.2026): жизнь групп мира этой партии —
    // составы и HP, занятия, контакты, источники, знание игрока
    // (WorldPopulationService). null у партий до слоя — заводится один раз.
    public WorldPopulationStateData Population;

    // Канонический поход: командир + от 0 до ExpeditionFighterSlots бойцов.
    // Без активной экспедиции возвращается расход на максимальный состав —
    // это оценка "худшего случая" для отображения запаса снабжения.
    public int ExpeditionSupplyConsumption
    {
        get
        {
            if (HasActiveExpedition)
            {
                int retinue = ActiveExpedition.RetinueIds != null ? ActiveExpedition.RetinueIds.Count : 0;
                return ActiveExpedition.FighterIds.Count + retinue + 1;
            }

            return ExpeditionFighterSlots + 1;
        }
    }

    public int FullSupplyDays
    {
        get
        {
            int dailyConsumption = ExpeditionSupplyConsumption;
            return dailyConsumption > 0 ? ArmySupply / dailyConsumption : 0;
        }
    }

    public bool HasActiveExpedition =>
        ActiveExpedition != null && ActiveExpedition.IsActive;

    public bool HasPendingExpeditionDecision =>
        HasActiveExpedition &&
        ActiveExpedition.PendingDecision != null;

    public bool CanCancelPreparedExpedition =>
        HasActiveExpedition &&
        ActiveExpedition.Phase == CommanderState.TravellingToLocation &&
        !HasPendingExpeditionDecision &&
        !ActiveExpedition.HasTimedActivity &&
        !ContinuousSimulationSystem.HasExpeditionStartedMoving(this);

    public bool CanResearchActiveLocation
    {
        get
        {
            if (!HasActiveExpedition || HasPendingExpeditionDecision)
                return false;

            ExpeditionData expedition = ActiveExpedition;
            if (expedition.Phase != CommanderState.AtLocation ||
                expedition.HasTimedActivity)
            {
                return false;
            }

            LocationData location = FindLocation(expedition.LocationId);
            return location != null &&
                   !location.IsWaypoint &&
                   location.ExplorationHours > 0.0 &&
                   !location.IsExplored &&
                   ArmySupply >= ExpeditionSupplyConsumption;
        }
    }

    public void CreateNewGame(
        int? worldSeed = null,
        IReadOnlyList<WorldMapLocationTemplateData> locationTemplates = null,
        WorldMapDefinitionData worldDefinition = null)
    {
        WorldSeed = worldSeed ?? Guid.NewGuid().GetHashCode();
        GeneratedMap = null;
        Fog = null;
        Population = null;
        // Канон v1.59: режим один — свободная игра. CampaignSetup дополняет
        // конфигурацию (ID партии, командир); партия, созданная напрямую
        // (тесты, инструменты), тоже остаётся свободной игрой.
        Configuration = new CampaignConfiguration
        {
            CrisisId = CampaignStartOptions.FreePlayId,
            CommanderProfileId = CampaignStartOptions.PlaceholderCommanderId,
            StartingConditionId = CampaignStartOptions.RoadCampStartId,
            WorldSeed = WorldSeed
        };

        // AM-02/AM-07.5 (канон v1.35, §9.9): если авторский мир подключён
        // (через WorldMapDatabaseAsset.ActiveWorld на стороне UI), география
        // берётся из него — WorldSeed остаётся только для наполнения
        // (расстановка допустимых малых локаций по слотам). Без авторского
        // мира — сплошная открытая местность, а не скрытая процедурная
        // генерация (см. WorldMapNavigation.ConfigureDefaultTerrain).
        if (worldDefinition != null && worldDefinition.IsValid)
            WorldMapNavigation.ConfigureFromDefinition(worldDefinition);
        else
            WorldMapNavigation.ConfigureDefaultTerrain();
        Day = 1;
        ConsecutiveExpeditionSupplyShortageDays = 0;
        ArmySupply = 0;
        ArmyGold = 0;

        // Единственный постоянный герой-командир. Имя и конкретная биография
        // ещё открыты в NARRATIVE, поэтому здесь используется нейтральный placeholder.
        CommanderData commander = new CommanderData(
            "commander",
            "Командир",
            "Командир",
            1,
            0);
        Commanders = new List<CommanderData> { commander };
        SelectedCommanderId = commander.Id;

        // Канон v1.59: бойцов на старте нет — герой начинает один, отряд
        // собирается наймом (HireService). Прежние бойцы исходного Дома —
        // неактивные заготовки (CharacterTemplates).
        Fighters = new List<FighterData>();

        IReadOnlyList<WorldMapLocationTemplateData> sourceTemplates =
            locationTemplates != null && locationTemplates.Count > 0
                ? locationTemplates
                : WorldMapLocationDefaults.Create();

        // AM-04 (канон v1.33, §9.9): расстановка вынесена в отдельный чистый
        // сервис — GameState создаёт кампанию и вызывает его, но больше не
        // отвечает за то, как выбираются точки Fixed/Anchored локаций.
        Locations = WorldMapPopulationService.Populate(
            WorldSeed,
            sourceTemplates,
            worldDefinition != null ? worldDefinition.SpawnSlots : null);
        ActiveExpedition = null;
        Narrative = new NarrativeStateData();
        Encounters = new EncounterRuntimeStateData();

        // ПР-06А: люди партии — на старте только Командир.
        People = PeopleService.CreateDefaults(this);

        // ПР-08: стартовое снаряжение героя.
        Inventory = new InventoryData();
        ItemService.EnsureInventory(this);

        Progression = new ProgressionStateData();
        CharacterProgressionService.EnsureState(this);
    }

    public CommanderData GetSelectedCommander()
    {
        return FindCommander(SelectedCommanderId);
    }

    public CommanderData FindCommander(string commanderId)
    {
        if (Commanders == null)
            return null;

        foreach (CommanderData commander in Commanders)
        {
            if (commander.Id == commanderId)
                return commander;
        }
        return null;
    }

    public LocationData FindLocation(string locationId)
    {
        if (string.IsNullOrEmpty(locationId) || Locations == null)
            return null;

        foreach (LocationData location in Locations)
        {
            if (location.Id == locationId)
                return location;
        }
        return null;
    }

    public FighterData FindFighter(string fighterId)
    {
        if (Fighters == null)
            return null;

        foreach (FighterData fighter in Fighters)
        {
            if (fighter.Id == fighterId)
                return fighter;
        }
        return null;
    }

    public bool IsFighterInActiveExpedition(string fighterId)
    {
        return HasActiveExpedition &&
               ActiveExpedition.FighterIds.Contains(fighterId);
    }

    public List<string> GetCommanderNames()
    {
        List<string> names = new List<string>();
        if (Commanders == null)
            return names;

        foreach (CommanderData commander in Commanders)
            names.Add(commander.Name);
        return names;
    }

    public bool SelectCommanderByName(string commanderName)
    {
        if (HasActiveExpedition || Commanders == null || Commanders.Count != 1)
            return false;

        CommanderData commander = Commanders[0];
        if (commander.Name != commanderName)
            return false;

        SelectedCommanderId = commander.Id;
        return true;
    }

    public bool TryStartExpedition(
        string locationId,
        List<string> selectedFighterIds,
        out string resultMessage,
        string retinueId = null)
    {
        if (HasActiveExpedition)
        {
            resultMessage = "Нельзя отправить вторую экспедицию: один поход уже активен.";
            return false;
        }

        LocationData location = FindLocation(locationId);
        if (location == null || location.IsWaypoint)
        {
            resultMessage = "Не удалось найти выбранную локацию.";
            return false;
        }

        return TryStartExpeditionToMapPoint(
            location.MapXPercent,
            location.MapYPercent,
            location.Id,
            false,
            selectedFighterIds,
            out resultMessage,
            retinueId);
    }

    public bool TryStartExpeditionToMapPoint(
        float targetXPercent,
        float targetYPercent,
        string locationId,
        bool isScoutingTarget,
        List<string> selectedFighterIds,
        out string resultMessage,
        string retinueId = null)
    {
        if (HasActiveExpedition)
        {
            resultMessage = "Нельзя отправить вторую экспедицию: один поход уже активен.";
            return false;
        }

        // ПР-07А-1: бойцы и свита проверяются вместе, до любых изменений —
        // ошибка свиты не отправляет бойцов без неё.
        if (!ValidateExpeditionFighters(selectedFighterIds, out resultMessage) ||
            !ExpeditionPreparation.Validate(this, selectedFighterIds, retinueId, out resultMessage))
            return false;

        CommanderData commander = GetSelectedCommander();
        if (commander == null)
        {
            resultMessage = "Не удалось найти постоянного командира.";
            return false;
        }

        LocationData location = FindLocation(locationId);
        if (location == null)
        {
            location = GetOrCreateRouteWaypoint(targetXPercent, targetYPercent);
            isScoutingTarget = false;
        }

        List<MapPointData> route = WorldMapNavigation.FindHeroPath(
            WorldMapNavigation.CapitalXPercent,
            WorldMapNavigation.CapitalYPercent,
            targetXPercent,
            targetYPercent);
        int routeCells = WorldMapNavigation.CalculateRouteCells(route);

        if (route.Count < 2 || routeCells <= 0)
        {
            resultMessage = "До выбранной точки нельзя построить доступный маршрут.";
            return false;
        }

        ExpeditionData expedition = new ExpeditionData
        {
            IsActive = true,
            CommanderId = commander.Id,
            LocationId = location.Id,
            Phase = CommanderState.TravellingToLocation,
            RemainingRouteCells = routeCells,
            RouteLengthCells = routeCells,
            CurrentMapXPercent = route[0].XPercent,
            CurrentMapYPercent = route[0].YPercent,
            TargetMapXPercent = route[route.Count - 1].XPercent,
            TargetMapYPercent = route[route.Count - 1].YPercent,
            IsScoutingTarget = isScoutingTarget,
            RouteIndex = 0,
            RouteDelayHoursRemaining = 0.0,
            Route = route,
            ActiveActivity = null,
            PendingDecision = null,
            HasInterruptedRoute = false
        };
        expedition.SetOrderTarget(location.Id, targetXPercent, targetYPercent);

        // Порядок мест задаёт игрок (подготовка), а не порядок списка бойцов.
        expedition.FighterIds.AddRange(selectedFighterIds);
        if (!string.IsNullOrEmpty(retinueId))
            expedition.RetinueIds.Add(retinueId);

        ConsecutiveExpeditionSupplyShortageDays = 0;
        ActiveExpedition = expedition;
        ExpeditionPreparation.RememberExpeditionRoster(this);
        commander.State = CommanderState.TravellingToLocation;
        FeatureDispatcher.Raise(new FeatureEvent { Trigger = FeatureTrigger.ExpeditionStarted, State = this, LocationId = location.Id });

        string destinationText = location.IsWaypoint
            ? "выбранную точку"
            : "локацию «" + location.Name + "»";

        // Канонический состав похода — 0-4 бойца, не всегда четыре
        // (KINGDOM_SURVIVAL_GAME_CONCEPT_CANON v1.25): формулировка не
        // должна называть конкретное число, которого может и не быть.
        int fighterCount = expedition.FighterIds.Count;
        string partyText = fighterCount > 0
            ? commander.Name + " и " + fighterCount + " " + GetFighterCountWord(fighterCount) +
              " получили приказ двигаться в " + destinationText
            : commander.Name + " получил приказ двигаться в " + destinationText + " один";

        resultMessage =
            partyText + ". Остальные бойцы остаются в поселении. " +
            "До начала фактического движения приказ можно отменить или изменить.";
        return true;
    }

    public bool TryChangeExpeditionRoute(
        float targetXPercent,
        float targetYPercent,
        string locationId,
        out string resultMessage)
    {
        resultMessage = "Не удалось изменить маршрут.";

        if (!HasActiveExpedition)
        {
            resultMessage = "Сейчас нет активной экспедиции.";
            return false;
        }
        if (HasPendingExpeditionDecision)
        {
            resultMessage = "Сначала требуется принять обязательное решение.";
            return false;
        }
        if (ActiveExpedition.IsLocationResearchInProgress)
        {
            resultMessage = "Нельзя менять маршрут во время начатого исследования.";
            return false;
        }

        CommanderData commander = FindCommander(ActiveExpedition.CommanderId);
        if (commander == null)
        {
            resultMessage = "Не удалось определить командира экспедиции.";
            return false;
        }

        LocationData location = FindLocation(locationId);
        if (location == null)
            location = GetOrCreateRouteWaypoint(targetXPercent, targetYPercent);

        List<MapPointData> route = WorldMapNavigation.FindHeroPath(
            ActiveExpedition.CurrentMapXPercent,
            ActiveExpedition.CurrentMapYPercent,
            targetXPercent,
            targetYPercent);
        int routeCells = WorldMapNavigation.CalculateRouteCells(route);

        if (route.Count < 2 || routeCells <= 0)
        {
            resultMessage = "Новая цель совпадает с текущей позицией или недоступна.";
            return false;
        }

        ActiveExpedition.LocationId = location.Id;
        ActiveExpedition.SetOrderTarget(location.Id, targetXPercent, targetYPercent);
        ActiveExpedition.Phase = CommanderState.TravellingToLocation;
        CancelRoadActivity(ActiveExpedition);
        ActiveExpedition.RemainingRouteCells = routeCells;
        ActiveExpedition.RouteLengthCells = routeCells;
        ActiveExpedition.Route = route;
        ActiveExpedition.RouteIndex = 0;
        ActiveExpedition.RouteDelayHoursRemaining = 0.0;
        ActiveExpedition.TargetMapXPercent = route[route.Count - 1].XPercent;
        ActiveExpedition.TargetMapYPercent = route[route.Count - 1].YPercent;
        ActiveExpedition.IsScoutingTarget = false;
        ActiveExpedition.HasInterruptedRoute = false;
        ActiveExpedition.LastTravelPoints.Clear();

        commander.State = CommanderState.TravellingToLocation;
        resultMessage = location.IsWaypoint
            ? "Маршрут изменён. Отряд направляется к новой точке от текущей позиции."
            : "Маршрут изменён. Отряд направляется к локации «" + location.Name +
              "» от текущей позиции.";
        return true;
    }

    public bool TryCancelPreparedExpedition(out string resultMessage)
    {
        if (!CanCancelPreparedExpedition)
        {
            resultMessage = "Отменить отправку уже нельзя. Используйте приказ о возвращении.";
            return false;
        }

        CommanderData commander = FindCommander(ActiveExpedition.CommanderId);
        if (commander == null)
        {
            resultMessage = "Не удалось определить данные экспедиции.";
            return false;
        }

        commander.State = CommanderState.InCastle;
        ActiveExpedition.IsActive = false;
        ActiveExpedition = null;
        ConsecutiveExpeditionSupplyShortageDays = 0;

        resultMessage =
            "Приказ на отправку отменён. " + commander.Name +
            " и выбранные бойцы остаются в поселении. Стратегическое время не продвинулось.";
        return true;
    }

    public bool TryStartLocationResearch(out string resultMessage)
    {
        resultMessage = "Исследование сейчас недоступно.";

        if (!HasActiveExpedition || HasPendingExpeditionDecision)
            return false;

        ExpeditionData expedition = ActiveExpedition;
        LocationData location = FindLocation(expedition.LocationId);

        if (location == null ||
            location.IsWaypoint ||
            expedition.Phase != CommanderState.AtLocation ||
            expedition.HasTimedActivity ||
            location.ExplorationHours <= 0.0 ||
            location.IsExplored)
        {
            return false;
        }

        int requiredSupply = ExpeditionSupplyConsumption;
        if (ArmySupply < requiredSupply)
        {
            resultMessage =
                "Для исследования нужен достаточный запас припасов. Требуется: " +
                requiredSupply + ".";
            return false;
        }

        expedition.ActiveActivity = new ExpeditionActivityData
        {
            Id = "research:" + location.Id,
            DisplayName = "ИССЛЕДОВАНИЕ",
            Kind = ExpeditionActivityKind.LocationResearch,
            LocationId = location.Id,
            TotalHours = location.ExplorationHours,
            RemainingHours = location.ExplorationHours,
            RewardArmyGold = location.RewardArmyGold,
            RewardArmySupply = location.RewardArmySupply
        };

        resultMessage =
            "Отряд начал исследование локации «" + location.Name +
            "». Требуется времени: " +
            ContinuousExpeditionCommands.FormatHours(location.ExplorationHours) +
            ". До завершения исследования приказ о возвращении недоступен.";
        return true;
    }

    public bool TryStartRoadActivity(
        string activityId,
        string displayName,
        double durationHours,
        int rewardArmyGold,
        int rewardArmySupply,
        out string resultMessage)
    {
        resultMessage = "Походное действие сейчас недоступно.";

        if (!HasActiveExpedition ||
            HasPendingExpeditionDecision ||
            durationHours <= 0.0 ||
            ActiveExpedition.HasTimedActivity)
        {
            return false;
        }

        ExpeditionData expedition = ActiveExpedition;
        if (expedition.Phase != CommanderState.TravellingToLocation &&
            expedition.Phase != CommanderState.ReturningToCastle)
        {
            return false;
        }

        expedition.ActiveActivity = new ExpeditionActivityData
        {
            Id = activityId,
            DisplayName = displayName,
            Kind = ExpeditionActivityKind.RoadStop,
            TotalHours = durationHours,
            RemainingHours = durationHours,
            RewardArmyGold = rewardArmyGold,
            RewardArmySupply = rewardArmySupply
        };

        resultMessage =
            displayName + " начат. Отряд остановится на " +
            ContinuousExpeditionCommands.FormatHours(durationHours) +
            " и затем автоматически продолжит маршрут.";
        return true;
    }

    public bool TryOrderReturn(out string resultMessage)
    {
        if (!HasActiveExpedition)
        {
            resultMessage = "Сейчас нет активной экспедиции.";
            return false;
        }
        if (HasPendingExpeditionDecision)
        {
            resultMessage =
                "Экспедиция ждёт решения по значимому происшествию. Сначала выберите вариант.";
            return false;
        }
        if (ActiveExpedition.IsLocationResearchInProgress)
        {
            resultMessage = "Исследование уже начато. Сначала дождитесь его завершения.";
            return false;
        }
        if (CanCancelPreparedExpedition)
        {
            resultMessage =
                "Отряд ещё не начал движение. Нажатие на дом отменяет отправку.";
            return false;
        }
        if (ActiveExpedition.Phase == CommanderState.ReturningToCastle)
        {
            resultMessage = "Экспедиция уже возвращается в поселение.";
            return false;
        }

        CommanderData commander = FindCommander(ActiveExpedition.CommanderId);
        if (commander == null)
        {
            resultMessage = "Не удалось определить данные экспедиции.";
            return false;
        }

        List<MapPointData> returnRoute = WorldMapNavigation.FindPath(
            ActiveExpedition.CurrentMapXPercent,
            ActiveExpedition.CurrentMapYPercent,
            WorldMapNavigation.CapitalXPercent,
            WorldMapNavigation.CapitalYPercent);
        int returnCells = Math.Max(
            1,
            WorldMapNavigation.CalculateRouteCells(returnRoute));

        ActiveExpedition.Phase = CommanderState.ReturningToCastle;
        CancelRoadActivity(ActiveExpedition);
        ActiveExpedition.RemainingRouteCells = returnCells;
        ActiveExpedition.RouteLengthCells = returnCells;
        ActiveExpedition.Route = returnRoute;
        ActiveExpedition.RouteIndex = 0;
        ActiveExpedition.RouteDelayHoursRemaining = 0.0;
        ActiveExpedition.TargetMapXPercent = WorldMapNavigation.CapitalXPercent;
        ActiveExpedition.TargetMapYPercent = WorldMapNavigation.CapitalYPercent;
        ActiveExpedition.HasInterruptedRoute = false;
        ActiveExpedition.LastTravelPoints.Clear();
        commander.State = CommanderState.ReturningToCastle;

        resultMessage =
            commander.Name + " получил приказ возвращаться. Расчётное время пути: " +
            ContinuousSimulationSystem.FormatTravelTime(returnRoute) + ".";
        return true;
    }

    public string CompleteExpeditionReturn()
    {
        if (ActiveExpedition == null)
            return "Походные запасы не переданы: данные экспедиции отсутствуют.";

        // ПР-08 (решение пользователя 25.09.2026): припасы и золото похода
        // при возвращении не передаются в Дом — остаются у отряда до
        // следующего выхода.
        CommanderData commander = FindCommander(ActiveExpedition.CommanderId);
        ConsecutiveExpeditionSupplyShortageDays = 0;

        if (commander != null)
            commander.State = CommanderState.InCastle;

        ActiveExpedition.ActiveActivity = null;
        ActiveExpedition.PendingDecision = null;
        ActiveExpedition.HasInterruptedRoute = false;
        // ПР-07А-1: вернувшийся состав — основа следующей подготовки.
        // 12Е-4: особенности узнают о возвращении (пока поход ещё известен).
        FeatureDispatcher.Raise(new FeatureEvent { Trigger = FeatureTrigger.ReturnedHome, State = this, LocationId = ActiveExpedition.LocationId });
        ExpeditionPreparation.RememberExpeditionRoster(this);
        ActiveExpedition.IsActive = false;

        return "Припасы остаются у отряда: " + ArmySupply + ".";
    }

    public LocationData FindFirstHiddenLocationAlongLastTravel()
    {
        if (!HasActiveExpedition ||
            ActiveExpedition.LastTravelPoints == null ||
            ActiveExpedition.LastTravelPoints.Count == 0)
        {
            return null;
        }

        foreach (MapPointData point in ActiveExpedition.LastTravelPoints)
        {
            foreach (LocationData location in Locations)
            {
                if (location.IsWaypoint || location.IsVisibleOnMap || location.RevealedByFog)
                    continue;

                if (WorldMapNavigation.IsWithinDiscoveryRadius(
                        point.XPercent,
                        point.YPercent,
                        location.MapXPercent,
                        location.MapYPercent))
                {
                    return location;
                }
            }
        }
        return null;
    }

    public bool StopAtDiscoveredLocation(
        LocationData location,
        out string resultMessage)
    {
        resultMessage = "Не удалось остановиться у обнаруженной локации.";
        if (!HasActiveExpedition || location == null || location.IsWaypoint)
            return false;

        ExpeditionData expedition = ActiveExpedition;
        CommanderData commander = FindCommander(expedition.CommanderId);
        if (commander == null)
            return false;

        expedition.HasInterruptedRoute = true;
        expedition.InterruptedPhase = expedition.LastTravelStartedPhase;
        expedition.InterruptedTargetLocationId = expedition.LastTravelTargetLocationId;
        expedition.InterruptedTargetXPercent = expedition.LastTravelTargetXPercent;
        expedition.InterruptedTargetYPercent = expedition.LastTravelTargetYPercent;

        location.IsVisibleOnMap = true;
        location.IsDiscovered = true;
        location.RegionName = GetRegionName(location.MapXPercent, location.MapYPercent);
        location.TravelHoursFromCapital =
            ContinuousSimulationSystem.CalculateTravelHours(
                WorldMapNavigation.FindPath(
                    WorldMapNavigation.CapitalXPercent,
                    WorldMapNavigation.CapitalYPercent,
                    location.MapXPercent,
                    location.MapYPercent));

        // 12И (канон v1.50 §9): отряд останавливается там, где заметил место,
        // а не переносится к нему скачком — фигура на карте не прыгает.
        expedition.LocationId = location.Id;
        expedition.Phase = CommanderState.AtLocation;
        expedition.TargetMapXPercent = location.MapXPercent;
        expedition.TargetMapYPercent = location.MapYPercent;
        expedition.RemainingRouteCells = 0;
        expedition.RouteLengthCells = 0;
        expedition.RouteIndex = 0;
        expedition.RouteDelayHoursRemaining = 0.0;
        expedition.ActiveActivity = null;
        expedition.Route = new List<MapPointData>
        {
            new MapPointData(expedition.CurrentMapXPercent, expedition.CurrentMapYPercent)
        };
        expedition.LastTravelPoints.Clear();
        commander.State = CommanderState.AtLocation;

        resultMessage =
            "Вы обнаружили локацию «" + location.Name + "». Отряд остановился у неё.";
        return true;
    }

    public bool TryResumeInterruptedRoute(out string resultMessage)
    {
        resultMessage = "Прерванного маршрута больше нет.";
        if (!HasActiveExpedition || !ActiveExpedition.HasInterruptedRoute)
            return false;

        ExpeditionData expedition = ActiveExpedition;
        CommanderData commander = FindCommander(expedition.CommanderId);
        if (commander == null)
            return false;

        CommanderState resumePhase = expedition.InterruptedPhase;
        string targetLocationId = expedition.InterruptedTargetLocationId;
        float targetX = expedition.InterruptedTargetXPercent;
        float targetY = expedition.InterruptedTargetYPercent;

        List<MapPointData> route = WorldMapNavigation.FindHeroPath(
            expedition.CurrentMapXPercent,
            expedition.CurrentMapYPercent,
            targetX,
            targetY);
        int routeCells = WorldMapNavigation.CalculateRouteCells(route);

        expedition.HasInterruptedRoute = false;
        expedition.PendingDecision = null;

        if (route.Count < 2 || routeCells <= 0)
        {
            if (resumePhase == CommanderState.ReturningToCastle)
            {
                string delivered = CompleteExpeditionReturn();
                resultMessage = "Отряд уже дома. " + delivered;
                return true;
            }

            expedition.LocationId = targetLocationId;
            expedition.Phase = CommanderState.AtLocation;
            commander.State = CommanderState.AtLocation;
            resultMessage = "Отряд уже достиг прежней цели.";
            return true;
        }

        expedition.LocationId = targetLocationId;
        expedition.SetOrderTarget(targetLocationId, targetX, targetY);
        expedition.Phase = resumePhase == CommanderState.ReturningToCastle
            ? CommanderState.ReturningToCastle
            : CommanderState.TravellingToLocation;
        expedition.RemainingRouteCells = routeCells;
        expedition.RouteLengthCells = routeCells;
        expedition.Route = route;
        expedition.RouteIndex = 0;
        expedition.RouteDelayHoursRemaining = 0.0;
        expedition.ActiveActivity = null;
        expedition.TargetMapXPercent = route[route.Count - 1].XPercent;
        expedition.TargetMapYPercent = route[route.Count - 1].YPercent;
        expedition.LastTravelPoints.Clear();
        commander.State = expedition.Phase;

        resultMessage = expedition.Phase == CommanderState.ReturningToCastle
            ? "Отряд продолжил прерванное возвращение в поселение."
            : "Отряд продолжил прежний маршрут от обнаруженной локации.";
        return true;
    }

    public LocationData RevealLocationNear(float xPercent, float yPercent)
    {
        LocationData nearest = null;
        float nearestDistanceSquared = float.MaxValue;

        foreach (LocationData location in Locations)
        {
            if (location.IsWaypoint || location.IsVisibleOnMap)
                continue;

            if (!WorldMapNavigation.IsWithinDiscoveryRadius(
                    xPercent,
                    yPercent,
                    location.MapXPercent,
                    location.MapYPercent))
            {
                continue;
            }

            float deltaX = location.MapXPercent - xPercent;
            float deltaY = location.MapYPercent - yPercent;
            float distanceSquared = deltaX * deltaX + deltaY * deltaY;

            if (distanceSquared < nearestDistanceSquared)
            {
                nearest = location;
                nearestDistanceSquared = distanceSquared;
            }
        }

        if (nearest != null)
        {
            nearest.RegionName = GetRegionName(nearest.MapXPercent, nearest.MapYPercent);
            nearest.IsVisibleOnMap = true;
            nearest.IsDiscovered = true;
            nearest.TravelHoursFromCapital =
                ContinuousSimulationSystem.CalculateTravelHours(
                    WorldMapNavigation.FindPath(
                        WorldMapNavigation.CapitalXPercent,
                        WorldMapNavigation.CapitalYPercent,
                        nearest.MapXPercent,
                        nearest.MapYPercent));
        }
        return nearest;
    }

    public static string GetRegionName(float xPercent, float yPercent) =>
        WorldMapRegionRegistry.FindRegion(xPercent, yPercent).Name;

    // Канонический состав похода — командир и от 0 до 4 бойцов
    // (KINGDOM_SURVIVAL_GAME_CONCEPT_CANON v1.25): герой может уйти один.
    private bool ValidateExpeditionFighters(
        List<string> selectedFighterIds,
        out string resultMessage)
    {
        if (selectedFighterIds == null)
        {
            resultMessage = "Не удалось определить состав похода.";
            return false;
        }

        if (selectedFighterIds.Count > ExpeditionFighterSlots)
        {
            resultMessage =
                "В поход можно взять не больше " + ExpeditionFighterSlots +
                " бойцов. Командир входит в отряд автоматически и занимает отдельное место.";
            return false;
        }

        HashSet<string> uniqueSelectedIds = new HashSet<string>(selectedFighterIds);
        if (uniqueSelectedIds.Count != selectedFighterIds.Count)
        {
            resultMessage = "В составе экспедиции один боец указан несколько раз.";
            return false;
        }

        foreach (string fighterId in uniqueSelectedIds)
        {
            if (FindFighter(fighterId) == null)
            {
                resultMessage =
                    "В составе экспедиции найден неизвестный боец: " + fighterId + ".";
                return false;
            }

            // ПР-06А: длительно раненый не начинает новый поход.
            ResidentState resident = PeopleService.Find(this, fighterId);
            if (resident != null && resident.Injury == ResidentInjury.Recovering)
            {
                resultMessage = resident.DisplayName + " ранен(а) и восстанавливается — в поход не пойдёт.";
                return false;
            }
        }

        resultMessage = string.Empty;
        return true;
    }

    private static string GetFighterCountWord(int count)
    {
        int lastTwoDigits = count % 100;
        if (lastTwoDigits >= 11 && lastTwoDigits <= 14)
            return "бойцов";

        switch (count % 10)
        {
            case 1:
                return "боец";
            case 2:
            case 3:
            case 4:
                return "бойца";
            default:
                return "бойцов";
        }
    }

    // Герой не дошёл до места приказа вплотную (цель недостижима): он
    // остановился там, где стоит, — место не открывается.
    public LocationData StopShortOfOrderTarget()
    {
        if (!HasActiveExpedition)
            return null;
        ExpeditionData expedition = ActiveExpedition;
        LocationData waypoint = GetOrCreateRouteWaypoint(expedition.CurrentMapXPercent, expedition.CurrentMapYPercent);
        expedition.LocationId = waypoint.Id;
        expedition.HasOrderTarget = false;
        return waypoint;
    }

    private LocationData GetOrCreateRouteWaypoint(
        float xPercent,
        float yPercent)
    {
        LocationData waypoint = FindLocation(RouteWaypointId);
        if (waypoint == null)
        {
            waypoint = new LocationData(RouteWaypointId, "Точка маршрута", 0, "—");
            waypoint.IsWaypoint = true;
            Locations.Add(waypoint);
        }

        waypoint.MapXPercent = WorldMapNavigation.ClampMapX(xPercent);
        waypoint.MapYPercent = WorldMapNavigation.ClampMapY(yPercent);
        waypoint.RegionId = "waypoint";
        waypoint.RegionName = GetRegionName(waypoint.MapXPercent, waypoint.MapYPercent);
        // 12И: точку пути переставляют по десять раз в секунду, пока кнопка
        // зажата, — оценка по прямой, без второго поиска пути от Дома.
        waypoint.TravelHoursFromCapital =
            WorldMapNavigation.DistanceHexes(
                WorldMapNavigation.CapitalXPercent,
                WorldMapNavigation.CapitalYPercent,
                waypoint.MapXPercent,
                waypoint.MapYPercent) *
            WorldMapMovementRules.Current.HoursPerHex(WorldMapGameplayTerrainType.OpenGround);
        waypoint.IsVisibleOnMap = false;
        waypoint.IsDiscovered = true;
        waypoint.IsExplored = false;
        waypoint.IsWaypoint = true;
        return waypoint;
    }

    private static void CancelRoadActivity(ExpeditionData expedition)
    {
        if (expedition != null && expedition.IsRoadStopInProgress)
            expedition.ActiveActivity = null;
    }
}
