using System.Collections.Generic;
using KingdomSurvival.MapLab;
using UnityEngine;

namespace KingdomSurvival.MapLabBridge
{
    // 12У-D/F: план региона игры (GeneratedWorldMap генератора свободной игры) →
    // композиция MapLab. Один результат генерации даёт и разметку клеток игры
    // (навигация, туман, места), и подробный рисунок MapLab (канон §9.9.1):
    // реки, дороги и тропы — по линиям плана, озёра — по клеткам озёр, холмы —
    // по клеткам холмов и гор, лес и поля — сетками клеток плана, деревни — по
    // деревням плана, приметные места — знаками. Игровая область — холст плана
    // (прямоугольник) внутри квадратной карты MapLab с природным окружением.
    public static class MapLabRegionPlan
    {
        // Мировых единиц MapLab на одну клетку пути плана (ширина холста =
        // HexesAcross клеток). Деревня MapLab ~ 34 ед. — около четырёх клеток.
        public const float UnitsPerHex = 9f;

        // Радиус лепестка воды на клетку озера, в клетках пути. Вода рисуется внутри
        // клеток озера и не доходит до центров соседних проходимых клеток (1 клетка
        // от центра) вместе с неровностью кромки (до ±16%): дорога, герой и группы
        // мира не оказываются под водой. Клетка озера — ≈0,58 клетки до вершины.
        public const float LakeLobeHexes = 0.75f;

        public struct Mapping
        {
            public float Frame, PlayWidth, PlayHeight, OffsetZ;

            // Проценты холста (x вправо, y вниз) → мир MapLab (x вправо, z вглубь).
            public Vector2 ToWorld(float xPercent, float yPercent)
            {
                return new Vector2(Frame + xPercent / 100f * PlayWidth, OffsetZ + (1f - yPercent / 100f) * PlayHeight);
            }

            public Vector2 ToPercent(Vector2 world)
            {
                return new Vector2((world.x - Frame) / PlayWidth * 100f, (1f - (world.y - OffsetZ) / PlayHeight) * 100f);
            }
        }

        // Игровая ширина мира MapLab для плана (для General.MapSize до генерации).
        public static float PlayWidth(GeneratedWorldMap plan) => Mathf.Max(64f, plan.HexesAcross * UnitsPerHex);

        public static Mapping MappingFor(GeneratedWorldMap plan, MapLabSettings settings)
        {
            float playWidth = PlayWidth(plan);
            float playHeight = playWidth * plan.CanvasHeight / Mathf.Max(1f, plan.CanvasWidth);
            float frame = settings.FrameWidth;
            return new Mapping
            {
                Frame = frame,
                PlayWidth = playWidth,
                PlayHeight = playHeight,
                OffsetZ = frame + (playWidth - playHeight) * 0.5f,
            };
        }

        // Настроить профиль под план и собрать композицию (settings.RegionPlan).
        // includeActors — нарисовать группы мира в положении на 8 ч (предпросмотр);
        // в игре группы рисует экран карты по часам мира, в рисунке их нет.
        // Рисунок места генератора по его виду, если правило своего не задаёт
        // (пакет выбранных мест 05.11.2026: ks-poi-043/044/045/046/048/051/052/053/057).
        // Рисунок не определяет смысла места; скрытое место до обнаружения не рисуется.
        public static string DefaultPlaceVisual(string kind)
        {
            switch (kind)
            {
                case "ruins": return "Ruined_Wall_A";
                case "hillfort": return "Ruined_Wall_A";
                case "mine": return "Mine_Entrance_A";
                case "cave": return "Cave_Entrance_A+Mushroom_Clump_A*2";
                case "lair": return "Cave_Entrance_A";
                case "barrow": return "Grave_Marker_A";
                case "abandoned-village": return "Burnt_House_A_FrontRight";
                case "abandoned-yard": return "Burnt_House_A_FrontRight";
                case "sanctuary": return "Old_Shrine_A";
                case "apiary": return "Log_Beehive_A";
                // Места без своего рисунка в пакете — знакомыми рисунками, чтобы
                // на живой карте не оставалось кнопок-значков.
                case "crossroads": return "Boundary_Post_A";
                case "grove": return "Fruit_Tree_A*2+Berry_Bush_A";
                case "spring": return "Map05_Rock_Round_A+Herb_Clump_A";
                case "hunters-hut": return "Camp_Tent_A";
                // 05.12.2026: виды мест исследования — заказанный пропс
                // (MAP_PLACE_PROPS_ART_BRIEF_RU.md), пока его нет — готовый рисунок.
                case "place-camp": return "Place_Camp_A|Cold_Campfire_A";
                case "place-bivouac": return "Place_Bivouac_A|Camp_Tent_A";
                case "place-road": return "Place_Road_A|Road_Shelter_A";
                case "place-toll": return "Place_Toll_A|Boundary_Post_A";
                case "place-ford": return "Place_Ford_A|Broken_Boat_A";
                case "place-swamp": return "Place_Swamp_A|Fallen_Tree_A";
                case "place-empty-village": return "Place_EmptyVillage_A|Burnt_House_A_FrontRight";
                case "place-fields": return "Place_Fields_A|Flax_Bundles_A";
                case "place-crafts": return "Place_Crafts_A|Charcoal_Mound_A";
                case "place-tower": return "Place_Tower_A|Watch_Tower_A";
                case "place-watchyard": return "Place_Watchyard_A|Ruined_Wall_A";
                case "lake2-cave": return "Cave_Entrance_A";
                default: return string.Empty;
            }
        }

        // 12Х: рисунок деревни по виду профиля Базы поселений (иначе по размеру) и
        // устойчивому варианту; «|» — запасные: заказанные пропсы
        // (SETTLEMENT_PROPS_ART_BRIEF_RU.md), а пока их нет — три избы Stage05.
        public const string VillagePlaceholderVisual = "Map05_House_Thatch_A_FrontRight+Map05_House_Shingle_A_FrontRight+Map05_Barn_A_FrontLeft";

        public static string VillageVisual(GeneratedMapSite site)
        {
            if (site == null)
                return VillagePlaceholderVisual;
            if (!string.IsNullOrWhiteSpace(site.Visual))
                return site.Visual.Trim() + "|" + VillagePlaceholderVisual;
            string type;
            SettlementProfileDefinition profile = string.IsNullOrEmpty(site.SettlementProfileId) ? null : SettlementCatalog.Current?.FindProfile(site.SettlementProfileId);
            if (profile != null)
                type = profile.Kind == SettlementKind.Town ? "Fort" : profile.Kind == SettlementKind.TradingPost ? "Trade" : "Road";
            else
                type = site.Size >= 3 ? "Fort" : site.Size == 2 ? "Trade" : "Road";
            string[] letters = { "A", "B", "C" };
            int first = (site.Variant % 3 + 3) % 3;
            List<string> options = new List<string>();
            for (int i = 0; i < letters.Length; i++)
                options.Add("Village_" + type + "_" + letters[(first + i) % 3]);
            options.Add(VillagePlaceholderVisual);
            return string.Join("|", options);
        }

        // Точка плана у края карты (в процентах холста, допуск percent).
        private static bool NearBorder(MapPointData p, float percent) =>
            p.XPercent <= percent || p.XPercent >= 100f - percent || p.YPercent <= percent || p.YPercent >= 100f - percent;

        public static MapLabComposition Apply(GeneratedWorldMap plan, MapLabSettings settings, bool includeActors = true)
        {
            settings.General.MapSize = PlayWidth(plan);
            settings.General.Seed = plan.Seed;
            // Пресеты MapLab «без деревни» (холм и уступ) держат нулевые поля и
            // дома; у плана игры деревни есть всегда — им нужны поля.
            if (settings.RoadsAndFields.FieldDensity < 0.05f)
                settings.RoadsAndFields.FieldDensity = 0.7f;
            MapLabComposition c = Build(plan, settings, includeActors);
            settings.RegionPlan = c;
            return c;
        }

        public static MapLabComposition Build(GeneratedWorldMap plan, MapLabSettings settings, bool includeActors = true)
        {
            Mapping m = MappingFor(plan, settings);
            WorldMapHexGrid grid = plan.CreateGrid();
            WorldMapTerrainLayer terrain = plan.CreateTerrainLayer();
            MapLabComposition c = new MapLabComposition
            {
                FromPlan = true,
                PlayRect = new Rect(m.Frame, m.OffsetZ, m.PlayWidth, m.PlayHeight),
                MapEdgeForest = 0f,
                LakeLevelFraction = 0.3f,
            };
            float hexWorld = m.PlayWidth / Mathf.Max(1, plan.HexesAcross);

            // Сетки леса и полей: регулярная сетка шагом в полклетки по холсту.
            int cols = Mathf.Max(2, plan.HexesAcross * 2 + 1);
            int rows = Mathf.Max(2, Mathf.RoundToInt(cols * m.PlayHeight / m.PlayWidth));
            c.PlanCols = cols;
            c.PlanRows = rows;
            c.PlanRect = new Rect(m.Frame, m.OffsetZ, m.PlayWidth, m.PlayHeight);
            c.PlanForest = new float[cols * rows];
            // 12Ф-4: у авторской карты лес — покров зон (густота, опушка, поляны).
            float[] forestCover = plan.Authored ? AuthoredWorldMapZones.ForestCover(plan) : null;
            c.PlanField = new float[cols * rows];
            // v1.78: пустота и «свежий скол»; края карты обрываются в бездну.
            c.VoidEdges = settings.Void.VoidEdges;
            c.PlanVoid = new float[cols * rows];
            HashSet<int> freshCells = plan.FreshEdgeCells != null && plan.FreshEdgeCells.Count > 0 ? new HashSet<int>(plan.FreshEdgeCells) : null;
            c.PlanFresh = freshCells != null ? new float[cols * rows] : null;
            for (int z = 0; z < rows; z++)
            {
                for (int x = 0; x < cols; x++)
                {
                    float xp = x / (float)(cols - 1) * 100f, yp = (1f - z / (float)(rows - 1)) * 100f;
                    WorldMapGameplayTerrainType t = terrain.GetAtPixel(grid.PercentToPixelX(xp), grid.PercentToPixelY(yp));
                    int i = z * cols + x;
                    c.PlanVoid[i] = t == WorldMapGameplayTerrainType.Void ? 1f : 0f;
                    if (freshCells != null && freshCells.Contains(grid.IndexOf(grid.CellAtPixel(grid.PercentToPixelX(xp), grid.PercentToPixelY(yp)))))
                        c.PlanFresh[i] = 1f;
                    c.PlanForest[i] = forestCover != null
                        ? SmoothHeight(grid, forestCover, grid.PercentToPixelX(xp), grid.PercentToPixelY(yp))
                        : t == WorldMapGameplayTerrainType.Forest || t == WorldMapGameplayTerrainType.Swamp ? 1f : 0f;
                    c.PlanField[i] = t == WorldMapGameplayTerrainType.Field ? 1f : 0f;
                }
            }

            // 12Ф: у авторской карты рельеф — высоты клеток автора, сглаженные
            // между соседними клетками (без ступенек по гексам). Холмы-капли
            // по типам клеток тогда не нужны.
            float[] authored = plan.AuthoredElevation();
            if (authored != null)
            {
                c.PlanHeight = new float[cols * rows];
                for (int z = 0; z < rows; z++)
                    for (int x = 0; x < cols; x++)
                    {
                        float xp = x / (float)(cols - 1) * 100f, yp = (1f - z / (float)(rows - 1)) * 100f;
                        c.PlanHeight[z * cols + x] = SmoothHeight(grid, authored, grid.PercentToPixelX(xp), grid.PercentToPixelY(yp)) * AuthoredHeightScale;
                    }
            }

            // Холмы и горы: по клетке — пологий холм; соседние сливаются в гряду.
            // Широкие и низкие: иначе каждая клетка — крутой бугорок, и уклон
            // красится камнем посреди луга (серые пятна); горы остаются круче.
            // Клетки Cliffs непроходимы и должны быть видны: на линии уступа их
            // рисует обрыв (ниже), прочие — у карт, созданных до уступов, —
            // горой.
            HashSet<int> ledgeCells = new HashSet<int>();
            if (plan.Ledges != null)
                foreach (GeneratedMapLedge ledge in plan.Ledges)
                    if (ledge?.Cells != null)
                        foreach (int cell in ledge.Cells)
                            ledgeCells.Add(cell);
            for (int i = 0; i < grid.CellCount; i++)
            {
                WorldMapGameplayTerrainType t = terrain.Get(grid.CellAt(i));
                bool strayCliff = t == WorldMapGameplayTerrainType.Cliffs && !ledgeCells.Contains(i);
                if (authored != null || t != WorldMapGameplayTerrainType.Hills && t != WorldMapGameplayTerrainType.Mountains && !strayCliff)
                    continue;
                grid.CellCenter(grid.CellAt(i), out double px, out double py);
                Vector2 w = m.ToWorld(grid.PixelToPercentX(px), (float)(py / grid.CanvasHeight * 100.0));
                bool mountain = t != WorldMapGameplayTerrainType.Hills;
                c.Hills.Add(new MapLabComposition.Hill { Center = w, Radius = Vector2.one * hexWorld * (mountain ? 1.9f : 2.0f), Height = mountain ? 0.5f : 0.17f });
            }

            // Уступы: линия плана → обрыв MapLab. Концы линии MapLab сводит в
            // травяной склон на первых и последних 22 ед. — это проходимые
            // клетки плана (LedgeEndHexes). Плато — слева по ходу линии на
            // экране; мир MapLab (x вправо, z вглубь) сохраняет эту сторону.
            if (plan.Ledges != null && plan.Ledges.Count > 0)
            {
                if (settings.Cliffs.CliffHeight < 1f)
                    settings.Cliffs.CliffHeight = 7f;
                foreach (GeneratedMapLedge ledge in plan.Ledges)
                {
                    if (ledge?.Points == null || ledge.Points.Count < 2)
                        continue;
                    MapLabComposition.Cliff cliff = new MapLabComposition.Cliff
                    {
                        HeightScale = ledge.HeightScale > 0f ? ledge.HeightScale : 1f,
                        UpperSide = ledge.UpperSide >= 0f ? 1f : -1f,
                        PlateauWidth = hexWorld * 2.5f,
                    };
                    foreach (MapPointData p in ledge.Points)
                        cliff.Control.Add(m.ToWorld(p.XPercent, p.YPercent));
                    c.Cliffs.Add(cliff);
                }
            }

            // Озёра: связные клетки озёр — одно озеро из долей по клеткам.
            if (plan.LakeCells != null && plan.LakeCells.Count > 0)
            {
                HashSet<int> left = new HashSet<int>(plan.LakeCells);
                while (left.Count > 0)
                {
                    int seed = 0;
                    foreach (int any in left) { seed = any; break; }
                    List<int> cluster = new List<int>();
                    Queue<int> queue = new Queue<int>();
                    queue.Enqueue(seed);
                    left.Remove(seed);
                    while (queue.Count > 0)
                    {
                        int cell = queue.Dequeue();
                        cluster.Add(cell);
                        WorldMapHexCell hc = grid.CellAt(cell);
                        foreach (int other in new List<int>(left))
                        {
                            if (grid.CellAt(other).DistanceTo(hc) <= 1)
                            {
                                left.Remove(other);
                                queue.Enqueue(other);
                            }
                        }
                    }
                    MapLabComposition.Lake lake = new MapLabComposition.Lake { Depth = 2.2f };
                    Vector2 sum = Vector2.zero;
                    foreach (int cell in cluster)
                    {
                        grid.CellCenter(grid.CellAt(cell), out double px, out double py);
                        Vector2 w = m.ToWorld(grid.PixelToPercentX(px), (float)(py / grid.CanvasHeight * 100.0));
                        lake.Lobes.Add(new Vector4(w.x, w.y, hexWorld * LakeLobeHexes, hexWorld * LakeLobeHexes));
                        sum += w;
                    }
                    lake.Center = sum / cluster.Count;
                    c.Lakes.Add(lake);
                }
            }

            // Реки, дороги, тропы — по сглаженным линиям плана.
            float riverWidth = Mathf.Max(3f, settings.Water.RiverWidth);
            if (plan.Rivers != null)
            {
                foreach (GeneratedMapLine line in plan.Rivers)
                {
                    if (line?.Points == null || line.Points.Count < 2)
                        continue;
                    MapLabComposition.River river = new MapLabComposition.River
                    {
                        WidthScale = Mathf.Clamp((line.StartWidthHexes + line.EndWidthHexes) * 0.5f * hexWorld / riverWidth, 0.3f, 2.5f),
                    };
                    foreach (MapPointData p in line.Points)
                        river.Control.Add(m.ToWorld(p.XPercent, p.YPercent));
                    // v1.78: река, доведённая до пустоты или края, тянется за
                    // кромку — там её подхватывает водопад.
                    if (line.FallsIntoVoid && river.Control.Count >= 2)
                    {
                        Vector2 b = river.Control[river.Control.Count - 1];
                        Vector2 dir = (b - river.Control[river.Control.Count - 2]).normalized;
                        river.Control.Add(b + dir * (hexWorld * 3f + settings.Void.EdgeMargin + settings.Void.EdgeNoise));
                    }
                    c.Rivers.Add(river);
                }
            }
            if (plan.Roads != null)
            {
                foreach (GeneratedMapLine line in plan.Roads)
                {
                    if (line?.Points == null || line.Points.Count < 2)
                        continue;
                    MapLabComposition.Road road = new MapLabComposition.Road
                    {
                        Kind = line.Kind == GeneratedMapLine.TrailKind ? MapLabRoadKind.Path : MapLabRoadKind.Road,
                    };
                    foreach (MapPointData p in line.Points)
                        road.Control.Add(m.ToWorld(p.XPercent, p.YPercent));
                    // v1.78: дорога к краю карты обрывается срезом — тянем её за
                    // кромку (в пустоте полотно не рисуется).
                    if (c.VoidEdges)
                    {
                        float reach = hexWorld * 2f + settings.Void.EdgeMargin + settings.Void.EdgeNoise;
                        if (NearBorder(line.Points[0], hexWorld / m.PlayWidth * 100f * 1.5f))
                            road.Control.Insert(0, road.Control[0] + (road.Control[0] - road.Control[1]).normalized * reach);
                        if (NearBorder(line.Points[line.Points.Count - 1], hexWorld / m.PlayWidth * 100f * 1.5f))
                        {
                            int last = road.Control.Count - 1;
                            road.Control.Add(road.Control[last] + (road.Control[last] - road.Control[last - 1]).normalized * reach);
                        }
                    }
                    c.Roads.Add(road);
                }
            }

            // Деревни плана: размер плана 1–3 → малая / средняя / крупная.
            if (plan.Villages != null)
            {
                for (int v = 0; v < plan.Villages.Count; v++)
                {
                    GeneratedMapSite site = plan.Villages[v];
                    // Старт партии — лагерь у дороги (канон), а не поселение: в
                    // рисунке стоянка (шалаш и кострище) на расчищенной площадке,
                    // без домов, в которые нельзя войти.
                    if (site.IsStart)
                    {
                        Vector2 camp = m.ToWorld(site.XPercent, site.YPercent);
                        c.Reserved.Add(new MapLabComposition.Zone { Center = camp, Radius = hexWorld * 1.1f, Strength = 1f });
                        c.Flats.Add(new MapLabComposition.Zone { Center = camp, Radius = hexWorld * 1.6f, Strength = 0.6f });
                        c.Features.Add((camp + new Vector2(-hexWorld * 0.35f, hexWorld * 0.2f), "Camp_Tent_A", "start-camp"));
                        c.Features.Add((camp + new Vector2(hexWorld * 0.25f, -hexWorld * 0.1f), "Cold_Campfire_A", "start-camp"));
                        continue;
                    }
                    int size = Mathf.Clamp(site.Size, 1, 3);
                    float radius = Mathf.Max(settings.Settlement.Radius * (0.7f + 0.2f * size), hexWorld * 2.5f);
                    MapLabComposition.Settlement settlement = new MapLabComposition.Settlement
                    {
                        Center = m.ToWorld(site.XPercent, site.YPercent),
                        Radius = radius,
                        FieldRadius = radius + hexWorld * (1.5f + size * 1.0f),
                        Size = size,
                        // Тот же ID, что у места игры (GeneratedMapPlaces): стартовая деревня — не место.
                        Id = site.IsStart ? "start" : GeneratedMapPlaces.IdPrefix + GeneratedMapPlaces.VillageKind + "-" + v,
                        Family = site.Family ?? string.Empty,
                        // 12Х (канон v1.76): деревня — один рисунок-пропс; дворов,
                        // изб и зданий услуг на карте нет, ручная планировка отменена.
                        PropOnly = true,
                    };
                    c.Settlements.Add(settlement);
                    Vector2 villageAt = m.ToWorld(site.XPercent, site.YPercent);
                    c.Reserved.Add(new MapLabComposition.Zone { Center = villageAt, Radius = hexWorld * 1.6f, Strength = 1f });
                    c.Features.Add((villageAt, VillageVisual(site), GeneratedMapSite.VillageKind));
                    c.Flats.Add(new MapLabComposition.Zone { Center = m.ToWorld(site.XPercent, site.YPercent), Radius = radius * 1.4f, Strength = 0.7f });
                }
            }
            if (c.Settlements.Count > 0)
            {
                c.HasSettlement = true;
                c.SettlementCenter = c.Settlements[0].Center;
                c.SettlementRadius = c.Settlements[0].Radius;
            }

            // Места и хозяйственные площадки: в рисунке — только расчищенная
            // площадка у тропы. Знак места показывает слой знаний игры, рисунок
            // не раскрывает неизвестное (гайд §6, дополнение о пространстве §6).
            if (plan.Landmarks != null)
            {
                foreach (GeneratedMapSite site in plan.Landmarks)
                {
                    Vector2 at = m.ToWorld(site.XPercent, site.YPercent);
                    c.Landmarks.Add((at, site.Kind, site.LocationId));
                    c.Reserved.Add(new MapLabComposition.Zone { Center = at, Radius = hexWorld * 0.75f, Strength = 1f });
                    string visual = !string.IsNullOrEmpty(site.Visual) ? site.Visual : DefaultPlaceVisual(site.Kind);
                    if (!site.Hidden && !string.IsNullOrEmpty(visual))
                        c.Features.Add((at, visual, site.Kind));
                }
            }
            // 12Ф-5: отдельные рисунки автора — как детали, без площадки и карточки.
            if (plan.Decor != null)
                foreach (GeneratedMapSite site in plan.Decor)
                    if (!string.IsNullOrEmpty(site.Visual))
                        c.Features.Add((m.ToWorld(site.XPercent, site.YPercent), site.Visual, site.Kind));
            if (plan.Features != null)
            {
                foreach (GeneratedMapSite site in plan.Features)
                {
                    Vector2 at = m.ToWorld(site.XPercent, site.YPercent);
                    c.Reserved.Add(new MapLabComposition.Zone { Center = at, Radius = hexWorld * 0.6f, Strength = 1f });
                    if (!site.Hidden && !string.IsNullOrEmpty(site.Visual))
                        c.Features.Add((at, site.Visual, site.Kind));
                }
            }
            // Группы мира — в предпросмотре стоят в положении на 8 ч утра
            // первого дня, ракурс — по направлению движения (без зеркала).
            if (includeActors && plan.Actors != null)
            {
                foreach (GeneratedMapActor actor in plan.Actors)
                {
                    if (string.IsNullOrEmpty(actor.FigureSet))
                        continue;
                    MapPointData at = WorldMapActorMotion.PositionAt(actor, 8.0, grid, out float dx, out float dy, out _);
                    string visual = actor.FigureSet + "_" + WorldMapActorMotion.Directions[WorldMapActorMotion.DirectionIndex(dx, dy)];
                    c.Features.Add((m.ToWorld(at.XPercent, at.YPercent), visual, "actor:" + actor.ActorId));
                }
            }
            if (plan.WorkSites != null)
                foreach (GeneratedMapSite site in plan.WorkSites)
                    c.Reserved.Add(new MapLabComposition.Zone { Center = m.ToWorld(site.XPercent, site.YPercent), Radius = hexWorld * 0.6f, Strength = 1f });
            return c;
        }

        // Высота 1 авторской карты — доля полного размаха рельефа MapLab.
        public const float AuthoredHeightScale = 0.9f;

        // Высота в точке полотна: клетка под точкой и шесть соседей с
        // гауссовым весом по расстоянию до их центров.
        public static float SmoothHeight(WorldMapHexGrid grid, float[] heights, double px, double py)
        {
            WorldMapHexCell center = grid.CellAtPixel(px, py);
            double sigma = grid.HexWidth * 0.6;
            double sum = 0.0, weight = 0.0;
            for (int dir = -1; dir < 6; dir++)
            {
                WorldMapHexCell cell = dir < 0 ? center : center.Neighbor(dir);
                if (!grid.IsInside(cell))
                    continue;
                int index = grid.IndexOf(cell);
                if (index < 0 || index >= heights.Length)
                    continue;
                grid.CellCenter(cell, out double cx, out double cy);
                double d2 = (cx - px) * (cx - px) + (cy - py) * (cy - py);
                double w = System.Math.Exp(-d2 / (2.0 * sigma * sigma));
                sum += heights[index] * w;
                weight += w;
            }
            return weight > 0.0 ? (float)(sum / weight) : 0f;
        }
    }
}
