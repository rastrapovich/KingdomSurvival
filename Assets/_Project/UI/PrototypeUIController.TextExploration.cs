using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.DialogueDatabase;
using KingdomSurvival.UILayout;
using UnityEngine;
using UnityEngine.UIElements;

// Текстовое исследование места (бриф 30.11.2026, канон §9.6, §28.3–28.8).
// Слева — иллюстрация с кружками этапов и линиями маршрутов (снизу вверх:
// вход внизу), справа — заголовок этапа, описание, риск, ограничения, итог,
// реплики диалога и действия с ценой во времени. Клик по кружку только
// выбирает этап; игровое действие — отдельной кнопкой. Пока экран открыт,
// часы мира стоят (RefreshAutoTimeState); подтверждённое действие тратит
// время обычным ходом часов (AdvanceLocalHours) — ровно указанную цену.
//
// Диалоги идут в правой панели: на время экрана элементы окна разговора
// подменяются элементами панели (один владелец фокуса, та же сессия
// диалога, те же эффекты и проверки). Схватка — прежний бой на месте
// (BattleSandbox на поле old_mine_01): экран места с локальной картой
// открывается только как хозяин боя, итог возвращается на схему.
//
// Правила и состояние — ExplorationService (Core); здесь только показ и
// команды. Композиция — UI Конструктор, экран «Исследование места».
public partial class PrototypeUIController
{
    private VisualElement textScreen;
    private VisualElement textArtColumn;
    private VisualElement textArt;
    private VisualElement textRoutes;
    private VisualElement textNodes;
    private Label textArtNote;
    private Label textPlaceLabel;
    private Label textTimeLabel;
    private VisualElement textProgressFill;
    private Label textProgressValue;
    private Label textStageTitle;
    private ScrollView textScroll;
    private Label textDescription;
    private Label textRisk;
    private Label textLimit;
    private Label textResult;
    private VisualElement textDialogue;
    private VisualElement textPortrait;
    private Label textPortraitPlaceholder;
    private Label textSpeaker;
    private Label textRole;
    private VisualElement textDialogueHistory;
    private VisualElement textDialogueChoices;
    private VisualElement textActions;
    private Button textExitButton;
    private VisualElement textCheckTooltip;
    private bool textUiBound;

    private GameState textBoundState;
    private ExplorationSchemeDefinition textScheme;
    private bool textScreenShown;
    private readonly Dictionary<string, Button> textNodeButtons = new Dictionary<string, Button>();
    private readonly List<KeyValuePair<Vector2, Vector2>> textRouteSegments = new List<KeyValuePair<Vector2, Vector2>>();
    private Color textRouteColor = new Color(0.92f, 0.82f, 0.58f, 0.85f);
    private float textRouteWidth = 4f;
    private Rect textImageRect;
    private Texture2D textFallbackBackground;
    // Подтверждение схватки: показано предупреждение (этап|действие).
    private string textConfirmKey;
    // Итог сцены ждёт закрытия разговора: время — обычным ходом часов.
    private ExplorationOutcome textDeferredOutcome;
    private bool textBattleLaunchRequested;
    private bool textBattleHosting;
    private string textNotice;

    private VisualTreeAsset textNodeTemplate;
    private VisualTreeAsset textActionTemplate;

    public bool IsTextExplorationOpen => textScreenShown && textScheme != null;

    // ------------------------------------------------------------------
    // Вход
    // ------------------------------------------------------------------

    // Из единой точки входа в место (TryOpenLocationInteraction). True — у
    // места есть текстовая схема (отряд вошёл или остался снаружи с причиной).
    private bool TryEnterTextExploration(LocationData location)
    {
        if (gameState == null || location == null)
            return false;
        ExplorationSchemeDefinition scheme = ExplorationCatalog.ForWorldLocation(gameState, location.Id);
        if (scheme == null)
            return false;
        return EnterTextExploration(scheme, false);
    }

    private bool EnterTextExploration(ExplorationSchemeDefinition scheme, bool sandbox)
    {
        BindTextExplorationUi();
        if (!textUiBound)
            return false;
        List<string> errors = ValidateScheme(scheme);
        if (errors.Count > 0)
        {
            // Безопасный выход: данные места неверны — отряд остаётся снаружи.
            Debug.LogError("Исследование места «" + scheme.DisplayName + "» с ошибками данных:\n" + string.Join("\n", errors));
            AddReport("Место «" + scheme.DisplayName + "» сейчас недоступно: ошибка данных.");
            return true;
        }
        if (!ExplorationService.Enter(gameState, scheme, out string reason, sandbox))
        {
            AddReport(reason);
            return true;
        }
        OpenTextExplorationScreen();
        AddReport("Отряд вошёл: " + scheme.DisplayName + ".");
        Autosave();
        return true;
    }

    private List<string> ValidateScheme(ExplorationSchemeDefinition scheme)
    {
        DialogueDatabaseAsset dialogues = narrativeDialogueDatabase ?? DialogueDatabaseRuntime.LoadDefaultDatabase();
        return ExplorationValidator.Validate(scheme, ExplorationCatalog.Situations,
            id => dialogues != null && dialogues.FindDialogue(id) != null);
    }

    // ------------------------------------------------------------------
    // Кадр
    // ------------------------------------------------------------------

    private void TickTextExploration()
    {
        TickExplorationSandbox();
        BindTextExplorationUi();
        if (!textUiBound)
            return;

        bool shouldShow = gameState != null && !isGameOver && ExplorationService.IsActive(gameState);
        if (textScheme != null && (textBoundState != gameState || !shouldShow))
            CloseTextExplorationScreen();
        if (shouldShow && textScheme == null)
        {
            // Загрузка или возврат: место могло исчезнуть, прерванная сцена
            // не засчитывается, незавершённый бой возвращает на схему.
            ExplorationService.NormalizeAfterLoad(gameState, IsExplorationSandbox);
            if (!string.IsNullOrEmpty(gameState.LocalExploration.PendingNotice))
            {
                AddReport(gameState.LocalExploration.PendingNotice);
                gameState.LocalExploration.PendingNotice = string.Empty;
            }
            if (!ExplorationService.IsActive(gameState))
                return;
            OpenTextExplorationScreen();
        }
        if (textScheme == null)
            return;

        // Схватка: поле места — хозяин боя; схема ждёт итога.
        if (textBattleHosting)
        {
            if (!IsLocalScreenOpen || (!IsLocalBattleRunning && !localBattleRequested && localPendingEncounter == null))
                AbortTextBattle("Бой не начался.");
            return;
        }
        SetTextScreenVisible(true);

        bool dialogue = IsNarrativeDialogueActive;
        if (!dialogue && !HasBlockingModalWork())
        {
            if (textDeferredOutcome != null)
            {
                ExplorationOutcome outcome = textDeferredOutcome;
                textDeferredOutcome = null;
                FinishTextAction(outcome);
            }
            else if (textBattleLaunchRequested)
            {
                textBattleLaunchRequested = false;
                LaunchTextBattle();
                return;
            }
        }

        if (textTimeLabel != null)
        {
            ContinuousClockSnapshot clock = ContinuousSimulationSystem.GetClock(gameState);
            textTimeLabel.text = "День " + clock.Day + " · " + ContinuousSimulationSystem.FormatClock(clock.HourOfDay);
        }
        bool showPanelText = !dialogue;
        textActions.style.display = showPanelText ? DisplayStyle.Flex : DisplayStyle.None;
        textExitButton.SetEnabled(!dialogue && !ExplorationService.HasPending(gameState));
        LayoutTextArt();
    }

    private void SetTextScreenVisible(bool visible)
    {
        if (textScreen == null)
            return;
        DisplayStyle display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        if (textScreen.style.display != display)
        {
            textScreen.style.display = display;
            if (visible)
                textScreen.BringToFront();
        }
    }

    // ------------------------------------------------------------------
    // Экран
    // ------------------------------------------------------------------

    private void BindTextExplorationUi()
    {
        if (textUiBound || interfaceRoot == null)
            return;
        const string screen = "Исследование места";
        textScreen = BindRequiredElement<VisualElement>(interfaceRoot, screen, "text-exploration-screen");
        if (textScreen == null)
            return;
        textArtColumn = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-art-column");
        textArt = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-art");
        textRoutes = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-routes");
        textNodes = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-nodes");
        textArtNote = BindRequiredElement<Label>(textScreen, screen, "text-exploration-art-note");
        textPlaceLabel = BindRequiredElement<Label>(textScreen, screen, "text-exploration-place");
        textTimeLabel = BindRequiredElement<Label>(textScreen, screen, "text-exploration-time");
        textProgressFill = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-progress-fill");
        textProgressValue = BindRequiredElement<Label>(textScreen, screen, "text-exploration-progress-value");
        textStageTitle = BindRequiredElement<Label>(textScreen, screen, "text-exploration-stage-title");
        textScroll = BindRequiredElement<ScrollView>(textScreen, screen, "text-exploration-text");
        textDescription = BindRequiredElement<Label>(textScreen, screen, "text-exploration-description");
        textRisk = BindRequiredElement<Label>(textScreen, screen, "text-exploration-risk");
        textLimit = BindRequiredElement<Label>(textScreen, screen, "text-exploration-limit");
        textResult = BindRequiredElement<Label>(textScreen, screen, "text-exploration-result");
        textDialogue = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-dialogue");
        textPortrait = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-portrait");
        textPortraitPlaceholder = BindRequiredElement<Label>(textScreen, screen, "text-exploration-portrait-placeholder");
        textSpeaker = BindRequiredElement<Label>(textScreen, screen, "text-exploration-speaker");
        textRole = BindRequiredElement<Label>(textScreen, screen, "text-exploration-role");
        textDialogueHistory = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-dialogue-history");
        textDialogueChoices = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-dialogue-choices");
        textActions = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-actions");
        textExitButton = BindRequiredElement<Button>(textScreen, screen, "text-exploration-exit-button");
        textCheckTooltip = BindRequiredElement<VisualElement>(textScreen, screen, "text-exploration-check-tooltip");
        if (textArtColumn == null || textArt == null || textRoutes == null || textNodes == null || textArtNote == null ||
            textPlaceLabel == null || textTimeLabel == null || textProgressFill == null || textProgressValue == null ||
            textStageTitle == null || textScroll == null || textDescription == null || textRisk == null || textLimit == null ||
            textResult == null || textDialogue == null || textPortrait == null || textPortraitPlaceholder == null ||
            textSpeaker == null || textRole == null || textDialogueHistory == null || textDialogueChoices == null ||
            textActions == null || textExitButton == null || textCheckTooltip == null)
            return;

        textExitButton.clicked += OnTextExitClicked;
        textRoutes.generateVisualContent += DrawTextRoutes;
        textArtColumn.RegisterCallback<GeometryChangedEvent>(_ => LayoutTextArt());
        textScreen.style.display = DisplayStyle.None;
        textUiBound = true;
    }

    private void OpenTextExplorationScreen()
    {
        BindTextExplorationUi();
        ExplorationSchemeDefinition scheme = ExplorationService.ActiveScheme(gameState);
        if (!textUiBound || scheme == null)
            return;
        textScheme = scheme;
        textBoundState = gameState;
        textConfirmKey = null;
        textDeferredOutcome = null;
        textBattleLaunchRequested = false;
        textBattleHosting = false;
        textNotice = null;

        Texture2D background = ExplorationDatabaseAsset.LoadBackground(scheme) ?? LayoutArtDefinition()?.Texture;
        textArt.style.backgroundImage = new StyleBackground(background != null ? background : FallbackExplorationBackground());
        textArtNote.text = background == null ? "технический фон — рисунка места ещё нет" : string.Empty;
        textPlaceLabel.text = scheme.DisplayName.ToUpperInvariant();

        textNodes.Clear();
        textNodeButtons.Clear();
        DockNarrativeIntoExploration();
        textScreenShown = true;
        SetTextScreenVisible(true);
        ContinuousSimulationSystem.SetPaused(gameState, true);
        RefreshTextExploration();
        textScreen.schedule.Execute(LayoutTextArt);
    }

    private void CloseTextExplorationScreen()
    {
        if (IsNarrativeDialogueActive && narrativeDocked)
            CloseNarrativeDialogue();
        UndockNarrativeFromExploration();
        textScheme = null;
        textBoundState = null;
        textScreenShown = false;
        textConfirmKey = null;
        textDeferredOutcome = null;
        textBattleLaunchRequested = false;
        textBattleHosting = false;
        textNodes?.Clear();
        textActions?.Clear();
        textNodeButtons.Clear();
        SetTextScreenVisible(false);
    }

    private void ShowTextNotice(string text)
    {
        textNotice = text;
        RefreshTextExploration();
    }

    // ------------------------------------------------------------------
    // Левая часть: рисунок, кружки, связи
    // ------------------------------------------------------------------

    private static UILayoutScreenDefinition ExplorationLayoutScreen()
    {
        UILayoutDatabaseAsset database = UILayoutRuntimeApplier.LoadDefaultDatabase();
        return database != null ? database.FindScreen(UILayoutExplorationArt.ScreenId) : null;
    }

    private static UILayoutElementDefinition LayoutArtDefinition() => ExplorationLayoutScreen()?.FindElement(UILayoutExplorationArt.ArtElementId);

    private Texture2D FallbackExplorationBackground()
    {
        if (textFallbackBackground != null)
            return textFallbackBackground;
        // Сменяемый технический фон: тёмный склон и светлее у низа (вход).
        const int width = 96;
        const int height = 64;
        textFallbackBackground = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "ExplorationFallback" };
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float v = y / (float)(height - 1);
                float noise = Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.06f;
                float shade = Mathf.Lerp(0.2f, 0.09f, v) + noise;
                textFallbackBackground.SetPixel(x, y, new Color(shade * 1.05f, shade, shade * 0.86f, 1f));
            }
        }
        textFallbackBackground.Apply();
        return textFallbackBackground;
    }

    // Рамка рисунка по UI Конструктору; кружки и линии — в долях рисунка.
    private void LayoutTextArt()
    {
        if (!IsTextExplorationOpen || textArtColumn == null)
            return;
        Vector2 frame = new Vector2(textArtColumn.contentRect.width, textArtColumn.contentRect.height);
        if (frame.x < 1f || frame.y < 1f)
            return;

        UILayoutDatabaseAsset database = UILayoutRuntimeApplier.LoadDefaultDatabase();
        Vector2 reference = database != null ? (Vector2)database.ReferenceResolution : new Vector2(1920f, 1080f);
        VisualElement root = interfaceRoot?.Q<VisualElement>("screen");
        Vector2 actual = root != null && root.resolvedStyle.height > 0f
            ? new Vector2(root.resolvedStyle.width, root.resolvedStyle.height)
            : reference;
        float resolution = UILayoutExplorationArt.ResolutionScale(reference, actual);

        UILayoutScreenDefinition layout = ExplorationLayoutScreen();
        UILayoutElementDefinition art = layout?.FindElement(UILayoutExplorationArt.ArtElementId);
        UILayoutElementDefinition node = layout?.FindElement(UILayoutExplorationArt.NodeElementId);
        UILayoutElementDefinition route = layout?.FindElement(UILayoutExplorationArt.RouteElementId);
        float diameter = (node != null && node.Rect.width > 0f ? node.Rect.width : 56f) * resolution;
        if (route != null)
        {
            textRouteColor = route.Tint;
            textRouteWidth = Mathf.Max(1f, (route.Rect.height > 0f ? route.Rect.height : 4f) * resolution);
        }

        List<ExplorationStageDefinition> visible = ExplorationService.VisibleStages(gameState, textScheme);
        List<Vector2> points = new List<Vector2>();
        foreach (ExplorationStageDefinition stage in visible)
            points.Add(new Vector2(stage.X, stage.Y));
        Vector2 offset = art != null ? new Vector2(art.ImageOffset.x * resolution, art.ImageOffset.y * resolution) : Vector2.zero;
        Rect rect = UILayoutExplorationArt.Fit(frame, ImageAspect(), art != null ? art.ImageMode : UILayoutImageMode.Cover,
            art != null ? art.ImageScale : 1f, offset, points, diameter);
        if (rect.width < 1f)
            return;

        if (rect != textImageRect)
        {
            textImageRect = rect;
            textArt.style.left = rect.x;
            textArt.style.top = rect.y;
            textArt.style.width = rect.width;
            textArt.style.height = rect.height;
        }
        foreach (KeyValuePair<string, Button> entry in textNodeButtons)
        {
            entry.Value.style.width = diameter;
            entry.Value.style.height = diameter;
            entry.Value.style.marginLeft = -diameter / 2f;
            entry.Value.style.marginTop = -diameter / 2f;
            entry.Value.Q<Label>("exploration-node-icon").style.fontSize = Mathf.Max(10f, diameter * 0.36f);
        }
        RebuildTextRoutes();
    }

    private float ImageAspect()
    {
        Texture background = textArt?.resolvedStyle.backgroundImage.texture;
        if (background != null && background != textFallbackBackground && background.height > 0)
            return background.width / (float)background.height;
        return textScheme != null && textScheme.ImageAspect > 0f ? textScheme.ImageAspect : 1.5f;
    }

    private void RebuildTextRoutes()
    {
        textRouteSegments.Clear();
        if (textScheme == null || textImageRect.width < 1f)
            return;
        Vector2 size = textImageRect.size;
        foreach (ExplorationStageDefinition stage in ExplorationService.VisibleStages(gameState, textScheme))
        {
            foreach (string fromId in stage.LinkedFrom)
            {
                ExplorationStageDefinition from = textScheme.FindStage(fromId);
                if (from == null || !ExplorationService.IsStageVisible(gameState, textScheme, from))
                    continue;
                textRouteSegments.Add(new KeyValuePair<Vector2, Vector2>(
                    new Vector2(from.X * size.x, from.Y * size.y), new Vector2(stage.X * size.x, stage.Y * size.y)));
            }
        }
        textRoutes.MarkDirtyRepaint();
    }

    private void DrawTextRoutes(MeshGenerationContext context)
    {
        if (textRouteSegments.Count == 0)
            return;
        Painter2D painter = context.painter2D;
        painter.lineCap = LineCap.Round;
        // Подложка темнее линии: проход читается и на светлом камне.
        for (int pass = 0; pass < 2; pass++)
        {
            painter.strokeColor = pass == 0 ? new Color(0f, 0f, 0f, 0.55f * textRouteColor.a) : textRouteColor;
            painter.lineWidth = pass == 0 ? textRouteWidth + 3f : textRouteWidth;
            foreach (KeyValuePair<Vector2, Vector2> segment in textRouteSegments)
            {
                painter.BeginPath();
                painter.MoveTo(segment.Key);
                painter.LineTo(segment.Value);
                painter.Stroke();
            }
        }
    }

    private Button EnsureTextNode(ExplorationStageDefinition stage)
    {
        if (textNodeButtons.TryGetValue(stage.Id, out Button existing))
            return existing;
        textNodeTemplate ??= Resources.Load<VisualTreeAsset>("Templates/ExplorationStageNode");
        Button button = InstantiateFlatTemplate<Button>(textNodeTemplate, "exploration-node");
        if (button == null)
            return null;
        string stageId = stage.Id;
        button.name = "exploration-node-" + stage.Id;
        button.style.position = Position.Absolute;
        button.style.left = Length.Percent(stage.X * 100f);
        button.style.top = Length.Percent(stage.Y * 100f);
        button.clicked += () => OnTextNodeClicked(stageId);
        textNodes.Add(button);
        textNodeButtons[stage.Id] = button;
        return button;
    }

    private void RefreshTextNodes()
    {
        string selected = gameState.LocalExploration.TextSelectedStageId;
        foreach (ExplorationStageDefinition stage in textScheme.Stages)
        {
            if (stage == null)
                continue;
            ExplorationStageStatus status = ExplorationService.StageStatus(gameState, textScheme, stage);
            if (status == ExplorationStageStatus.Hidden)
            {
                // Скрытая точка отсутствует в дереве, фокусе и подсказках.
                if (textNodeButtons.TryGetValue(stage.Id, out Button hidden))
                {
                    hidden.RemoveFromHierarchy();
                    textNodeButtons.Remove(stage.Id);
                }
                continue;
            }
            Button button = EnsureTextNode(stage);
            if (button == null)
                continue;
            bool entry = ExplorationService.IsEntry(textScheme, stage);
            button.style.left = Length.Percent(stage.X * 100f);
            button.style.top = Length.Percent(stage.Y * 100f);
            button.EnableInClassList("exploration-node--entry", entry);
            button.EnableInClassList("exploration-node--available", status == ExplorationStageStatus.Available);
            button.EnableInClassList("exploration-node--done", status == ExplorationStageStatus.Completed);
            button.EnableInClassList("exploration-node--locked", status == ExplorationStageStatus.Locked);
            button.EnableInClassList("exploration-node--selected", stage.Id == selected);
            button.Q<Label>("exploration-node-name").text = stage.DisplayShortName;
            button.Q<Label>("exploration-node-icon").text = !string.IsNullOrEmpty(stage.Icon) ? stage.Icon
                : entry ? "⌂"
                : status == ExplorationStageStatus.Completed ? "✓"
                : status == ExplorationStageStatus.Locked ? "–"
                : "•";
        }
    }

    // ------------------------------------------------------------------
    // Правая часть
    // ------------------------------------------------------------------

    private void RefreshTextExploration()
    {
        if (!IsTextExplorationOpen || gameState?.LocalExploration == null)
            return;
        RefreshTextNodes();

        float progress = ExplorationService.Progress(gameState, textScheme);
        textProgressFill.style.width = Length.Percent(progress * 100f);
        textProgressValue.text = Mathf.RoundToInt(progress * 100f) + "%";

        ExplorationStageDefinition stage = textScheme.FindStage(gameState.LocalExploration.TextSelectedStageId) ?? textScheme.EntryStage;
        textStageTitle.text = stage.Title;
        textDescription.text = stage.Description;
        SetTextLabel(textRisk, stage.RiskText);
        SetTextLabel(textLimit, stage.LimitText);
        string result = ExplorationService.StageResultText(gameState, textScheme, stage);
        if (!string.IsNullOrWhiteSpace(textNotice))
            result = string.IsNullOrWhiteSpace(result) ? textNotice : result + "\n\n" + textNotice;
        if (ExplorationService.IsEntry(textScheme, stage) && ExplorationService.IsFullyExplored(gameState, textScheme))
            result = string.IsNullOrWhiteSpace(result) ? "Место исследовано полностью." : result;
        SetTextLabel(textResult, result);
        RefreshTextActions(stage);
        LayoutTextArt();
    }

    private static void SetTextLabel(Label label, string text)
    {
        label.text = text ?? string.Empty;
        label.style.display = string.IsNullOrWhiteSpace(text) ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private Button AddTextActionButton(string label, string cost, System.Action onClick, params string[] classes)
    {
        textActionTemplate ??= Resources.Load<VisualTreeAsset>("Templates/ExplorationActionButton");
        Button button = InstantiateFlatTemplate<Button>(textActionTemplate, "exploration-action");
        if (button == null)
            return null;
        button.Q<Label>("exploration-action-label").text = label;
        Label costLabel = button.Q<Label>("exploration-action-cost");
        costLabel.text = cost ?? string.Empty;
        costLabel.style.display = string.IsNullOrEmpty(cost) ? DisplayStyle.None : DisplayStyle.Flex;
        foreach (string className in classes)
            button.AddToClassList(className);
        button.clicked += onClick;
        textActions.Add(button);
        return button;
    }

    private static string CostText(int minutes)
    {
        if (minutes <= 0)
            return "без времени";
        return minutes < 60 ? minutes + " мин" : (minutes / 60) + " ч" + (minutes % 60 > 0 ? " " + minutes % 60 + " мин" : string.Empty);
    }

    private void RefreshTextActions(ExplorationStageDefinition stage)
    {
        textActions.Clear();
        foreach (ExplorationActionDefinition action in ExplorationService.VisibleActions(gameState, textScheme, stage))
        {
            string key = stage.Id + "|" + action.Id;
            int minutes = ExplorationService.DisplayedMinutes(gameState, textScheme, stage, action);
            bool available = ExplorationService.IsActionAvailable(gameState, textScheme, stage, action, out string reason);
            if (action.Kind == ExplorationActionKind.Battle && available && textConfirmKey == key)
            {
                // Предупреждение видно до решения; отказ оставляет схему как была.
                SetTextLabel(textRisk, string.IsNullOrWhiteSpace(action.ConfirmText) ? stage.RiskText : action.ConfirmText);
                AddTextActionButton("Начать бой", CostText(minutes), () => OnTextBattleConfirmed(stage.Id, action.Id), "exploration-action--danger");
                AddTextActionButton("Не сейчас", null, () => { textConfirmKey = null; RefreshTextExploration(); }, "exploration-action--secondary");
                continue;
            }
            Button button = AddTextActionButton(action.Label, CostText(minutes), () => OnTextActionClicked(stage.Id, action.Id),
                action.Kind == ExplorationActionKind.Battle ? "exploration-action--danger" : "exploration-action--normal");
            if (button == null)
                continue;
            button.SetEnabled(available);
            if (!available)
                button.Q<Label>("exploration-action-cost").text = reason;
        }
    }

    // ------------------------------------------------------------------
    // Команды
    // ------------------------------------------------------------------

    private bool TextCommandsBlocked =>
        !IsTextExplorationOpen || IsNarrativeDialogueActive || HasBlockingModalWork() || ExplorationService.HasPending(gameState) ||
        textBattleHosting || textDeferredOutcome != null;

    private void OnTextNodeClicked(string stageId)
    {
        if (TextCommandsBlocked)
            return;
        if (!ExplorationService.Select(gameState, stageId))
            return;
        textConfirmKey = null;
        textNotice = null;
        RefreshTextExploration();
    }

    private void OnTextActionClicked(string stageId, string actionId)
    {
        if (TextCommandsBlocked)
            return;
        ExplorationStageDefinition stage = textScheme.FindStage(stageId);
        ExplorationActionDefinition action = stage?.FindAction(actionId);
        if (action == null)
            return;
        textNotice = null;
        if (action.Kind == ExplorationActionKind.Battle)
        {
            textConfirmKey = stageId + "|" + actionId;
            RefreshTextExploration();
            return;
        }

        if (!ExplorationService.BeginAction(gameState, stageId, actionId, out ExplorationActionPlan plan, out string reason))
        {
            ShowTextNotice(reason);
            return;
        }
        if (!string.IsNullOrEmpty(plan.DialogueId))
        {
            if (!TryOpenNarrativeDialogueById(plan.DialogueId))
            {
                ExplorationService.CancelPending(gameState);
                ShowTextNotice("Сейчас не получится.");
            }
            RefreshTextExploration();
            return;
        }
        FinishTextAction(ExplorationService.CompletePending(gameState));
    }

    // Итог действия: время — ровно показанная цена, обычным ходом часов
    // (обязательные события часов идут своим порядком после итога).
    private void FinishTextAction(ExplorationOutcome outcome)
    {
        if (outcome == null)
            return;
        foreach (string report in outcome.Reports)
            AddReport(report);
        AdvanceTextMinutes(outcome.Minutes);
        RefreshInterface();
        RefreshTextExploration();
        Autosave();
    }

    private void AdvanceTextMinutes(int minutes)
    {
        if (minutes <= 0 || gameState == null)
            return;
        ContinuousSimulationBatch batch = ContinuousSimulationSystem.AdvanceLocalHours(gameState, minutes / 60.0);
        if (batch.HasReportableContent)
            ProcessContinuousSimulationBatch(batch);
        RefreshContinuousClockOnly();
    }

    // Из OnStoryDialogueCompleted: итог сцены действия или начало схватки.
    private void OnTextExplorationDialogueCompleted(string dialogueId)
    {
        ExplorationOutcome outcome = ExplorationService.OnDialogueCompleted(gameState, dialogueId);
        if (outcome != null)
        {
            textDeferredOutcome = outcome;
            return;
        }
        LocalEncounterDefinition encounter = PendingTextEncounter(out _);
        if (encounter != null && encounter.IntroDialogueId == dialogueId)
            textBattleLaunchRequested = true;
    }

    private void OnTextExitClicked()
    {
        if (TextCommandsBlocked)
            return;
        string name = textScheme.DisplayName;
        ExplorationService.Exit(gameState);
        CloseTextExplorationScreen();
        AddReport("Отряд вышел: " + name + ".");
        RefreshInterface();
        Autosave();
        if (IsExplorationSandbox)
            ShowExplorationSandbox();
    }

    // ------------------------------------------------------------------
    // Схватка
    // ------------------------------------------------------------------

    private LocalEncounterDefinition PendingTextEncounter(out LocalLocationDefinition location)
    {
        location = null;
        LocalExplorationStateData data = gameState?.LocalExploration;
        if (textScheme == null || data == null || string.IsNullOrEmpty(data.TextBattleActionId))
            return null;
        ExplorationActionDefinition action = textScheme.FindStage(data.TextBattleStageId)?.FindAction(data.TextBattleActionId);
        location = LocalLocationCatalog.Find(textScheme.LocalLocationId);
        return location?.FindEncounter(action?.EncounterId);
    }

    private void OnTextBattleConfirmed(string stageId, string actionId)
    {
        if (TextCommandsBlocked)
            return;
        textConfirmKey = null;
        if (!ExplorationService.BeginBattle(gameState, stageId, actionId, out LocalLocationDefinition _,
                out LocalEncounterDefinition encounter, out int minutes, out string reason))
        {
            ShowTextNotice(reason);
            return;
        }
        // Цена входа в бой — до боя; предбоевое сохранение её уже содержит.
        AdvanceTextMinutes(minutes);
        RefreshTextExploration();
        if (!string.IsNullOrEmpty(encounter.IntroDialogueId) && TryOpenNarrativeDialogueById(encounter.IntroDialogueId))
            return;
        textBattleLaunchRequested = true;
    }

    // Бой на поле места: экран локальной карты — только хозяин боя.
    private void LaunchTextBattle()
    {
        LocalEncounterDefinition encounter = PendingTextEncounter(out LocalLocationDefinition location);
        if (encounter == null || location == null)
        {
            ExplorationService.CancelBattle(gameState);
            ShowTextNotice("Бой не начался.");
            return;
        }
        if (!LocalExplorationService.Enter(gameState, location, null, out string reason, IsExplorationSandbox ? gameState.ActiveExpedition?.LocationId : null))
        {
            ExplorationService.CancelBattle(gameState);
            ShowTextNotice(reason);
            return;
        }
        // Отряд стоит у логова: бойцы — на ближайших клетках своей стороны.
        LocalAreaData area = encounter.TriggerArea;
        foreach (string personId in PartyPresence.PresentIds(gameState))
            LocalExplorationService.StorePartyPosition(gameState, personId, area.X + area.Width / 2f, area.Y + area.Height / 2f, 0);

        UndockNarrativeFromExploration();
        SetTextScreenVisible(false);
        textBattleHosting = true;
        OpenLocalScreen();
        if (!IsLocalScreenOpen)
        {
            AbortTextBattle("Бой не начался: место недоступно.");
            return;
        }
        localPendingEncounter = encounter;
        localBattleRequested = true;
    }

    private void AbortTextBattle(string notice)
    {
        textBattleHosting = false;
        ExplorationService.CancelBattle(gameState);
        if (LocalExplorationService.IsActive(gameState))
            LocalExplorationService.Exit(gameState);
        if (IsLocalScreenOpen)
            CloseLocalScreen();
        DockNarrativeIntoExploration();
        SetTextScreenVisible(true);
        ShowTextNotice(notice);
    }

    // Из OnLocalBattleFinished: итог боя уже применён к месту и партии.
    private bool ReturnFromTextBattle(CampaignBattleResult result)
    {
        if (!textBattleHosting)
            return false;
        textBattleHosting = false;
        ExplorationService.ApplyBattleOutcome(gameState, result);
        LocalExplorationService.Exit(gameState);
        CloseLocalScreen();
        DockNarrativeIntoExploration();
        SetTextScreenVisible(true);
        textNotice = null;
        RefreshTextExploration();
        Autosave();
        return true;
    }

    // ------------------------------------------------------------------
    // Диалог в правой панели
    // ------------------------------------------------------------------

    private bool narrativeDocked;
    private VisualElement savedNarrativeOverlay;
    private VisualElement savedNarrativePortrait;
    private Label savedNarrativePortraitPlaceholder;
    private Label savedNarrativeSpeaker;
    private Label savedNarrativeRole;
    private ScrollView savedNarrativeTextScroll;
    private VisualElement savedNarrativeHistory;
    private VisualElement savedNarrativeChoices;
    private VisualElement savedNarrativeCheckTooltip;

    private void DockNarrativeIntoExploration()
    {
        if (narrativeDocked || !textUiBound || !narrativeUiBound || IsNarrativeDialogueActive)
            return;
        savedNarrativeOverlay = narrativeDialogueOverlay;
        savedNarrativePortrait = narrativePortrait;
        savedNarrativePortraitPlaceholder = narrativePortraitPlaceholder;
        savedNarrativeSpeaker = narrativeSpeakerLabel;
        savedNarrativeRole = narrativeRoleLabel;
        savedNarrativeTextScroll = narrativeTextScroll;
        savedNarrativeHistory = narrativeHistoryContainer;
        savedNarrativeChoices = narrativeChoicesContainer;
        savedNarrativeCheckTooltip = narrativeCheckTooltip;

        narrativeDialogueOverlay = textDialogue;
        narrativePortrait = textPortrait;
        narrativePortraitPlaceholder = textPortraitPlaceholder;
        narrativeSpeakerLabel = textSpeaker;
        narrativeRoleLabel = textRole;
        narrativeTextScroll = textScroll;
        narrativeHistoryContainer = textDialogueHistory;
        narrativeChoicesContainer = textDialogueChoices;
        narrativeCheckTooltip = textCheckTooltip;
        narrativeCheckTooltipHost = null;
        textDialogue.style.display = DisplayStyle.None;
        narrativeDocked = true;
    }

    private void UndockNarrativeFromExploration()
    {
        if (!narrativeDocked)
            return;
        textDialogueChoices.Clear();
        textDialogueHistory.Clear();
        textDialogue.style.display = DisplayStyle.None;
        narrativeDialogueOverlay = savedNarrativeOverlay;
        narrativePortrait = savedNarrativePortrait;
        narrativePortraitPlaceholder = savedNarrativePortraitPlaceholder;
        narrativeSpeakerLabel = savedNarrativeSpeaker;
        narrativeRoleLabel = savedNarrativeRole;
        narrativeTextScroll = savedNarrativeTextScroll;
        narrativeHistoryContainer = savedNarrativeHistory;
        narrativeChoicesContainer = savedNarrativeChoices;
        narrativeCheckTooltip = savedNarrativeCheckTooltip;
        narrativeCheckTooltipHost = null;
        narrativeDocked = false;
    }

    // Портрет — только у сцены с персонажем (по базе диалогов); у рассказчика
    // и места рамки нет.
    private void ApplyDockedNarrativePortrait(string dialogueId, string speakerId)
    {
        DialogueDefinitionData dialogue = narrativeDialogueDatabase != null ? narrativeDialogueDatabase.FindDialogue(dialogueId) : null;
        Sprite sprite = dialogue != null && dialogue.SceneIllustration != null
            ? null
            : narrativeDialogueDatabase?.FindSpeaker(speakerId)?.Portrait;
        textPortrait.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : new StyleBackground((Texture2D)null);
        textPortrait.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
        textPortrait.style.display = sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
