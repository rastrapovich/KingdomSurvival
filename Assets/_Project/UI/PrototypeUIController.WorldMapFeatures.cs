using System.Collections.Generic;
using KingdomSurvival.MapLabBridge;
using UnityEngine;
using UnityEngine.UIElements;

// 12У-G (запрос пользователя 08.11.2026: «объекты, чтобы с ними можно
// взаимодействовать»): детали мест на живой карте (сети, кладбище, грот,
// навес, сломанная телега...) и группы мира — цели. Наведение подсвечивает
// рисунок (по маске альфы, как у зданий) и называет место; клик — карточка
// с описанием и кнопкой «Идти сюда». Содержания у деталей пока нет: только
// описание места (CONTENT_TODO пакета); новых действий и наград нет.
// Видны цели только на разведанной земле — скрытое не выдаётся.
public partial class PrototypeUIController
{
    private VisualElement worldMapFeatureLayer;
    private MapLabGameLive.World worldMapFeaturesWorld;
    private float worldMapFeatureTimer;
    private readonly List<(GeneratedMapSite Site, List<VisualElement> Targets, Label Label, Rect Union)> worldMapFeatureTargets =
        new List<(GeneratedMapSite, List<VisualElement>, Label, Rect)>();

    // Карточка места или группы.
    private VisualElement worldMapInfoCard;
    private Label worldMapInfoTitle, worldMapInfoText;
    private Button worldMapInfoGo;
    private System.Action worldMapInfoGoAction;

    // ---------- Найденные места: рисунок вместо значка ----------

    private readonly List<(Label Label, LocationData Location, float HeightPx)> worldMapPlacePictures = new List<(Label, LocationData, float)>();

    private void ClearWorldMapPlacePictures()
    {
        foreach ((Label label, LocationData _, float _) in worldMapPlacePictures)
            label.RemoveFromHierarchy();
        worldMapPlacePictures.Clear();
    }

    // Место генератора (не поселение), найденное на живой карте: рисунок
    // MapLab в его точке (видимые места уже нарисованы самим MapLab — там
    // цель даёт деталь места; здесь — те, что были скрытыми). Наведение —
    // подсветка и название, клик — как по значку: отряд идёт к месту.
    private bool TryCreateWorldMapPlacePicture(LocationData location)
    {
        MapLabGameLive.World world = MapLabGameLive.Current;
        if (worldMapMapLab == null || world == null || !world.Ready || location == null || location.IsSettlement || string.IsNullOrEmpty(location.PlaceKind))
            return false;
        // Видимое место плана нарисовано MapLab — значок не нужен, цель уже есть.
        // Связь — по ID места (локация стоит в ближайшей проходимой клетке и
        // может отстоять от рисунка); без ID — по виду и близости.
        foreach ((GeneratedMapSite site, Rect _, List<(Rect Rect, string ArtId)> _) in world.Features)
            if (SiteIsLocation(site, location))
                return true;
        if (!MapLabGameMap.PlaceArt(location.PlaceKind, out Texture2D texture, out float worldHeight, out float aspect, out Vector2 pivot))
            return false;
        float pxPerUnit = world.CanvasPixelsPerUnit(worldMapCanvasWidth);
        float height = worldHeight * pxPerUnit;
        float width = height * aspect;
        float shift = MapLabGameLive.ElevationShiftPercent(world, location.MapXPercent, location.MapYPercent);
        float baseX = location.MapXPercent / 100f * worldMapCanvasWidth;
        float baseY = (location.MapYPercent + shift) / 100f * worldMapCanvasHeight;
        MapLabSpriteMask mask = MapLabSpriteMask.For(texture);
        string id = location.Id;
        MaskedTarget picture = new MaskedTarget { name = "world-map-place-" + id, pickingMode = PickingMode.Position, Mask = mask };
        picture.style.position = Position.Absolute;
        picture.style.left = baseX - pivot.x * width;
        picture.style.top = baseY - (1f - pivot.y) * height;
        picture.style.width = width;
        picture.style.height = height;
        picture.style.backgroundImage = new StyleBackground(Background.FromTexture2D(texture));
        picture.style.unityBackgroundScaleMode = ScaleMode.StretchToFill;
        VisualElement glow = new VisualElement { pickingMode = PickingMode.Ignore };
        glow.style.position = Position.Absolute;
        glow.style.left = glow.style.top = glow.style.right = glow.style.bottom = 0;
        if (mask?.Glow != null)
            glow.style.backgroundImage = new StyleBackground(Background.FromTexture2D(mask.Glow));
        glow.style.unityBackgroundScaleMode = ScaleMode.StretchToFill;
        glow.style.opacity = 0f;
        picture.Add(glow);
        Label label = MakeWorldMapHoverLabel(location.Name);
        picture.RegisterCallback<PointerEnterEvent>(_ =>
        {
            glow.style.opacity = 1f;
            label.style.display = DisplayStyle.Flex;
        });
        picture.RegisterCallback<PointerLeaveEvent>(_ =>
        {
            glow.style.opacity = 0f;
            label.style.display = DisplayStyle.None;
        });
        picture.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
        picture.RegisterCallback<ClickEvent>(evt =>
        {
            evt.StopPropagation();
            if (gameState == null || isGameOver)
                return;
            ExpeditionData expedition = gameState.ActiveExpedition;
            if (expedition != null && expedition.Phase == CommanderState.AtLocation && expedition.LocationId == id && !expedition.HasTimedActivity)
            {
                TryOpenLocationInteraction(id);
                return;
            }
            SelectWorldMapLocation(id);
        });
        worldMapMarkers.Add(picture);
        worldMapPlacePictures.Add((label, location, height));
        return true;
    }

    // Смена наклона камеры: скрытые места, нарисованные значком, встают на землю заново
    // (сдвиг по высоте и высота полотна зависят от наклона).
    private readonly Dictionary<string, VisualElement> worldMapPlacePictureIndex = new Dictionary<string, VisualElement>();

    private void RepositionWorldMapPlacePictures()
    {
        MapLabGameLive.World world = MapLabGameLive.Current;
        if (world == null || !world.Ready || worldMapMarkers == null)
            return;
        // Один проход по значкам вместо поиска Q<> на каждую картинку.
        worldMapPlacePictureIndex.Clear();
        foreach (VisualElement child in worldMapMarkers.Children())
            if (child.name != null && child.name.StartsWith("world-map-place-"))
                worldMapPlacePictureIndex[child.name] = child;
        foreach ((Label _, LocationData location, float height) in worldMapPlacePictures)
        {
            worldMapPlacePictureIndex.TryGetValue("world-map-place-" + location.Id, out VisualElement picture);
            if (picture == null || !MapLabGameMap.PlaceArt(location.PlaceKind, out Texture2D _, out float _, out float _, out Vector2 pivot))
                continue;
            float shift = MapLabGameLive.ElevationShiftPercent(world, location.MapXPercent, location.MapYPercent);
            float baseY = (location.MapYPercent + shift) / 100f * worldMapCanvasHeight;
            picture.style.top = baseY - (1f - pivot.y) * height;
        }
    }

    private void PlaceWorldMapPlacePictureLabels()
    {
        foreach ((Label label, LocationData location, float height) in worldMapPlacePictures)
        {
            if (label.style.display == DisplayStyle.None)
                continue;
            Vector2 at = MapPercentToWorldMapViewport(location.MapXPercent, location.MapYPercent);
            float width = float.IsNaN(label.resolvedStyle.width) ? 0f : label.resolvedStyle.width;
            float lh = float.IsNaN(label.resolvedStyle.height) ? 0f : label.resolvedStyle.height;
            label.style.translate = new Translate(at.x - width * 0.5f, at.y - height * worldMapZoom - lh - 4f);
        }
    }

    private void TickWorldMapFeatures()
    {
        PlaceWorldMapPlacePictureLabels();
        MapLabGameLive.World world = MapLabGameLive.Current;
        bool active = worldMapMapLab != null && world != null && world.Ready && gameState != null && gameState.HasGeneratedMap
                      && ReferenceEquals(world.Plan, gameState.GeneratedMap) && !isGameOver;
        if (worldMap == null)
            return;
        // Детали мест — в общем слое со зданиями: так ближний рисунок
        // перекрывает дальний независимо от того, здание это или деталь.
        EnsureWorldMapBuildingUi();
        worldMapFeatureLayer = worldMapBuildingLayer;
        if (worldMapFeatureLayer == null)
            return;
        if (!ReferenceEquals(world, worldMapFeaturesWorld))
            BuildWorldMapFeatureTargets(active ? world : null);
        bool screen = IsSettlementScreenOpen || IsLocalScreenOpen || IsTextExplorationOpen;
        TickWorldMapFeatureArrival();
        if (!active || screen)
        {
            foreach ((GeneratedMapSite _, List<VisualElement> _, Label label, Rect _) in worldMapFeatureTargets)
                label.style.display = DisplayStyle.None;
            HideWorldMapInfoCard();
            return;
        }
        // Видимость по разведанной земле — не каждый кадр.
        worldMapFeatureTimer += Time.unscaledDeltaTime;
        if (worldMapFeatureTimer >= 0.5f)
        {
            worldMapFeatureTimer = 0f;
            foreach ((GeneratedMapSite site, List<VisualElement> targets, Label _, Rect _) in worldMapFeatureTargets)
            {
                bool known = WorldMapFog.IsExploredAtPercent(gameState, site.XPercent, site.YPercent);
                foreach (VisualElement t in targets)
                    t.style.display = known ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
        foreach ((GeneratedMapSite _, List<VisualElement> _, Label label, Rect union) in worldMapFeatureTargets)
        {
            if (label.style.display == DisplayStyle.None)
                continue;
            Vector2 top = MapPercentToWorldMapViewport(union.center.x, union.yMin);
            float width = float.IsNaN(label.resolvedStyle.width) ? 0f : label.resolvedStyle.width;
            float height = float.IsNaN(label.resolvedStyle.height) ? 0f : label.resolvedStyle.height;
            label.style.translate = new Translate(top.x - width * 0.5f, top.y - height - 4f);
        }
    }

    // Сдвинуть цели деталей мест по новым прямоугольникам (смена наклона).
    private void RepositionWorldMapFeatureTargets(MapLabGameLive.World world)
    {
        if (!ReferenceEquals(world, worldMapFeaturesWorld) || world.Features.Count != worldMapFeatureTargets.Count)
        {
            BuildWorldMapFeatureTargets(world);
            return;
        }
        for (int i = 0; i < world.Features.Count; i++)
        {
            (GeneratedMapSite site, Rect union, List<(Rect Rect, string ArtId)> parts) = world.Features[i];
            (GeneratedMapSite shownSite, List<VisualElement> targets, Label label, Rect _) = worldMapFeatureTargets[i];
            if (!ReferenceEquals(site, shownSite) || parts.Count != targets.Count)
            {
                BuildWorldMapFeatureTargets(world);
                return;
            }
            for (int j = 0; j < parts.Count; j++)
                SetWorldMapTargetRect(targets[j], parts[j].Rect);
            worldMapFeatureTargets[i] = (shownSite, targets, label, union);
        }
    }

    private void BuildWorldMapFeatureTargets(MapLabGameLive.World world)
    {
        WorldMapPlaceApproach.Resolver = ResolveWorldMapPlaceApproach;
        foreach ((GeneratedMapSite _, List<VisualElement> _, Label label, Rect _) in worldMapFeatureTargets)
            label.RemoveFromHierarchy();
        worldMapFeatureTargets.Clear();
        RemoveWorldMapTargets("world-map-feature-");
        worldMapFeaturesWorld = world;
        if (world == null)
            return;
        foreach ((GeneratedMapSite site, Rect union, List<(Rect Rect, string ArtId)> parts) in world.Features)
        {
            GeneratedMapSite captured = site;
            Label label = MakeWorldMapHoverLabel(site.Name);
            List<VisualElement> targets = new List<VisualElement>();
            List<VisualElement> glows = new List<VisualElement>();
            void Hover(bool on)
            {
                foreach (VisualElement g in glows)
                    g.style.opacity = on ? 1f : 0f;
                if (on)
                {
                    // Найденное место — его имя; деталь без названия — без подписи.
                    string name = PlaceLocationFor(captured)?.Name ?? captured.Name;
                    label.text = name ?? string.Empty;
                    label.style.display = string.IsNullOrWhiteSpace(name) ? DisplayStyle.None : DisplayStyle.Flex;
                }
                else
                    label.style.display = DisplayStyle.None;
            }
            foreach ((Rect rect, string artId) in parts)
            {
                MapLabSpriteMask mask = MapLabSpriteMask.For(MapLabGameMap.ArtTexture(artId));
                MaskedTarget target = new MaskedTarget { name = "world-map-feature-" + site.Kind, pickingMode = PickingMode.Position, Mask = mask, userData = site };
                target.style.position = Position.Absolute;
                target.style.left = Length.Percent(rect.x);
                target.style.top = Length.Percent(rect.y);
                target.style.width = Length.Percent(rect.width);
                target.style.height = Length.Percent(rect.height);
                VisualElement glow = new VisualElement { pickingMode = PickingMode.Ignore };
                glow.style.position = Position.Absolute;
                glow.style.left = glow.style.top = glow.style.right = glow.style.bottom = 0;
                if (mask?.Glow != null)
                    glow.style.backgroundImage = new StyleBackground(Background.FromTexture2D(mask.Glow));
                glow.style.unityBackgroundScaleMode = ScaleMode.StretchToFill;
                glow.style.opacity = 0f;
                target.Add(glow);
                glows.Add(glow);
                target.RegisterCallback<PointerEnterEvent>(_ => Hover(true));
                target.RegisterCallback<PointerLeaveEvent>(_ => Hover(false));
                target.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
                target.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();
                    // Место игры (видимое место генератора) — как клик по его значку:
                    // отряд идёт туда, прибытие открывает место.
                    LocationData place = PlaceLocationFor(captured);
                    if (place != null)
                    {
                        ExpeditionData expedition = gameState?.ActiveExpedition;
                        if (expedition != null && expedition.Phase == CommanderState.AtLocation && expedition.LocationId == place.Id && !expedition.HasTimedActivity)
                            TryOpenLocationInteraction(place.Id);
                        else
                            SelectWorldMapLocation(place.Id);
                        return;
                    }
                    // Деталь места: герой идёт к ней, на месте — её карточка.
                    WalkToWorldMapFeature(captured, union);
                });
                target.style.display = DisplayStyle.None;
                worldMapFeatureLayer.Add(target);
                targets.Add(target);
            }
            worldMapFeatureTargets.Add((site, targets, label, union));
        }
        SortWorldMapTargetsByDepth();
    }

    // ---------- Подход к детали места ----------

    private GeneratedMapSite worldMapPendingFeature;
    private Rect worldMapPendingFeatureRect;
    private Vector2 worldMapPendingFeatureBeside;

    private void WalkToWorldMapFeature(GeneratedMapSite site, Rect union)
    {
        if (gameState == null || isGameOver || site == null)
            return;
        HideWorldMapInfoCard();
        // Подходят к месту сбоку-спереди, не встают на рисунок.
        Vector2 beside = new Vector2(union.xMax + union.width * 0.15f, union.yMax + union.height * 0.05f);
        // Рисунок сдвинут по высоте земли; путь — в координатах земли.
        beside.y -= MapLabGameLive.ElevationShiftPercent(MapLabGameLive.Current, beside.x, beside.y);
        // 08.12.2026: подходят с той стороны, откуда идёт отряд (точки вокруг рисунка).
        MapLabGameLive.World liveWorld = MapLabGameLive.Current;
        int featureIndex = WorldMapFeatureIndex(liveWorld, site);
        if (featureIndex >= 0)
        {
            ExpeditionData hero = gameState.ActiveExpedition;
            Vector2 from = hero != null
                ? new Vector2(hero.CurrentMapXPercent, hero.CurrentMapYPercent)
                : new Vector2(WorldMapNavigation.CapitalXPercent, WorldMapNavigation.CapitalYPercent);
            beside = NearestWorldMapApproach(liveWorld, featureIndex, from);
        }
        // Уже вплотную — карточка сразу.
        if (HeroNearWorldMapFeature(site, beside))
        {
            ShowWorldMapFeatureCard(site, union);
            return;
        }
        string inside = SettlementCampService.InsideLocationId(gameState);
        if (!string.IsNullOrEmpty(inside))
        {
            AddReport("Отряд в поселении: сначала «Уйти», потом — к месту «" + site.Name + "».");
            return;
        }
        worldMapPendingFeature = site;
        worldMapPendingFeatureRect = union;
        worldMapPendingFeatureBeside = beside;
        GoToWorldMapPoint(beside.x, beside.y);
    }

    // Деталь места осматривают вплотную: у точки подхода или у самого места.
    private bool HeroNearWorldMapFeature(GeneratedMapSite site, Vector2 beside)
    {
        double radius = WorldMapNavigation.InteractionRadiusHexes;
        return HeroNearWorldMapPoint(beside.x, beside.y, radius) ||
               HeroNearWorldMapPoint(site.XPercent, site.YPercent, radius);
    }

    private bool HeroNearWorldMapPoint(float x, float y, double hexes)
    {
        ExpeditionData expedition = gameState?.ActiveExpedition;
        float hx = expedition != null ? expedition.CurrentMapXPercent : WorldMapNavigation.CapitalXPercent;
        float hy = expedition != null ? expedition.CurrentMapYPercent : WorldMapNavigation.CapitalYPercent;
        WorldMapHexGrid grid = WorldMapNavigation.Grid;
        return grid != null && grid.DistanceHexes(hx, hy, x, y) <= hexes;
    }

    // Отряд дошёл (остановился рядом) — карточка; ушёл в другую сторону — отмена.
    private void TickWorldMapFeatureArrival()
    {
        GeneratedMapSite site = worldMapPendingFeature;
        if (site == null || gameState == null)
            return;
        bool running = ContinuousSimulationSystem.IsExpeditionRunning(gameState);
        ExpeditionData expedition = gameState.ActiveExpedition;
        if (expedition != null && running && expedition.Route != null && expedition.Route.Count > 0)
        {
            MapPointData end = expedition.Route[expedition.Route.Count - 1];
            WorldMapHexGrid grid = WorldMapNavigation.Grid;
            Vector2 beside = worldMapPendingFeatureBeside;
            if (grid != null && grid.DistanceHexes(end.XPercent, end.YPercent, beside.x, beside.y) > 1.0 &&
                grid.DistanceHexes(end.XPercent, end.YPercent, site.XPercent, site.YPercent) > 1.0)
                worldMapPendingFeature = null;
            return;
        }
        if (running)
            return;
        worldMapPendingFeature = null;
        if (HeroNearWorldMapFeature(site, worldMapPendingFeatureBeside))
            ShowWorldMapFeatureCard(site, worldMapPendingFeatureRect);
    }

    private void ShowWorldMapFeatureCard(GeneratedMapSite site, Rect union)
    {
        // Без названия и описания (место ещё не найдено) — не пустая карточка «—».
        ShowWorldMapInfoCard(string.IsNullOrWhiteSpace(site.Name) ? "Неизвестное место" : site.Name,
            string.IsNullOrWhiteSpace(site.Description) ? "Издалека не разобрать, что здесь. Нужно подойти и осмотреться." : site.Description,
            null, null);
        if (worldMapInfoCard == null)
            return;
        // Карточка — рядом с местом, а не в углу экрана.
        Vector2 at = MapPercentToWorldMapViewport(union.xMax, union.yMin);
        float vw = worldMapViewport.resolvedStyle.width, vh = worldMapViewport.resolvedStyle.height;
        worldMapInfoCard.style.right = StyleKeyword.Auto;
        worldMapInfoCard.style.left = Mathf.Clamp(at.x + 8f, 8f, Mathf.Max(8f, vw - 336f));
        worldMapInfoCard.style.top = Mathf.Clamp(at.y, 8f, Mathf.Max(8f, vh - 160f));
    }

    // Место игры, созданное из места плана; null — деталь. Сначала — по ID
    // места (локация стоит в ближайшей проходимой клетке и может отстоять от
    // рисунка), иначе — по виду и близости.
    // 06.12.2026: точка, где герой встаёт у места, — вплотную перед входом
    // главного рисунка места (MapLabGameLive.FeatureApproach).
    // 08.12.2026: с любой стороны — ближайшая по пути точка вокруг рисунка.
    private (bool Found, float X, float Y) ResolveWorldMapPlaceApproach(LocationData location, float fromX, float fromY)
    {
        MapLabGameLive.World world = MapLabGameLive.Current;
        if (world == null || !world.Ready || gameState == null || !ReferenceEquals(world.Plan, gameState.GeneratedMap))
            return (false, 0f, 0f);
        for (int i = 0; i < world.Features.Count && i < world.FeatureApproach.Count; i++)
            if (SiteIsLocation(world.Features[i].Site, location))
            {
                Vector2 stand = NearestWorldMapApproach(world, i, new Vector2(fromX, fromY));
                return (true, stand.x, stand.y);
            }
        return (false, 0f, 0f);
    }

    // Сколько ближайших по прямой точек кольца сравнивать по настоящему пути.
    private const int WorldMapApproachPathChecks = 4;

    // Точка подхода к месту i с той стороны, откуда идёт отряд: из точек вокруг
    // рисунка — проходимые и не на основаниях построек; из ближних по прямой —
    // та, до которой короче путь (через реку — к мосту, а не к воде). Ни одной
    // годной — точка перед входом.
    private Vector2 NearestWorldMapApproach(MapLabGameLive.World world, int index, Vector2 from)
    {
        Vector2 front = world.FeatureApproach[index];
        if (index >= world.FeatureRing.Count || world.FeatureRing[index] == null)
            return front;
        WorldMapHexGrid grid = WorldMapNavigation.Grid;
        List<(Vector2 Point, double Distance)> candidates = new List<(Vector2, double)>();
        foreach (Vector2 p in world.FeatureRing[index])
        {
            if (p.x < 2f || p.x > 98f || p.y < 2f || p.y > 96f)
                continue;
            if (!WorldMapNavigation.IsTraversableAtPercent(p.x, p.y) || WorldMapObstacles.At(p.x, p.y) >= 0)
                continue;
            candidates.Add((p, grid.DistanceHexes(from.x, from.y, p.x, p.y)));
        }
        if (candidates.Count == 0)
            return front;
        candidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        Vector2 best = candidates[0].Point;
        double bestLength = double.MaxValue;
        for (int i = 0; i < candidates.Count && i < WorldMapApproachPathChecks; i++)
        {
            Vector2 p = candidates[i].Point;
            if (candidates[i].Distance < 0.05)
                return p;
            List<MapPointData> path = WorldMapNavigation.FindHeroPath(from.x, from.y, p.x, p.y);
            if (path == null || path.Count < 2)
                continue;
            MapPointData end = path[path.Count - 1];
            // Путь, не дошедший до точки (обрыв, вода), не годится.
            if (grid.DistanceHexes(end.XPercent, end.YPercent, p.x, p.y) > 0.75)
                continue;
            double length = WorldMapNavigation.PathLengthHexes(path);
            if (length < bestLength)
            {
                bestLength = length;
                best = p;
            }
        }
        return best;
    }

    private int WorldMapFeatureIndex(MapLabGameLive.World world, GeneratedMapSite site)
    {
        if (world == null || site == null)
            return -1;
        for (int i = 0; i < world.Features.Count && i < world.FeatureApproach.Count; i++)
            if (ReferenceEquals(world.Features[i].Site, site))
                return i;
        return -1;
    }

    private LocationData PlaceLocationFor(GeneratedMapSite site)
    {
        if (gameState?.Locations == null || site == null)
            return null;
        foreach (LocationData location in gameState.Locations)
            if (location != null && !location.IsWaypoint && location.IsVisibleOnMap && SiteIsLocation(site, location))
                return location;
        return null;
    }

    private static bool SiteIsLocation(GeneratedMapSite site, LocationData location)
    {
        if (site == null || location == null)
            return false;
        if (!string.IsNullOrEmpty(site.LocationId))
            return site.LocationId == location.Id;
        return site.Kind == location.PlaceKind &&
               Mathf.Abs(location.MapXPercent - site.XPercent) < 0.6f && Mathf.Abs(location.MapYPercent - site.YPercent) < 0.6f;
    }

    private Label MakeWorldMapHoverLabel(string text)
    {
        Label label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.style.position = Position.Absolute;
        label.style.left = 0;
        label.style.top = 0;
        label.style.fontSize = 15;
        label.style.color = new Color(0.98f, 0.93f, 0.8f);
        label.style.backgroundColor = new Color(0.18f, 0.14f, 0.1f, 0.82f);
        label.style.paddingLeft = label.style.paddingRight = 6;
        label.style.borderTopLeftRadius = label.style.borderTopRightRadius = label.style.borderBottomLeftRadius = label.style.borderBottomRightRadius = 4;
        label.style.whiteSpace = WhiteSpace.NoWrap;
        label.style.display = DisplayStyle.None;
        worldMapViewport?.Add(label);
        return label;
    }

    // Отряд идёт к точке карты (тот же приказ, что клик по земле).
    private void GoToWorldMapPoint(float x, float y)
    {
        if (gameState == null || isGameOver)
            return;
        string inside = SettlementCampService.InsideLocationId(gameState);
        if (!string.IsNullOrEmpty(inside))
        {
            AddReport("Отряд в поселении: сначала «Уйти».");
            return;
        }
        ShowWorldMapClickMarker(x, y);
        IssueContinuousMapOrder(x, y, null);
    }

    // ---------- Карточка ----------

    private void EnsureWorldMapInfoCard()
    {
        if (worldMapInfoCard != null || worldMapViewport == null)
            return;
        worldMapInfoCard = new VisualElement { name = "world-map-info-card", pickingMode = PickingMode.Position };
        worldMapInfoCard.style.position = Position.Absolute;
        worldMapInfoCard.style.right = 16;
        worldMapInfoCard.style.top = 64;
        worldMapInfoCard.style.width = 320;
        worldMapInfoCard.style.paddingLeft = worldMapInfoCard.style.paddingRight = 12;
        worldMapInfoCard.style.paddingTop = worldMapInfoCard.style.paddingBottom = 10;
        worldMapInfoCard.style.backgroundColor = new Color(0.16f, 0.13f, 0.1f, 0.94f);
        worldMapInfoCard.style.borderTopLeftRadius = worldMapInfoCard.style.borderTopRightRadius =
            worldMapInfoCard.style.borderBottomLeftRadius = worldMapInfoCard.style.borderBottomRightRadius = 6;
        worldMapInfoTitle = new Label { name = "world-map-info-title" };
        worldMapInfoTitle.style.fontSize = 17;
        worldMapInfoTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
        worldMapInfoTitle.style.color = new Color(0.97f, 0.92f, 0.8f);
        worldMapInfoCard.Add(worldMapInfoTitle);
        worldMapInfoText = new Label { name = "world-map-info-text" };
        worldMapInfoText.style.whiteSpace = WhiteSpace.Normal;
        worldMapInfoText.style.color = new Color(0.86f, 0.82f, 0.72f);
        worldMapInfoText.style.fontSize = 14;
        worldMapInfoText.style.marginTop = 6;
        worldMapInfoText.style.marginBottom = 8;
        worldMapInfoCard.Add(worldMapInfoText);
        VisualElement row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        worldMapInfoGo = new Button(() =>
        {
            System.Action go = worldMapInfoGoAction;
            HideWorldMapInfoCard();
            go?.Invoke();
        }) { text = "Идти сюда", name = "world-map-info-go" };
        StyleSettlementMapButton(worldMapInfoGo);
        row.Add(worldMapInfoGo);
        Button close = new Button(HideWorldMapInfoCard) { text = "Закрыть", name = "world-map-info-close" };
        StyleSettlementMapButton(close);
        row.Add(close);
        worldMapInfoCard.Add(row);
        worldMapInfoCard.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
        worldMapInfoCard.style.display = DisplayStyle.None;
        worldMapViewport.Add(worldMapInfoCard);
    }

    private void ShowWorldMapInfoCard(string title, string text, string goLabel, System.Action go)
    {
        EnsureWorldMapInfoCard();
        if (worldMapInfoCard == null)
            return;
        // По умолчанию — справа вверху (группы); детали ставят её у места.
        worldMapInfoCard.style.left = StyleKeyword.Auto;
        worldMapInfoCard.style.right = 16;
        worldMapInfoCard.style.top = 64;
        worldMapInfoTitle.text = title ?? string.Empty;
        worldMapInfoText.text = string.IsNullOrWhiteSpace(text) ? "—" : text;
        worldMapInfoGoAction = go;
        worldMapInfoGo.text = goLabel ?? "Идти сюда";
        worldMapInfoGo.style.display = go != null ? DisplayStyle.Flex : DisplayStyle.None;
        worldMapInfoCard.style.display = DisplayStyle.Flex;
        worldMapInfoCard.BringToFront();
    }

    private void HideWorldMapInfoCard()
    {
        worldMapInfoGoAction = null;
        if (worldMapInfoCard != null)
            worldMapInfoCard.style.display = DisplayStyle.None;
    }
}
