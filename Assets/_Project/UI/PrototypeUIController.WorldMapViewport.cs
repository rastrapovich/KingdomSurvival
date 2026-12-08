using KingdomSurvival.WorldMapVisual;
using UnityEngine;
using UnityEngine.UIElements;

public partial class PrototypeUIController
{
    // WM-03: единый скроллируемый/зумируемый холст (не набор экранов-регионов —
    // раздел 9.9 канона). Зум/панорама — чисто визуальный слой поверх world-map:
    // все проценто-позиционированные дети (местность, локации, маршрут, армия)
    // не меняются, координатное преобразование делает сам UI Toolkit через
    // worldMap.style.scale/left/top + WorldToLocal при клике.
    //
    // AM-06 (раздел 9 инструкции по миграции): нижняя граница зума раньше была
    // фиксированной константой 0.75, которая не гарантирует, что вся карта
    // помещается в viewport на большом полотне — RecalculateWorldMapMinZoom
    // считает её от реального размера viewport ("вся карта помещается").
    // Запасное значение до первого GeometryChangedEvent.
    private const float WorldMapMinZoomFallback = 0.75f;
    // WM-13: раньше фиксированное число (10×), подобранное на глаз под одно
    // разрешение окна. Теперь maxZoom считается от реального размера
    // viewport в RecalculateWorldMapMaxZoom — критерий "одна клетка занимает
    // ~85-90% меньшей стороны экрана" не зависит от того, каким было окно
    // при подборе константы. Это значение — только запасной вариант до
    // первого GeometryChangedEvent.
    private const float WorldMapMaxZoomFallback = 10f;
    // 12И: доля меньшей стороны viewport, которую занимает одна клетка на
    // максимальном приближении. Раньше 0,875 (клетка во весь экран) — для
    // бегущей фигуры героя достаточно трети экрана.
    private const float WorldMapMaxZoomCellFraction = 0.3f;
    // Мультипликативный шаг (±15% за нотч), а не аддитивный — даёт
    // равномерное ощущение зума независимо от того, насколько широк
    // фактический диапазон [WorldMapMinZoom; worldMapMaxZoom].
    private const float WorldMapZoomStepFactor = 1.15f;

    private float worldMapMinZoom = WorldMapMinZoomFallback;
    private float worldMapMaxZoom = WorldMapMaxZoomFallback;
    // AM-06: старт со средним масштабом вокруг Дома, а не с максимальным
    // приближением — игрок сразу видит географическое окружение Дома, а не
    // только его саму клетку (раздел 9 инструкции: "Нынешний принудительный
    // старт на максимальном приближении заменить"). Настоящее значение
    // считается в RecalculateWorldMapMinMaxZoom как среднее геометрическое
    // между min и max — до первого GeometryChangedEvent используется
    // запасной уровень между запасными min/max.
    private float worldMapZoom =
        (WorldMapMinZoomFallback + WorldMapMaxZoomFallback) * 0.5f;
    private float worldMapPanOffsetX;
    private float worldMapPanOffsetY;
    private bool isPanningWorldMap;
    private Vector2 worldMapPanPointerStart;
    private Vector2 worldMapPanOffsetStart;
    private bool worldMapInitialFocusApplied;
    // 12И: собственный размер .world-map при zoom=1 — полотно активного мира
    // в пикселях (то же, в котором считается шестиугольная сетка).
    private float worldMapCanvasWidth;
    private float worldMapCanvasHeight;
    // Высота полотна на базовом наклоне (по ней считается «вся карта») и без сжатия наклоном
    // (высота сетки карты): живая карта меняет наклон от приближения, и высота полотна
    // = плоская высота × sin(текущего наклона).
    private float worldMapCanvasHeightBase;
    private float worldMapCanvasHeightFlat;

    private void InitializeWorldMapViewport()
    {
        if (worldMapViewport == null)
            return;

        ConfigureWorldMapCanvasSize();

        worldMapViewport.RegisterCallback<GeometryChangedEvent>(
            OnWorldMapViewportGeometryChanged);

        ApplyWorldMapViewportTransform();
    }

    // 12И: размер полотна — из активного мира (MapCanvasWidth/Height), не
    // зависит от viewport, поэтому выставляется сразу.
    private void ConfigureWorldMapCanvasSize()
    {
        if (worldMap == null)
            return;

        WorldMapDatabaseAsset database = WorldMapVisualRuntime.LoadDatabase();
        WorldMapWorldDefinitionAsset world = database != null ? database.ActiveWorld : null;
        if (gameState != null && gameState.HasGeneratedMap)
        {
            // Канон v1.58 §9.9: полотно сгенерированной карты партии.
            worldMapCanvasWidth = gameState.GeneratedMap.CanvasWidth;
            worldMapCanvasHeight = gameState.GeneratedMap.CanvasHeight;
            worldMapCanvasHeightFlat = worldMapCanvasHeight;
            worldMapCanvasHeightBase = worldMapCanvasHeight;
            // 12У-F: живая карта MapLab рисуется камерой под наклоном — глубина
            // сжата на sin(наклона); проценты значков и рисунка совпадают.
            // Мир MapLab строится в следующих кадрах (экран успевает показать
            // «Рисуем карту…»), пока — бумага.
            if (WorldMapLiveWanted())
            {
                worldMapCanvasHeightBase = worldMapCanvasHeight * KingdomSurvival.MapLabBridge.MapLabGameLive.ExpectedHeightScale;
                KingdomSurvival.MapLabBridge.MapLabGameLive.World liveWorld = KingdomSurvival.MapLabBridge.MapLabGameLive.Current;
                worldMapCanvasHeight *= liveWorld != null && liveWorld.Ready ? liveWorld.Sin : KingdomSurvival.MapLabBridge.MapLabGameLive.ExpectedHeightScale;
                ScheduleWorldMapLiveBuild();
            }
            else
                worldMapMapLab = null;
        }
        else
        {
            worldMapCanvasWidth = world != null ? world.MapCanvasWidth : WorldMapHexGrid.DefaultCanvasWidth;
            worldMapCanvasHeight = world != null ? world.MapCanvasHeight : WorldMapHexGrid.DefaultCanvasHeight;
            worldMapCanvasHeightFlat = worldMapCanvasHeightBase = worldMapCanvasHeight;
        }

        worldMap.style.width = worldMapCanvasWidth;
        worldMap.style.height = worldMapCanvasHeight;
    }

    private void OnWorldMapViewportGeometryChanged(GeometryChangedEvent evt)
    {
        // WM-14/AM-06: порядок принципиален — сначала пересчитать min/max от
        // актуального размера viewport, и только потом (при первом входе)
        // ставить стартовый zoom и центрировать на нём.
        RecalculateWorldMapMinZoom();
        RecalculateWorldMapMaxZoom();

        // AM-06: старт со средним масштабом (геометрическое среднее min/max)
        // вокруг Дома — игрок сразу видит географическое окружение, а не
        // только клетку Дома (раздел 9 инструкции). При zoom > 1 канвас
        // крупнее viewport, и panOffset=(0,0) по умолчанию показывает левый
        // верхний угол карты — центрируем явно.
        if (!worldMapInitialFocusApplied)
        {
            ApplyWorldMapInitialFocus();
        }
        else
        {
            // Окно могло измениться (например, изменение размера панели) —
            // min/max могли сместиться, не даём текущему zoom выйти за
            // новые пределы.
            worldMapZoom = Mathf.Clamp(worldMapZoom, worldMapMinZoom, worldMapMaxZoom);
            worldMapZoomTarget = Mathf.Clamp(worldMapZoomTarget, worldMapMinZoom, worldMapMaxZoom);
        }

        RefreshWorldMapZoomIndicator();

        // WM-12: на самом первом layout-проходе (до этого события) Button
        // измеряет свой текст/минимальный контент по исходной UXML-разметке
        // ("СТОЛИЦА" и т.п.), и Unity кэширует это измерение — просто задать
        // маленькие width/height/minWidth/minHeight в коде оказывается
        // недостаточно, пока не случится настоящий пересчёт geometry (тот же
        // класс проблемы, что и NaN-баг реки в WM-09). Пересобираем
        // столицу/армию здесь же, как только реальный размер известен.
        if (gameState != null && WorldMapElementsExist())
        {
            RefreshWorldMapArmyMarker();
        }

        ClampWorldMapPan();
        ApplyWorldMapViewportTransform();
    }

    // AM-06 (раздел 9 инструкции): "вся карта помещается в viewport" —
    // computed вместо фиксированной константы 0.75, которая на большом
    // полотне (WM-11: карта в 16 раз больше по площади) не гарантирует
    // видимость всей карты целиком по кнопке "Вся карта".
    private void RecalculateWorldMapMinZoom()
    {
        if (worldMapViewport == null || worldMapCanvasWidth <= 0f || worldMapCanvasHeightBase <= 0f)
            return;

        float viewportWidth = Mathf.Max(1f, worldMapViewport.resolvedStyle.width);
        float viewportHeight = Mathf.Max(1f, worldMapViewport.resolvedStyle.height);

        worldMapMinZoom = Mathf.Min(
            viewportWidth / worldMapCanvasWidth,
            viewportHeight / worldMapCanvasHeightBase);
        // v1.78: остров целиком с бездной вокруг — чуть дальше «всей карты».
        if (WorldMapHasVoidEdge())
            worldMapMinZoom *= 0.75f;
    }

    // AM-06: единственный источник координат Дома для новых элементов
    // управления камерой ("К Дому", стартовый фокус). Не заменяет
    // WorldMapNavigation.CapitalXPercent/YPercent там, где эти константы уже
    // читают существующие 16 файлов (см. AM-01) — только новый код здесь.
    // Старт камеры — над стартом героя («Старт героя (лагерь)» в редакторе
    // карты), средний масштаб. Вызывается на первом размере viewport и в
    // каждой новой партии (раньше вторая новая партия за запуск оставляла
    // камеру там, где она была).
    private void ApplyWorldMapInitialFocus()
    {
        CancelWorldMapZoomAnimation();
        // 07.12.2026: сразу над героем и чуть ближе среднего масштаба
        // (доля «Приближение заставки» из настроек анимации диалога) — без
        // облёта всей карты.
        float closer = Mathf.Clamp01(DialogueAnimationSettings.Current.NewGameIntroZoom);
        worldMapZoom = Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(0.0001f, worldMapMinZoom)), Mathf.Log(Mathf.Max(0.0001f, worldMapMaxZoom)), closer));
        WorldMapIntroHero(out float x, out float y);
        CenterWorldMapOn(x, y);
        worldMapInitialFocusApplied = true;
        worldMapIntroPending = false;
        worldMapIntroActive = false;
    }

    // Новая партия: камера показывает карту целиком над стартом героя, затем
    // плавно наезжает на героя (заставка начала игры). Viewport может быть
    // ещё не размечен — заставка стартует с первого готового кадра.
    private bool worldMapIntroPending;
    private bool worldMapIntroActive;
    private float worldMapIntroTime;

    private void FocusWorldMapOnNewGame()
    {
        worldMapInitialFocusApplied = false;
        worldMapIntroActive = false;
        worldMapIntroPending = DialogueAnimationSettings.Current.NewGameIntroSeconds > 0f;
        if (worldMapViewport == null)
            return;

        TryApplyWorldMapNewGameFocus();
        worldMapViewport.schedule.Execute(TryApplyWorldMapNewGameFocus);
    }

    private void TryApplyWorldMapNewGameFocus()
    {
        if (worldMapViewport == null
            || worldMapViewport.layout.width <= 0f
            || worldMapViewport.layout.height <= 0f)
            return;

        RecalculateWorldMapMinZoom();
        RecalculateWorldMapMaxZoom();
        if (worldMapIntroActive)
            return;
        ApplyWorldMapInitialFocus();
        ClampWorldMapPan();
        ApplyWorldMapViewportTransform();
    }

    // Где герой сейчас: позиция похода или старт героя.
    private void WorldMapIntroHero(out float x, out float y)
    {
        if (gameState != null && gameState.HasActiveExpedition)
        {
            x = gameState.ActiveExpedition.CurrentMapXPercent;
            y = gameState.ActiveExpedition.CurrentMapYPercent;
            return;
        }
        x = GetWorldMapHomeXPercent();
        y = GetWorldMapHomeYPercent();
    }

    // Кадр заставки: пауза над картой, затем наезд (плавный в логарифме
    // масштаба) с героем в центре. Ручная панорама или колесо прерывают её.
    private void TickWorldMapNewGameIntro(float dt)
    {
        if (!worldMapIntroActive)
            return;
        if (isPanningWorldMap || worldMapZoomAnimating)
        {
            worldMapIntroActive = false;
            worldMapIntroPending = false;
            return;
        }
        // Карта ещё не открыта (меню, экран поверх) — заставка ждёт.
        if (!IsWorldMapScreenOpen)
            return;
        DialogueAnimationSettings s = DialogueAnimationSettings.Current;
        worldMapIntroTime += dt;
        float t = Mathf.Clamp01((worldMapIntroTime - s.NewGameIntroDelaySeconds) / Mathf.Max(0.05f, s.NewGameIntroSeconds));
        float eased = t * t * (3f - 2f * t);
        float target = Mathf.Exp(Mathf.Lerp(Mathf.Log(worldMapMinZoom), Mathf.Log(worldMapMaxZoom), s.NewGameIntroZoom));
        worldMapZoom = Mathf.Exp(Mathf.Lerp(Mathf.Log(worldMapMinZoom), Mathf.Log(target), eased));
        WorldMapIntroHero(out float x, out float y);
        CenterWorldMapOn(x, y);
        ClampWorldMapPan();
        ApplyWorldMapViewportTransform();
        if (t >= 1f)
        {
            worldMapIntroActive = false;
            worldMapIntroPending = false;
        }
    }

    // 07.12.2026: старт героя — из карты партии (там же рисуется фигура
    // героя), а не из статичного ассета мира: из-за расхождения камера
    // новой игры уезжала мимо героя.
    private float GetWorldMapHomeXPercent() => WorldMapNavigation.CapitalXPercent;

    private float GetWorldMapHomeYPercent() => WorldMapNavigation.CapitalYPercent;

    // WM-14: цель — одна (теперь всегда квадратная) клетка занимает
    // ~85-90% МЕНЬШЕЙ стороны viewport на максимальном приближении.
    // baseCellSizePx — фактический пиксельный размер клетки при zoom=1,
    // выведенный из canvasWidth (а не повторно из константы), чтобы формула
    // оставалась верной, даже если ConfigureWorldMapCanvasSize когда-нибудь
    // станет считать канвас иначе.
    private void RecalculateWorldMapMaxZoom()
    {
        if (worldMapViewport == null || worldMapCanvasWidth <= 0f)
            return;

        float viewportWidth = Mathf.Max(1f, worldMapViewport.resolvedStyle.width);
        float viewportHeight = Mathf.Max(1f, worldMapViewport.resolvedStyle.height);

        WorldMapHexGrid grid = WorldMapNavigation.Grid;
        float baseCellSizePx =
            (float)grid.HexWidth * worldMapCanvasWidth / grid.CanvasWidth;
        float targetVisibleCellPx =
            WorldMapMaxZoomCellFraction * Mathf.Min(viewportWidth, viewportHeight);

        worldMapMaxZoom = Mathf.Max(
            worldMapMinZoom,
            targetVisibleCellPx / baseCellSizePx);
        // 12У-F: рисунок MapLab — снимок конечной плотности: ближе, чем два
        // экранных пикселя на тексель, он расплывается.
        if (worldMapMapLab != null && worldMapCanvasWidth > 0f)
            worldMapMaxZoom = Mathf.Max(worldMapMinZoom, Mathf.Min(worldMapMaxZoom, worldMapMapLab.PixelWidth / worldMapCanvasWidth * 2f));
    }

    // WM-14: центрируем по РЕАЛЬНОМУ размеру канваса (canvasWidth/Height), а
    // не по размеру viewport — до этой правки формула молча предполагала
    // canvasSize == viewportSize, что было правдой только пока .world-map
    // был растянут на 100%/100% viewport (и именно это растяжение и
    // деформировало клетки — WM-14 отменяет его).
    private void CenterWorldMapOn(float xPercent, float yPercent)
    {
        if (worldMapViewport == null || worldMapCanvasWidth <= 0f)
            return;

        // Наклон камеры уже должен соответствовать приближению: высота полотна — по нему.
        SyncWorldMapPitch(new Vector2(worldMapViewport.resolvedStyle.width * 0.5f, worldMapViewport.resolvedStyle.height * 0.5f));

        float viewportWidth = Mathf.Max(1f, worldMapViewport.resolvedStyle.width);
        float viewportHeight = Mathf.Max(1f, worldMapViewport.resolvedStyle.height);

        float targetPixelX = xPercent / 100f * worldMapCanvasWidth * worldMapZoom;
        float targetPixelY = yPercent / 100f * worldMapCanvasHeight * worldMapZoom;

        worldMapPanOffsetX = viewportWidth * 0.5f - targetPixelX;
        worldMapPanOffsetY = viewportHeight * 0.5f - targetPixelY;
    }

    private void RegisterWorldMapViewportCallbacks()
    {
        if (worldMapViewport == null)
            return;

        worldMapViewport.RegisterCallback<WheelEvent>(OnWorldMapViewportWheel);
        worldMapViewport.RegisterCallback<PointerDownEvent>(OnWorldMapViewportPointerDown);
        worldMapViewport.RegisterCallback<PointerMoveEvent>(OnWorldMapViewportPointerMove);
        worldMapViewport.RegisterCallback<PointerUpEvent>(OnWorldMapViewportPointerUp);
        worldMapViewport.RegisterCallback<PointerCaptureOutEvent>(OnWorldMapViewportPointerCaptureOut);
    }

    private void UnregisterWorldMapViewportCallbacks()
    {
        if (worldMapViewport == null)
            return;

        worldMapViewport.UnregisterCallback<WheelEvent>(OnWorldMapViewportWheel);
        worldMapViewport.UnregisterCallback<PointerDownEvent>(OnWorldMapViewportPointerDown);
        worldMapViewport.UnregisterCallback<PointerMoveEvent>(OnWorldMapViewportPointerMove);
        worldMapViewport.UnregisterCallback<PointerUpEvent>(OnWorldMapViewportPointerUp);
        worldMapViewport.UnregisterCallback<PointerCaptureOutEvent>(OnWorldMapViewportPointerCaptureOut);

        isPanningWorldMap = false;
    }

    // Зум колесом мыши, привязанный к точке под курсором (точка под курсором
    // остаётся на месте на экране при изменении масштаба).
    private void OnWorldMapViewportWheel(WheelEvent evt)
    {
        if (worldMapViewport == null || worldMap == null)
            return;

        // Во время панорамы средней кнопкой колесо не масштабирует: смена масштаба
        // сдвигала полотно, и следующее движение мыши уносило камеру.
        if (isPanningWorldMap)
        {
            evt.StopPropagation();
            return;
        }

        float factor = evt.delta.y > 0f
            ? 1f / WorldMapZoomStepFactor
            : WorldMapZoomStepFactor;

        Vector2 localPoint = worldMapViewport.WorldToLocal(evt.mousePosition);
        StartWorldMapZoom(factor, localPoint);
        evt.StopPropagation();
    }

    // AM-06: общая точка входа для колеса мыши и кнопок +/- ("Зум — до 10×,
    // мультипликативный шаг" остаётся неизменным правилом). pivotScreenPoint
    // — точка (в координатах viewport), которая должна остаться на месте на
    // экране; кнопки передают центр viewport.
    private bool ZoomWorldMapAroundScreenPoint(float factor, Vector2 pivotScreenPoint)
    {
        if (worldMapViewport == null || worldMap == null)
            return false;

        float newZoom = Mathf.Clamp(
            worldMapZoom * factor,
            worldMapMinZoom,
            worldMapMaxZoom);

        if (Mathf.Approximately(newZoom, worldMapZoom))
            return false;

        float canvasPointX = (pivotScreenPoint.x - worldMapPanOffsetX) / worldMapZoom;
        float canvasPointY = (pivotScreenPoint.y - worldMapPanOffsetY) / worldMapZoom;

        worldMapZoom = newZoom;
        worldMapPanOffsetX = pivotScreenPoint.x - canvasPointX * worldMapZoom;
        worldMapPanOffsetY = pivotScreenPoint.y - canvasPointY * worldMapZoom;
        // Наклон камеры меняется с приближением: точка под курсором остаётся под курсором.
        SyncWorldMapPitch(pivotScreenPoint);

        ClampWorldMapPan();
        ApplyWorldMapViewportTransform();
        RefreshWorldMapZoomIndicator();
        return true;
    }

    private void OnWorldMapZoomInButtonClicked() => ZoomWorldMapAroundViewportCenter(WorldMapZoomStepFactor);

    private void OnWorldMapZoomOutButtonClicked() =>
        ZoomWorldMapAroundViewportCenter(1f / WorldMapZoomStepFactor);

    private void ZoomWorldMapAroundViewportCenter(float factor)
    {
        if (worldMapViewport == null)
            return;

        Vector2 center = new Vector2(
            worldMapViewport.resolvedStyle.width * 0.5f,
            worldMapViewport.resolvedStyle.height * 0.5f);
        StartWorldMapZoom(factor, center);
    }

    // "Вся карта" — раздел 7 инструкции: минимальный зум, при котором вся
    // карта помещается в viewport, с центрированием.
    private void OnWorldMapFitButtonClicked()
    {
        SuspendWorldMapCameraFollow();
        CancelWorldMapZoomAnimation();
        worldMapZoom = worldMapMinZoom;
        CenterWorldMapOn(50f, 50f);
        ClampWorldMapPan();
        ApplyWorldMapViewportTransform();
        RefreshWorldMapZoomIndicator();
    }

    private void OnWorldMapFocusHeroButtonClicked()
    {
        if (gameState == null)
            return;

        float heroX = GetWorldMapHomeXPercent();
        float heroY = GetWorldMapHomeYPercent();

        if (gameState.HasActiveExpedition)
        {
            heroX = gameState.ActiveExpedition.CurrentMapXPercent;
            heroY = gameState.ActiveExpedition.CurrentMapYPercent;
        }

        CenterWorldMapOn(heroX, heroY);
        ClampWorldMapPan();
        ApplyWorldMapViewportTransform();
        ResumeWorldMapCameraFollow();
    }

    private void RefreshWorldMapZoomIndicator()
    {
        if (worldMapZoomIndicatorLabel == null || worldMapMaxZoom <= 0f)
            return;

        // Компактный индикатор — доля от максимального приближения, не
        // "голое" число zoom (которое само по себе ничего не говорит
        // игроку, см. §6 инструкции: "компактный индикатор масштаба").
        float percent = Mathf.Clamp01(worldMapZoom / worldMapMaxZoom) * 100f;
        worldMapZoomIndicatorLabel.text = Mathf.RoundToInt(percent) + "%";
    }

    // Панорамирование — средней кнопкой мыши, чтобы не конфликтовать с левым
    // кликом (сразу отдаёт приказ) и с ПКМ (осмотр локации на маркере, UI-M08).
    private void OnWorldMapViewportPointerDown(PointerDownEvent evt)
    {
        if (evt.button != 2 || worldMapViewport == null)
            return;

        isPanningWorldMap = true;
        SuspendWorldMapCameraFollow();
        worldMapPanPointerStart = evt.position;
        worldMapPanOffsetStart = new Vector2(worldMapPanOffsetX, worldMapPanOffsetY);
        worldMapViewport.CapturePointer(evt.pointerId);
        evt.StopPropagation();
    }

    private void OnWorldMapViewportPointerMove(PointerMoveEvent evt)
    {
        if (!isPanningWorldMap)
            return;

        Vector2 delta = (Vector2)evt.position - worldMapPanPointerStart;
        worldMapPanOffsetX = worldMapPanOffsetStart.x + delta.x;
        worldMapPanOffsetY = worldMapPanOffsetStart.y + delta.y;

        ClampWorldMapPan();
        ApplyWorldMapViewportTransform();
        evt.StopPropagation();
    }

    private void OnWorldMapViewportPointerUp(PointerUpEvent evt)
    {
        if (!isPanningWorldMap || evt.button != 2)
            return;

        isPanningWorldMap = false;
        worldMapViewport.ReleasePointer(evt.pointerId);
    }

    private void OnWorldMapViewportPointerCaptureOut(PointerCaptureOutEvent evt)
    {
        isPanningWorldMap = false;
    }

    // Не даёт карте (или пустому полю вокруг неё при zoom < 1) уехать за
    // пределы рамки просмотра; при zoom <= 1 карта центрируется в рамке.
    // WM-14: масштабируем реальный размер канваса (worldMapCanvasWidth/
    // Height), а не размер viewport — раньше формула молча предполагала их
    // равенство.
    private void ClampWorldMapPan()
    {
        if (worldMapViewport == null || worldMapCanvasWidth <= 0f)
            return;

        float viewportWidth = Mathf.Max(1f, worldMapViewport.resolvedStyle.width);
        float viewportHeight = Mathf.Max(1f, worldMapViewport.resolvedStyle.height);
        float scaledCanvasWidth = worldMapCanvasWidth * worldMapZoom;
        float scaledCanvasHeight = worldMapCanvasHeight * worldMapZoom;
        // v1.78: карту можно увести за край — рассмотреть обрыв и бездну.
        float over = WorldMapHasVoidEdge() ? WorldMapEdgeOverscroll : 0f;

        worldMapPanOffsetX = ClampWorldMapPanAxis(worldMapPanOffsetX, viewportWidth, scaledCanvasWidth, viewportWidth * over);
        worldMapPanOffsetY = ClampWorldMapPanAxis(worldMapPanOffsetY, viewportHeight, scaledCanvasHeight, viewportHeight * over);
    }

    // Доля рамки просмотра, на которую карту можно увести за её край.
    private const float WorldMapEdgeOverscroll = 0.4f;

    private static float ClampWorldMapPanAxis(float offset, float viewportSize, float canvasSize, float over = 0f)
    {
        if (canvasSize <= viewportSize)
        {
            float centered = (viewportSize - canvasSize) * 0.5f;
            return over > 0f ? Mathf.Clamp(offset, centered - over, centered + over) : centered;
        }

        float minOffset = viewportSize - canvasSize;
        return Mathf.Clamp(offset, minOffset - over, over);
    }

    // Наклон камеры живой карты зависит от приближения (канон MAP_STYLE_GUIDE §7):
    // от базового на общем виде к 25° на наибольшем. Высота полотна = плоская высота ×
    // sin(наклона), поэтому при смене наклона точка земли под anchor (точка экрана, например
    // курсор при зуме) остаётся на месте: полотно пересчитывается заново. Карта и кэш не
    // пересобираются — только камера, высота полотна и цели кликов (проценты карточек).
    // True — наклон изменился.
    private bool SyncWorldMapPitch(Vector2 anchor)
    {
        KingdomSurvival.MapLabBridge.MapLabGameLive.World world = KingdomSurvival.MapLabBridge.MapLabGameLive.Current;
        if (worldMapMapLab == null || world == null || !world.Ready || worldMapCanvasHeightFlat <= 0f || worldMapCanvasWidth <= 0f)
            return false;
        float pitch = KingdomSurvival.MapLabBridge.MapLabGameLive.PitchForZoom(worldMapZoom, worldMapMinZoom, worldMapMaxZoom, world.BasePitch);
        if (Mathf.Abs(pitch - world.Pitch) < 0.02f)
            return false;
        float zoom = Mathf.Max(0.0001f, worldMapZoom);
        float xPercent = WorldMapNavigation.ClampMapX((anchor.x - worldMapPanOffsetX) / (zoom * worldMapCanvasWidth) * 100f);
        float yScreenPercent = (anchor.y - worldMapPanOffsetY) / (zoom * Mathf.Max(1f, worldMapCanvasHeight)) * 100f;
        // Земля под точкой — по старому наклону, до его смены.
        float groundY = KingdomSurvival.MapLabBridge.MapLabGameLive.GroundYFromScreenY(world, xPercent, yScreenPercent);
        KingdomSurvival.MapLabBridge.MapLabGameLive.SetPitch(world, pitch);
        worldMapCanvasHeight = worldMapCanvasHeightFlat * world.Sin;
        worldMap.style.height = worldMapCanvasHeight;
        worldMapMapLab.HeightScale = world.Sin;
        worldMapMapLab.Pitch = world.Pitch;
        for (int i = 0; i < world.Buildings.Count && i < worldMapMapLab.Buildings.Count; i++)
            worldMapMapLab.Buildings[i] = (world.Buildings[i].SettlementId, world.Buildings[i].Role, world.Buildings[i].Percent);
        // Цели зданий и деталей мест — по новым процентам в этот же кадр (иначе один кадр они стоят по-старому).
        // 06.12.2026: при смене наклона цели не пересоздаются (это давало
        // ~1 МБ выделений за кадр масштаба), а только сдвигаются.
        if (worldMapBuildingLayer != null && worldMapBuildingsShownFor != null)
            RepositionWorldMapBuildingTargets();
        if (worldMapFeaturesWorld != null)
            RepositionWorldMapFeatureTargets(world);
        SortWorldMapTargetsByDepth();
        float screenPercent = groundY + KingdomSurvival.MapLabBridge.MapLabGameLive.ElevationShiftPercent(world, xPercent, groundY);
        worldMapPanOffsetY = anchor.y - screenPercent / 100f * worldMapCanvasHeight * zoom;
        RepositionWorldMapPlacePictures();
        return true;
    }

    private void ApplyWorldMapViewportTransform()
    {
        if (worldMap == null)
            return;

        // Наклон камеры живой карты следует за приближением; якорь — центр рамки (прямой
        // зум колесом уже сделал это с точкой под курсором).
        if (worldMapViewport != null && SyncWorldMapPitch(new Vector2(worldMapViewport.resolvedStyle.width * 0.5f, worldMapViewport.resolvedStyle.height * 0.5f)))
            ClampWorldMapPan();

        // 12И: сдвиг — translate, а не left/top: камера едет за героем каждый
        // кадр, и пересчёт раскладки всего полотна с маркерами давал рывки.
        worldMap.style.scale = new Scale(new Vector3(worldMapZoom, worldMapZoom, 1f));
        worldMap.style.left = 0f;
        worldMap.style.top = 0f;
        worldMap.style.translate = new Translate(worldMapPanOffsetX, worldMapPanOffsetY);

        RefreshWorldMapZoomCompensatedVisuals();
    }
}
