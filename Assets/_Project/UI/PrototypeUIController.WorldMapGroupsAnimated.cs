using System.Collections.Generic;
using KingdomSurvival.AnimationDatabase;
using KingdomSurvival.MapLabBridge;
using UnityEngine;
using UnityEngine.UIElements;

// Анимированные фигуры групп мира (29.11.2026, окно «Группы на карте»):
// если группе (по ID пресета, правила или прежней фишки) привязан набор
// раздела «Глобальная карта» Базы анимаций, она идёт по карте, как герой:
// «Ходьба» при движении, «Ожидание» на стоянке, ракурс — по шагу на экране.
// На живой карте MapLab фигура стоит в сцене (сортировка с деревьями и
// домами), иначе — картинкой поверх полотна. Без привязки — прежняя фишка.
public partial class PrototypeUIController
{
    private sealed class WorldMapGroupFigureState
    {
        public readonly WorldMapSetAnimator Animator = new WorldMapSetAnimator();
        public HexFacing Facing = HexFacing.SouthEast;
        public Vector2 LastPercent;
        public bool HasLast;
        public float LastTime = -1f;
        public float LastMoveTime = -1f;
        public Image Image;
    }

    // 06.12.2026: группа вне маршрута (погоня, обход, уход, возврат) меняет
    // точку раз в такт симуляции мира — между тактами она стояла, на такте
    // прыгала. Показ ведёт её от прежней точки к новой за время между
    // тактами (на такт позади симуляции), поэтому фигура идёт ровно.
    private sealed class WorldMapGroupSmoothing
    {
        public Vector2 From;
        public Vector2 To;
        public float Start;
        public float Duration = 0.2f;
        public float LastChange = -1f;
    }

    private readonly Dictionary<string, WorldMapGroupSmoothing> worldMapGroupSmoothing =
        new Dictionary<string, WorldMapGroupSmoothing>();

    private MapPointData SmoothWorldMapGroupPosition(string id, MapPointData target, bool steppedMotion, WorldMapHexGrid grid)
    {
        Vector2 to = new Vector2(target.XPercent, target.YPercent);
        float now = Time.realtimeSinceStartup;
        if (!worldMapGroupSmoothing.TryGetValue(id, out WorldMapGroupSmoothing s))
        {
            s = new WorldMapGroupSmoothing { From = to, To = to, Start = now, LastChange = now };
            worldMapGroupSmoothing[id] = s;
        }
        Vector2 shown = Vector2.Lerp(s.From, s.To, s.Duration > 0f ? Mathf.Clamp01((now - s.Start) / s.Duration) : 1f);
        if ((to - s.To).sqrMagnitude > 1e-10f)
        {
            bool teleport = !steppedMotion ||
                            grid.DistanceHexes(shown.x, shown.y, to.x, to.y) > 2.0;
            s.From = teleport ? to : shown;
            s.To = to;
            s.Duration = Mathf.Clamp(now - s.LastChange, 0.05f, 1.5f);
            s.Start = now;
            s.LastChange = now;
            shown = s.From;
        }
        else if (!steppedMotion)
        {
            s.From = s.To = to;
            shown = to;
        }
        return new MapPointData(shown.x, shown.y);
    }

    private readonly Dictionary<string, WorldMapGroupFigureState> worldMapGroupFigures =
        new Dictionary<string, WorldMapGroupFigureState>();

    private static WorldMapAnimationSetData WorldMapGroupAnimationSet(PopulationGroupState group, GeneratedMapActor actor)
    {
        WorldMapAnimationDatabaseAsset database = WorldMapAnimationDatabaseAsset.Current;
        if (database == null || database.GroupFigures.Count == 0)
            return null;
        return database.FindGroupSet(group?.PresetId, actor.PresetId, actor.RuleId, actor.FigureSet);
    }

    // Возвращает рост фигуры на полотне карты (пиксели при масштабе 1).
    private float TickWorldMapGroupAnimated(
        string id,
        VisualElement marker,
        WorldMapAnimationSetData set,
        MapLabGameLive.World live,
        MapPointData at,
        float dirX,
        float dirY,
        float hexPx)
    {
        if (!worldMapGroupFigures.TryGetValue(id, out WorldMapGroupFigureState state))
        {
            state = new WorldMapGroupFigureState();
            worldMapGroupFigures[id] = state;
        }

        float now = Time.realtimeSinceStartup;
        float dt = state.LastTime < 0f ? 0f : Mathf.Min(0.5f, now - state.LastTime);
        state.LastTime = now;

        Vector2 percent = new Vector2(at.XPercent, at.YPercent);
        Vector2 motion = state.HasLast ? percent - state.LastPercent : Vector2.zero;
        if (!state.HasLast && (dirX != 0f || dirY != 0f))
            state.Facing = WorldMapAnimationDatabaseAsset.FacingFromScreen(
                new Vector2(dirX * worldMapCanvasWidth, dirY * worldMapCanvasHeight), state.Facing);
        state.LastPercent = percent;
        state.HasLast = true;
        Vector2 screen = new Vector2(motion.x * worldMapCanvasWidth, motion.y * worldMapCanvasHeight);
        if (screen.sqrMagnitude > 1e-6f)
            state.Facing = WorldMapAnimationDatabaseAsset.FacingFromScreen(screen, state.Facing);

        WorldMapHexGrid grid = worldMapGroupsGrid ?? WorldMapNavigation.Grid;
        float hexPercent = (float)(grid.HexWidth / grid.CanvasWidth * 100.0);
        float stepHexes = WorldMapSetAnimator.GroundHexes(
            motion,
            worldMapCanvasHeight / Mathf.Max(1f, worldMapCanvasWidth),
            worldMapMapLab != null ? worldMapMapLab.HeightScale : 1f,
            hexPercent);
        // Перенос (новая карта, загрузка) — не шаг.
        if (stepHexes > 2f)
            stepHexes = 0f;
        // Короткая остановка между перерисовками — ещё шаг, а не «стоит»:
        // иначе «Ходьба» каждый раз начиналась бы с первого кадра (подскок).
        if (stepHexes > 1e-4f)
            state.LastMoveTime = now;
        bool running = state.LastMoveTime >= 0f && now - state.LastMoveTime < 0.35f;

        CreatureAnimationDirection direction = WorldMapAnimationDatabaseAsset.BattleDirection(state.Facing);
        Sprite sprite = state.Animator.Tick(set, direction, running, dt, stepHexes, set.SyncCadenceToSpeed);

        float height = set.HeightInHexes * hexPx;
        Vector2 canvas = sprite != null ? WorldMapSetAnimator.CanvasOf(set.Animation, sprite) : Vector2.one;
        float width = height * canvas.x / Mathf.Max(1f, canvas.y);
        bool mirrored = state.Animator.IsMirrored;
        Vector2 pivot = WorldMapSetAnimator.CardPivot(set.Animation, state.Animator.Clip, mirrored);
        float groundX = at.XPercent / 100f * worldMapCanvasWidth;
        float groundY = at.YPercent / 100f * worldMapCanvasHeight;

        // Прозрачная цель наведения и клика — рамка фигуры на полотне.
        marker.style.display = DisplayStyle.Flex;
        marker.style.width = width;
        marker.style.height = height;
        marker.style.left = groundX - pivot.x * width;
        marker.style.top = groundY - (1f - pivot.y) * height;

        bool inScene = false;
        if (sprite != null && sprite.texture != null && live != null && live.Ready)
        {
            float worldHeight = set.HeightInHexes * hexPercent / 100f * live.Play.width;
            inScene = MapLabLiveFigures.Place(live, "group-" + id, sprite.texture,
                WorldMapSetAnimator.FrameUv(sprite, mirrored), FrameOutline(sprite), percent,
                worldHeight, width / Mathf.Max(0.0001f, height), pivot, 0f, true);
        }
        if (!inScene)
            MapLabLiveFigures.Hide("group-" + id);

        // Без сцены — картинка кадра внутри рамки (отражение — у картинки,
        // чтобы «!» и увеличение при наведении не зеркалились).
        Image image = EnsureWorldMapGroupFigureImage(marker, state);
        bool flat = !inScene && sprite != null;
        image.style.display = flat ? DisplayStyle.Flex : DisplayStyle.None;
        if (flat)
        {
            if (!ReferenceEquals(image.sprite, sprite))
                image.sprite = sprite;
            float scaleX = mirrored ? -1f : 1f;
            if (image.style.scale.value.value.x != scaleX)
                image.style.scale = new Scale(new Vector3(scaleX, 1f, 1f));
        }
        PlaceGroupShadow(id, groundX - height * 0.5f, groundY - height * 0.97f, height, flat);
        return height;
    }

    private static Image EnsureWorldMapGroupFigureImage(VisualElement marker, WorldMapGroupFigureState state)
    {
        if (state.Image != null && state.Image.parent == marker)
            return state.Image;
        Image image = marker.Q<Image>("world-map-group-figure");
        if (image == null)
        {
            image = new Image { name = "world-map-group-figure", pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.StretchToFill };
            image.style.position = Position.Absolute;
            image.style.left = 0f;
            image.style.top = 0f;
            image.style.right = 0f;
            image.style.bottom = 0f;
            marker.Insert(0, image);
        }
        state.Image = image;
        return image;
    }

    private static void HideWorldMapGroupFigureImage(VisualElement marker)
    {
        Image image = marker?.Q<Image>("world-map-group-figure");
        if (image != null)
            image.style.display = DisplayStyle.None;
    }

    // ------------------------------------------------------------------
    // Для окна редактора «Группы на карте» (Play Mode)
    // ------------------------------------------------------------------

    public GameState EditorGameState => gameState;

    // Камера карты — на точку (проценты полотна); следование за героем
    // отпускается до следующего приказа.
    public void EditorFocusWorldMap(float xPercent, float yPercent)
    {
        if (worldMapViewport == null)
            return;
        SuspendWorldMapCameraFollow();
        CenterWorldMapOn(xPercent, yPercent);
        ApplyWorldMapViewportTransform();
    }
}
