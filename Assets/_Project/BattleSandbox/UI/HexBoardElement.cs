using System;
using System.Collections.Generic;
using KingdomSurvival.AnimationDatabase;
using KingdomSurvival.BattlefieldDatabase;
using UnityEngine;
using UnityEngine.UIElements;

namespace KingdomSurvival.BattleSandbox
{
    public sealed partial class HexBoardElement : VisualElement
    {
        private const float AttackLungeDuration = 0.12f;
        private const float AttackReturnDuration = 0.10f;
        private const float DamageFloatDuration = 0.58f;
        // Скорость перемещения миниатюр и жетонов без ходьбы, гексов в секунду.
        private const float HealthBarWidthScale = 0.875f;
        private const float HealthBarHeight = 4.2f;
        private const float HealthBarBottomInset = 8f;
        private const float MeleeAutoSelectRadiusScale = 0.48f;
        private const float GridVerticalScale = 0.75f;

        // Поле из Базы полей боя: кадр, отключённые гексы и вид гекса.
        private BattlefieldDefinitionData battlefield;
        private BattlefieldHexStyle hexStyle = new BattlefieldHexStyle();
        // Основной вид гексов рисует BattlefieldView под полем.
        private bool baseGridDrawnBelow;
        // ПР-12К: бой на гексах всей локации — раскладка по сетке места в
        // прямоугольнике поля (весь элемент — рисунок места).
        private LocationBattleGrid? locationGrid;

        // Рельеф арены MapLab: центры клеток, гексы, путь и фигуры поднимаются
        // по земле, выбор мышью — по видимому гексу. null — плоское поле.
        private IBattlefieldRelief relief;

        public IBattlefieldRelief Relief
        {
            get => relief;
            set
            {
                relief = value;
                MarkDirtyRepaint();
            }
        }

        public void SetLocationGrid(LocationBattleGrid? grid)
        {
            locationGrid = grid;
            MarkDirtyRepaint();
        }

        private SandboxBattle battle;
        private string selectedTargetId;
        private IReadOnlyDictionary<string, SandboxUnitVisual> unitVisuals =
            new Dictionary<string, SandboxUnitVisual>();
        private static readonly IReadOnlyDictionary<string, SandboxUnitVisual> EmptyVisualOverrides =
            new Dictionary<string, SandboxUnitVisual>();
        private IReadOnlyDictionary<string, SandboxUnitVisual> unitVisualOverrides = EmptyVisualOverrides;
        private readonly Dictionary<string, Image> unitImages =
            new Dictionary<string, Image>();
        private readonly Dictionary<string, Label> unitTokenLabels =
            new Dictionary<string, Label>();
        private readonly Dictionary<string, VisualElement> unitHealthBars =
            new Dictionary<string, VisualElement>();
        private readonly Dictionary<string, VisualElement> unitHealthFills =
            new Dictionary<string, VisualElement>();
        private readonly VisualElement attackCursorOverlay;
        private readonly Label damageLabel;

        // Текущий шаг очереди ударов (HexBoardElement.Presentation.cs).
        private string animationAttackerId;
        private string animationTargetId;
        private Vector2 attackerOffset;
        private Vector2 targetOffset;
        private float targetFlash;

        private IVisualElementScheduledItem movementAnimationItem;
        private string movementUnitId;
        private IReadOnlyList<HexCoord> movementPath;
        private int movementSegmentIndex;
        private float movementStartedAt;
        private float[] movementSegmentDurations;
        private Vector2 movementVisualPosition;
        private Action movementCompletionCallback;

        // ПР-12М: бой на месте — картинки бойцов рисует рендерер места (под его
        // светом и тенями). Поле по-прежнему считает кадр, позицию и отражение,
        // но само картинки не показывает; полосы здоровья и жетоны — здесь же.
        private bool externalFigures;
        private readonly List<BoardFigure> figures = new List<BoardFigure>();

        public bool ExternalFigures
        {
            get => externalFigures;
            set
            {
                externalFigures = value;
                foreach (Image image in unitImages.Values)
                    image.style.visibility = value ? Visibility.Hidden : Visibility.Visible;
            }
        }

        // Кадр фигур после последней раскладки (координаты поля).
        public IReadOnlyList<BoardFigure> Figures => figures;

        // Отметки клеток, пути и колец рисует мир под доской (рендерер места,
        // под людьми и предметами), а не поле поверх кадра: поле только
        // собирает их в Marks. Жетоны без рисунка и прицел — по-прежнему здесь.
        private bool marksDrawnBelow;
        private readonly List<BoardMark> marks = new List<BoardMark>();

        public bool MarksDrawnBelow
        {
            get => marksDrawnBelow;
            set
            {
                if (marksDrawnBelow == value) return;
                marksDrawnBelow = value;
                marks.Clear();
                MarkDirtyRepaint();
            }
        }

        // Отметки последней отрисовки (координаты поля); пусто, если MarksDrawnBelow выключено.
        public IReadOnlyList<BoardMark> Marks => marks;

        private string hoverAttackTargetId;
        private HexCoord? hoverAttackPosition;
        private Vector2 hoverCursorPosition;
        private Vector2 hoverAttackDirection;
        private bool hoverRangedAttack;
        private bool attackCursorActive;
        private bool nativeCursorHidden;
        private readonly List<HexCoord> hoverMovePath = new List<HexCoord>();

        public event Action<HexCoord> HexClicked;
        public event Action<string, Vector2> UnitDetailsRequested;
        public event Action<string, HexCoord?> AttackRequested;
        // Момент попадания удара (запись и «цель — наш боец»): обработка кадра места даёт всплеск.
        public event Action<SandboxHitRecord, bool> ImpactShown;
        // Подкраска фигуры по типу (обработка кадра арены, раздел «Персонажи»); null — без неё.
        public Func<string, Color> UnitTint;

        private Color LookTint(SandboxUnitState unit) => UnitTint != null && unit?.Definition != null ? UnitTint(unit.Definition.Id) : Color.white;
        public bool IsAnimating { get; private set; }

        public HexBoardElement()
        {
            name = "battle-sandbox-board";
            style.flexGrow = 1f;
            style.minWidth = 620f;
            style.minHeight = 520f;
            style.backgroundColor = new Color(0.055f, 0.065f, 0.075f, 1f);
            style.borderLeftWidth = 1f;
            style.borderRightWidth = 1f;
            style.borderTopWidth = 1f;
            style.borderBottomWidth = 1f;
            Color borderColor = new Color(0.30f, 0.32f, 0.32f, 1f);
            style.borderLeftColor = borderColor;
            style.borderRightColor = borderColor;
            style.borderTopColor = borderColor;
            style.borderBottomColor = borderColor;
            pickingMode = PickingMode.Position;

            attackCursorOverlay = new VisualElement
            {
                name = "sandbox-attack-cursor-overlay",
                pickingMode = PickingMode.Ignore
            };
            attackCursorOverlay.style.position = Position.Absolute;
            attackCursorOverlay.style.left = 0f;
            attackCursorOverlay.style.top = 0f;
            attackCursorOverlay.style.right = 0f;
            attackCursorOverlay.style.bottom = 0f;
            attackCursorOverlay.generateVisualContent += DrawAttackCursorOverlay;
            Add(attackCursorOverlay);

            generateVisualContent += DrawBoard;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerLeaveEvent>(_ => { HideStatusTooltip(); ClearPointerPreview(); });
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                ClearPointerPreview(false);
                ClearUnitImages();
                movementAnimationItem?.Pause();
                PausePresentation();
            });
            RegisterCallback<AttachToPanelEvent>(_ => EnsurePresentationTicker());
            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                SyncUnitImages();
                MarkDirtyRepaint();
                attackCursorOverlay.MarkDirtyRepaint();
            });

            damageLabel = new Label();
            damageLabel.name = "sandbox-floating-damage";
            damageLabel.pickingMode = PickingMode.Ignore;
            damageLabel.style.display = DisplayStyle.None;
            damageLabel.style.position = Position.Absolute;
            damageLabel.style.width = 120f;
            damageLabel.style.height = 36f;
            damageLabel.style.fontSize = 23f;
            damageLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            damageLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            damageLabel.style.color = new Color(0.98f, 0.33f, 0.25f, 1f);
            Add(damageLabel);
        }

        internal void SetUnitVisuals(
            IReadOnlyDictionary<string, SandboxUnitVisual> visuals,
            CreatureAnimationDatabaseAsset animations = null)
        {
            unitVisuals = visuals ?? new Dictionary<string, SandboxUnitVisual>();
            animationDatabase = animations;
            presentations.Clear();
            depthOrder.Clear();
            SyncUnitImages();
            MarkDirtyRepaint();
        }

        public void SetBattlefield(
            BattlefieldDefinitionData field,
            BattlefieldHexStyle style,
            bool gridDrawnBelow)
        {
            battlefield = field;
            hexStyle = style ?? new BattlefieldHexStyle();
            baseGridDrawnBelow = gridDrawnBelow;
            SyncUnitImages();
            MarkDirtyRepaint();
        }

        // Доля здоровья героя (вождя отряда игрока) 0..1; нет вождя — 1. Для обработки кадра места.
        public float LeaderHealthShare
        {
            get
            {
                if (battle == null || string.IsNullOrEmpty(battle.LeaderUnitId)) return 1;
                SandboxUnitState leader = battle.GetUnit(battle.LeaderUnitId);
                return leader == null ? 1 : UnityEngine.Mathf.Clamp01(leader.HitPoints / (float)UnityEngine.Mathf.Max(1, leader.MaxHitPoints));
            }
        }

        // 07.12.2026: личная фигура участника поверх фигуры его типа —
        // стойка Командира по оружию (ID участника → облик).
        internal void SetUnitVisualOverrides(IReadOnlyDictionary<string, SandboxUnitVisual> overrides)
        {
            IReadOnlyDictionary<string, SandboxUnitVisual> next = overrides ?? EmptyVisualOverrides;
            if (ReferenceEquals(next, unitVisualOverrides))
                return;
            foreach (string unitId in unitVisualOverrides.Keys)
                presentations.Remove(unitId);
            foreach (string unitId in next.Keys)
                presentations.Remove(unitId);
            unitVisualOverrides = next;
            SyncUnitImages();
            MarkDirtyRepaint();
        }

        public void SetBattle(SandboxBattle value, string targetId)
        {
            battle = value;
            ResetPresentationsIfBattleChanged();
            selectedTargetId = targetId;
            ClearPointerPreview(false);
            SyncUnitImages();
            MarkDirtyRepaint();
        }

        public bool PlayMoveAnimation(
            string unitId,
            IReadOnlyList<HexCoord> path,
            Action onComplete)
        {
            if (IsAnimating || battle == null || path == null || path.Count < 2)
                return false;

            SandboxUnitState unit = battle.GetUnit(unitId);
            if (unit == null || unit.IsDefeated || path[0] != unit.Position)
                return false;

            ClearPointerPreview(false);
            IsAnimating = true;
            movementUnitId = unitId;
            movementPath = new List<HexCoord>(path);
            movementSegmentIndex = 0;
            movementVisualPosition = CalculateLayout().GetCenter(path[0]);
            movementCompletionCallback = onComplete;
            BeginWalkPresentation(unitId, movementPath);
            // Скорость — по анимации ходьбы набора (или общая для миниатюр),
            // постоянная по всему маршруту; время — часы показа боя.
            movementSegmentDurations = SandboxMovementTimeline.BuildSegmentDurations(
                battle, movementPath, GetWalkHexesPerSecond(unitId));
            movementStartedAt = PresentationTime;
            movementAnimationItem = schedule.Execute(UpdateMovementAnimation).Every(16);
            SyncUnitImages();
            MarkDirtyRepaint();
            return true;
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (battle == null || IsAnimating || (evt.button != 0 && evt.button != 1))
                return;

            Vector2 pointerPosition = new Vector2(evt.localPosition.x, evt.localPosition.y);
            HexCoord best;
            if (!TryGetHexAt(pointerPosition, out best))
            {
                if (abilityTargeting != null && evt.button == 1)
                    AbilityTargetingCancelled?.Invoke();
                return;
            }

            // ПР-16: режим выбора цели способности перехватывает клики.
            if (HandleAbilityPointerDown(evt, best))
                return;

            if (evt.button == 1)
            {
                SandboxUnitState occupant = battle.GetUnitAt(best);
                if (occupant == null)
                    return;

                Vector2 panelPosition = new Vector2(evt.position.x, evt.position.y);
                UnitDetailsRequested?.Invoke(occupant.Id, panelPosition);
                evt.StopPropagation();
                return;
            }

            UpdatePointerPreview(pointerPosition);
            SandboxUnitState target = battle.GetUnitAt(best);
            if (attackCursorActive && target != null && target.Id == hoverAttackTargetId)
            {
                string targetId = hoverAttackTargetId;
                HexCoord? attackPosition = hoverAttackPosition;
                ClearPointerPreview();
                AttackRequested?.Invoke(targetId, attackPosition);
                evt.StopPropagation();
                return;
            }

            HexClicked?.Invoke(best);
            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            Vector2 pointerPosition = new Vector2(evt.localPosition.x, evt.localPosition.y);
            UpdateStatusTooltip(pointerPosition);
            UpdatePointerPreview(pointerPosition);
        }

        private void UpdatePointerPreview(Vector2 pointerPosition)
        {
            ClearPointerPreview(false);
            if (battle == null || IsAnimating)
                return;

            HexCoord coord;
            if (!TryGetHexAt(pointerPosition, out coord))
            {
                UpdateAbilityHover(null);
                return;
            }

            if (UpdateAbilityHover(coord))
                return;

            SandboxUnitState attacker = battle.CurrentUnit;
            string cellNote = DescribeCell(coord);
            if (attacker == null || attacker.Team != SandboxTeam.Player)
            {
                tooltip = cellNote;
                return;
            }
            tooltip = cellNote;

            SandboxUnitState target = battle.GetUnitAt(coord);
            if (target != null && target.Team != attacker.Team)
            {
                UpdateAttackCursor(pointerPosition, attacker, target);
                return;
            }

            if (target != null)
                return;

            IReadOnlyList<HexCoord> path;
            int movementCost;
            if (SandboxMovementPath.TryBuild(
                    battle,
                    attacker.Id,
                    coord,
                    out path,
                    out movementCost) &&
                path.Count > 1)
            {
                hoverMovePath.AddRange(path);
                tooltip = "Маршрут · " + movementCost + " движения · ЛКМ для перемещения";
                MarkDirtyRepaint();
            }
        }

        private void UpdateAttackCursor(
            Vector2 pointerPosition,
            SandboxUnitState attacker,
            SandboxUnitState target)
        {
            HexLayout layout = CalculateLayout();
            HexCoord attackPosition;
            int movementCost;
            bool valid;
            bool autoSelectMeleeSide = false;
            if (attacker.AttackRange > 1)
            {
                valid = battle.TryFindAttackPosition(
                    attacker.Id,
                    target.Id,
                    out attackPosition,
                    out movementCost);
                hoverRangedAttack = true;
                // Значок — под курсором: системный курсор скрыт (07.12.2026).
                hoverCursorPosition = pointerPosition;
                hoverAttackDirection = Vector2.right;
            }
            else
            {
                hoverRangedAttack = false;
                Vector2 targetCenter = layout.GetCenter(target.Position);
                float autoSelectRadius = layout.Size * MeleeAutoSelectRadiusScale;
                autoSelectMeleeSide =
                    layout.GetSquaredGridDistance(pointerPosition, targetCenter) <=
                    autoSelectRadius * autoSelectRadius;

                if (autoSelectMeleeSide)
                {
                    valid = battle.TryFindAttackPosition(
                        attacker.Id,
                        target.Id,
                        out attackPosition,
                        out movementCost);
                }
                else
                {
                    attackPosition = SelectMeleeAttackPosition(
                        attacker,
                        target,
                        pointerPosition,
                        layout);
                    valid = battle.TryGetMeleeAttackPosition(
                        attacker.Id,
                        target.Id,
                        attackPosition,
                        out movementCost);
                }

                if (valid)
                {
                    Vector2 attackCenter = layout.GetCenter(attackPosition);
                    Vector2 fromTarget = attackCenter - targetCenter;
                    fromTarget = fromTarget.sqrMagnitude > 0.001f
                        ? fromTarget.normalized
                        : Vector2.left;
                    // Выбор грани — значок на этой грани. Автовыбор (курсор в
                    // центре цели) — значок под курсором: иначе он уезжал к
                    // выбранной клетке, а под скрытым курсором было пусто (07.12.2026).
                    hoverCursorPosition = autoSelectMeleeSide
                        ? pointerPosition
                        : targetCenter + fromTarget * layout.Size * 0.82f;
                    hoverAttackDirection = -fromTarget;
                }
            }

            if (!valid)
            {
                tooltip = attacker.AttackRange > 1
                    ? "Цель находится вне доступной зоны выстрела."
                    : autoSelectMeleeSide
                        ? "К цели нельзя подойти для удара в пределах оставшегося движения."
                        : "С выбранной грани подойти и ударить нельзя.";
                MarkDirtyRepaint();
                return;
            }

            SandboxAttackPreview preview = battle.PreviewReachableAttack(attacker.Id, target.Id);
            if (!preview.IsValid)
                return;

            if (movementCost > 0 && attackPosition != attacker.Position)
            {
                IReadOnlyList<HexCoord> path;
                int pathCost;
                if (SandboxMovementPath.TryBuild(
                        battle,
                        attacker.Id,
                        attackPosition,
                        out path,
                        out pathCost))
                {
                    hoverMovePath.AddRange(path);
                }
            }

            hoverAttackTargetId = target.Id;
            hoverAttackPosition = attackPosition;
            attackCursorActive = true;
            nativeCursorHidden = true;
            UnityEngine.Cursor.visible = false;
            tooltip = (hoverRangedAttack ? "Выстрел" : "Удар мечом") +
                      (movementCost > 0 ? " · движение " + movementCost : string.Empty) +
                      " · " + preview.Damage + " урона" +
                      (string.IsNullOrEmpty(preview.Details) ? string.Empty : " (" + preview.Details + ")") + " · ЛКМ для атаки";
            MarkDirtyRepaint();
            SyncAttackCursorArt();
            attackCursorOverlay.MarkDirtyRepaint();
        }

        private static HexCoord SelectMeleeAttackPosition(
            SandboxUnitState attacker,
            SandboxUnitState target,
            Vector2 pointerPosition,
            HexLayout layout)
        {
            Vector2 targetCenter = layout.GetCenter(target.Position);
            Vector2 pointerDirection = layout.ToGridSpaceVector(pointerPosition - targetCenter);
            if (pointerDirection.sqrMagnitude <= 4f)
            {
                pointerDirection = layout.ToGridSpaceVector(
                    layout.GetCenter(attacker.Position) - targetCenter);
            }
            pointerDirection = pointerDirection.sqrMagnitude > 0.001f
                ? pointerDirection.normalized
                : Vector2.left;

            HexCoord selected = target.Position;
            float bestDot = float.MinValue;
            foreach (HexCoord neighbor in target.Position.Neighbors())
            {
                Vector2 direction = layout.ToGridSpaceVector(
                    layout.GetCenter(neighbor) - targetCenter);
                float dot = Vector2.Dot(pointerDirection, direction.normalized);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    selected = neighbor;
                }
            }

            return selected;
        }

        private void ClearPointerPreview(bool repaint = true)
        {
            hoverMovePath.Clear();
            ClearAttackCursor(false);
            if (repaint)
                MarkDirtyRepaint();
        }

        private void ClearAttackCursor(bool repaint = true)
        {
            hoverAttackTargetId = null;
            hoverAttackPosition = null;
            hoverCursorPosition = Vector2.zero;
            hoverAttackDirection = Vector2.right;
            hoverRangedAttack = false;
            attackCursorActive = false;
            tooltip = string.Empty;
            if (nativeCursorHidden)
            {
                UnityEngine.Cursor.visible = true;
                nativeCursorHidden = false;
            }

            SyncAttackCursorArt();
            attackCursorOverlay.MarkDirtyRepaint();
            if (repaint)
                MarkDirtyRepaint();
        }

        private bool TryGetHexAt(Vector2 pointerPosition, out HexCoord best)
        {
            best = default;
            if (battle == null)
                return false;

            HexLayout layout = CalculateLayout();
            // Рельеф: видимый гекс под курсором, передние ряды заслоняют задние
            // (вершина холма выбирает свою клетку, а не ту, что за ней).
            if (layout.Relief != null)
            {
                for (int r = battle.Height - 1; r >= 0; r--)
                {
                    for (int q = 0; q < battle.Width; q++)
                    {
                        HexCoord coord = new HexCoord(q, r);
                        if (IsBoardCell(coord) && BattlefieldReliefMath.DrapedHexContains(layout.Relief, layout.Frame,
                                layout.GetFlatCenter(coord), layout.Size, layout.VerticalScale, pointerPosition))
                        {
                            best = coord;
                            return true;
                        }
                    }
                }
            }

            float bestDistance = float.MaxValue;
            bool found = false;
            for (int r = 0; r < battle.Height; r++)
            {
                for (int q = 0; q < battle.Width; q++)
                {
                    HexCoord coord = new HexCoord(q, r);
                    if (!IsBoardCell(coord))
                        continue;

                    float distance = layout.GetSquaredGridDistance(
                        layout.GetCenter(coord),
                        pointerPosition);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = coord;
                        found = true;
                    }
                }
            }

            return found && bestDistance <= layout.Size * layout.Size;
        }

        private void DrawBoard(MeshGenerationContext context)
        {
            marks.Clear();
            if (battle == null || contentRect.width <= 1f || contentRect.height <= 1f)
                return;

            Painter2D painter = context.painter2D;
            HexLayout layout = CalculateLayout();
            SandboxUnitState current = battle.CurrentUnit;
            paintLayout = layout;
            paintContext = context;
            IReadOnlyDictionary<HexCoord, int> reachable =
                !IsAnimating && abilityTargeting == null && current != null && current.Team == SandboxTeam.Player
                    ? battle.GetReachable(current.Id)
                    : new Dictionary<HexCoord, int>();

            float radius = layout.Size * (1f - hexStyle.Gap);
            Color lineColor = hexStyle.Fade(hexStyle.LineColor);
            bool drawLine = hexStyle.LineWidth > 0.01f && lineColor.a > 0.001f;
            // Своя сетка доски (без поля под ней) пером: общие рёбра — один раз,
            // одной сеткой после подложки клеток, а не кольцом у каждой клетки.
            bool inkBoardGrid = drawLine && hexStyle.InkLines && !baseGridDrawnBelow && !marksDrawnBelow;
            for (int r = 0; r < battle.Height; r++)
            {
                for (int q = 0; q < battle.Width; q++)
                {
                    HexCoord coord = new HexCoord(q, r);
                    if (!IsBoardCell(coord))
                        continue;

                    SandboxTerrain terrain = battle.GetTerrain(coord);
                    SandboxUnitState occupant = battle.GetUnitAt(coord);
                    Color fill = GetTerrainColor(terrain);

                    if (occupant != null && occupant.Id == selectedTargetId)
                        fill = hexStyle.TargetColor;

                    // Без BattlefieldView под полем подложку и линию рисует поле.
                    if (!baseGridDrawnBelow)
                        PaintHex(painter, layout.GetCenter(coord), radius, hexStyle.Fade(hexStyle.FillColor),
                            drawLine && !inkBoardGrid ? lineColor : Color.clear, drawLine && !inkBoardGrid ? hexStyle.LineWidth : 0f,
                            true, layout.VerticalScale);

                    // Заливка местности и цели. Контур клетки при рисованной
                    // сетке уже нарисован пером — ровная обводка его не дублирует.
                    bool fillLine = drawLine && !(baseGridDrawnBelow && hexStyle.InkLines);
                    if (fill.a > 0.001f)
                        PaintHex(painter, layout.GetCenter(coord), radius, fill,
                            fillLine ? lineColor : Color.clear, fillLine ? hexStyle.LineWidth : 0f,
                            true, layout.VerticalScale);
                }
            }

            if (inkBoardGrid)
                PaintInkBoardGrid(layout);

            DrawTerrainSurfaces(painter, layout);
            DrawAbilityGround(painter, layout);

            if (!IsAnimating && reachable.Count > 0)
            {
                foreach (KeyValuePair<HexCoord, int> pair in reachable)
                {
                    if (current != null && pair.Key == current.Position)
                        continue;
                    if (!IsBoardCell(pair.Key))
                        continue;

                    PaintHex(
                        painter,
                        layout.GetCenter(pair.Key),
                        Mathf.Max(1f, radius - hexStyle.ReachableLineWidth * 0.5f),
                        new Color(0f, 0f, 0f, 0f),
                        hexStyle.ReachableColor,
                        hexStyle.ReachableLineWidth,
                        false,
                        layout.VerticalScale);
                }
            }

            if (hoverMovePath.Count > 1 && !IsAnimating)
                PaintMovePath(painter, layout, hoverMovePath);

            foreach (SandboxUnitState unit in battle.Units)
            {
                if (!IsShownAlive(unit))
                    continue;
                DrawUnit(painter, layout, unit, current);
            }

            DrawAbilityOverlay(painter, layout);

            if (attackCursorActive && !IsAnimating)
            {
                if (hoverAttackPosition.HasValue && current != null &&
                    hoverAttackPosition.Value != current.Position)
                {
                    PaintHex(
                        painter,
                        layout.GetCenter(hoverAttackPosition.Value),
                        Mathf.Max(1f, radius - 2.5f),
                        hexStyle.AttackHoverFill,
                        hexStyle.AttackHoverLine,
                        3f,
                        true,
                        layout.VerticalScale);
                }
            }
        }

        private void DrawAttackCursorOverlay(MeshGenerationContext context)
        {
            if (!attackCursorActive || IsAnimating || battle == null || HasAttackCursorArt)
                return;

            DrawAttackCursor(
                context.painter2D,
                hoverCursorPosition,
                hoverRangedAttack,
                hoverAttackDirection);
        }

        // Раскладка текущей отрисовки доски (рельеф для гексов).
        private HexLayout paintLayout;

        // Гекс клетки: при MarksDrawnBelow — отметкой для мира под фигурами,
        // иначе — сразу на поле.
        private void PaintHex(
            Painter2D painter,
            Vector2 center,
            float radius,
            Color fill,
            Color stroke,
            float lineWidth,
            bool fillShape = true,
            float verticalScale = 1f)
        {
            if (!marksDrawnBelow)
            {
                // Контур клетки (ход, цель, наведение атаки) — пером дорог MapLab,
                // как сетка; заливка — как прежде.
                if (hexStyle.InkLines && lineWidth > 0.01f && stroke.a > 0.001f && paintContext != null)
                {
                    if (fillShape && fill.a > 0.001f)
                        PaintHex(painter, center, radius, fill, Color.clear, 0f, true, verticalScale);
                    PaintInkOutline(center, radius, stroke, lineWidth, verticalScale);
                    return;
                }
                if (paintLayout.Relief != null)
                {
                    // Гекс лежит на земле: центр — видимый, контур — по склону.
                    Vector2 flat = BattlefieldReliefMath.Lower(paintLayout.Relief, paintLayout.Frame, center);
                    painter.fillColor = fill;
                    painter.strokeColor = stroke;
                    painter.lineWidth = lineWidth;
                    BattlefieldReliefMath.DrapedHexPath(painter, paintLayout.Relief, paintLayout.Frame, flat, radius, verticalScale);
                    if (fillShape)
                        painter.Fill();
                    if (lineWidth > 0.01f && stroke.a > 0.001f)
                        painter.Stroke();
                    return;
                }
                DrawHex(painter, center, radius, fill, stroke, lineWidth, fillShape, verticalScale);
                return;
            }
            marks.Add(new BoardMark
            {
                Kind = BoardMarkKind.Hex, A = center, Radius = radius, VerticalScale = verticalScale,
                Fill = fillShape ? fill : Color.clear, Line = stroke, LineWidth = lineWidth, Ink = hexStyle.InkLines
            });
        }

        // ---------- контуры пером (BattlefieldInkGrid) ----------

        private MeshGenerationContext paintContext;
        private readonly List<Vector2> inkCenters = new List<Vector2>();
        private readonly List<Vector2> inkPositions = new List<Vector2>();
        private readonly List<float> inkAlphas = new List<float>();
        private readonly List<int> inkIndices = new List<int>();

        private float InkPixels => panel != null ? panel.scaledPixelsPerPoint : 1f;

        private Func<Vector2, Vector2> InkRaise()
        {
            IBattlefieldRelief relief = paintLayout.Relief;
            Rect frame = paintLayout.Frame;
            return relief != null ? p => BattlefieldReliefMath.Raise(relief, frame, p) : (Func<Vector2, Vector2>)null;
        }

        // Видимый центр → плоский (контур лежит на земле, по склону).
        private Vector2 InkFlat(Vector2 center) =>
            paintLayout.Relief != null ? BattlefieldReliefMath.Lower(paintLayout.Relief, paintLayout.Frame, center) : center;

        private void PaintInkOutline(Vector2 center, float radius, Color stroke, float lineWidth, float verticalScale)
        {
            inkCenters.Clear();
            inkCenters.Add(InkFlat(center));
            float pixels = InkPixels;
            // Разные отметки одной клетки (ход, атака) — разный рисунок.
            uint salt = (uint)stroke.GetHashCode();
            BattlefieldInkGrid.Result result = BattlefieldInkGrid.BuildOutlines(inkCenters, radius, verticalScale, InkRaise(),
                BattlefieldInkPen.Current ?? new BattlefieldInkPen(), lineWidth, paintLayout.Frame.position, Mathf.Max(1f, paintLayout.Size), salt,
                new BattlefieldInkGrid.Options { PixelScale = pixels, Endings = true, Calm = true });
            BattlefieldInkGrid.Triangulate(result.Strokes, 1.1f / Mathf.Max(0.1f, pixels), inkPositions, inkAlphas, inkIndices);
            BattlefieldView.WriteInkMesh(paintContext, stroke, inkPositions, inkAlphas, inkIndices);
        }

        private void PaintInkBoardGrid(HexLayout layout)
        {
            inkCenters.Clear();
            for (int r = 0; r < battle.Height; r++)
                for (int q = 0; q < battle.Width; q++)
                {
                    HexCoord coord = new HexCoord(q, r);
                    if (IsBoardCell(coord))
                        inkCenters.Add(InkFlat(layout.GetCenter(coord)));
                }
            BattlefieldInkPen pen = BattlefieldInkPen.Current ?? new BattlefieldInkPen();
            float pixels = InkPixels;
            BattlefieldInkGrid.Result result = BattlefieldInkGrid.Build(inkCenters, layout.Size, layout.VerticalScale, InkRaise(), pen,
                new BattlefieldInkGrid.Options
                {
                    Opacity = hexStyle.InkOpacity * hexStyle.Opacity, PixelScale = pixels, Endings = true,
                    UseAnchor = true, Anchor = layout.Frame.position
                });
            BattlefieldInkGrid.Triangulate(result.Strokes, 1.1f / Mathf.Max(0.1f, pixels), inkPositions, inkAlphas, inkIndices);
            BattlefieldView.WriteInkMesh(paintContext, pen.Color, inkPositions, inkAlphas, inkIndices);
        }

        private void PaintCircle(
            Painter2D painter,
            Vector2 center,
            float radius,
            Color fill,
            Color stroke,
            float lineWidth,
            bool fillShape = true)
        {
            if (!marksDrawnBelow)
            {
                DrawCircle(painter, center, radius, fill, stroke, lineWidth, fillShape);
                return;
            }
            marks.Add(new BoardMark
            {
                Kind = BoardMarkKind.Circle, A = center, Radius = radius, VerticalScale = 1f,
                Fill = fillShape ? fill : Color.clear, Line = stroke, LineWidth = lineWidth
            });
        }

        private void PaintMovePath(
            Painter2D painter,
            HexLayout layout,
            IReadOnlyList<HexCoord> path)
        {
            if (path == null || path.Count < 2)
                return;

            // Траектория — контуры клеток пути тем же пером, что у клеток хода и сетки;
            // цвет и толщина — в виде гекса поля («Траектория хода»). Конечная клетка — жирнее.
            Color routeColor = hexStyle.RouteColor;
            float width = hexStyle.RouteLineWidth;
            float radius = Mathf.Max(1f, layout.Size - width * 0.5f);
            for (int i = 1; i < path.Count; i++)
            {
                bool last = i == path.Count - 1;
                PaintHex(
                    painter,
                    layout.GetCenter(path[i]),
                    radius,
                    last ? new Color(routeColor.r, routeColor.g, routeColor.b, routeColor.a * 0.16f) : Color.clear,
                    routeColor,
                    last ? width * 1.35f : width,
                    last,
                    layout.VerticalScale);
            }
        }

        private static void DrawUnitShadow(Painter2D painter, HexLayout layout, Vector2 center)
        {
            float vertical = Mathf.Max(0.2f, layout.VerticalScale) * 0.55f;
            Vector2 foot = center + new Vector2(layout.Size * 0.06f, layout.Size * 0.12f * vertical);
            const int layers = 4, segments = 20;
            for (int layer = 0; layer < layers; layer++)
            {
                // От широкого прозрачного к узкому плотному: край растушёван.
                float t = layer / (float)(layers - 1);
                float radius = layout.Size * Mathf.Lerp(0.72f, 0.4f, t);
                painter.fillColor = new Color(0.06f, 0.07f, 0.02f, 0.15f);
                painter.BeginPath();
                for (int i = 0; i < segments; i++)
                {
                    float angle = Mathf.PI * 2f * i / segments;
                    Vector2 point = foot + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * vertical);
                    if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
                }
                painter.ClosePath();
                painter.Fill();
            }
        }

        private void DrawUnit(
            Painter2D painter,
            HexLayout layout,
            SandboxUnitState unit,
            SandboxUnitState current)
        {
            Vector2 center = layout.GetCenter(unit.Position);
            if (IsAnimating && unit.Id == movementUnitId && movementPath != null)
            {
                center = movementVisualPosition;
            }
            else if (IsAnimating && unit.Id == animationAttackerId)
            {
                center += attackerOffset;
            }
            else if (IsAnimating && unit.Id == animationTargetId)
            {
                center += targetOffset;
            }

            // Мягкая тень под бойцом: стилизованный овал на земле, края размыты слоями.
            if (!unit.IsHidden && !unit.IsDefeated && !marksDrawnBelow && !UnitShadowsOn)
                DrawUnitShadow(painter, layout, center);

            // ПР-16: скрытый Срубник виден подозрительным пнём без имени.
            bool hasBattlefieldSprite = !unit.IsHidden && HasBattlefieldSprite(unit.TypeId);
            string tokenText = unit.IsHidden ? "?" : GetTokenText(unit.TypeId, out _);
            float tokenScale = 1f;
            if (!unit.IsHidden)
                GetTokenText(unit.TypeId, out tokenScale);
            float radius = layout.Size * 0.55f * (hasBattlefieldSprite ? 1f : tokenScale);
            if (!hasBattlefieldSprite)
            {
                Color fill = unit.IsHidden
                    ? new Color(0.36f, 0.27f, 0.17f, 1f)
                    : unit.Team == SandboxTeam.Player
                    ? new Color(0.78f, 0.62f, 0.27f, 1f)
                    : new Color(0.70f, 0.25f, 0.22f, 1f);
                if (IsAnimating && unit.Id == animationTargetId && targetFlash > 0f)
                    fill = Color.Lerp(fill, Color.white, targetFlash * 0.72f);

                Color outline = current != null && current.Id == unit.Id
                    ? new Color(1f, 1f, 1f, 0.5f)
                    : new Color(0.05f, 0.05f, 0.05f, 1f);
                DrawCircle(
                    painter,
                    center,
                    radius,
                    fill,
                    outline,
                    current != null && current.Id == unit.Id ? 4f : 2f);
            }
            else if (current != null && current.Id == unit.Id)
            {
                PaintCircle(
                    painter,
                    center,
                    radius,
                    new Color(0f, 0f, 0f, 0f),
                    new Color(1f, 1f, 1f, 0.5f),
                    4f,
                    false);
            }

            if (unit.IsGuarding)
            {
                PaintCircle(
                    painter,
                    center,
                    radius + 5f,
                    new Color(0f, 0f, 0f, 0f),
                    new Color(0.35f, 0.82f, 0.90f, 1f),
                    3f,
                    false);
            }

            // У существа без рисунка вместо значка роли — буквы названия
            // (подпись ставит SyncUnitImages).
            if (!hasBattlefieldSprite && string.IsNullOrEmpty(tokenText))
                DrawRoleMark(painter, center, layout.Size, unit.Role);
        }

        private string GetTokenText(string typeId, out float tokenScale)
        {
            tokenScale = 1f;
            SandboxUnitVisual visual;
            if (string.IsNullOrWhiteSpace(typeId) || !unitVisuals.TryGetValue(typeId, out visual) || visual == null)
                return string.Empty;
            tokenScale = visual.TokenScale;
            return visual.TokenText;
        }

        private static void DrawAttackCursor(
            Painter2D painter,
            Vector2 center,
            bool ranged,
            Vector2 direction)
        {
            const float radius = 13f;
            DrawCircle(
                painter,
                center,
                radius,
                new Color(0.10f, 0.09f, 0.06f, 0.92f),
                new Color(0.98f, 0.86f, 0.61f, 1f),
                2f);

            painter.strokeColor = new Color(0.98f, 0.93f, 0.82f, 1f);
            painter.lineWidth = 2.6f;
            painter.BeginPath();
            float half = radius * 0.58f;

            if (ranged)
            {
                painter.MoveTo(center + new Vector2(-half, 0f));
                painter.LineTo(center + new Vector2(half, 0f));
                painter.MoveTo(center + new Vector2(half * 0.25f, -half * 0.55f));
                painter.LineTo(center + new Vector2(half, 0f));
                painter.LineTo(center + new Vector2(half * 0.25f, half * 0.55f));
            }
            else
            {
                Vector2 blade = direction.sqrMagnitude > 0.001f
                    ? direction.normalized
                    : Vector2.right;
                Vector2 cross = new Vector2(-blade.y, blade.x);
                Vector2 pommel = center - blade * half * 0.68f;
                Vector2 tip = center + blade * half * 0.90f;
                Vector2 guard = center - blade * half * 0.28f;
                painter.MoveTo(pommel);
                painter.LineTo(tip);
                painter.MoveTo(guard - cross * half * 0.42f);
                painter.LineTo(guard + cross * half * 0.42f);
            }

            painter.Stroke();
        }

        private void UpdateMovementAnimation()
        {
            if (!IsAnimating || battle == null || movementPath == null || movementPath.Count < 2)
            {
                FinishMovementAnimation();
                return;
            }

            // Постоянная скорость без торможения на каждом гексе.
            float elapsed = PresentationTime - movementStartedAt;
            HexLayout layout = CalculateLayout();
            if (!SandboxMovementTimeline.Locate(movementSegmentDurations, elapsed, out int segment, out float progress))
            {
                movementVisualPosition = layout.GetCenter(movementPath[movementPath.Count - 1]);
                FinishMovementAnimation();
                return;
            }

            if (segment != movementSegmentIndex)
            {
                movementSegmentIndex = segment;
                UpdateWalkFacing(movementUnitId, movementPath, movementSegmentIndex);
            }
            Vector2 start = layout.GetCenter(movementPath[segment]);
            Vector2 end = layout.GetCenter(movementPath[segment + 1]);
            movementVisualPosition = Vector2.Lerp(start, end, progress);

            SyncUnitImages();
            MarkDirtyRepaint();
        }

        // Идущий сейчас боец: точка ног в долях кадра поля (0..1, Y вниз) — для
        // прогиба травы на арене. false — никто не идёт.
        public bool TryGetWalkerFrameShare(out Vector2 share)
        {
            share = default;
            if (!IsAnimating || movementPath == null || string.IsNullOrEmpty(movementUnitId))
                return false;
            Rect frame = CalculateLayout().Frame;
            if (frame.width < 1f || frame.height < 1f)
                return false;
            share = new Vector2((movementVisualPosition.x - frame.x) / frame.width, (movementVisualPosition.y - frame.y) / frame.height);
            return true;
        }

        private void FinishMovementAnimation()
        {
            if (movementAnimationItem == null && movementPath == null)
                return;

            movementAnimationItem?.Pause();
            movementAnimationItem = null;
            IsAnimating = false;
            EndWalkPresentation(movementUnitId);
            movementUnitId = null;
            movementPath = null;
            movementSegmentIndex = 0;
            movementVisualPosition = Vector2.zero;

            Action callback = movementCompletionCallback;
            movementCompletionCallback = null;
            SyncUnitImages();
            MarkDirtyRepaint();
            callback?.Invoke();
        }

        private bool HasBattlefieldSprite(string typeId)
        {
            SandboxUnitVisual visual = GetVisual(typeId);
            return visual != null && visual.HasImage;
        }

        private void SyncUnitImages()
        {
            figures.Clear();
            if (battle == null || contentRect.width <= 1f || contentRect.height <= 1f)
            {
                ClearUnitImages();
                return;
            }

            HexLayout layout = CalculateLayout();
            HashSet<string> visibleUnitIds = new HashSet<string>();
            HashSet<string> visibleImageIds = new HashSet<string>();
            HashSet<string> visibleTokenIds = new HashSet<string>();
            List<(string id, float key, VisualElement element)> depthEntries =
                new List<(string id, float key, VisualElement element)>();
            frontRows.Clear();
            foreach (SandboxUnitState unit in battle.Units)
            {
                bool shownAlive = IsShownAlive(unit);
                bool corpse = !shownAlive && IsCorpse(unit);
                if (!shownAlive && !corpse)
                    continue;

                Vector2 unitCenter = GetUnitVisualCenter(layout, unit);
                Vector2 healthCenter = unitCenter;
                float healthTop = unitCenter.y + layout.Size * 0.34f;

                SandboxUnitVisual visual = unit.IsHidden ? HiddenStumpVisual : GetVisual(unit);
                if (visual != null && visual.HasImage)
                {
                    Image image;
                    if (!unitImages.TryGetValue(unit.Id, out image))
                    {
                        image = new Image
                        {
                            pickingMode = PickingMode.Ignore,
                            scaleMode = ScaleMode.ScaleToFit
                        };
                        image.style.position = Position.Absolute;
                        unitImages.Add(unit.Id, image);
                        Add(image);
                    }

                    visibleImageIds.Add(unit.Id);
                    bool flashing = IsAnimating && unit.Id == animationTargetId && targetFlash > 0f;
                    if (visual.IsAnimated)
                    {
                        UnitPresentation presentation = GetPresentation(unit);
                        LayoutAnimatedImage(image, visual, presentation, unitCenter, layout);
                        image.tintColor = (presentation.CorpseDarkened
                            ? CorpseTint
                            : flashing
                                ? Color.Lerp(Color.white, new Color(1f, 0.58f, 0.52f, 1f), targetFlash)
                                : Color.white) * LookTint(unit);
                        // Полоса здоровья привязана к гексу, а не к границам кадра.
                        healthTop = unitCenter.y + layout.Size * 0.30f;
                    }
                    else
                    {
                        // Прежнее правило миниатюры: квадратная рамка, центр гекса
                        // на 15% выше её нижнего края.
                        // Противник, как и с анимацией, отражён по горизонтали;
                        // смещение X отражается вместе с картинкой.
                        bool mirrored = unit.Team == SandboxTeam.Enemy;
                        image.sprite = visual.BattlefieldSprite;
                        image.scaleMode = ScaleMode.ScaleToFit;
                        image.style.scale = new Scale(new Vector3(mirrored ? -1f : 1f, 1f, 1f));
                        float size = layout.Size * FieldHeightInHexSizes * visual.BattlefieldScale;
                        Vector2 offset = visual.BattlefieldOffset;
                        if (mirrored)
                            offset.x = -offset.x;
                        Vector2 center = unitCenter + offset;
                        image.style.width = size;
                        image.style.height = size;
                        image.style.left = center.x - size * 0.5f;
                        image.style.top = center.y - size * (1f - StaticAnchorFromBottom);
                        image.tintColor = (flashing
                            ? Color.Lerp(Color.white, new Color(1f, 0.58f, 0.52f, 1f), targetFlash)
                            : Color.white) * LookTint(unit);
                        healthCenter = center;
                        healthTop = center.y + size * StaticAnchorFromBottom - HealthBarBottomInset - HealthBarHeight;
                    }
                    image.style.display = DisplayStyle.Flex;
                    image.style.visibility = externalFigures ? Visibility.Hidden : Visibility.Visible;
                    figures.Add(new BoardFigure
                    {
                        UnitId = unit.Id,
                        UnitTypeId = unit.TypeId,
                        Sprite = image.sprite,
                        Rect = new Rect(image.style.left.value.value, image.style.top.value.value,
                            image.style.width.value.value, image.style.height.value.value),
                        Mirrored = image.style.scale.value.value.x < 0f,
                        FitInside = !visual.IsAnimated,
                        Tint = image.tintColor,
                        Ground = unitCenter,
                        Corpse = corpse
                    });
                    depthEntries.Add((unit.Id, (corpse ? -100000f : 0f) + unitCenter.y, image));
                    if (!corpse)
                        NoteFrontRow(layout, unitCenter);
                    SyncUnitShadow(unit, image, unitCenter, corpse, depthEntries);
                    SyncUnitOutline(unit, image, shownAlive);
                }
                else if (visual != null && !string.IsNullOrEmpty(visual.TokenText))
                {
                    Label token;
                    if (!unitTokenLabels.TryGetValue(unit.Id, out token))
                    {
                        token = new Label { pickingMode = PickingMode.Ignore };
                        token.style.position = Position.Absolute;
                        token.style.unityTextAlign = TextAnchor.MiddleCenter;
                        token.style.unityFontStyleAndWeight = FontStyle.Bold;
                        token.style.color = new Color(0.98f, 0.94f, 0.86f, 1f);
                        unitTokenLabels.Add(unit.Id, token);
                        Add(token);
                    }

                    visibleTokenIds.Add(unit.Id);
                    float tokenSize = layout.Size * 1.1f * visual.TokenScale;
                    token.text = visual.TokenText;
                    token.style.fontSize = Mathf.Max(9f, layout.Size * 0.42f * visual.TokenScale);
                    token.style.width = tokenSize;
                    token.style.height = tokenSize;
                    token.style.left = unitCenter.x - tokenSize * 0.5f;
                    token.style.top = unitCenter.y - tokenSize * 0.5f;
                    healthTop = unitCenter.y + layout.Size * 0.34f * visual.TokenScale;
                    depthEntries.Add((unit.Id, unitCenter.y, token));
                }

                if (shownAlive && !unit.IsHidden)
                {
                    visibleUnitIds.Add(unit.Id);
                    SyncHealthBar(unit, healthCenter, healthTop, layout.Size * HealthBarWidthScale);
                    // Пакет состояний: якорь значков — верх стабильной рамки фигуры.
                    float figureTop = figures.Count > 0 && figures[figures.Count - 1].UnitId == unit.Id
                        ? figures[figures.Count - 1].Rect.yMin
                        : unitCenter.y - layout.Size * 0.9f;
                    CollectStatusAnchor(unit, unitCenter, figureTop, layout);
                }
            }

            List<string> removedTokenIds = null;
            foreach (KeyValuePair<string, Label> pair in unitTokenLabels)
            {
                if (visibleTokenIds.Contains(pair.Key))
                    continue;
                if (removedTokenIds == null)
                    removedTokenIds = new List<string>();
                removedTokenIds.Add(pair.Key);
                pair.Value.RemoveFromHierarchy();
            }

            if (removedTokenIds != null)
            {
                for (int i = 0; i < removedTokenIds.Count; i++)
                    unitTokenLabels.Remove(removedTokenIds[i]);
            }

            List<string> removedImageIds = null;
            foreach (KeyValuePair<string, Image> pair in unitImages)
            {
                if (visibleImageIds.Contains(pair.Key))
                    continue;
                if (removedImageIds == null)
                    removedImageIds = new List<string>();
                removedImageIds.Add(pair.Key);
                pair.Value.RemoveFromHierarchy();
            }

            if (removedImageIds != null)
            {
                for (int i = 0; i < removedImageIds.Count; i++)
                    unitImages.Remove(removedImageIds[i]);
            }

            List<string> removedHealthIds = null;
            foreach (KeyValuePair<string, VisualElement> pair in unitHealthBars)
            {
                if (visibleUnitIds.Contains(pair.Key))
                    continue;
                if (removedHealthIds == null)
                    removedHealthIds = new List<string>();
                removedHealthIds.Add(pair.Key);
                pair.Value.RemoveFromHierarchy();
            }

            if (removedHealthIds != null)
            {
                for (int i = 0; i < removedHealthIds.Count; i++)
                {
                    unitHealthBars.Remove(removedHealthIds[i]);
                    unitHealthFills.Remove(removedHealthIds[i]);
                }
            }

            SyncTerrainObjectImages(layout, depthEntries);
            AddFrontLayers(layout, depthEntries);
            FinishUnitShadows();
            ApplyDepthOrder(depthEntries);
            SyncTerrainOverlay(layout);
            FinishUnitOutlines();
            foreach (VisualElement healthBar in unitHealthBars.Values)
                healthBar.BringToFront();
            SyncStatusIcons();
            attackCursorOverlay.BringToFront();
            damageLabel.BringToFront();
            BringProjectileToFront();
        }

        private void SyncHealthBar(
            SandboxUnitState unit,
            Vector2 center,
            float top,
            float width)
        {
            VisualElement healthBar;
            VisualElement healthFill;
            if (!unitHealthBars.TryGetValue(unit.Id, out healthBar))
            {
                healthBar = new VisualElement
                {
                    pickingMode = PickingMode.Ignore
                };
                healthBar.style.position = Position.Absolute;
                healthBar.style.backgroundColor = new Color(0.04f, 0.04f, 0.04f, 0.92f);
                healthBar.style.overflow = Overflow.Hidden;
                healthBar.style.borderTopLeftRadius = 2f;
                healthBar.style.borderTopRightRadius = 2f;
                healthBar.style.borderBottomLeftRadius = 2f;
                healthBar.style.borderBottomRightRadius = 2f;

                healthFill = new VisualElement
                {
                    pickingMode = PickingMode.Ignore
                };
                healthFill.style.position = Position.Absolute;
                healthFill.style.left = 0f;
                healthFill.style.top = 0f;
                healthFill.style.bottom = 0f;
                healthBar.Add(healthFill);

                unitHealthBars.Add(unit.Id, healthBar);
                unitHealthFills.Add(unit.Id, healthFill);
                Add(healthBar);
            }
            else
            {
                healthFill = unitHealthFills[unit.Id];
            }

            int shownHitPoints = GetShownHitPoints(unit);
            float ratio = Mathf.Clamp01((float)shownHitPoints / Mathf.Max(1, unit.MaxHitPoints));
            healthBar.style.width = width;
            healthBar.style.height = HealthBarHeight;
            healthBar.style.left = center.x - width * 0.5f;
            healthBar.style.top = top;
            healthBar.style.display = DisplayStyle.Flex;
            healthFill.style.width = Length.Percent(ratio * 100f);
            healthFill.style.backgroundColor = shownHitPoints > unit.MaxHitPoints * 0.35f
                ? new Color(0.32f, 0.72f, 0.38f, 1f)
                : new Color(0.84f, 0.31f, 0.26f, 1f);
        }

        private Vector2 GetUnitVisualCenter(HexLayout layout, SandboxUnitState unit)
        {
            Vector2 center = layout.GetCenter(unit.Position);
            if (IsAnimating && unit.Id == movementUnitId && movementPath != null)
                return movementVisualPosition;
            if (IsAnimating && unit.Id == animationAttackerId)
                return center + attackerOffset;
            if (IsAnimating && unit.Id == animationTargetId)
                return center + targetOffset;
            return center;
        }

        private void ClearUnitImages()
        {
            foreach (Image image in unitImages.Values)
                image.RemoveFromHierarchy();
            unitImages.Clear();

            foreach (Label token in unitTokenLabels.Values)
                token.RemoveFromHierarchy();
            unitTokenLabels.Clear();

            foreach (VisualElement healthBar in unitHealthBars.Values)
                healthBar.RemoveFromHierarchy();
            unitHealthBars.Clear();
            unitHealthFills.Clear();
            ClearUnitOutlines();
            ClearStatusIcons();
        }

        private static void DrawRoleMark(
            Painter2D painter,
            Vector2 center,
            float size,
            SandboxUnitRole role)
        {
            painter.strokeColor = new Color(0.10f, 0.09f, 0.07f, 0.9f);
            painter.lineWidth = 3f;
            float half = size * 0.22f;
            painter.BeginPath();

            if (role == SandboxUnitRole.Archer)
            {
                painter.MoveTo(center + new Vector2(-half, half));
                painter.LineTo(center + new Vector2(half, -half));
                painter.MoveTo(center + new Vector2(half * 0.2f, -half));
                painter.LineTo(center + new Vector2(half, -half));
                painter.LineTo(center + new Vector2(half, -half * 0.2f));
            }
            else if (role == SandboxUnitRole.Guard)
            {
                painter.MoveTo(center + new Vector2(-half, -half));
                painter.LineTo(center + new Vector2(-half, half));
                painter.LineTo(center + new Vector2(half, half));
                painter.LineTo(center + new Vector2(half, -half));
                painter.ClosePath();
            }
            else if (role == SandboxUnitRole.Healer)
            {
                painter.MoveTo(center + new Vector2(-half, 0f));
                painter.LineTo(center + new Vector2(half, 0f));
                painter.MoveTo(center + new Vector2(0f, -half));
                painter.LineTo(center + new Vector2(0f, half));
            }
            else if (role == SandboxUnitRole.Spearman)
            {
                painter.MoveTo(center + new Vector2(-half, half));
                painter.LineTo(center + new Vector2(half, -half));
            }
            else if (role == SandboxUnitRole.Scout)
            {
                painter.MoveTo(center + new Vector2(0f, -half));
                painter.LineTo(center + new Vector2(half, 0f));
                painter.LineTo(center + new Vector2(0f, half));
                painter.LineTo(center + new Vector2(-half, 0f));
                painter.ClosePath();
            }
            else
            {
                painter.MoveTo(center + new Vector2(-half, 0f));
                painter.LineTo(center + new Vector2(half, 0f));
            }

            painter.Stroke();
        }

        private Color GetTerrainColor(SandboxTerrain terrain)
        {
            switch (terrain)
            {
                case SandboxTerrain.Difficult:
                    // Холм на рельефе MapLab-арены и так виден — без серой
                    // подложки; без рельефа (прежняя картинка поля) — заливкой.
                    return Relief != null ? Color.clear : hexStyle.DifficultColor;
                case SandboxTerrain.Impassable:
                    return hexStyle.ImpassableColor;
                default:
                    return Color.clear;
            }
        }

        private static void DrawHex(
            Painter2D painter,
            Vector2 center,
            float radius,
            Color fill,
            Color stroke,
            float lineWidth,
            bool fillShape = true,
            float verticalScale = 1f)
        {
            painter.fillColor = fill;
            painter.strokeColor = stroke;
            painter.lineWidth = lineWidth;
            painter.BeginPath();

            for (int i = 0; i < 6; i++)
            {
                float angle = Mathf.Deg2Rad * (60f * i - 30f);
                Vector2 point = center + new Vector2(
                    Mathf.Cos(angle) * radius,
                    Mathf.Sin(angle) * radius * verticalScale);
                if (i == 0)
                    painter.MoveTo(point);
                else
                    painter.LineTo(point);
            }

            painter.ClosePath();
            if (fillShape)
                painter.Fill();
            if (lineWidth > 0.01f && stroke.a > 0.001f)
                painter.Stroke();
        }

        private static void DrawRectangle(
            Painter2D painter,
            Vector2 origin,
            Vector2 size,
            Color fill)
        {
            painter.fillColor = fill;
            painter.BeginPath();
            painter.MoveTo(origin);
            painter.LineTo(origin + new Vector2(size.x, 0f));
            painter.LineTo(origin + size);
            painter.LineTo(origin + new Vector2(0f, size.y));
            painter.ClosePath();
            painter.Fill();
        }

        private static void DrawCircle(
            Painter2D painter,
            Vector2 center,
            float radius,
            Color fill,
            Color stroke,
            float lineWidth,
            bool fillShape = true)
        {
            const int segments = 20;
            painter.fillColor = fill;
            painter.strokeColor = stroke;
            painter.lineWidth = lineWidth;
            painter.BeginPath();
            for (int i = 0; i < segments; i++)
            {
                float angle = Mathf.PI * 2f * i / segments;
                Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (i == 0)
                    painter.MoveTo(point);
                else
                    painter.LineTo(point);
            }
            painter.ClosePath();
            if (fillShape)
                painter.Fill();
            painter.Stroke();
        }

        private bool IsBoardCell(HexCoord coord)
        {
            if (battle == null || !battle.IsInside(coord))
                return false;

            if (!SandboxArenaShape.MatchesDimensions(battle.Width, battle.Height))
                return true;

            return SandboxArenaShape.Contains(coord);
        }

        private HexLayout CalculateLayout()
        {
            if (locationGrid.HasValue)
            {
                BattlefieldGridLayout grid = locationGrid.Value.LayoutIn(new Rect(0f, 0f, contentRect.width, contentRect.height));
                return new HexLayout(grid.Size, grid.Origin, grid.VerticalScale);
            }
            // Стандартная арена — в кадре поля боя, как фон и окно базы.
            if (SandboxArenaShape.MatchesDimensions(battle.Width, battle.Height))
            {
                Rect gridArea = BattlefieldFrame.GetGridArea(battlefield);
                Rect frame = BattlefieldFrame.FitFrame(contentRect, gridArea, true);
                BattlefieldGridLayout grid = BattlefieldFrame.ComputeLayout(frame, gridArea);
                return new HexLayout(grid.Size, grid.Origin, grid.VerticalScale, relief, frame);
            }

            float availableWidth = Mathf.Max(100f, contentRect.width - 36f);
            float availableHeight = Mathf.Max(100f, contentRect.height - 36f);
            bool compactArena = SandboxArenaShape.MatchesDimensions(battle.Width, battle.Height);
            float stagger = compactArena ? 0f : (battle.Height > 1 ? 0.5f : 0f);
            float widthUnits = Mathf.Sqrt(3f) * (battle.Width + stagger);
            float unscaledHeightUnits = 1.5f * (battle.Height - 1) + 2f;
            float heightUnits = unscaledHeightUnits * GridVerticalScale;
            float size = Mathf.Min(availableWidth / widthUnits, availableHeight / heightUnits);
            size = Mathf.Max(18f, size);

            float boardWidth = widthUnits * size;
            float boardHeight = heightUnits * size;
            Vector2 origin = new Vector2(
                (contentRect.width - boardWidth) * 0.5f + Mathf.Sqrt(3f) * size * 0.5f,
                (contentRect.height - boardHeight) * 0.5f + size * GridVerticalScale);
            return new HexLayout(size, origin, GridVerticalScale);
        }

        private readonly struct HexLayout
        {
            public float Size { get; }
            public float VerticalScale { get; }
            private Vector2 Origin { get; }

            public IBattlefieldRelief Relief { get; }
            public Rect Frame { get; }

            public HexLayout(float size, Vector2 origin, float verticalScale, IBattlefieldRelief relief = null, Rect frame = default)
            {
                Size = size;
                Origin = origin;
                VerticalScale = Mathf.Max(0.01f, verticalScale);
                Relief = relief;
                Frame = frame;
            }

            // Видимый центр клетки — на земле (с подъёмом рельефа).
            public Vector2 GetCenter(HexCoord coord)
            {
                return BattlefieldReliefMath.Raise(Relief, Frame, GetFlatCenter(coord));
            }

            // Центр клетки на плоском поле (без рельефа).
            public Vector2 GetFlatCenter(HexCoord coord)
            {
                float rowOffset = (coord.R & 1) == 0 ? 0f : 0.5f;
                float x = Size * Mathf.Sqrt(3f) * (coord.Q + rowOffset);
                float y = Size * 1.5f * coord.R * VerticalScale;
                return Origin + new Vector2(x, y);
            }

            public Vector2 ToGridSpaceVector(Vector2 vector)
            {
                return new Vector2(vector.x, vector.y / VerticalScale);
            }

            public float GetSquaredGridDistance(Vector2 first, Vector2 second)
            {
                return ToGridSpaceVector(first - second).sqrMagnitude;
            }
        }
    }
}
