using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.BattleSandbox;
using KingdomSurvival.DialogueDatabase;
using KingdomSurvival.UILayout;
using UnityEngine;
using UnityEngine.UIElements;

// Текстовое исследование места (бриф 30.11.2026, канон §9.6, §28.3–28.8;
// правки пользователя 30.11.2026; оформление «След фонаря»).
//
// Слева — рисунок вида места и случайная схема этой партии: вход у правого
// края, точки деревом вверх и влево. Видны вход и точки за исследованными;
// новая точка — «?». Справа — общее окно диалога в роли окна рассказчика:
// место, прогресс, точка; у «?» — кнопка «Исследовать», после неё —
// описание, что сделал отряд, итог и «Выйти». Сцены Базы диалогов идут в
// том же окне обычным порядком. Клик по точке только выбирает её. Пока
// экран открыт, часы мира стоят; действие тратит ровно показанную цену
// обычным ходом часов (AdvanceLocalHours).
//
// Схватка — прежний бой на месте (BattleSandbox на поле вида): экран места с
// локальной картой открывается только как хозяин боя, итог — на схему.
// Правила и состояние — ExplorationService; здесь показ и команды.
// Композиция рисунка, размер точки и толщина линий — UI Конструктор, экран
// «Исследование места»; окно справа — экран «Диалог».
public partial class PrototypeUIController
{
    private const string ExplorationOverlayClass = "narrative-dialogue-overlay--exploration";
    private const string TextPanelContentName = "text-exploration-panel-content";
    // Значки и маршруты «След фонаря» (Resources; растр в Git не хранится —
    // без него остаётся прежний рисованный вид).
    private const string ExplorationArtRoot = "ExplorationUI/";
    // Видимая оправа значка — около 2/3 холста 144×144: холст больше точки.
    private const float NodeArtScale = 1.5f;
    private const float RingDegreesPerSecond = 60f;

    private VisualElement textScreen;
    private VisualElement textArtColumn;
    private VisualElement textArt;
    private VisualElement textRoutes;
    private VisualElement textNodes;
    private Label textTimeLabel;
    private bool textUiBound;

    private GameState textBoundState;
    private ExplorationSchemeDefinition textScheme;
    private bool textScreenShown;
    // Окно диалога сейчас показывает место (а не сцену разговора).
    private bool textPanelShown;
    private readonly Dictionary<string, Button> textNodeButtons = new Dictionary<string, Button>();
    private Color textRouteColor = new Color(0.92f, 0.82f, 0.58f, 0.85f);
    private float textRouteWidth = 4f;
    private float textNodeDiameter = 28f;
    // Правая граница точек (координаты экрана): левее окна рассказчика.
    private float textNodesRight;
    // Где на рисунке (в его пикселях) раскладывается схема партии.
    private Rect textNodeArea;

    // Положение точки на рисунке в пикселях: доли схемы — внутри области точек.
    private Vector2 NodePx(Vector2 normalized) =>
        new Vector2(textNodeArea.x + normalized.x * textNodeArea.width, textNodeArea.y + normalized.y * textNodeArea.height);
    private Rect textImageRect;
    private string textRouteSignature;
    private ExplorationOutcome textDeferredOutcome;
    private bool textDeferredRewardShown;
    private GameState textOutcomeRollOwner;
    private bool IsTextOutcomeRolling => textOutcomeRollOwner != null && textOutcomeRollOwner == gameState;
    private bool textBattleLaunchRequested;
    private bool textBattleHosting;
    // Последние донесения действия (деньги, находка) — строкой под итогом.
    private string textNotice;

    private VisualTreeAsset textNodeTemplate;
    private readonly Dictionary<string, Texture2D> explorationArt = new Dictionary<string, Texture2D>();

    // Вращение кольца выбранной точки (реальное время UI, не часы игры).
    private IVisualElementScheduledItem textRingTicker;
    private string textRingStageId;
    private float textRingStart;

    public bool IsTextExplorationOpen => textScreenShown && textScheme != null;

    // Окно диалога над схемой: без затемнения, клики мимо панели — по рисунку.
    private bool IsNarrativeOverExploration => IsTextExplorationOpen && !textBattleHosting;

    // ------------------------------------------------------------------
    // Вход
    // ------------------------------------------------------------------

    // Картинка места для окна, где его ещё только нашли: та же, что встретит
    // игрока у входа (картинка фона места по ключу партии), иначе — фон вида.
    private Texture2D PlacePictureFor(LocationData location, out ExplorationPictureEntry entry)
    {
        entry = null;
        if (gameState == null || location == null)
            return null;
        ExplorationSchemeDefinition scheme = ExplorationCatalog.ForWorldLocation(gameState, location.Id);
        if (scheme == null)
            return null;
        ExplorationDatabaseAsset database = ExplorationDatabaseAsset.Load();
        string key = gameState.WorldSeed + ":" + ExplorationService.PlaceKey(gameState, scheme);
        entry = database?.BackgroundEntryFor(scheme, key);
        if (entry?.Picture == null)
            entry = null;
        return entry?.Picture ?? ExplorationDatabaseAsset.LoadBackground(scheme);
    }

    // Кадр картинки места во врезке — как у входа (сдвиг и приближение из базы).
    private void ApplyPictureCrop(ExplorationPictureEntry entry)
    {
        if (narrativePortrait == null || entry?.Picture == null)
            return;
        Vector2 frame = narrativePortrait.layout.size;
        if (frame.x < 1f || frame.y < 1f)
            return;
        Rect crop = ExplorationPictureEntry.Crop(frame, new Vector2(entry.Picture.width, entry.Picture.height), entry.Focus, entry.Zoom);
        narrativePortrait.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
        narrativePortrait.style.backgroundSize = new BackgroundSize(new Length(crop.width), new Length(crop.height));
        narrativePortrait.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Left, new Length(crop.x));
        narrativePortrait.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top, new Length(crop.y));
    }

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
            Debug.LogError("Исследование места «" + scheme.DisplayName + "» с ошибками данных:\n" + string.Join("\n", errors));
            AddReport("Место «" + scheme.DisplayName + "» сейчас недоступно: ошибка данных.");
            return true;
        }
        if (!ExplorationService.Enter(gameState, scheme, out string reason, sandbox))
        {
            AddReport(reason);
            return true;
        }
        RequestTextEntryReveal();
        OpenTextExplorationScreen();
        AddReport("Отряд вошёл: " + ExplorationService.PlaceName(gameState, scheme) + ".");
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

        if (textBattleHosting)
        {
            if (textBattle == null && textBattleHost == null)
                AbortTextBattle("Бой не начался.");
            return;
        }
        SetTextScreenVisible(true);

        bool dialogue = IsNarrativeDialogueActive;
        if (dialogue)
            textPanelShown = false;
        if (!dialogue && !HasBlockingModalWork())
        {
            if (textDeferredOutcome != null)
            {
                ExplorationOutcome outcome = textDeferredOutcome;
                textDeferredOutcome = null;
                bool shown = textDeferredRewardShown;
                textDeferredRewardShown = false;
                if (shown)
                    FinishTextAction(outcome, rewardAlreadyShown: true);
                else
                    PlayTextOutcome(outcome);
            }
            else if (textBattleLaunchRequested)
            {
                textBattleLaunchRequested = false;
                LaunchTextBattle();
                return;
            }
        }
        // Сцена закрылась без итога (вышли из разговора) — начатое действие
        // снимается, иначе кнопки остались бы заблокированы. Точка открыта,
        // действие можно начать снова.
        if (!dialogue && !HasBlockingModalWork() && textDeferredOutcome == null && !textBattleLaunchRequested)
        {
            LocalExplorationStateData data = gameState.LocalExploration;
            if (!string.IsNullOrEmpty(data.TextPendingStageId))
                ExplorationService.CancelPending(gameState);
            if (!string.IsNullOrEmpty(data.TextBattleStageId))
                ExplorationService.CancelBattle(gameState);
        }
        // Сцена или событие закрыли окно — окно снова показывает место.
        if (!dialogue && !HasBlockingModalWork() && (!textPanelShown || narrativeDialogueOverlay == null ||
                          narrativeDialogueOverlay.style.display == DisplayStyle.None ||
                          narrativeHistoryContainer?.Q(TextPanelContentName) == null))
            RefreshTextExploration();

        if (textTimeLabel != null && textPanelShown)
        {
            ContinuousClockSnapshot clock = ContinuousSimulationSystem.GetClock(gameState);
            textTimeLabel.text = "День " + clock.Day + " · " + ContinuousSimulationSystem.FormatClock(clock.HourOfDay);
        }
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
            {
                textScreen.BringToFront();
                narrativeDialogueOverlay?.BringToFront();
            }
        }
        if (visible && IsTextExplorationOpen)
            textRingTicker?.Resume();
        else
            textRingTicker?.Pause();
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
        if (textArtColumn == null || textArt == null || textRoutes == null || textNodes == null)
            return;

        textRoutes.generateVisualContent += DrawTextRoutesFallback;
        textArtColumn.RegisterCallback<GeometryChangedEvent>(_ => LayoutTextArt());
        textRingTicker = textScreen.schedule.Execute(TickTextRing).Every(16);
        textRingTicker.Pause();
        BindTextRevealLayer();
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
        textDeferredOutcome = null;
        textDeferredRewardShown = false;
        textBattleLaunchRequested = false;
        textBattleHosting = false;
        textNotice = null;
        textRouteSignature = null;
        textRingStageId = null;

        // Фон — случайная картинка пулов вида (устойчиво для партии и места).
        Texture2D background = ExplorationDatabaseAsset.Load()?.BackgroundFor(scheme, PictureKey()) ?? ExplorationDatabaseAsset.LoadBackground(scheme) ?? LayoutArtDefinition()?.Texture;
        // Пропорция — у этой самой картинки (иначе рисунок растягивается);
        // у картинки пула — свой кадр фона из базы.
        textBackground = background;
        textBackgroundEntry = ExplorationDatabaseAsset.Load()?.BackgroundEntryFor(scheme, PictureKey());
        if (textBackgroundEntry?.Picture != background)
            textBackgroundEntry = null;
        textArt.style.backgroundImage = background != null ? new StyleBackground(background) : new StyleBackground((Texture2D)null);
        textArt.style.backgroundColor = background != null ? new Color(0f, 0f, 0f, 0f) : new Color(0.13f, 0.12f, 0.1f);

        // Первый показ, загрузка, повторный вход — исходный снимок без вспышек.
        ResetTextReveal();
        textNodes.Clear();
        textRoutes.Clear();
        textNodeButtons.Clear();
        textScreenShown = true;
        SetTextScreenVisible(true);
        ContinuousSimulationSystem.SetPaused(gameState, true);
        RefreshTextExploration();
        textScreen.schedule.Execute(LayoutTextArt);
    }

    private void CloseTextExplorationScreen()
    {
        if (IsNarrativeDialogueActive)
            CloseNarrativeDialogue();
        if (textFindOutcome != null)
            ClearFindReward();
        DisposeTextBattle();
        HideTextPanel();
        textScheme = null;
        textBoundState = null;
        textScreenShown = false;
        textDeferredOutcome = null;
        textDeferredRewardShown = false;
        textOutcomeRollOwner = null;
        textBattleLaunchRequested = false;
        textBattleHosting = false;
        textRingStageId = null;
        ResetTextReveal();
        textRevealEntryPending = false;
        textNodes?.Clear();
        textRoutes?.Clear();
        textNodeButtons.Clear();
        SetTextScreenVisible(false);
    }

    private void ShowTextNotice(string text)
    {
        textNotice = text;
        RefreshTextExploration();
    }

    // ------------------------------------------------------------------
    // Левая часть: рисунок, точки, маршруты
    // ------------------------------------------------------------------

    private static UILayoutScreenDefinition ExplorationLayoutScreen()
    {
        UILayoutDatabaseAsset database = UILayoutRuntimeApplier.LoadDefaultDatabase();
        return database != null ? database.FindScreen(UILayoutExplorationArt.ScreenId) : null;
    }

    private static UILayoutElementDefinition LayoutArtDefinition() => ExplorationLayoutScreen()?.FindElement(UILayoutExplorationArt.ArtElementId);

    private Texture2D ExplorationArtTexture(string path)
    {
        if (!explorationArt.TryGetValue(path, out Texture2D texture))
        {
            texture = Resources.Load<Texture2D>(ExplorationArtRoot + path);
            explorationArt[path] = texture;
        }
        return texture;
    }

    private Vector2 StagePoint(ExplorationStageDefinition stage)
    {
        (float x, float y) = ExplorationService.Position(gameState, textScheme, stage);
        return new Vector2(x, y);
    }

    // Рамка рисунка по UI Конструктору; точки и линии — в долях рисунка.
    private void LayoutTextArt()
    {
        if (!IsTextExplorationOpen || textArtColumn == null)
            return;
        FitArtColumnToDialoguePanel();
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
        float diameter = (node != null && node.Rect.width > 0f ? node.Rect.width : 28f) * resolution;
        if (route != null)
        {
            textRouteColor = route.Tint;
            textRouteWidth = Mathf.Max(1f, (route.Rect.height > 0f ? route.Rect.height : 4f) * resolution);
        }

        // Рисунок стоит на месте — как задано в UI Конструкторе (режим, масштаб,
        // смещение); точки его не двигают. Схема партии раскладывается в
        // видимой части рисунка левее окна рассказчика и его имени.
        Vector2 offset = art != null ? new Vector2(art.ImageOffset.x * resolution, art.ImageOffset.y * resolution) : Vector2.zero;
        Rect rect = textBackgroundEntry != null
            // Картинка пула — по кадру фона, подогнанному в базе.
            ? ExplorationPictureEntry.Crop(frame, new Vector2(textBackground.width, textBackground.height),
                textBackgroundEntry.BackgroundFocus, textBackgroundEntry.BackgroundZoom)
            : UILayoutExplorationArt.Fit(frame, ImageAspect(), art != null ? art.ImageMode : UILayoutImageMode.Cover,
                art != null ? art.ImageScale : 1f, offset, null, 0f);
        if (rect.width < 1f)
            return;
        float nodesRight = textNodesRight > 1f ? Mathf.Min(frame.x, textNodesRight - textArtColumn.worldBound.x + textScreen.worldBound.x) : frame.x;
        if (nodesRight < frame.x * 0.4f)
            nodesRight = frame.x;
        float margin = diameter * NodeArtScale * 0.6f;
        float left = Mathf.Max(rect.x, 0f) + margin;
        float right = Mathf.Min(rect.xMax, nodesRight) - margin;
        float top = Mathf.Max(rect.y, 0f) + margin;
        float bottom = Mathf.Min(rect.yMax, frame.y) - margin;
        Rect area = new Rect(left - rect.x, top - rect.y, Mathf.Max(1f, right - left), Mathf.Max(1f, bottom - top));
        bool areaChanged = area != textNodeArea;
        textNodeArea = area;

        bool resized = areaChanged || rect != textImageRect || !Mathf.Approximately(diameter, textNodeDiameter);
        textNodeDiameter = diameter;
        if (rect != textImageRect)
        {
            textImageRect = rect;
            textArt.style.left = rect.x;
            textArt.style.top = rect.y;
            textArt.style.width = rect.width;
            textArt.style.height = rect.height;
        }
        float artSize = diameter * NodeArtScale;
        foreach (KeyValuePair<string, Button> entry in textNodeButtons)
        {
            Button button = entry.Value;
            button.style.width = diameter;
            button.style.height = diameter;
            button.style.marginLeft = -diameter / 2f;
            button.style.marginTop = -diameter / 2f;
            foreach (string part in new[] { "exploration-node-body", "exploration-node-ring" })
            {
                VisualElement layer = button.Q(part);
                if (layer == null)
                    continue;
                layer.style.width = artSize;
                layer.style.height = artSize;
                layer.style.left = (diameter - artSize) / 2f;
                layer.style.top = (diameter - artSize) / 2f;
            }
            button.Q<Label>("exploration-node-icon").style.fontSize = Mathf.Max(9f, diameter * 0.42f);
            ExplorationStageDefinition placed = textScheme.FindStage(entry.Key);
            if (placed != null)
            {
                Vector2 px = NodePx(StagePoint(placed));
                button.style.left = px.x;
                button.style.top = px.y;
            }
        }
        RebuildTextRoutes(resized);
    }

    private Texture2D textBackground;
    private ExplorationPictureEntry textBackgroundEntry;

    private float ImageAspect()
    {
        Texture background = textBackground != null ? textBackground : textArt?.resolvedStyle.backgroundImage.texture;
        if (background != null && background.height > 0)
            return background.width / (float)background.height;
        return textScheme != null && textScheme.ImageAspect > 0f ? textScheme.ImageAspect : 1.5f;
    }

    // Маршрут: подложка, повторяемые штрихи, сужающийся конец и стрелка по
    // направлению «предыдущая точка → эта». Оливковый — к пройденной точке,
    // светлый — к выбранной, охристый — к остальным. Без картинок «Следа
    // фонаря» — рисованные линии (DrawTextRoutesFallback).
    private void RebuildTextRoutes(bool force)
    {
        if (textScheme == null || textImageRect.width < 1f)
            return;
        string selected = gameState.LocalExploration.TextSelectedStageId;
        List<(ExplorationStageDefinition From, ExplorationStageDefinition To, ExplorationStageStatus Status)> links =
            new List<(ExplorationStageDefinition, ExplorationStageDefinition, ExplorationStageStatus)>();
        System.Text.StringBuilder signature = new System.Text.StringBuilder();
        foreach (ExplorationStageDefinition stage in ExplorationService.VisibleStages(gameState, textScheme))
        {
            ExplorationStageDefinition from = ExplorationService.MapStage(gameState, textScheme,
                ExplorationService.ParentOf(gameState, textScheme, stage));
            if (from == null || !ExplorationService.IsStageVisible(gameState, textScheme, from))
                continue;
            ExplorationStageStatus status = ExplorationService.StageStatus(gameState, textScheme, stage);
            links.Add((from, stage, status));
            signature.Append(stage.Id).Append((int)status).Append(stage.Id == selected ? "*" : "").Append(';');
        }
        string key = signature + "|" + textImageRect + "|" + textNodeArea + "|" + textRouteWidth + "|" + textNodeDiameter;
        if (!force && key == textRouteSignature)
            return;
        textRouteSignature = key;
        textRoutes.Clear();

        Texture2D underlay = ExplorationArtTexture("Routes/route_underlay");
        bool art = underlay != null && ExplorationArtTexture("Routes/route_unexplored_tile") != null;
        textRoutes.userData = art ? null : links;
        if (art)
        {
            foreach ((ExplorationStageDefinition from, ExplorationStageDefinition to, ExplorationStageStatus status) in links)
            {
                string tone = to.Id == selected ? "selected" : status == ExplorationStageStatus.Completed ? "explored" : "unexplored";
                VisualElement segment = BuildRouteSegment(StagePoint(from), StagePoint(to), tone);
                if (segment == null)
                    continue;
                if (status == ExplorationStageStatus.Locked)
                    segment.style.opacity = 0.6f;
                textRoutes.Add(segment);
            }
        }
        textRoutes.MarkDirtyRepaint();
    }

    private VisualElement BuildRouteSegment(Vector2 fromPoint, Vector2 toPoint, string tone)
    {
        Vector2 a = NodePx(fromPoint);
        Vector2 b = NodePx(toPoint);
        Vector2 direction = b - a;
        float full = direction.magnitude;
        // Линия не заходит в центр значков: обрезаем у оправы.
        float trim = textNodeDiameter * 0.55f;
        float length = full - trim * 2f;
        if (length < 4f)
            return null;
        direction /= full;
        Vector2 start = a + direction * trim;
        // Видимая толщина штриха в PNG — около 4 px из 24; route.height в
        // Конструкторе задаёт именно её.
        float k = textRouteWidth / 4f;
        float height = 24f * k;

        VisualElement segment = new VisualElement { pickingMode = PickingMode.Ignore, name = "exploration-route" };
        segment.AddToClassList("exploration-route");
        segment.AddToClassList("exploration-route--" + tone);
        segment.style.position = Position.Absolute;
        segment.style.left = start.x;
        segment.style.top = start.y - height / 2f;
        segment.style.width = length;
        segment.style.height = height;
        segment.style.transformOrigin = new TransformOrigin(new Length(0f), new Length(50f, LengthUnit.Percent));
        segment.style.rotate = new Rotate(new Angle(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, AngleUnit.Degree));
        segment.style.opacity = Mathf.Clamp01(textRouteColor.a / 0.85f);

        void Layer(string texture, float left, float width, float layerHeight, bool tile)
        {
            VisualElement layer = new VisualElement { pickingMode = PickingMode.Ignore };
            layer.style.position = Position.Absolute;
            layer.style.left = left;
            layer.style.width = width;
            layer.style.height = layerHeight;
            layer.style.top = (height - layerHeight) / 2f;
            layer.style.backgroundImage = new StyleBackground(ExplorationArtTexture(texture));
            if (tile)
            {
                layer.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.NoRepeat);
                layer.style.backgroundSize = new BackgroundSize(new Length(128f * k), new Length(layerHeight));
                layer.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Left);
            }
            segment.Add(layer);
        }

        float tail = Mathf.Min(56f * k, length * 0.4f);
        Layer("Routes/route_underlay", 0f, length, height, false);
        Layer("Routes/route_" + tone + "_tile", 0f, length - tail, height, true);
        Layer("Routes/route_" + tone + "_tail", length - tail, tail, height, false);
        float arrowWidth = 40f * k;
        if (length > arrowWidth * 3f)
            Layer("Routes/route_" + tone + "_arrow", length / 2f - arrowWidth / 2f, arrowWidth, 32f * k, false);
        return segment;
    }

    // Запасной вид без картинок: тёмная подложка и светлая линия.
    private void DrawTextRoutesFallback(MeshGenerationContext context)
    {
        if (!(textRoutes.userData is List<(ExplorationStageDefinition From, ExplorationStageDefinition To, ExplorationStageStatus Status)> links) ||
            links.Count == 0 || textImageRect.width < 1f)
            return;
        Painter2D painter = context.painter2D;
        painter.lineCap = LineCap.Round;
        for (int pass = 0; pass < 2; pass++)
        {
            painter.strokeColor = pass == 0 ? new Color(0f, 0f, 0f, 0.55f * textRouteColor.a) : textRouteColor;
            painter.lineWidth = pass == 0 ? textRouteWidth + 3f : textRouteWidth;
            foreach ((ExplorationStageDefinition from, ExplorationStageDefinition to, ExplorationStageStatus _) in links)
            {
                Vector2 a = StagePoint(from);
                Vector2 b = StagePoint(to);
                painter.BeginPath();
                painter.MoveTo(NodePx(a));
                painter.LineTo(NodePx(b));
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
        button.clicked += () => OnTextNodeClicked(stageId);
        textNodes.Add(button);
        textNodeButtons[stage.Id] = button;
        return button;
    }

    private void RefreshTextNodes()
    {
        string selected = gameState.LocalExploration.TextSelectedStageId;
        bool battleRequired = ExplorationService.RequiredBattleAfterFailedCheck(gameState) != null;
        bool art = ExplorationArtTexture("Nodes/node_unexplored") != null;
        foreach (ExplorationStageDefinition stage in textScheme.Stages)
        {
            ExplorationStageStatus status = ExplorationService.StageStatus(gameState, textScheme, stage);
            if (status == ExplorationStageStatus.Hidden || ExplorationService.MapStage(gameState, textScheme, stage).Id != stage.Id)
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
            bool isSelected = stage.Id == selected;
            button.SetEnabled(!battleRequired || isSelected);
            bool battle = ExplorationService.IsBattleAvailable(gameState, textScheme, stage) ||
                ExplorationService.ReadyBattleAfterAction(gameState, textScheme, stage) != null;
            Vector2 point = StagePoint(stage);
            Vector2 px = NodePx(point);
            button.style.left = px.x;
            button.style.top = px.y;
            button.EnableInClassList("exploration-node--art", art);
            button.EnableInClassList("exploration-node--entry", entry);
            button.EnableInClassList("exploration-node--unknown", status == ExplorationStageStatus.Unknown);
            button.EnableInClassList("exploration-node--available", status == ExplorationStageStatus.Available);
            button.EnableInClassList("exploration-node--done", status == ExplorationStageStatus.Completed && !battle);
            button.EnableInClassList("exploration-node--locked", status == ExplorationStageStatus.Locked);
            button.EnableInClassList("exploration-node--enemy", battle);
            button.EnableInClassList("exploration-node--selected", isSelected);
            button.Q<Label>("exploration-node-name").text = status == ExplorationStageStatus.Unknown
                ? "?"
                : ExplorationService.StageTitle(gameState, textScheme, stage);

            // Знак: вход — дверь; доступный бой — череп; пройдена — галочка;
            // закрыта — свой знак; «?» — неисследованная; выбранная
            // доступная — светлый центр.
            string body = entry ? "node_entrance"
                : battle ? "node_enemy_slate"
                : status == ExplorationStageStatus.Completed ? "node_explored"
                : status == ExplorationStageStatus.Locked ? "node_locked"
                : status == ExplorationStageStatus.Available && isSelected ? "node_selected_body"
                : "node_unexplored";
            VisualElement bodyLayer = button.Q("exploration-node-body");
            VisualElement ringLayer = button.Q("exploration-node-ring");
            Texture2D bodyTexture = ExplorationArtTexture("Nodes/" + body);
            if (bodyLayer != null)
            {
                bodyLayer.style.backgroundImage = bodyTexture != null ? new StyleBackground(bodyTexture) : new StyleBackground((Texture2D)null);
                bodyLayer.style.display = bodyTexture != null ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (ringLayer != null)
            {
                Texture2D ring = ExplorationArtTexture("Nodes/selected_ring");
                ringLayer.style.backgroundImage = ring != null ? new StyleBackground(ring) : new StyleBackground((Texture2D)null);
                if (!isSelected)
                    ringLayer.style.rotate = new Rotate(new Angle(0f));
            }
            string glyph = status == ExplorationStageStatus.Unknown ? "?"
                : entry ? "⌂"
                : battle ? "☠"
                : status == ExplorationStageStatus.Completed ? "✓"
                : status == ExplorationStageStatus.Locked ? "–"
                : "•";
            Label icon = button.Q<Label>("exploration-node-icon");
            icon.text = glyph;
            // С картинкой знак уже нарисован; текстовым остаётся только «?».
            icon.style.display = !art || status == ExplorationStageStatus.Unknown ? DisplayStyle.Flex : DisplayStyle.None;
        }
        if (textRingStageId != selected)
        {
            textRingStageId = selected;
            textRingStart = Time.realtimeSinceStartup;
        }
        // Новые пути после результата — акцент (PrototypeUIController.TextExplorationRevealFx).
        DetectTextReveals();
    }

    // Одно кольцо крутится по часовой: 60°/с, от 0° при новом выборе.
    private void TickTextRing()
    {
        if (!IsTextExplorationOpen || textBattleHosting || string.IsNullOrEmpty(textRingStageId) ||
            !textNodeButtons.TryGetValue(textRingStageId, out Button button))
            return;
        VisualElement ring = button.Q("exploration-node-ring");
        if (ring == null)
            return;
        float angle = (Time.realtimeSinceStartup - textRingStart) * RingDegreesPerSecond % 360f;
        ring.style.rotate = new Rotate(new Angle(angle, AngleUnit.Degree));
    }

    // ------------------------------------------------------------------
    // Правая часть: окно рассказчика (общее окно диалога)
    // ------------------------------------------------------------------

    private void EnterExplorationOverlayMode()
    {
        if (narrativeDialogueOverlay == null)
            return;
        narrativeDialogueOverlay.AddToClassList(ExplorationOverlayClass);
        narrativeDialogueOverlay.pickingMode = PickingMode.Ignore;
        narrativeDialogueOverlay.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
        EnsureExplorationSkin();
    }

    private void LeaveExplorationOverlayMode()
    {
        if (narrativeDialogueOverlay == null)
            return;
        narrativeDialogueOverlay.RemoveFromClassList(ExplorationOverlayClass);
        // Знак «?» — только у неизвестной точки исследования.
        SetExplorationUnknownPortrait(false);
        ClearExplorationNarratorFrame();
        ResetNarratorCrop();
        if (narrativePortrait != null)
            narrativePortrait.style.backgroundImage = StyleKeyword.Null;
        narrativeDialogueOverlay.pickingMode = PickingMode.Position;
        if (narrativeSpeakerLabel != null)
            narrativeSpeakerLabel.pickingMode = PickingMode.Position;
        if (narrativeRoleLabel != null)
            narrativeRoleLabel.pickingMode = PickingMode.Position;
        narrativeDialogueOverlay.style.backgroundColor = StyleKeyword.Null;
    }

    private void HideTextPanel()
    {
        if (textPanelShown && !IsNarrativeDialogueActive && narrativeDialogueOverlay != null)
        {
            narrativeHistoryContainer?.Clear();
            narrativeChoicesContainer?.Clear();
            narrativeDialogueOverlay.style.display = DisplayStyle.None;
            if (narrativePortrait != null)
                narrativePortrait.style.display = DisplayStyle.Flex;
        }
        textPanelShown = false;
        textTimeLabel = null;
        LeaveExplorationOverlayMode();
    }

    private void RefreshTextExploration()
    {
        if (!IsTextExplorationOpen || gameState?.LocalExploration == null)
            return;
        RefreshTextNodes();
        if (!IsNarrativeDialogueActive && !textBattleHosting && !HasBlockingModalWork())
            RenderTextPanel();
        else if (HasBlockingModalWork())
            textPanelShown = false;
        LayoutTextArt();
    }

    // Рассказчик: имя и портрет из базы исследования, иначе — рассказчик Базы диалогов.
    // Окно рассказчика (рамка портрета окна диалога) видно всегда: в нём
    // картинка точки после «Исследовать»; у «?» — портрет рассказчика; у
    // входа — рисунок места. Подписи над рисунком клики не перехватывают.
    private void ApplyExplorationNarrator(ExplorationStageDefinition stage, ExplorationSituationDefinition row, bool unknown)
    {
        ExplorationDatabaseAsset database = ExplorationDatabaseAsset.Load();
        string name = database != null ? database.NarratorDisplayName : ExplorationDatabaseAsset.DefaultNarratorName;
        // Своя картинка точки (только её); у входа — картинка фона места с её кадром.
        ExplorationPictureEntry entry = null;
        if (database != null && !unknown && row != null)
            entry = database.NarratorPictureFor(row.Id);
        else if (database != null && ExplorationService.IsEntry(textScheme, stage))
            entry = database.BackgroundEntryFor(textScheme, PictureKey());
        Texture2D picture = entry?.Picture;
        Sprite narrator = database != null ? database.narratorPortrait : null;
        if (picture == null && narrator == null && ExplorationService.IsEntry(textScheme, stage) &&
            narrativeDialogueDatabase?.FindSpeaker("narrator")?.Portrait == null)
            picture = ExplorationDatabaseAsset.LoadBackground(textScheme);
        if (narrativeSpeakerLabel != null)
        {
            narrativeSpeakerLabel.text = name;
            narrativeSpeakerLabel.pickingMode = PickingMode.Ignore;
        }
        if (narrativeRoleLabel != null)
        {
            narrativeRoleLabel.text = string.Empty;
            narrativeRoleLabel.pickingMode = PickingMode.Ignore;
        }
        if (narrativePortrait != null)
        {
            narrativePortrait.style.backgroundImage = StyleKeyword.Null;
            narrativePortrait.style.display = DisplayStyle.Flex;
        }
        if (narrativePortraitPlaceholder != null)
            narrativePortraitPlaceholder.style.display = DisplayStyle.None;
        textNarratorFrameActive = true;
        textNarratorPicture = picture;
        textNarratorPictureEntry = entry;
        textNarratorPortrait = narrator;
        // Неизвестный этап: во врезке — ткань панели и знак вопроса.
        SetExplorationUnknownPortrait(unknown);
        // Имя могло смениться без смены размеров подписи — тень под ним пересчитать.
        ScheduleExplorationSkinLayout();
        if (narrativePortrait != null && !textNarratorCropBound)
        {
            narrativePortrait.RegisterCallback<GeometryChangedEvent>(_ => ApplyExplorationNarratorFrame());
            textNarratorCropBound = true;
        }
        ApplyExplorationNarratorFrame();
    }

    private bool textNarratorFrameActive;
    private Texture2D textNarratorPicture;
    private ExplorationPictureEntry textNarratorPictureEntry;
    private Sprite textNarratorPortrait;

    // Ключ случайного выбора картинок: партия и место.
    private string PictureKey() => (gameState?.WorldSeed ?? 0) + ":" + ExplorationService.PlaceKey(gameState, textScheme);
    private bool textNarratorCropBound;

    private void ApplyExplorationNarratorFrame()
    {
        if (!textNarratorFrameActive || narrativePortrait == null ||
            !IsNarrativeOverExploration || IsNarrativeDialogueActive || eventDialogueShown)
            return;

        if (textNarratorPicture == null)
        {
            NarrativeDialogueRendering.ApplySpeakerPortrait(narrativePortrait, null, narrativeDialogueDatabase,
                null, "narrator", GetNarrativeScreenSize(), textNarratorPortrait);
            return;
        }

        Vector2 frame = narrativePortrait.layout.size;
        if (!(frame.x >= 1f && frame.y >= 1f))
            return;

        UILayoutDatabaseAsset layout = UILayoutRuntimeApplier.LoadDefaultDatabase();
        UILayoutElementDefinition portrait = layout?.FindScreen(UILayoutDatabaseAsset.NarrativeDialogueScreenId)?.FindElement("portrait");
        Vector2 focus = textNarratorPictureEntry?.Focus ?? new Vector2(0.5f, 0.5f);
        float zoom = textNarratorPictureEntry?.Zoom ?? 1f;
        Vector2 sourceSize = new Vector2(textNarratorPicture.width, textNarratorPicture.height);
        Rect crop = ExplorationPictureEntry.Crop(frame, sourceSize, focus, zoom);
        if (layout != null)
            crop = UILayoutExplorationArt.ApplyNarratorImageLayout(crop, sourceSize, frame, portrait,
                layout.ReferenceResolution, GetNarrativeScreenSize());
        UILayoutRuntimeApplier.ApplyCroppedImage(narrativePortrait, textNarratorPicture, crop, portrait);
    }

    private void ClearExplorationNarratorFrame()
    {
        if (textNarratorFrameActive)
        {
            textNarratorFrameActive = false;
            UILayoutRuntimeApplier.ClearDynamicImage(narrativePortrait);
        }
        textNarratorPicture = null;
        textNarratorPictureEntry = null;
        textNarratorPortrait = null;
    }

    private void ResetNarratorCrop()
    {
        if (narrativePortrait == null)
            return;
        narrativePortrait.style.backgroundRepeat = StyleKeyword.Null;
        narrativePortrait.style.backgroundSize = StyleKeyword.Null;
        narrativePortrait.style.backgroundPositionX = StyleKeyword.Null;
        narrativePortrait.style.backgroundPositionY = StyleKeyword.Null;
    }

    private void RenderTextPanel()
    {
        if (narrativeDialogueOverlay == null || narrativeHistoryContainer == null || narrativeChoicesContainer == null)
            return;
        EnterExplorationOverlayMode();
        ExplorationStageDefinition stage = textScheme.FindStage(gameState.LocalExploration.TextSelectedStageId) ?? textScheme.EntryStage;
        ExplorationSituationDefinition row = ExplorationService.RowAt(gameState, textScheme, stage);
        ExplorationStageStatus status = ExplorationService.StageStatus(gameState, textScheme, stage);
        ExplorationStageDefinition followUpBattle = ExplorationService.ReadyBattleAfterAction(gameState, textScheme, stage);
        bool unknown = status == ExplorationStageStatus.Unknown;
        ApplyExplorationNarrator(stage, row, unknown);

        narrativeHistoryContainer.Clear();
        VisualElement content = new VisualElement { name = TextPanelContentName };
        content.AddToClassList("text-exploration-panel-content");

        VisualElement header = new VisualElement();
        header.AddToClassList("text-exploration-header");
        header.Add(PanelLabel("text-exploration-place", ExplorationService.PlaceName(gameState, textScheme).ToUpperInvariant(), "text-exploration-place"));
        textTimeLabel = PanelLabel("text-exploration-time", string.Empty, "text-exploration-time");
        header.Add(textTimeLabel);
        content.Add(header);

        float progress = ExplorationService.Progress(gameState, textScheme);
        VisualElement progressRow = new VisualElement();
        progressRow.AddToClassList("text-exploration-progress");
        progressRow.Add(PanelLabel("text-exploration-progress-label", "Исследовано", "text-exploration-progress-label"));
        VisualElement bar = new VisualElement();
        bar.AddToClassList("text-exploration-progress-bar");
        VisualElement fill = new VisualElement();
        fill.AddToClassList("text-exploration-progress-fill");
        fill.style.width = Length.Percent(progress * 100f);
        bar.Add(fill);
        progressRow.Add(bar);
        progressRow.Add(PanelLabel("text-exploration-progress-value", Mathf.RoundToInt(progress * 100f) + "%", "text-exploration-progress-value"));
        content.Add(progressRow);

        content.Add(PanelLabel("text-exploration-stage-title", ExplorationService.StageTitle(gameState, textScheme, stage), "text-exploration-stage-title"));
        // Описание → что сделал отряд → итог.
        AddPanelText(content, "text-exploration-description", ExplorationService.StageDescription(gameState, textScheme, stage), null);
        if (!unknown && row != null)
        {
            // История точки: осмотр → (прошли мимо) → действие, проверка, итог.
            ExplorationRecordData record = ExplorationService.FindRecord(gameState, textScheme, stage.Id);
            if (record != null && record.Inspected)
            {
                content.Add(PanelLabel("text-exploration-inspect", "— " + row.InspectLabel, "narrative-dialogue-history-player"));
                AddPanelText(content, "text-exploration-inspect-text", row.InspectText, null);
            }
            bool completed = ExplorationService.IsStageCompleted(gameState, textScheme, stage);
            bool bypassIsLastResult = row.AllowBattleBypass && record?.ResultText == row.SkipText;
            if (!completed && record != null && record.Skipped && (!ExplorationService.IsBattle(row) || bypassIsLastResult))
            {
                content.Add(PanelLabel("text-exploration-player", "— " + (string.IsNullOrWhiteSpace(row.SkipLabel) ? "Пойти дальше" : row.SkipLabel), "narrative-dialogue-history-player"));
                AddPanelText(content, "text-exploration-result", record.ResultText, "text-exploration-result");
            }
            else if (ExplorationService.HasActed(gameState, textScheme, stage))
            {
                content.Add(PanelLabel("text-exploration-player", "— " + ExplorationService.ActionLabel(row), "narrative-dialogue-history-player"));
                AddPanelText(content, "text-exploration-check", record?.CheckText, "narrative-dialogue-history-check-result");
                string text = ExplorationService.StageResultText(gameState, textScheme, stage);
                if (textFindOutcome != null)
                    text = FindOutcomeText(textFindOutcome, text);
                AddPanelText(content, "text-exploration-result", text, "text-exploration-result");
            }
            string warning = followUpBattle != null
                ? ExplorationService.RowAt(gameState, textScheme, followUpBattle).ConfirmText
                : ExplorationService.IsBattleAvailable(gameState, textScheme, stage) ? row.ConfirmText : null;
            AddPanelText(content, "text-exploration-risk", warning, "text-exploration-risk");
            AddPanelText(content, "text-exploration-battle-result", ExplorationService.BattleStepResult(gameState, textScheme, stage),
                "text-exploration-result");
        }
        if (ExplorationService.IsEntry(textScheme, stage) && ExplorationService.IsFullyExplored(gameState, textScheme))
            AddPanelText(content, "text-exploration-result", "Место исследовано полностью.", "text-exploration-result");
        AddPanelText(content, "text-exploration-notice", textNotice, "event-dialogue-consequence");
        if (textFindOutcome != null)
            content.Add(BuildFindReward(textFindOutcome.Reward));

        VisualElement entry = new VisualElement();
        entry.AddToClassList("narrative-dialogue-history-entry");
        entry.Add(content);
        narrativeHistoryContainer.Add(entry);

        if (textFindOutcome != null)
            RenderFindRewardContinue();
        else
            RenderTextActions(stage, row, status, followUpBattle);
        ApplyNarrativeLayoutPresentation();
        narrativeDialogueOverlay.style.display = DisplayStyle.Flex;
        narrativeDialogueOverlay.BringToFront();
        textPanelShown = true;
        if (narrativeTextScroll != null)
            narrativeTextScroll.scrollOffset = Vector2.zero;
    }

    private static Label PanelLabel(string name, string text, string className)
    {
        Label label = new Label(text ?? string.Empty) { name = name };
        label.AddToClassList(className);
        return label;
    }

    // Текст места — тем же классом, что реплики окна.
    private static void AddPanelText(VisualElement parent, string name, string text, string className)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;
        Label label = PanelLabel(name, text, "narrative-dialogue-history-text");
        if (!string.IsNullOrEmpty(className))
            label.AddToClassList(className);
        parent.Add(label);
    }

    private Button AddTextChoice(string name, string label, string cost, System.Action onClick, params string[] classes)
    {
        Button button = InstantiateFlatTemplate<Button>(LoadNarrativeChoiceButtonTemplate(), "narrative-dialogue-choice");
        if (button == null)
            return null;
        button.name = name;
        button.text = string.IsNullOrEmpty(cost) ? label : label + "  ·  " + cost;
        foreach (string className in classes)
            button.AddToClassList(className);
        button.clicked += onClick;
        narrativeChoicesContainer.Add(button);
        return button;
    }

    private static string CostText(int minutes)
    {
        if (minutes <= 0)
            return null;
        return minutes < 60 ? minutes + " мин" : (minutes / 60) + " ч" + (minutes % 60 > 0 ? " " + minutes % 60 + " мин" : string.Empty);
    }

    // Только то, что можно сделать сейчас; сделанное в кнопки не попадает.
    private void RenderTextActions(ExplorationStageDefinition stage, ExplorationSituationDefinition row, ExplorationStageStatus status,
        ExplorationStageDefinition followUpBattle)
    {
        narrativeChoicesContainer.Clear();
        bool pending = ExplorationService.HasPending(gameState);
        ExplorationStageDefinition requiredBattle = ExplorationService.RequiredBattleAfterFailedCheck(gameState);
        followUpBattle = requiredBattle ?? followUpBattle;
        string stageId = stage.Id;
        int minutes = ExplorationService.DisplayedMinutes(gameState, textScheme, stage);
        if (followUpBattle != null)
            AddTextChoice("exploration-battle", "К бою",
                CostText(ExplorationService.DisplayedMinutes(gameState, textScheme, followUpBattle)),
                () => OnTextBattleClicked(followUpBattle.Id), "exploration-choice--danger")?.SetEnabled(!pending);
        else if (status == ExplorationStageStatus.Unknown)
            AddTextChoice("exploration-explore", "Исследовать", CostText(minutes), () => OnTextExploreClicked(stageId))?.SetEnabled(!pending);
        else if (ExplorationService.IsBattleAvailable(gameState, textScheme, stage))
        {
            if (ExplorationService.CanBypassBattle(gameState, textScheme, stage))
                AddTextChoice("exploration-skip", row.SkipLabel, CostText(row.BattleBypassMinutes),
                    () => OnTextSkipClicked(stageId))?.SetEnabled(!pending);
            AddTextChoice("exploration-battle", ExplorationService.ActionLabel(row), CostText(minutes), () => OnTextBattleClicked(stageId),
                "exploration-choice--danger")?.SetEnabled(!pending);
        }
        else if (ExplorationService.CanInspect(gameState, textScheme, stage))
        {
            // Сначала осмотреть, потом решать.
            AddTextChoice("exploration-inspect", row.InspectLabel, null, () => OnTextInspectClicked(stageId))?.SetEnabled(!pending);
            if (!(ExplorationService.FindRecord(gameState, textScheme, stageId)?.Skipped ?? false))
                AddTextChoice("exploration-skip", string.IsNullOrWhiteSpace(row.SkipLabel) ? "Пойти дальше" : row.SkipLabel, null,
                    () => OnTextSkipClicked(stageId))?.SetEnabled(!pending);
        }
        else if (ExplorationService.CanAttempt(gameState, textScheme, stage))
        {
            // Выбор после «Исследовать»: действие точки (с проверкой — её
            // шанс на кнопке, без сложности — решение 07.12.2026) или пойти дальше.
            string hint = CostText(minutes);
            if (ExplorationService.UsesCheck(row))
            {
                int chance = Mathf.RoundToInt((float)ExplorationService.CheckChance(gameState, textScheme, row) * 100f);
                string check = "Шанс " + chance + "%";
                hint = hint != null ? check + " · " + hint : check;
            }
            string blockedReason = ExplorationService.ActionBlockedReason(gameState, row);
            AddTextChoice("exploration-attempt", ExplorationService.ActionLabel(row),
                string.IsNullOrEmpty(blockedReason) ? hint : blockedReason,
                () => OnTextAttemptClicked(stageId))?.SetEnabled(!pending && string.IsNullOrEmpty(blockedReason));
            if (!(ExplorationService.FindRecord(gameState, textScheme, stageId)?.Skipped ?? false))
                AddTextChoice("exploration-skip", string.IsNullOrWhiteSpace(row.SkipLabel) ? "Пойти дальше" : row.SkipLabel, null,
                    () => OnTextSkipClicked(stageId))?.SetEnabled(!pending);
        }
        else if (ExplorationService.CanRepeat(gameState, textScheme, stage))
            AddTextChoice("exploration-repeat", ExplorationService.ActionLabel(row), CostText(minutes), () => OnTextAttemptClicked(stageId))?.SetEnabled(!pending);
        if (requiredBattle != null)
            return;
        // С точки — сначала ко входу; выйти из места можно только от входа.
        if (ExplorationService.IsEntry(textScheme, stage))
            AddTextChoice("text-exploration-exit-button", "Выйти", null, OnTextExitClicked, "narrative-dialogue-choice-exit")?.SetEnabled(!pending);
        else
        {
            if (ExplorationService.CanUseSecondaryExit(gameState, stageId))
                AddTextChoice("text-exploration-secondary-exit", "Выйти через другой ход", null,
                    () => OnTextSecondaryExitClicked(stageId), "narrative-dialogue-choice-exit")?.SetEnabled(!pending);
            AddTextChoice("text-exploration-to-entry", "Ко входу", null, OnTextToEntryClicked, "narrative-dialogue-choice-exit")?.SetEnabled(!pending);
        }
    }

    private void OnTextInspectClicked(string stageId)
    {
        if (TextCommandsBlocked)
            return;
        textNotice = null;
        if (ExplorationService.Inspect(gameState, stageId))
        {
            RefreshTextExploration();
            Autosave();
        }
    }

    private void OnTextToEntryClicked()
    {
        if (TextCommandsBlocked)
            return;
        if (!ExplorationService.Select(gameState, textScheme.EntryStageId))
            return;
        textNotice = null;
        RefreshTextExploration();
    }

    // Рисунок занимает место слева от панели окна диалога.
    private void FitArtColumnToDialoguePanel()
    {
        VisualElement panel = narrativeDialogueOverlay?.Q<VisualElement>("narrative-dialogue-panel");
        if (panel == null || textScreen == null || (!textPanelShown && !IsNarrativeDialogueActive))
            return;
        float screenWidth = textScreen.layout.width;
        float overlayLeft = narrativeDialogueOverlay.ChangeCoordinatesTo(textScreen, Vector2.zero).x;
        float left = overlayLeft + panel.layout.x;
        // Рисунок тянется до панели и виден за рамкой рассказчика; точки —
        // только левее рамки и имени рассказчика (textNodesRight).
        float zone = left;
        if (narrativePortrait != null && narrativePortrait.resolvedStyle.display == DisplayStyle.Flex && narrativePortrait.layout.width > 1f)
            zone = Mathf.Min(zone, overlayLeft + narrativePortrait.layout.x - 8f);
        if (TryGetNarrativeSpeakerTextBounds(out Rect speakerBounds))
            zone = Mathf.Min(zone, overlayLeft + speakerBounds.xMin - 8f);
        textNodesRight = zone > 0f ? zone : 0f;
        if (screenWidth < 1f || panel.layout.width < 1f || left <= 0f || left >= screenWidth)
            return;
        float right = screenWidth - left;
        if (Mathf.Abs(textArtColumn.resolvedStyle.right - right) < 0.5f && textArtColumn.style.width.keyword == StyleKeyword.Auto)
            return;
        textArtColumn.style.right = right;
        textArtColumn.style.width = StyleKeyword.Auto;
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
        if (stageId == gameState.LocalExploration.TextSelectedStageId)
            return;
        if (!ExplorationService.Select(gameState, stageId))
            return;
        textNotice = null;
        RefreshTextExploration();
    }

    // Сцена разговора займёт окно: портрет — по обычным правилам окна.
    private void PrepareTextDialogue()
    {
        ClearExplorationNarratorFrame();
        SetExplorationUnknownPortrait(false);
        ResetNarratorCrop();
        // Сцена кладёт свой портрет сама — картинка места под ним не нужна.
        if (narrativePortrait != null)
            narrativePortrait.style.backgroundImage = StyleKeyword.Null;
        textPanelShown = false;
        textTimeLabel = null;
        if (narrativePortrait != null)
            narrativePortrait.style.display = DisplayStyle.Flex;
    }

    // «Исследовать» у «?» или повтор действия (крепь).
    private void OnTextExploreClicked(string stageId)
    {
        if (TextCommandsBlocked)
            return;
        textNotice = null;
        if (!ExplorationService.Explore(gameState, stageId, out ExplorationActionPlan plan, out string reason))
        {
            ShowTextNotice(reason);
            return;
        }
        if (plan.RevealOnly)
        {
            AdvanceTextMinutes(plan.Minutes);
            RefreshInterface();
            RefreshTextExploration();
            Autosave();
            return;
        }
        if (!string.IsNullOrEmpty(plan.DialogueId))
        {
            PrepareTextDialogue();
            if (!TryOpenNarrativeDialogueById(plan.DialogueId))
            {
                ExplorationService.CancelPending(gameState);
                ShowTextNotice("Сейчас не получится.");
            }
            RefreshTextNodes();
            return;
        }
        PlayTextOutcome(ExplorationService.CompletePending(gameState));
    }

    // Канон v1.77 §27.12.5: проверка точки — бросок D12, затем итог.
    private void PlayTextOutcome(ExplorationOutcome outcome)
    {
        if (outcome?.Reward.HasFind == true)
            outcome.Reward.SuppressToasts();
        if (outcome?.CheckPresentation != null && outcome.CheckPresentation.HasDice)
        {
            GameState owner = gameState;
            textOutcomeRollOwner = owner;
            D12DiceRollOverlay.Play(interfaceRoot, outcome.CheckPresentation, () =>
            {
                if (textOutcomeRollOwner != owner)
                    return;
                textOutcomeRollOwner = null;
                if (owner == gameState && IsTextExplorationOpen)
                    FinishTextAction(outcome);
            });
            return;
        }
        FinishTextAction(outcome);
    }

    private void OnTextAttemptClicked(string stageId)
    {
        if (TextCommandsBlocked)
            return;
        textNotice = null;
        if (!ExplorationService.Attempt(gameState, stageId, out ExplorationActionPlan plan, out string reason))
        {
            ShowTextNotice(reason);
            return;
        }
        if (!string.IsNullOrEmpty(plan.DialogueId))
        {
            PrepareTextDialogue();
            if (!TryOpenNarrativeDialogueById(plan.DialogueId))
            {
                ExplorationService.CancelPending(gameState);
                ShowTextNotice("Сейчас не получится.");
            }
            RefreshTextNodes();
            return;
        }
        PlayTextOutcome(ExplorationService.CompletePending(gameState));
    }

    private void OnTextSkipClicked(string stageId)
    {
        if (TextCommandsBlocked)
            return;
        textNotice = null;
        FinishTextAction(ExplorationService.Skip(gameState, stageId));
    }

    private void FinishTextAction(ExplorationOutcome outcome, bool rewardAlreadyShown = false)
    {
        if (outcome == null)
            return;
        foreach (string report in outcome.Reports)
            AddReport(report);
        List<string> notices = outcome.Reports.FindAll(report =>
            !outcome.Reward.HasFind || !outcome.RewardReports.Contains(report));
        textNotice = notices.Count > 0 ? string.Join(" ", notices) : null;
        if (!string.IsNullOrEmpty(outcome.ReadyBattleStageId))
            ExplorationService.Select(gameState, outcome.StageId);

        void Complete()
        {
            AdvanceTextMinutes(outcome.Minutes);
            RefreshInterface();
            RefreshTextExploration();
            Autosave();
        }

        if (outcome.Reward.HasFind && !rewardAlreadyShown)
        {
            outcome.Reward.SuppressToasts();
            outcome.Reward.RecordInChronicle(gameState);
            textFindOutcome = outcome;
            HoldFindReward(Complete);
            RefreshTextNodes();
            RenderTextPanel();
        }
        else
            Complete();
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

    // Из OnStoryDialogueCompleted: итог осмотра или финал вступления к уже выбранной схватке.
    private void OnTextExplorationDialogueCompleted(string dialogueId)
    {
        if (textDeferredOutcome != null)
            return;
        ExplorationOutcome outcome = ExplorationService.OnDialogueCompleted(gameState, dialogueId);
        if (outcome != null)
        {
            textDeferredOutcome = outcome;
            return;
        }
        ExplorationSituationDefinition battleRow = ExplorationService.PendingBattleRow(gameState);
        if (battleRow != null && !string.IsNullOrEmpty(battleRow.IntroDialogueId) && battleRow.IntroDialogueId == dialogueId)
            textBattleLaunchRequested = true;
    }

    private void OnTextExitClicked()
    {
        if (TextCommandsBlocked || ExplorationService.RequiredBattleAfterFailedCheck(gameState) != null)
            return;
        string name = ExplorationService.PlaceName(gameState, textScheme);
        ExplorationService.Exit(gameState);
        CloseTextExplorationScreen();
        AddReport("Отряд вышел: " + name + ".");
        RefreshInterface();
        Autosave();
        if (IsExplorationSandbox)
            ShowExplorationSandbox();
    }

    private void OnTextSecondaryExitClicked(string stageId)
    {
        if (TextCommandsBlocked || !ExplorationService.ExitThroughSecondaryPassage(gameState, stageId))
            return;
        CloseTextExplorationScreen();
        AddReport("Отряд вышел на поверхность по другую сторону склона.");
        RefreshInterface();
        Autosave();
    }

    // ------------------------------------------------------------------
    // Схватка
    // ------------------------------------------------------------------

    // 03.12.2026: схватка точки — генерируемая арена поверх экрана
    // исследования; противники, поле и тексты — в строке точки.
    private BattleSandboxController textBattle;
    private VisualElement textBattleHost;
    private int textBattleGeneration;

    // Предупреждение уже видно в окне; кнопка — решение начать бой.
    private void OnTextBattleClicked(string stageId)
    {
        if (TextCommandsBlocked)
            return;
        textNotice = null;
        if (!ExplorationService.BeginBattle(gameState, stageId, out int minutes, out string reason))
        {
            ShowTextNotice(reason);
            return;
        }
        AdvanceTextMinutes(minutes);
        RefreshTextNodes();
        ExplorationSituationDefinition row = ExplorationService.PendingBattleRow(gameState);
        if (!string.IsNullOrEmpty(row?.IntroDialogueId))
        {
            PrepareTextDialogue();
            if (TryOpenNarrativeDialogueById(row.IntroDialogueId))
                return;
        }
        textBattleLaunchRequested = true;
    }

    private void LaunchTextBattle()
    {
        CampaignBattleRequest request = ExplorationService.BuildBattleRequest(gameState);
        if (request == null || request.Enemies.Count == 0 || request.Participants.Count == 0)
        {
            ExplorationService.CancelBattle(gameState);
            ShowTextNotice(request == null || request.Enemies.Count == 0 ? "Здесь не с кем сражаться." : "Сражаться некому.");
            return;
        }
        // Тема не задана (лагерь, стоянка, двор) — обычная арена по местности.
        if (string.IsNullOrEmpty(request.ArenaTheme))
            SelectRoadArenaTheme(request);
        // ПР-04: предбоевая точка возврата — до показа боя.
        Autosave();

        VisualElement parent = textScreen?.parent ?? interfaceRoot;
        textBattleHost = new VisualElement { name = "text-battle-host" };
        textBattleHost.style.position = Position.Absolute;
        textBattleHost.style.left = 0f;
        textBattleHost.style.right = 0f;
        textBattleHost.style.top = 0f;
        textBattleHost.style.bottom = 0f;
        textBattleHost.style.backgroundColor = new Color(0.035f, 0.043f, 0.050f, 1f);
        parent.Add(textBattleHost);
        HideTextPanel();
        SetTextScreenVisible(false);
        textBattleHosting = true;
        textRingTicker?.Pause();
        ClearTextRevealAccents();

        int generation = ++textBattleGeneration;
        textBattle = BattleSandboxController.HostLocalBattle(textBattleHost, request,
            result => OnTextBattleFinished(result, generation), out string error);
        if (textBattle == null)
        {
            AddReport("Бой не начался: " + error);
            AbortTextBattle("Бой не начался.");
            return;
        }
        CampaignSession.EnterBattle(request);
    }

    private void RemoveTextBattleHost()
    {
        textBattleHost?.RemoveFromHierarchy();
        textBattleHost = null;
    }

    // Выход из партии или закрытие экрана посреди боя: бой снимается без итога.
    private void DisposeTextBattle()
    {
        textBattleGeneration++;
        if (textBattle != null)
        {
            textBattle.DisposeHosted();
            textBattle = null;
        }
        RemoveTextBattleHost();
    }

    private void AbortTextBattle(string notice)
    {
        DisposeTextBattle();
        textBattleHosting = false;
        ExplorationService.CancelBattle(gameState);
        SetTextScreenVisible(true);
        ShowTextNotice(notice);
    }

    private void OnTextBattleFinished(CampaignBattleResult result, int generation)
    {
        textBattle = null;
        RemoveTextBattleHost();
        // Прежний показ (загрузка, новая партия) — итог не применяется.
        if (generation != textBattleGeneration || gameState == null || textBoundState != gameState)
            return;
        CampaignSession.CompleteBattle(result);
        textBattleHosting = false;
        if (!ApplyReturnedCampaignBattle())
            return;
        ExplorationService.ApplyBattleOutcome(gameState, result);
        SetTextScreenVisible(true);
        textNotice = null;
        textRingStageId = null;
        RefreshTextExploration();
        Autosave();
    }
}
