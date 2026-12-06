using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public partial class PrototypeUIController
{
    private Button debugToggleButton;
    private VisualElement debugPanel;

    private Label debugArmyGoldValueLabel;
    private Label debugArmySupplyValueLabel;
    private Label debugExpeditionStateLabel;

    private Button debugArmyGoldMinus10Button;
    private Button debugArmyGoldPlus10Button;
    private Button debugArmySupplyMinus10Button;
    private Button debugArmySupplyPlus10Button;
    // Поле сохранено для совместимости с ContinuousTime. Кнопка теперь всегда
    // отключена: старый CapitalCrisisSystem удалён.
    private Button debugCapitalCrisisButton;
    private Button debugBackgroundIncidentButton;
    private Button debugSignificantDecisionButton;
    private Button debugForceEncounterButton;
    private Button debugAddMilitiaButton;
    private Button debugAddArcherButton;
    private Button debugResetGameButton;
    private Button debugSaveCampaignButton;
    private Button debugLoadCampaignButton;

    private bool debugMenuInitialized;

    private static bool DebugToolsAvailable
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return true;
#else
            return false;
#endif
        }
    }

    private void Start()
    {
        if (!DebugToolsAvailable || debugMenuInitialized)
            return;

        BuildDebugMenu();
        debugMenuInitialized = true;
        RefreshDebugMenu();
    }

    private void LateUpdate()
    {
        // P11/P12: единый LateUpdate всей partial-класса (отдельный
        // LateUpdate в другом partial-файле создаёт CS0111).
        HandleGameMenuHotkeys();
        HandleHeroScreenHotkeys();
        RefreshStoryBattle();
        TryResolveCampEncounterOpportunity();
        if (gameState != null)
        {
            // ПР-12Б: содержание свободной игры (история походов, истории)
            // — с донесениями для игрока.
            foreach (string report in CampaignContent.Refresh(gameState))
                AddReport(report);
        }

        if (!debugMenuInitialized)
            return;

        if (isGameOver && debugPanel.resolvedStyle.display == DisplayStyle.Flex)
            debugPanel.style.display = DisplayStyle.None;

        RefreshDebugMenu();
    }

    private void BuildDebugMenu()
    {
        UIDocument document = GetComponent<UIDocument>();
        VisualElement root = document.rootVisualElement;
        VisualElement screen = root.Q<VisualElement>("screen");
        VisualElement topBar = root.Q<VisualElement>(className: "top-bar");

        if (screen == null || topBar == null)
        {
            Debug.LogError("Prototype debug menu: не найден screen или top-bar.");
            return;
        }

        HideOldResourceTestContainers(root);

        debugToggleButton = new Button(ToggleDebugPanel)
        {
            text = "DEBUG",
            tooltip = "Инструменты разработчика"
        };
        debugToggleButton.AddToClassList("debug-toggle-button");
        topBar.Add(debugToggleButton);

        debugPanel = new VisualElement();
        debugPanel.AddToClassList("debug-panel");
        debugPanel.style.display = DisplayStyle.None;

        VisualElement header = new VisualElement();
        header.AddToClassList("debug-header");

        Label title = new Label("DEBUG MENU");
        title.AddToClassList("debug-title");
        header.Add(title);

        Button closeButton = new Button(() => debugPanel.style.display = DisplayStyle.None)
        {
            text = "×"
        };
        closeButton.AddToClassList("debug-close-button");
        header.Add(closeButton);
        debugPanel.Add(header);

        ScrollView scroll = new ScrollView(ScrollViewMode.Vertical);
        scroll.AddToClassList("debug-scroll");
        debugPanel.Add(scroll);

        AddDebugSectionTitle(scroll, "ОТРЯД");

        debugArmyGoldMinus10Button = CreateDebugStepButton("−10", () => AdjustDebugArmyGold(-10));
        debugArmyGoldPlus10Button = CreateDebugStepButton("+10", () => AdjustDebugArmyGold(10));
        debugArmyGoldValueLabel = CreateDebugValueLabel();
        scroll.Add(CreateDebugResourceRow(
            "Серебро отряда",
            debugArmyGoldMinus10Button,
            debugArmyGoldValueLabel,
            debugArmyGoldPlus10Button));

        debugArmySupplyMinus10Button = CreateDebugStepButton("−10", () => AdjustDebugArmySupply(-10));
        debugArmySupplyPlus10Button = CreateDebugStepButton("+10", () => AdjustDebugArmySupply(10));
        debugArmySupplyValueLabel = CreateDebugValueLabel();
        scroll.Add(CreateDebugResourceRow(
            "Припасы",
            debugArmySupplyMinus10Button,
            debugArmySupplyValueLabel,
            debugArmySupplyPlus10Button));

        // 06.12.2026: боец в отряд похода — ополченец и лучник Базы существ.
        debugAddMilitiaButton = CreateDebugActionButton("+ ОПОЛЧЕНЕЦ", () => DebugAddFighter("militia", "Ополченец"));
        scroll.Add(debugAddMilitiaButton);
        debugAddArcherButton = CreateDebugActionButton("+ ЛУЧНИК", () => DebugAddFighter("archer", "Лучник"));
        scroll.Add(debugAddArcherButton);

        // 06.12.2026: разделы «Экспедиция» и «Нарратив» скрыты по просьбе
        // пользователя; код оставлен — вернуть можно снятием display: none.
        VisualElement expeditionSection = new VisualElement { name = "debug-expedition-section" };
        expeditionSection.style.display = DisplayStyle.None;
        scroll.Add(expeditionSection);
        VisualElement section = expeditionSection;

        AddDebugSectionTitle(section, "ЭКСПЕДИЦИЯ");

        debugExpeditionStateLabel = new Label();
        debugExpeditionStateLabel.AddToClassList("debug-state-label");
        section.Add(debugExpeditionStateLabel);

        debugCapitalCrisisButton = CreateDebugActionButton(
            "ЗАЩИТА ДОМА — НЕ УТВЕРЖДЕНА",
            () => AddReport("[DEBUG] Старая система кризиса/автобоя удалена. Модель защиты поселения требует отдельного решения."));
        debugCapitalCrisisButton.SetEnabled(false);
        section.Add(debugCapitalCrisisButton);

        debugBackgroundIncidentButton = CreateDebugActionButton(
            "ВЫЗВАТЬ ФОНОВОЕ ПРОИСШЕСТВИЕ",
            DebugTriggerBackgroundIncident);
        section.Add(debugBackgroundIncidentButton);

        debugSignificantDecisionButton = CreateDebugActionButton(
            "ВЫЗВАТЬ ЗНАЧИМОЕ СОБЫТИЕ",
            DebugTriggerSignificantDecision);
        section.Add(debugSignificantDecisionButton);

        // P14-T01 «Принудительный запуск для тестирования»: гоняет тот же
        // runtime-путь, что и настоящий дорожный Encounter
        // (EncounterRuntimeService.SelectEncounter → TryOpenNarrativeDialogueById →
        // RecordEncounterStarted), а не открывает Narrative UI напрямую в обход
        // системы. См. PrototypeUIController.Encounters.cs.
        debugForceEncounterButton = CreateDebugActionButton(
            "ВЫЗВАТЬ ДОРОЖНЫЙ ENCOUNTER",
            DebugTriggerAuthoredEncounter);
        section.Add(debugForceEncounterButton);

        // ПР-12К: техническое поселение у отряда, наёмник и существо-союзник
        // (существо в поселение не пускают) — проверка лагеря и присутствия.
        section.Add(CreateDebugActionButton(
            "ТЕХНИЧЕСКОЕ ПОСЕЛЕНИЕ И ЛАГЕРЬ (ПР-12К)",
            DebugSettlementCamp));

        // 12Т: то же техническое поселение с профилем торгового села из Базы
        // поселений и 60 зол. похода — проверка торговли, корчмы и доски.
        section.Add(CreateDebugActionButton(
            "ТОРГОВОЕ СЕЛО ДЛЯ ПРОВЕРКИ (12Т)",
            DebugSettlementTrade));

        // ПР-03: черновой вход в бой реальным отрядом похода. Сюжетного боя
        // в главе пока нет — настоящий вход появится в ПР-10.
        section.Add(CreateDebugActionButton(
            "БОЙ ЗДЕСЬ (ЧЕРНОВИК ПР-03)",
            DebugStartCampaignBattle));

        AddDebugSectionTitle(scroll, "ПАРТИЯ");

        // AM-05: минимальный действующий вход Save/Load — единственный слот.
        // Постоянное место в меню паузы ещё не введено (в проекте пока нет
        // отдельного экрана паузы/настроек), поэтому первая рабочая версия
        // временно живёт здесь же, рядом со сбросом партии.
        debugSaveCampaignButton = CreateDebugActionButton(
            "СОХРАНИТЬ ПАРТИЮ",
            () => SaveCampaign(CampaignSaveStore.ManualSlotIds[0]));
        scroll.Add(debugSaveCampaignButton);

        debugLoadCampaignButton = CreateDebugActionButton(
            "ЗАГРУЗИТЬ ПАРТИЮ",
            () => LoadMostRecentCampaign());
        scroll.Add(debugLoadCampaignButton);

        debugResetGameButton = CreateDebugActionButton(
            "СБРОСИТЬ ПАРТИЮ",
            DebugResetGame);
        debugResetGameButton.AddToClassList("debug-danger-button");
        scroll.Add(debugResetGameButton);

        // Канон v1.77 §27.12.2: проверка проверок — освоить/снять компетенцию Командира.
        AddDebugSectionTitle(scroll, "КОМПЕТЕНЦИИ КОМАНДИРА");
        debugCompetencyList = new VisualElement();
        scroll.Add(debugCompetencyList);

        Label note = new Label(
            "Debug доступен только в Unity Editor и Development Build. " +
            "Старый стратегический BattleSystem и кризис столицы удалены.");
        note.AddToClassList("debug-note");
        scroll.Add(note);

        screen.Add(debugPanel);
    }

    private void HideOldResourceTestContainers(VisualElement root)
    {
        root.Query<VisualElement>(className: "resource-test-controls")
            .ForEach(container => container.style.display = DisplayStyle.None);
    }

    private VisualElement CreateDebugResourceRow(
        string title,
        Button minusButton,
        Label valueLabel,
        Button plusButton)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("debug-resource-row");

        Label titleLabel = new Label(title);
        titleLabel.AddToClassList("debug-resource-name");
        row.Add(titleLabel);

        MoveButtonToDebugRow(minusButton, row);
        row.Add(valueLabel);
        MoveButtonToDebugRow(plusButton, row);
        return row;
    }

    private void MoveButtonToDebugRow(Button button, VisualElement row)
    {
        button.RemoveFromHierarchy();
        button.AddToClassList("debug-step-button");
        row.Add(button);
    }

    private Label CreateDebugValueLabel()
    {
        Label label = new Label("0");
        label.AddToClassList("debug-resource-value");
        return label;
    }

    private Button CreateDebugStepButton(string text, Action clicked)
    {
        Button button = new Button(clicked) { text = text };
        button.AddToClassList("debug-step-button");
        return button;
    }

    private Button CreateDebugActionButton(string text, Action clicked)
    {
        Button button = new Button(clicked) { text = text };
        button.AddToClassList("debug-action-button");
        return button;
    }

    private void AddDebugSectionTitle(VisualElement parent, string text)
    {
        Label label = new Label(text);
        label.AddToClassList("debug-section-title");
        parent.Add(label);
    }

    private void ToggleDebugPanel()
    {
        if (!DebugToolsAvailable || isGameOver)
            return;

        bool isOpen = debugPanel.resolvedStyle.display == DisplayStyle.Flex;
        debugPanel.style.display = isOpen ? DisplayStyle.None : DisplayStyle.Flex;
        RefreshDebugMenu();
    }

    private VisualElement debugCompetencyList;

    private void RefreshDebugCompetencies()
    {
        if (debugCompetencyList == null)
            return;
        debugCompetencyList.Clear();
        CommanderData commander = gameState?.GetSelectedCommander();
        if (commander == null)
            return;
        foreach (string competencyId in NarrativeCompetencyIds.Known)
        {
            string id = competencyId;
            Toggle toggle = new Toggle(NarrativeCompetencyLabels.GetLabel(id))
            {
                value = CharacterProgressionService.IsCompetencyMastered(gameState, commander.Id, id)
            };
            toggle.AddToClassList("debug-note");
            toggle.RegisterValueChangedCallback(evt =>
            {
                CharacterProgressionService.SetCompetencyMastered(gameState, commander.Id, id, evt.newValue);
                AddReport("[DEBUG] " + NarrativeCompetencyLabels.GetLabel(id) + ": " + (evt.newValue ? "освоена" : "не освоена") + ".");
                RefreshInterface();
            });
            debugCompetencyList.Add(toggle);
        }
    }

    private void RefreshDebugMenu()
    {
        if (!debugMenuInitialized || gameState == null)
            return;
        RefreshDebugCompetencies();

        debugToggleButton.SetEnabled(!isGameOver);
        debugArmyGoldValueLabel.text = gameState.ArmyGold.ToString();
        debugArmySupplyValueLabel.text = gameState.ArmySupply.ToString();

        bool available = !isGameOver;
        debugArmyGoldMinus10Button.SetEnabled(available && gameState.ArmyGold > 0);
        debugArmyGoldPlus10Button.SetEnabled(available);
        debugArmySupplyMinus10Button.SetEnabled(available && gameState.ArmySupply > 0);
        debugArmySupplyPlus10Button.SetEnabled(available);
        debugCapitalCrisisButton.SetEnabled(false);
        bool canAddFighter = SettlementCampDevFixture.CanAddDebugFighter(gameState, out string addReason);
        debugAddMilitiaButton.SetEnabled(available && canAddFighter);
        debugAddArcherButton.SetEnabled(available && canAddFighter);
        debugAddMilitiaButton.tooltip = canAddFighter ? "Добавить ополченца в отряд похода" : addReason;
        debugAddArcherButton.tooltip = canAddFighter ? "Добавить лучника в отряд похода" : addReason;

        bool hasExpedition = gameState.HasActiveExpedition;
        bool hasDecision = gameState.HasPendingExpeditionDecision;
        bool hasTimedActivity = hasExpedition && gameState.ActiveExpedition.HasTimedActivity;

        debugBackgroundIncidentButton.SetEnabled(
            available && hasExpedition && !hasDecision && !hasTimedActivity);

        bool canCreateDecision = false;
        if (hasExpedition && !hasDecision && !hasTimedActivity)
        {
            ExpeditionData expedition = gameState.ActiveExpedition;
            canCreateDecision =
                expedition.RemainingRouteCells > 0 &&
                (expedition.Phase == CommanderState.TravellingToLocation ||
                 expedition.Phase == CommanderState.ReturningToCastle);
        }

        debugSignificantDecisionButton.SetEnabled(available && canCreateDecision);
        debugForceEncounterButton.SetEnabled(
            available && hasExpedition && !hasDecision && !hasTimedActivity && !IsNarrativeDialogueActive);
        debugResetGameButton.SetEnabled(true);
        debugSaveCampaignButton.SetEnabled(true);
        debugLoadCampaignButton.SetEnabled(true);
        debugExpeditionStateLabel.text = BuildDebugExpeditionStateText();
    }

    private string BuildDebugExpeditionStateText()
    {
        if (!gameState.HasActiveExpedition)
        {
            return
                "Состояние: отряд дома\n" +
                "Активная экспедиция: нет\n" +
                "Голод экспедиции подряд: " +
                gameState.ConsecutiveExpeditionSupplyShortageDays +
                BuildDebugWorldLayoutText();
        }

        ExpeditionData expedition = gameState.ActiveExpedition;
        LocationData location = gameState.FindLocation(expedition.LocationId);
        CommanderData commander = gameState.FindCommander(expedition.CommanderId);

        string locationName = location != null ? location.TravelTargetName : "неизвестно";
        string commanderName = commander != null ? commander.Name : "неизвестно";
        string phaseText = gameState.HasPendingExpeditionDecision
            ? "ожидает решения"
            : expedition.IsLocationResearchInProgress
                ? "исследует локацию"
                : GetCommanderStateText(expedition.Phase);

        string researchText = "не начато";
        if (location != null)
        {
            if (location.IsExplored)
                researchText = "завершено";
            else if (expedition.IsLocationResearchInProgress)
            {
                double completed = Math.Max(
                    0.0,
                    location.ExplorationHours - expedition.ActiveActivity.RemainingHours);
                researchText =
                    ContinuousExpeditionCommands.FormatHours(completed) + "/" +
                    ContinuousExpeditionCommands.FormatHours(location.ExplorationHours);
            }
            else if (location.ExplorationHours > 0)
                researchText = "0 ч./" + ContinuousExpeditionCommands.FormatHours(location.ExplorationHours);
            else
                researchText = "не реализовано";
        }

        return
            "Командир: " + commanderName + "\n" +
            "Цель: " + locationName + "\n" +
            "Состояние: " + phaseText + "\n" +
            "Расчётное время пути: " +
            ContinuousExpeditionCommands.FormatHours(
                ContinuousSimulationSystem.GetTravelHoursRemaining(gameState)) + "\n" +
            "Голод подряд: " + gameState.ConsecutiveExpeditionSupplyShortageDays + "\n" +
            "Исследование: " + researchText +
            BuildDebugWorldLayoutText();
    }

    private string BuildDebugWorldLayoutText()
    {
        string result = "\nSeed карты: " + gameState.WorldSeed;
        foreach (LocationData location in gameState.Locations)
        {
            result +=
                "\n" + location.RegionName + " → " + location.Name +
                (location.IsDiscovered ? " [открыта]" : " [скрыта]");
        }
        return result;
    }

    private void AdjustDebugArmyGold(int delta)
    {
        if (isGameOver)
            return;
        gameState.ArmyGold = Math.Max(0, gameState.ArmyGold + delta);
        RefreshInterface();
    }

    private void DebugAddFighter(string unitTypeId, string name)
    {
        if (isGameOver)
            return;
        SettlementCampDevFixture.TryAddDebugFighter(gameState, unitTypeId, name, out string message);
        AddReport("[DEBUG] " + message);
        RefreshInterface();
    }

    private void AdjustDebugArmySupply(int delta)
    {
        if (isGameOver)
            return;
        gameState.ArmySupply = Math.Max(0, gameState.ArmySupply + delta);
        RefreshInterface();
    }

    private void DebugTriggerBackgroundIncident()
    {
        if (isGameOver ||
            !gameState.HasActiveExpedition ||
            gameState.HasPendingExpeditionDecision ||
            gameState.ActiveExpedition.HasTimedActivity)
        {
            AddReport("[DEBUG] Фоновое происшествие сейчас недоступно.");
            return;
        }

        StrategicSimulationResult resolved = null;
        for (int attempt = 0; attempt < 30; attempt++)
        {
            StrategicSimulationResult candidate = new StrategicSimulationResult();
            ExpeditionIncidentSystem.ResolveAtScheduledCheck(gameState, gameState.Day, candidate);
            if (candidate.NewExpeditionIncidents.Count > 0)
            {
                resolved = candidate;
                break;
            }
        }

        if (resolved == null)
        {
            AddReport("[DEBUG] Не удалось создать подходящее фоновое происшествие.");
            return;
        }

        ApplyDebugResolutionResult(resolved, "Фоновое происшествие вызвано вручную.");
    }

    private void DebugTriggerSignificantDecision()
    {
        if (isGameOver ||
            !gameState.HasActiveExpedition ||
            gameState.HasPendingExpeditionDecision ||
            gameState.ActiveExpedition.HasTimedActivity)
        {
            AddReport("[DEBUG] Значимое событие сейчас недоступно.");
            return;
        }

        StrategicSimulationResult resolved = null;
        for (int attempt = 0; attempt < 30; attempt++)
        {
            StrategicSimulationResult candidate = new StrategicSimulationResult();
            ExpeditionDecisionSystem.ResolveAtScheduledCheck(gameState, gameState.Day, candidate);
            if (gameState.HasPendingExpeditionDecision)
            {
                resolved = candidate;
                break;
            }
        }

        if (resolved == null)
        {
            AddReport(
                "[DEBUG] Не удалось создать значимое событие: " +
                "нет доступного события или экспедиция не находится в пути.");
            return;
        }

        ApplyDebugResolutionResult(resolved, "Значимое событие вызвано вручную.");
    }

    // Принудительный запуск дорожного Encounter для тестирования (P14-T01).
    // Обёртка вокруг TryDebugForceRoadEncounter (PrototypeUIController.Encounters.cs) —
    // сама логика "найти кандидата → выбрать → открыть диалог → записать
    // occurrence" не дублируется здесь, а вызывает те же
    // EncounterRuntimeService.SelectEncounter/RecordSelectionPacing/RecordEncounterStarted
    // и тот же TryOpenNarrativeDialogueById, что и настоящий игровой путь.
    private void DebugTriggerAuthoredEncounter()
    {
        if (isGameOver ||
            !gameState.HasActiveExpedition ||
            gameState.HasPendingExpeditionDecision ||
            gameState.ActiveExpedition.HasTimedActivity ||
            IsNarrativeDialogueActive)
        {
            AddReport("[DEBUG] Дорожный Encounter сейчас недоступен.");
            return;
        }

        TryDebugForceRoadEncounter(out string message);
        AddReport("[DEBUG] " + message);
    }

    private void DebugStartCampaignBattle()
    {
        if (!TryStartCampaignBattle("debug." + Guid.NewGuid().ToString("N"), out string message))
            AddReport("[DEBUG] " + message);
    }

    // ПР-12К: техническое поселение у отряда + наёмник и существо-союзник.
    private void DebugSettlementCamp()
    {
        if (gameState == null || isGameOver)
            return;
        if (!SettlementCampDevFixture.Apply(gameState, out string report))
        {
            AddReport("[DEBUG] " + report);
            return;
        }
        AddReport("[DEBUG] " + report);
        // Окно прежнего места (например, места прибытия) уступает поселению.
        if (IsLocationInteractionActive)
            CloseLocationInteraction();
        RefreshInterface();
        TryOpenLocationInteraction(SettlementCampDevFixture.SettlementId);
    }

    private void DebugSettlementTrade()
    {
        if (gameState == null || isGameOver)
            return;
        bool ok = SettlementTradeDevFixture.Apply(gameState, SettlementTradeDevFixture.TradingPostProfileId, out string report);
        AddReport("[DEBUG] " + report);
        if (!ok)
            return;
        if (IsLocationInteractionActive)
            CloseLocationInteraction();
        if (IsSettlementScreenOpen)
            CloseSettlementScreen();
        RefreshInterface();
        TryOpenLocationInteraction(SettlementCampDevFixture.SettlementId);
    }

    // Для ручной проверки домашней части: открывает сцену, которая сейчас
    // открылась бы сама, иначе — первое дело в Доме; ночное событие —
    // сразу, не дожидаясь ночи. С N11 глава продвигается сама — через
    // маршрут, место и возвращение, — поэтому кнопка там только объясняет.
    private void ApplyDebugResolutionResult(
        StrategicSimulationResult result,
        string fallbackMessage)
    {
        if (result.NewExpeditionIncidents.Count > 0)
            unreadIncidents.AddRange(result.NewExpeditionIncidents);

        string resultMessage = result.Messages.Count > 0
            ? string.Join("\n", result.Messages)
            : fallbackMessage;

        AddReport("[DEBUG]\n" + resultMessage);
        RefreshInterface();
    }

    private void DebugResetGame()
    {
        debugPanel.style.display = DisplayStyle.None;
        StartNewGame();
    }
}
