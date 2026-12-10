using System;
using System.Collections.Generic;
using KingdomSurvival.WorldMapVisual;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public partial class PrototypeUIController : MonoBehaviour
{
    // Канон v1.59: экрана Дома нет — главный экран один, карта.
    private enum MainScreen
    {
        Expeditions
    }

    private const int MaxIncidentNotificationButtons = 6;
    private const float NavigationClickCooldownSeconds = 0.18f;

    private GameState gameState;
    private MainScreen? openedScreen;
    private float lastNavigationClickTime = -NavigationClickCooldownSeconds;
    private bool callbacksRegistered;
    private bool isGameOver;
    private VisualElement interfaceRoot;

    private Button navExpeditionsButton;
    private VisualElement expeditionsScreen;

    private Label dayLabel;
    private Button timeToggleButton;

    // ПР-07А-1: выбор бойцов — не отдельное поле UI, а общий подготовленный
    // состав кампании (ExpeditionPreparation). Обёртка сохраняет прежний
    // вид обращений (Contains/Count/Add/Remove), но каждое изменение идёт
    // через атомарную команду с проверками.
    private PreparedFighterSelection selectedFighterIds => new PreparedFighterSelection(this);

    private sealed class PreparedFighterSelection : IEnumerable<string>
    {
        private readonly PrototypeUIController owner;

        public PreparedFighterSelection(PrototypeUIController owner)
        {
            this.owner = owner;
        }

        private IReadOnlyList<string> Ids => owner.gameState != null
            ? ExpeditionPreparation.GetFighterIds(owner.gameState)
            : new List<string>();

        public int Count => Ids.Count;

        public bool Contains(string personId)
        {
            foreach (string id in Ids)
            {
                if (id == personId)
                    return true;
            }
            return false;
        }

        public void Add(string personId)
        {
            if (owner.gameState != null &&
                !ExpeditionPreparation.TryAddFighter(owner.gameState, personId, out string message) &&
                !string.IsNullOrEmpty(message))
            {
                owner.AddReport(message);
            }
        }

        public void Remove(string personId)
        {
            if (owner.gameState != null &&
                !ExpeditionPreparation.TryRemove(owner.gameState, personId, out string message) &&
                !string.IsNullOrEmpty(message))
            {
                owner.AddReport(message);
            }
        }

        public void Clear()
        {
            if (owner.gameState != null && ExpeditionPreparation.CanEdit(owner.gameState))
                ExpeditionPreparation.Clear(owner.gameState);
        }

        public IEnumerator<string> GetEnumerator()
        {
            return new List<string>(Ids).GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    private Label expeditionStatusLabel;
    private VisualElement activeExpeditionCard;
    private Label activeExpeditionTitle;
    private Label activeExpeditionDetails;
    private Button researchExpeditionButton;
    private Button returnExpeditionButton;

    private ScrollView reportHistoryScroll;
    private Label reportHistoryLabel;
    private readonly List<string> reportHistory = new List<string>();
    private readonly List<bool> reportRequiresAcknowledgement = new List<bool>();
    private readonly List<bool> reportReadStates = new List<bool>();

    private VisualElement incidentNotificationStack;
    private VisualElement incidentModalOverlay;
    private Label incidentModalTitle;
    private Label incidentModalDescription;
    private Label incidentModalConsequence;
    private Button incidentUnderstoodButton;
    private VisualElement incidentModalTextColumn;
    private Button decisionOptionAButton;
    private Button decisionOptionBButton;


    private readonly List<ExpeditionIncidentOccurrence> unreadIncidents =
        new List<ExpeditionIncidentOccurrence>();

    private ExpeditionIncidentOccurrence openedIncident;
    private ExpeditionDecisionOccurrence openedDecision;

    private void OnEnable()
    {
        WorldMapVisualRuntime.ApplyMovementRules();
        UIDocument document = GetComponent<UIDocument>();
        VisualElement root = document.rootVisualElement;

        FindInterfaceElements(root);

        if (!AllRequiredElementsExist())
        {
            Debug.LogError(
                "PrototypeUIController: в Prototype_Main.uxml отсутствуют необходимые элементы.");
            enabled = false;
            return;
        }

        reportHistoryLabel.enableRichText = true;

        // Мост кампании с базой существ/бойцов: HP и боевые данные людей
        // читаются из UnitDatabase.
        if (GameState.UnitStatsProvider == null)
            GameState.UnitStatsProvider = new KingdomSurvival.UnitDatabase.UnitDatabaseStatsProvider();
        // Бриф «Живое население»: проверка существ для новых групп и
        // названия типов для подписей групп карты.
        if (GameState.UnitStatsProvider is KingdomSurvival.UnitDatabase.UnitDatabaseStatsProvider unitProvider)
        {
            WorldPopulationCatalog.Availability ??= unitProvider;
            WorldPopulationService.UnitLabelProvider ??= unitProvider.Label;
        }

        CreateDecisionChoiceButtons();
        RegisterCallbacks();
        InitializeGameMenus();
        // ПР-01: показ интерфейса больше не создаёт кампанию. Уже идущая
        // кампания (возврат в сцену) подхватывается, иначе — главное меню.
        StartOrResumeSession();
        InitializeHeroScreenUi();
        InitializeJournalUi();
        InitializeCampUi();
        InitializeNarrativeDialogueUi();
        InitializeUILayoutScreens();
#if UNITY_EDITOR
        KingdomSurvival.UILayout.UILayoutDatabaseAsset.EditedInConstructor += RefreshEditedUILayout;
#endif
    }

    private void FindInterfaceElements(VisualElement root)
    {
        interfaceRoot = root;
        navExpeditionsButton = root.Q<Button>("nav-expeditions-button");
        expeditionsScreen = root.Q<VisualElement>("expeditions-screen");

        dayLabel = root.Q<Label>("day-label");
        timeToggleButton = root.Q<Button>("time-toggle-button");

        expeditionStatusLabel = root.Q<Label>("expedition-status-label");
        FindWorldMapElements(root);

        activeExpeditionCard = root.Q<VisualElement>("active-expedition-card");
        activeExpeditionTitle = root.Q<Label>("active-expedition-title");
        activeExpeditionDetails = root.Q<Label>("active-expedition-details");
        researchExpeditionButton = root.Q<Button>("research-expedition-button");
        returnExpeditionButton = root.Q<Button>("return-expedition-button");

        reportHistoryScroll = root.Q<ScrollView>("report-history-scroll");
        reportHistoryLabel = root.Q<Label>("report-history-label");

        incidentNotificationStack =
            root.Q<VisualElement>("incident-notification-stack");
        incidentModalOverlay =
            root.Q<VisualElement>("incident-modal-overlay");
        incidentModalTitle = root.Q<Label>("incident-modal-title");
        incidentModalDescription = root.Q<Label>("incident-modal-description");
        incidentModalConsequence = root.Q<Label>("incident-modal-consequence");
        incidentUnderstoodButton = root.Q<Button>("incident-understood-button");
        incidentModalTextColumn =
            root.Q<VisualElement>(className: "incident-modal-text-column");

    }

    private bool AllRequiredElementsExist()
    {
        return
            navExpeditionsButton != null &&
            expeditionsScreen != null &&
            dayLabel != null &&
            timeToggleButton != null &&
            expeditionStatusLabel != null &&
            WorldMapElementsExist() &&
            activeExpeditionCard != null &&
            activeExpeditionTitle != null &&
            activeExpeditionDetails != null &&
            researchExpeditionButton != null &&
            returnExpeditionButton != null &&
            reportHistoryScroll != null &&
            reportHistoryLabel != null &&
            incidentNotificationStack != null &&
            incidentModalOverlay != null &&
            incidentModalTitle != null &&
            incidentModalDescription != null &&
            incidentModalConsequence != null &&
            incidentUnderstoodButton != null &&
            incidentModalTextColumn != null;
    }

    private void CreateDecisionChoiceButtons()
    {
        decisionOptionAButton = new Button(OnDecisionOptionAClicked);
        decisionOptionAButton.AddToClassList("incident-understood-button");
        decisionOptionAButton.text = "Вариант 1";
        decisionOptionAButton.style.width = 360;
        decisionOptionAButton.style.height = 54;
        decisionOptionAButton.style.alignSelf = Align.FlexStart;

        decisionOptionBButton = new Button(OnDecisionOptionBClicked);
        decisionOptionBButton.AddToClassList("incident-understood-button");
        decisionOptionBButton.text = "Вариант 2";
        decisionOptionBButton.style.width = 360;
        decisionOptionBButton.style.height = 54;
        decisionOptionBButton.style.alignSelf = Align.FlexStart;

        incidentModalTextColumn.Add(decisionOptionAButton);
        incidentModalTextColumn.Add(decisionOptionBButton);
    }

    private void StartNewGame()
    {
        StartNewGame(new CampaignSetup());
    }

    // ПР-05: кампания создаётся из проверенного выбора (CampaignSetup) и
    // фиксирует свою конфигурацию в GameState.Configuration.
    private void StartNewGame(CampaignSetup setup)
    {
        // Правила движения и времени (время идёт само, темп, скорость) — из
        // ассета настроек и для новой партии: раньше они подхватывались
        // только при загрузке сохранения, и в новой партии часы мира вставали,
        // как только герой останавливался.
        WorldMapVisualRuntime.ApplyMovementRules();
        WorldMapDatabaseAsset mapDatabase = WorldMapVisualRuntime.LoadDatabase();

        // Канон v1.71 §9.9.1 (12Ф): карта свободной игры — авторская, из
        // «Редактора карты». Seed партии остаётся для наполнения (население,
        // встречи), географию он не меняет.
        setup.WorldSeed ??= Guid.NewGuid().GetHashCode();
        GeneratedWorldMap generatedMap = WorldMapVisualRuntime.BuildFreePlayMap(setup.WorldSeed.Value);
        setup.MapHexesAcross = generatedMap.HexesAcross;

        GameState created = setup.CreateCampaign(
            mapDatabase != null
                ? mapDatabase.BuildRuntimeLocationTemplates()
                : null,
            mapDatabase != null && mapDatabase.ActiveWorld != null
                ? mapDatabase.ActiveWorld.ToData()
                : null,
            generatedMap);

        CampaignSession.Begin(created);
        gameState = created;

        if (quickExpeditionPopup != null)
            BindQuickExpeditionPopup();

        isGameOver = false;
        lastNavigationClickTime = -NavigationClickCooldownSeconds;
        unreadIncidents.Clear();
        reportHistory.Clear();
        reportRequiresAcknowledgement.Clear();
        reportReadStates.Clear();
        // P08J: «НОВОЕ» — session-only UI-пометка, не сюжетный прогресс
        // (раздел 29 инструкции) — на новой игре сбрасывается вместе с
        // остальным сеансовым состоянием интерфейса.
        seenJournalRevisionIds.Clear();
        selectedJournalGoalId = null;
        ClearQueuedModals();
        ResetWorldMapSelection();
        reportHistoryLabel.text = string.Empty;

        HideIncidentModal();
        HideGameOver();

        AddReport(
            "Прототип запущен. Выберите цель на карте экспедиций — герой " +
            "отправится в путь с текущим составом отряда.");

        CloseMainScreen();
        RefreshInterface();
        FocusWorldMapOnNewGame();
    }

    // Канон v1.58–v1.59: под картой нет другого главного экрана — карта
    // всегда открыта (раньше это обеспечивал обход «свободная игра без Дома»).
    private void EnsureMapScreenOpen()
    {
        if (!openedScreen.HasValue)
            OpenScreen(MainScreen.Expeditions);
    }

    private void OpenScreen(MainScreen screen)
    {
        openedScreen = screen;

        expeditionsScreen.style.display =
            screen == MainScreen.Expeditions ? DisplayStyle.Flex : DisplayStyle.None;

        SetNavigationButtonActive(navExpeditionsButton, screen == MainScreen.Expeditions);
    }

    private void CloseMainScreen()
    {
        openedScreen = null;
        expeditionsScreen.style.display = DisplayStyle.None;

        SetNavigationButtonActive(navExpeditionsButton, false);
    }

    private void SetNavigationButtonActive(Button button, bool isActive)
    {
        if (isActive)
            button.AddToClassList("nav-button-active");
        else
            button.RemoveFromClassList("nav-button-active");
    }

    private bool CanProcessNavigationClick()
    {
        float currentTime = Time.unscaledTime;

        if (currentTime - lastNavigationClickTime < NavigationClickCooldownSeconds)
            return false;

        lastNavigationClickTime = currentTime;
        return true;
    }

    private void OnExpeditionsNavigationClicked()
    {
        if (CanProcessNavigationClick())
            OpenScreen(MainScreen.Expeditions);
    }

    private void RegisterCallbacks()
    {
        navExpeditionsButton.clicked += OnExpeditionsNavigationClicked;

        RegisterWorldMapCallbacks();
        researchExpeditionButton.clicked += OnResearchExpeditionClicked;
        returnExpeditionButton.clicked += OnExpeditionActionClicked;
        incidentUnderstoodButton.clicked += OnIncidentUnderstoodClicked;

        callbacksRegistered = true;
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        KingdomSurvival.UILayout.UILayoutDatabaseAsset.EditedInConstructor -= RefreshEditedUILayout;
#endif
        if (!callbacksRegistered)
            return;

        navExpeditionsButton.clicked -= OnExpeditionsNavigationClicked;

        UnregisterWorldMapCallbacks();
        researchExpeditionButton.clicked -= OnResearchExpeditionClicked;
        returnExpeditionButton.clicked -= OnExpeditionActionClicked;
        incidentUnderstoodButton.clicked -= OnIncidentUnderstoodClicked;

        callbacksRegistered = false;
    }

    private void TrySendExpedition(string locationId)
    {
        if (isGameOver)
            return;

        string resultMessage;
        List<string> selectedIds = GetSelectedFighterIdsInArmyOrder();
        gameState.TryStartExpedition(locationId, selectedIds, out resultMessage,
            ExpeditionPreparation.GetRetinueId(gameState));
        AddReport(resultMessage);
        RefreshInterface();
    }

    private void OnResearchExpeditionClicked()
    {
        if (isGameOver)
            return;

        string resultMessage;
        gameState.TryStartLocationResearch(out resultMessage);
        AddReport(resultMessage);
        RefreshInterface();
    }

    private void OnExpeditionActionClicked()
    {
        string resultMessage;

        if (gameState.CanCancelPreparedExpedition)
        {
            gameState.TryCancelPreparedExpedition(out resultMessage);
        }
        else
            gameState.TryOrderReturn(out resultMessage);

        AddReport(resultMessage);
        RefreshInterface();
    }

    private int AddReport(string message, int? dayOverride = null)
    {
        if (string.IsNullOrWhiteSpace(message))
            return -1;

        int reportDay = dayOverride ?? gameState.Day;
        reportHistory.Add("День " + reportDay + "\n" + message);
        reportRequiresAcknowledgement.Add(false);
        reportReadStates.Add(true);
        // Бриф правок п. 1: текст показа собирается один раз и только из
        // последних записей (RenderRoyalReportsNewestFirst) — раньше каждое
        // донесение заново раскладывало всю историю партии.
        ScheduleRoyalReportsRefresh();

        return reportHistory.Count - 1;
    }

    private void RefreshInterface()
    {
        dayLabel.text = "День: " + gameState.Day;

        RefreshHeroScreenSupplyPanel();
        RefreshPartyResources();
        RefreshExpeditionPanel();
        RefreshIncidentNotifications();

        // P08J: Narrative-поток (завершение N09/N10) обновляет интерфейс
        // через этот метод, не через RefreshStableUiAfterStateChange — без
        // этого кнопка «Журнал •» отставала бы до следующего несвязанного
        // действия игрока.
        RefreshJournalNotificationState();
        if (IsJournalOpen)
            RefreshJournal();

        // P09-T05: та же логика, что у кнопки «Журнал •» выше — кнопка
        // «Лагерь» и содержимое открытого экрана лагеря обязаны отражать
        // состояние сразу, а не только при следующем несвязанном клике.
        RefreshCampNavButtonState();
        if (IsCampScreenOpen)
            RefreshCampScreen();

        EnsureMapScreenOpen();
    }

    private List<string> GetSelectedFighterIdsInArmyOrder()
    {
        // Порядок мест задаёт игрок (ПР-07А-1), а не порядок списка бойцов.
        return new List<string>(ExpeditionPreparation.GetFighterIds(gameState));
    }

    private string GetFighterNames(List<string> fighterIds)
    {
        List<string> names = new List<string>();

        foreach (string fighterId in fighterIds)
        {
            FighterData fighter = gameState.FindFighter(fighterId);

            if (fighter != null)
                names.Add(fighter.Name);
        }

        return names.Count > 0
            ? string.Join(", ", names)
            : "—";
    }

    private string GetFighterWord(int count)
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

    private void RefreshExpeditionPanel()
    {
        bool expeditionActive = gameState.HasActiveExpedition;
        bool awaitingDecision = gameState.HasPendingExpeditionDecision;
        bool controlsAvailable = !isGameOver;
        bool hasSelectedFighters = selectedFighterIds.Count > 0;

        RefreshWorldMapPanel();

        activeExpeditionCard.style.display =
            expeditionActive ? DisplayStyle.Flex : DisplayStyle.None;

        if (!expeditionActive)
        {
            expeditionStatusLabel.text = hasSelectedFighters
                ? "Подготовка экспедиции: выбрано бойцов — " +
                  selectedFighterIds.Count + ". Выберите цель на карте."
                : "Активная экспедиция: нет. Выберите цель на карте — герой " +
                  "может отправиться и один.";
            researchExpeditionButton.style.display = DisplayStyle.None;
            return;
        }

        ExpeditionData expedition = gameState.ActiveExpedition;
        LocationData location = gameState.FindLocation(expedition.LocationId);
        CommanderData commander = gameState.FindCommander(expedition.CommanderId);
        bool exploring = expedition.IsLocationResearchInProgress;
        bool researchImplemented = location != null && location.ExplorationHours > 0;
        string targetName = location != null
            ? location.TravelTargetName
            : expedition.IsScoutingTarget ? "точка разведки" : "выбранный сектор";

        string stateText = awaitingDecision
            ? "ожидает приказа"
            : exploring
                ? "исследует локацию"
                : expedition.IsRoadStopInProgress
                    ? expedition.ActiveActivity.DisplayName.ToLowerInvariant()
                : GetCommanderStateText(expedition.Phase);

        expeditionStatusLabel.text =
            "Активная экспедиция: " + commander.Name + " · " +
            targetName + " · " + stateText;

        activeExpeditionTitle.text =
            "ЭКСПЕДИЦИЯ: " + targetName.ToUpper();

        string currentTask;
        string timingInformation;

        if (awaitingDecision)
        {
            currentTask = "Ожидает приказа короля";
            timingInformation = "Время остановлено до решения.";
        }
        else if (exploring)
        {
            currentTask = "Исследовать локацию";
            timingInformation =
                "До завершения исследования: " +
                ContinuousExpeditionCommands.FormatHours(
                    expedition.ActiveActivity.RemainingHours);
        }
        else if (expedition.IsRoadStopInProgress)
        {
            currentTask = expedition.ActiveActivity.DisplayName;
            timingInformation =
                "До продолжения маршрута: " +
                ContinuousExpeditionCommands.FormatHours(
                    expedition.ActiveActivity.RemainingHours);
        }
        else if (expedition.Phase == CommanderState.TravellingToLocation)
        {
            currentTask = "Добраться до цели";
            timingInformation = "До цели: " +
                ContinuousExpeditionCommands.FormatHours(
                    ContinuousSimulationSystem.GetTravelHoursRemaining(gameState));
        }
        else if (expedition.Phase == CommanderState.ReturningToCastle)
        {
            currentTask = "Вернуться на стоянку";
            timingInformation = "До стоянки: " +
                ContinuousExpeditionCommands.FormatHours(
                    ContinuousSimulationSystem.GetTravelHoursRemaining(gameState));
        }
        else if (location != null && location.IsExplored)
        {
            currentTask = "Локация исследована";
            timingInformation =
                "Расстояние до стоянки: " +
                ContinuousExpeditionCommands.FormatHours(
                    location.TravelHoursFromCapital);
        }
        else if (researchImplemented)
        {
            currentTask = "Выбрать: исследовать или возвращаться";
            timingInformation =
                "Исследование займёт: " +
                ContinuousExpeditionCommands.FormatHours(
                    location.ExplorationHours);
        }
        else if (location != null)
        {
            currentTask = "Исследование этой локации пока не реализовано";
            timingInformation =
                "Расстояние до стоянки: " +
                ContinuousExpeditionCommands.FormatHours(
                    location.TravelHoursFromCapital);
        }
        else
        {
            currentTask = "Разведка сектора завершена";
            timingInformation = "Можно приказать возвращаться";
        }

        activeExpeditionDetails.text =
            "Герой: " + commander.Name + "\n" +
            "Бойцы: " + GetFighterNames(expedition.FighterIds) + "\n" +
            "Цель: " + targetName + "\n" +
            "Состояние: " + stateText + "\n" +
            "Текущая задача: " + currentTask + "\n" +
            timingInformation;

        RefreshResearchButton(
            controlsAvailable,
            awaitingDecision,
            expedition,
            location,
            researchImplemented);

        bool canCancel = gameState.CanCancelPreparedExpedition;
        bool alreadyReturning = expedition.Phase == CommanderState.ReturningToCastle;

        if (!controlsAvailable)
        {
            returnExpeditionButton.SetEnabled(false);
            returnExpeditionButton.text = "Партия завершена";
        }
        else if (awaitingDecision)
        {
            returnExpeditionButton.SetEnabled(false);
            returnExpeditionButton.text = "Сначала требуется приказ";
        }
        else if (exploring)
        {
            returnExpeditionButton.SetEnabled(false);
            returnExpeditionButton.text = "Идёт исследование";
        }
        else if (canCancel)
        {
            returnExpeditionButton.SetEnabled(true);
            returnExpeditionButton.text = "Отменить отправку";
        }
        else if (alreadyReturning)
        {
            returnExpeditionButton.SetEnabled(false);
            returnExpeditionButton.text = "Возвращение уже приказано";
        }
        else
        {
            returnExpeditionButton.SetEnabled(true);
            returnExpeditionButton.text = "Приказать возвращаться";
        }
    }

    private void RefreshResearchButton(
        bool controlsAvailable,
        bool awaitingDecision,
        ExpeditionData expedition,
        LocationData location,
        bool researchImplemented)
    {
        bool atLocation = expedition.Phase == CommanderState.AtLocation;
        bool shouldShow = atLocation && researchImplemented;

        researchExpeditionButton.style.display =
            shouldShow ? DisplayStyle.Flex : DisplayStyle.None;

        if (!shouldShow)
            return;

        if (!controlsAvailable)
        {
            researchExpeditionButton.SetEnabled(false);
            researchExpeditionButton.text = "Партия завершена";
        }
        else if (awaitingDecision)
        {
            researchExpeditionButton.SetEnabled(false);
            researchExpeditionButton.text = "Сначала требуется приказ";
        }
        else if (expedition.IsLocationResearchInProgress)
        {
            researchExpeditionButton.SetEnabled(false);
            researchExpeditionButton.text =
                "ИССЛЕДОВАНИЕ — " +
                ContinuousExpeditionCommands.FormatHours(
                    expedition.ActiveActivity.RemainingHours);
        }
        else if (location.IsExplored)
        {
            researchExpeditionButton.SetEnabled(false);
            researchExpeditionButton.text = "ИССЛЕДОВАНО";
        }
        else
        {
            researchExpeditionButton.SetEnabled(gameState.CanResearchActiveLocation);
            researchExpeditionButton.text = "ИССЛЕДОВАТЬ";
        }
    }

    private void RefreshIncidentNotifications()
    {
        incidentNotificationStack.Clear();

        if (isGameOver)
            return;

        bool hasDecision = gameState.HasPendingExpeditionDecision;
        int availableBackgroundSlots =
            hasDecision
                ? MaxIncidentNotificationButtons - 1
                : MaxIncidentNotificationButtons;

        int unreadCount = unreadIncidents.Count;

        if (unreadCount <= availableBackgroundSlots)
        {
            foreach (ExpeditionIncidentOccurrence occurrence in unreadIncidents)
                incidentNotificationStack.Add(CreateIncidentButton(occurrence));
        }
        else
        {
            int visibleIncidentCount = availableBackgroundSlots - 1;
            int hiddenCount = unreadCount - visibleIncidentCount;

            Button overflowButton =
                new Button(() => OpenIncident(unreadIncidents[0]));
            overflowButton.text = "+" + hiddenCount;
            overflowButton.tooltip =
                "Ещё " + hiddenCount + " непрочитанных происшествий";
            overflowButton.AddToClassList("incident-notification-button");
            overflowButton.AddToClassList("incident-overflow");
            incidentNotificationStack.Add(overflowButton);

            int firstVisibleIndex = unreadCount - visibleIncidentCount;

            for (int i = firstVisibleIndex; i < unreadCount; i++)
                incidentNotificationStack.Add(CreateIncidentButton(unreadIncidents[i]));
        }

        if (hasDecision)
        {
            Button decisionButton = new Button(
                () => OpenDecision(gameState.ActiveExpedition.PendingDecision));
            decisionButton.text = "!";
            decisionButton.tooltip = "Требуется приказ по экспедиции";
            decisionButton.AddToClassList("incident-notification-button");
            decisionButton.AddToClassList("incident-mixed");
            incidentNotificationStack.Add(decisionButton);
        }
    }

    private Button CreateIncidentButton(ExpeditionIncidentOccurrence occurrence)
    {
        Button button = new Button(() => OpenIncident(occurrence));
        button.text = string.Empty;
        button.tooltip = "Непрочитанное происшествие";
        button.AddToClassList("incident-notification-button");
        button.AddToClassList(GetIncidentToneClass(occurrence.Tone));
        return button;
    }

    private string GetIncidentToneClass(ExpeditionIncidentTone tone)
    {
        switch (tone)
        {
            case ExpeditionIncidentTone.Positive:
                return "incident-positive";
            case ExpeditionIncidentTone.Negative:
                return "incident-negative";
            case ExpeditionIncidentTone.Mixed:
                return "incident-mixed";
            default:
                return "incident-overflow";
        }
    }

    private void OpenIncident(ExpeditionIncidentOccurrence occurrence)
    {
        if (occurrence == null || isGameOver)
            return;

        PauseForBlockingModal();
        openedDecision = null;
        openedIncident = occurrence;
        incidentModalTitle.text =
            "ДЕНЬ " + occurrence.Day + " · " + occurrence.Title.ToUpper();
        incidentModalDescription.text = occurrence.Description;
        incidentModalConsequence.text =
            "Последствие: " + occurrence.ConsequenceText;

        incidentUnderstoodButton.style.display = DisplayStyle.Flex;
        decisionOptionAButton.style.display = DisplayStyle.None;
        decisionOptionBButton.style.display = DisplayStyle.None;
        incidentModalOverlay.style.display = DisplayStyle.Flex;

        // Бриф правок п. 15: показ — слоем диалога.

        PresentIncidentModalAsDialogue();
        RefreshTimeControlAvailability();
    }

    private void OpenDecision(ExpeditionDecisionOccurrence occurrence)
    {
        if (occurrence == null || isGameOver)
            return;

        PauseForBlockingModal();
        openedIncident = null;
        openedDecision = occurrence;

        incidentModalTitle.text =
            "ДЕНЬ " + occurrence.Day + " · " + occurrence.Title.ToUpper();
        incidentModalDescription.text = occurrence.Description;
        incidentModalConsequence.text =
            "Требуется приказ. Экспедиция не будет продвигаться, пока решение не принято.";

        decisionOptionAButton.text =
            occurrence.OptionA.Label + "\n" + occurrence.OptionA.ConsequencePreview;
        decisionOptionBButton.text =
            occurrence.OptionB.Label + "\n" + occurrence.OptionB.ConsequencePreview;

        decisionOptionAButton.SetEnabled(
            ExpeditionDecisionSystem.CanChooseOption(
                gameState,
                occurrence.OptionA.Id));
        decisionOptionBButton.SetEnabled(
            ExpeditionDecisionSystem.CanChooseOption(
                gameState,
                occurrence.OptionB.Id));

        incidentUnderstoodButton.style.display = DisplayStyle.None;
        decisionOptionAButton.style.display = DisplayStyle.Flex;
        decisionOptionBButton.style.display = DisplayStyle.Flex;
        incidentModalOverlay.style.display = DisplayStyle.Flex;

        // Бриф правок п. 15: показ — слоем диалога.

        PresentIncidentModalAsDialogue();
        RefreshTimeControlAvailability();
    }

    private void OnIncidentUnderstoodClicked()
    {
        if (activeQueuedModal != null && activeQueuedModal.Decision == null)
        {
            FinishActiveQueuedModal();
            return;
        }

        if (openedIncident == null)
        {
            HideIncidentModal();
            ResumeAfterBlockingModalIfReady();
            return;
        }

        int readIncidentId = openedIncident.Id;

        unreadIncidents.RemoveAll(
            occurrence => occurrence.Id == readIncidentId);

        AcknowledgeIncidentReport(readIncidentId);

        HideIncidentModal();
        RefreshIncidentNotifications();
        ResumeAfterBlockingModalIfReady();
    }

    private void OnDecisionOptionAClicked()
    {
        if (openedDecision == null)
            return;

        ResolveOpenedDecisionChoice(openedDecision.OptionA.Id);
    }

    private void OnDecisionOptionBClicked()
    {
        if (openedDecision == null)
            return;

        ResolveOpenedDecisionChoice(openedDecision.OptionB.Id);
    }

    private void ResolveOpenedDecisionChoice(string optionId)
    {
        string resultMessage;

        if (!ExpeditionDecisionSystem.TryApplyChoice(
                gameState,
                optionId,
                out resultMessage))
        {
            incidentModalConsequence.text = resultMessage;
            PresentIncidentModalAsDialogue();
            return;
        }

        int resultReportIndex = AddReport(resultMessage);
        StrategicSimulationResult decisionResult = new StrategicSimulationResult();

        if (decisionResult.ExpeditionReturnNotice != null)
        {
            QueueNotice(decisionResult.ExpeditionReturnNotice, resultReportIndex);
            MarkReportUnread(resultReportIndex);
        }

        if (activeQueuedModal != null)
            FinishActiveQueuedModal();
        else
            HideIncidentModal();

        RefreshInterface();
        // «Исследовать» найденное место — сразу исследование по точкам
        // (прежнее исследование по времени убрано 01.12.2026).
        if (optionId == InvestigateDiscoveredLocationOptionId && gameState != null && gameState.HasActiveExpedition &&
            TryOpenLocationInteraction(gameState.ActiveExpedition.LocationId))
            return;
        TryShowNextQueuedModal();
        ResumeAfterBlockingModalIfReady();
    }

    private const string InvestigateDiscoveredLocationOptionId = "investigate_discovered_location";

    private void HideIncidentModal()
    {
        HideEventDialogue();
        openedIncident = null;
        openedDecision = null;

        if (decisionOptionAButton != null)
            decisionOptionAButton.style.display = DisplayStyle.None;

        if (decisionOptionBButton != null)
            decisionOptionBButton.style.display = DisplayStyle.None;

        if (incidentUnderstoodButton != null)
            incidentUnderstoodButton.style.display = DisplayStyle.Flex;

        incidentModalOverlay.style.display = DisplayStyle.None;
    }

    private void HideGameOver()
    {
        isGameOver = false;
        timeToggleButton.SetEnabled(true);
    }

    private string GetDayWord(int value)
    {
        int lastTwoDigits = value % 100;

        if (lastTwoDigits >= 11 && lastTwoDigits <= 14)
            return "дней";

        switch (value % 10)
        {
            case 1:
                return "день";
            case 2:
            case 3:
            case 4:
                return "дня";
            default:
                return "дней";
        }
    }

    private string GetCommanderStateText(CommanderState state)
    {
        switch (state)
        {
            case CommanderState.InCastle:
                return "в замке";
            case CommanderState.TravellingToLocation:
                return "в пути к цели";
            case CommanderState.AtLocation:
                return "действует в локации";
            case CommanderState.ReturningToCastle:
                return "возвращается в замок";
            default:
                return "состояние неизвестно";
        }
    }
}
