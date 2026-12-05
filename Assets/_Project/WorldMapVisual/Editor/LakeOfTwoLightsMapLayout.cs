using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // Первый регион «Озеро двух огней» (бриф KingdomSurvival_Lake_of_Two_Lights,
    // 05.12.2026): одноразовая черновая раскладка авторской карты по листу 01.
    //
    // Источник правды после сборки — сам ассет авторской карты: его правят в
    // «Редакторе карты». Эта команда запускается только вручную и ЗАМЕНЯЕТ
    // всю карту (с подтверждением и Undo); при открытии редактора, Play Mode
    // или новой партии ничего не пересобирается. Координаты — проценты листа
    // (X вправо, Y вниз), переводятся в клетки через сетку карты.
    public static class LakeOfTwoLightsMapLayout
    {
        // Бриф: стартовый размер 250 × 180. Замер пути показал, что при штатных
        // скоростях западный берег на 250 клетках — около 270 клеток пути (сутки
        // с лишним игрового времени), места редки. Размер уменьшен при той же
        // топологии (координаты — проценты листа), см. DEVELOPMENT_STATUS.
        public const int Columns = 160;
        public const int Rows = 115;
        public const string MapName = "Озеро двух огней";
        // Префикс якорей и флагов региона.
        public const string Prefix = "lake2-";
        public const string VillageProfile = "settlement.village.road";
        public const string TradeProfile = "settlement.trading.post";
        public const string CaveVisual = "Cave_Entrance_A";

        private const int ZoneForest = 1, ZoneRidge = 2, ZoneLake = 3, ZoneFields = 4, ZoneMarsh = 5, ZoneSaltRoad = 6;

        [MenuItem("Kingdom Survival/Карта/Служебно: собрать «Озеро двух огней» заново", priority = 300)]
        private static void BuildFromMenu()
        {
            if (!EditorUtility.DisplayDialog("Собрать «Озеро двух огней» заново",
                    "Команда ЗАМЕНИТ всю авторскую карту черновой раскладкой первого региона.\n\n" +
                    "Все правки карты в «Редакторе карты» будут потеряны (Undo — Ctrl+Z сразу после).\n" +
                    "Обычно эта команда не нужна: карту правят в «Редакторе карты».",
                    "Заменить карту", "Отмена"))
                return;
            Debug.Log(Apply());
        }

        // Для batchmode: -executeMethod KingdomSurvival.WorldMapVisual.Editor.LakeOfTwoLightsMapLayout.BuildBatch
        public static void BuildBatch()
        {
            string report = Apply();
            Debug.Log(report);
            Console.WriteLine(report);
        }

        public static string Apply()
        {
            AuthoredWorldMapAsset asset = AssetDatabase.LoadAssetAtPath<AuthoredWorldMapAsset>(AuthoredWorldMapAsset.AssetPath);
            if (asset == null)
                return "Нет ассета авторской карты: " + AuthoredWorldMapAsset.AssetPath;
            AuthoredWorldMapData data = Create();
            Undo.RecordObject(asset, "Озеро двух огней");
            asset.Replace(data);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return Report(data);
        }

        public static string Report(AuthoredWorldMapData data)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[LakeOfTwoLights] " + data.Columns + "×" + data.Rows + ", деревень " + data.Villages.Count +
                          ", мест " + data.Places.Count + ", дорог " + data.Roads.Count + ", якорей " + data.Anchors.Count);
            AuthoredWorldMapLayout layout = AuthoredWorldMapLayout.Compute(data);
            int bridges = 0;
            foreach (AuthoredWorldMapLayout.RoadInfo road in layout.Roads)
                bridges += road.Crossings.Count;
            sb.AppendLine("Мостов на дорогах: " + bridges + ", бродов: " + layout.Fords.Count);
            WorldMapMovementSettingsAsset movement = Resources.Load<WorldMapMovementSettingsAsset>(WorldMapMovementSettingsAsset.ResourcesPath);
            WorldMapMovementRules rules = movement != null ? movement.ToRules() : WorldMapMovementRules.Current;
            foreach (AuthoredWorldMapValidation.Problem p in AuthoredWorldMapValidation.Check(data, rules, layout))
                sb.AppendLine((p.IsError ? "ОШИБКА " : "предупр. ") + p.Text + " @" + p.Column + "," + p.Row);
            sb.AppendLine(Route(data, layout, rules, "Западный берег", "01", "07", "02", "08", "03", "09", "06", "15"));
            sb.AppendLine(Route(data, layout, rules, "Восточный берег", "01", "17", "10", "05", "13", "04", "15"));
            sb.AppendLine(Route(data, layout, rules, "Возвращение через 16", "16", "06", "04", "13", "05", "10", "17", "01"));
            sb.AppendLine(Route(data, layout, rules, "Возвращение без щели", "15", "04", "13", "05", "10", "17", "01"));
            sb.AppendLine(Route(data, layout, rules, "Старт → первое дело", "start", "01"));
            AuthoredPlace fire = data.Places.Find(p => p.ExplorationKindId == "lake2.second_fire");
            AuthoredPlace mouth = data.Places.Find(p => p.ExplorationKindId == "lake2.rock_mouth");
            if (fire != null && mouth != null)
            {
                WorldMapHexGrid g = data.Grid;
                g.CellCenter(g.CellAtPixel(mouth.At.X, mouth.At.Y), out double mx, out double my);
                sb.AppendLine($"Второй выход 15 → 16: столбцов {(mx - fire.At.X) / g.HexWidth:0.00}, рядов {(my - fire.At.Y) / g.RowStep:0.00}");
            }
            return sb.ToString();
        }

        // Замер маршрута по якорям: часы по правилам местности (как слой «Время
        // пути») и клетки пути; при независимом времени — реальные секунды бега.
        private static string Route(AuthoredWorldMapData data, AuthoredWorldMapLayout layout, WorldMapMovementRules rules,
            string title, params string[] stops)
        {
            WorldMapHexGrid g = data.Grid;
            int CellOf(string sheet)
            {
                if (sheet == "start")
                    return g.IndexOf(new WorldMapHexCell(data.StartColumn, data.StartRow));
                foreach (AuthoredAnchor a in data.Anchors)
                    if (a.Id == Prefix + sheet)
                        return g.IndexOf(g.CellAtPixel(a.At.X, a.At.Y));
                return -1;
            }
            WorldMapMovementRules flat = new WorldMapMovementRules { TravelHoursPerHex = 1f };
            foreach (WorldMapTerrainRule r in WorldMapMovementRules.DefaultTerrainRules())
                flat.Terrain.Add(new WorldMapTerrainRule { Terrain = r.Terrain, Traversable = rules.IsTraversable(r.Terrain), TravelSpeedMultiplier = 1f });
            double hours = 0, hexes = 0;
            for (int i = 1; i < stops.Length; i++)
            {
                int from = CellOf(stops[i - 1]), to = CellOf(stops[i]);
                if (from < 0 || to < 0)
                    return title + ": нет якоря";
                double h = AuthoredWorldMapTravel.HoursFrom(data, layout, rules, new[] { from })[to];
                double n = AuthoredWorldMapTravel.HoursFrom(data, layout, flat, new[] { from })[to];
                if (double.IsInfinity(h))
                    return title + ": " + stops[i - 1] + " → " + stops[i] + " НЕ ДОЙТИ";
                hours += h;
                hexes += n;
            }
            double seconds = hexes / Math.Max(0.05, rules.HeroRunSpeedHexesPerSecond);
            string independent = rules.IndependentTime
                ? $", бег ≈ {seconds / 60.0:0.0} мин, по часам мира ≈ {seconds * rules.WorldGameHoursPerRealSecond:0.0} ч"
                : string.Empty;
            return $"{title}: {hexes:0} клеток, {hours:0.0} ч по местности{independent}";
        }

        // --- Раскладка ---

        public static AuthoredWorldMapData Create()
        {
            AuthoredWorldMapData data = new AuthoredWorldMapData
            {
                Name = MapName,
                Columns = Columns,
                Rows = Rows,
                AutoReliefTerrain = true,
                AutoPopulation = true
            };
            WorldMapHexGrid g = data.Grid;
            byte[] terrain = data.Terrain;
            float[] heights = data.Heights;
            byte[] zones = data.ZoneMap;

            data.Zones.Add(new AuthoredZone { Name = "Звонкий бор", Kind = GeneratedMapDistrict.DeepForest, ForestDensity = 0.85f, ForestEdgeHexes = 2f, Clearings = 0.25f });
            data.Zones.Add(new AuthoredZone { Name = "Белая гряда", Kind = GeneratedMapDistrict.Upland, ForestDensity = 0.15f, Clearings = 0.6f });
            data.Zones.Add(new AuthoredZone { Name = "Тёмное озеро", Kind = GeneratedMapDistrict.Water, ForestDensity = 0f });
            data.Zones.Add(new AuthoredZone { Name = "Льняные поля", Kind = GeneratedMapDistrict.Settled, ForestDensity = 0.1f, Clearings = 0.8f });
            data.Zones.Add(new AuthoredZone { Name = "Заболоченный сток", Kind = GeneratedMapDistrict.Waterside, ForestDensity = 0.3f, Clearings = 0.4f });
            data.Zones.Add(new AuthoredZone { Name = "Соляной тракт", Kind = GeneratedMapDistrict.Open, ForestDensity = 0.2f, Clearings = 0.6f });

            for (int i = 0; i < g.CellCount; i++)
            {
                g.CellCenter(g.CellAt(i), out double px, out double py);
                float x = g.PixelToPercentX(px);
                float y = g.PixelToPercentY(py);
                float n = Noise(x * 0.11f, y * 0.11f);
                float fine = Noise(x * 0.37f + 40f, y * 0.37f + 17f);

                // Общий уклон к югу: вода стекает от гряды к стоку.
                float h = 0.05f + 0.09f * (1f - y / 100f) + 0.05f * n;
                WorldMapGameplayTerrainType t = WorldMapGameplayTerrainType.OpenGround;
                int zone = 0;

                if (InRidge(x, y))
                {
                    zone = ZoneRidge;
                    float depth = Mathf.Clamp01((15f - y) / 12f);
                    h = 0.22f + 0.62f * depth + 0.08f * n;
                }
                else if (InLake(x, y))
                {
                    zone = ZoneLake;
                    t = WorldMapGameplayTerrainType.Water;
                    h = 0.02f;
                }
                else if (InForest(x, y))
                {
                    zone = ZoneForest;
                    // Поляны — по шуму.
                    if (fine > 0.3f || n > 0.25f)
                        t = WorldMapGameplayTerrainType.Forest;
                }
                else if (y > 79f && x > 17f && x < 58f)
                {
                    zone = ZoneMarsh;
                    h = Mathf.Max(0f, 0.025f * (1f - (y - 79f) / 21f)) + 0.01f * n;
                    if (fine > 0.42f)
                        t = WorldMapGameplayTerrainType.Swamp;
                }
                else if (x > 61f && y > 35f && y < 93f)
                {
                    zone = ZoneFields;
                    if (fine > 0.35f && n > 0.3f)
                        t = WorldMapGameplayTerrainType.Field;
                }
                else if (x > 84f && y < 35f)
                {
                    zone = ZoneSaltRoad;
                }

                // Скальный выступ под вторым огнём — чуть выше берега.
                float dx15 = (x - 77f) / 6f, dy15 = (y - 23f) / 6f;
                float bump = Mathf.Clamp01(1f - (dx15 * dx15 + dy15 * dy15));
                if (zone != ZoneLake)
                    h += 0.15f * bump;
                // Русла притока и стока — ровный спуск к озеру и от него.
                if (Mathf.Abs(x - 55.5f) < 3f && y < 21f && zone != ZoneLake)
                    h = Mathf.Min(h, 0.06f + 0.7f * Mathf.Clamp01((16f - y) / 16f));
                if (x > 37f && x < 49f && y > 74f && zone != ZoneLake)
                    h = Mathf.Min(h, 0.03f * (1f - (y - 74f) / 26f));
                if (zone == ZoneLake)
                    h = 0.035f;

                terrain[i] = (byte)t;
                heights[i] = Mathf.Clamp01(h);
                zones[i] = (byte)zone;
            }

            // Реки: северный приток, южный сток, ручей Берестянка.
            data.Rivers.Add(River(g, "Северный приток", 0.8f, 1.2f, (55f, 0f), (55.5f, 6f), (56f, 13f), (55.5f, 20f)));
            data.Rivers.Add(River(g, "Южный сток", 1.4f, 1.9f, (44.5f, 77f), (43f, 83f), (42f, 88f), (42.5f, 94f), (43f, 100f)));
            data.Rivers.Add(River(g, "Берестянка", 0.6f, 1f, (4f, 58f), (8f, 72f), (10f, 82f), (16f, 92f), (28f, 96f), (41.8f, 97f)));

            // Уступ под вторым огнём: плато (сторожка 15) — восточнее линии.
            data.Ledges.Add(new AuthoredLedge
            {
                Points = Points(g, (72.5f, 19.5f), (74f, 24f), (74.5f, 28f)),
                UpperLeft = true,
                Height = 1.2f,
                PassAtEnds = true
            });
            // Брод через южный сток ниже моста.
            data.Fords.Add(P(g, 42.7f, 94.5f));

            // Старт — стоянка у пристани, рядом отдельная деревня 01.
            WorldMapHexCell start = g.CellAtPercent(16f, 88f);
            data.StartColumn = start.Column;
            data.StartRow = start.Row;

            Village(data, g, "Берестовый Усть", 14f, 86f, 1, VillageProfile);
            Village(data, g, "Жерново", 27f, 70f, 1, VillageProfile);
            Village(data, g, "Головань", 30f, 18f, 2, VillageProfile);
            Village(data, g, "Солёные Дворы", 82f, 38f, 2, TradeProfile);
            Village(data, g, "Льняное", 72f, 82f, 2, VillageProfile);

            // Дороги. Западный берег 01–02–03–09–06, восточный 06–04–13–05–10–17–01,
            // ответвление 04–18 к соляному тракту. Участки вдоль озера не строят
            // мостов через озеро (AvoidWater); мосты — только 09 и 10.
            Road(data, g, false, true, (14f, 86f), (27f, 70f));
            Road(data, g, false, true, (27f, 70f), (24.5f, 52f), (25f, 36f), (30f, 18f));
            Road(data, g, false, false, (30f, 18f), (43f, 15.5f), (56f, 13f), (63f, 22f));
            Road(data, g, false, true, (63f, 22f), (72f, 30f), (82f, 38f));
            Road(data, g, false, true, (82f, 38f), (87f, 52f), (80f, 66f), (72f, 82f));
            Road(data, g, false, false, (72f, 82f), (56f, 86f), (42f, 88f), (30f, 88f), (14f, 86f));
            Road(data, g, false, true, (82f, 38f), (94f, 23f), (99.6f, 17f));

            // Тропы.
            Road(data, g, true, true, (14f, 86f), (17f, 78f), (27f, 70f));
            Road(data, g, true, true, (27f, 70f), (27f, 50f), (22f, 34f), (30f, 18f));
            Road(data, g, true, true, (27f, 50f), (29f, 34f), (30f, 18f));
            Road(data, g, true, true, (72f, 82f), (62f, 77f), (68f, 60f), (87f, 52f));
            Road(data, g, true, true, (82f, 38f), (77f, 23f), (74.5f, 18f), (63f, 22f));
            // От устья в скале к дороге у мыса — сухой участок по уступу.
            Road(data, g, true, true, (72f, 32f), (70.5f, 29.5f));

            // Опорные места листа 01 (кроме поселений).
            Place(data, g, "06", 63f, 21.5f, "Городище на мысу",
                "Старый вал на мысу. С озёрной стороны брёвна закопчены, дверь забита, у стены — гнездо от стойки.",
                kind: "lake2.cape");
            Place(data, g, "07", 17f, 78f, "Рыбьи сушила",
                "Жерди с вялящейся рыбой на краю бора. Чья-то сеть сушится не на своём месте.",
                kind: "lake2.drying", hours: 0.5);
            Place(data, g, "08", 27f, 50f, "Сухой грот",
                "Щель в скальном лбу над тропой, сухая и закопчённая. Кто-то здесь ночевал.",
                kind: "lake2.grotto", hidden: true, visual: CaveVisual);
            Place(data, g, "09", 57.5f, 14.5f, "Верхний мост",
                "Мост через северный приток. Утром тут проходит воз, к вечеру меняется дозор.",
                kind: "lake2.upper_bridge", hours: 0.3);
            Place(data, g, "11", 68f, 60f, "Запасной фонарь",
                "Фонарь с двумя фитилями в сарайчике у тропы. Заслонка прорезная, железная.",
                kind: "lake2.lantern", hours: 0.5);
            Place(data, g, "12", 22f, 34f, "Волчья ложбина",
                "Сырая ложбина в бору. Пахнет рыбой и зверем; тропа уходит за лежбище.",
                kind: "lake2.wolf_hollow", threat: "Волчья стая");
            Place(data, g, "13", 87f, 52f, "Дозорный столб",
                "Столб с лестницей и навесом над льняным полем. На дощечке — зарубки смен.",
                kind: "lake2.watch_post", hours: 0.5);
            Place(data, g, "14", 61.5f, 76.5f, "Камышовый причал",
                "Тумба в камышах, на ней парные зарубки. Железное кольцо завёрнуто в тряпку.",
                kind: "lake2.reed_pier", hidden: true, hours: 0.5);
            Place(data, g, "15", 77f, 23f, "Второй огонь",
                "Деревянная сторожка на скальном выступе над водой, под ней — старое каменное основание.",
                kind: "lake2.second_fire", hours: 1.5);
            Place(data, g, "16", 72f, 32f, "Устье в скале",
                "Сухая площадка у скалы. В камне — узкая щель, заваленная изнутри.",
                kind: "lake2.rock_mouth", hidden: true, hours: 0.3, visual: CaveVisual);
            Place(data, g, "17", 30f, 87f, "Первый рейс",
                "Пустая причальная площадка у дороги к нижнему мосту.",
                kind: "lake2.first_run", hours: 0.2);
            Place(data, g, "18", 94f, 23f, "Граница соляного тракта",
                "Пограничный пост у тракта. Здесь считают лодки и берут знак сборщика.",
                kind: "lake2.salt_border", hours: 0.3);

            // Собеседники у деревень — малые места рядом с пропсом поселения
            // (у деревни нет своих диалоговых точек: профиль общий).
            Place(data, g, "01", 16.8f, 85.3f, "Пристань Берестового Устья",
                "Мостки над ручьём и перевёрнутая лодка. Женщина конопатит её, хотя плыть некуда.",
                kind: "lake2.pier", hours: 0.3);
            Place(data, g, "02", 25f, 72.5f, "Угольные ямы Жернова",
                "Дымные ямы у околицы. Старик-углежог смотрит на озеро.",
                kind: "lake2.coal", hours: 0.3);
            Place(data, g, "03", 27.5f, 16.5f, "Двор зверолова",
                "Шкурки на распорках, бочки с дёгтем, верёвки на каждом гвозде.",
                kind: "lake2.trapper", hours: 0.3);
            Place(data, g, "04", 84.5f, 40.5f, "Соляной амбар",
                "Мешки соли под навесом и приказчик Ратша, недовольный всеми.",
                kind: "lake2.salt", hours: 0.3);
            Place(data, g, "05", 69.5f, 84.5f, "Сушило Льняного",
                "Вешала со льном до самой воды.",
                kind: "lake2.linen", hours: 0.3);

            // Якоря историй — для каждой точки листа (поселения тоже): по ним
            // сюжет следует за автором, когда тот двигает места.
            Anchor(data, g, "01", "Пристань Берестового Устья", 14f, 86f);
            Anchor(data, g, "02", "Жерново: свидетель огня", 27f, 70f);
            Anchor(data, g, "03", "Головань: зверолов", 30f, 18f);
            Anchor(data, g, "04", "Солёные Дворы: Ратша", 82f, 38f);
            Anchor(data, g, "05", "Льняное: хозяйка сушила", 72f, 82f);
            Anchor(data, g, "06", "Городище на мысу", 63f, 21.5f);
            Anchor(data, g, "07", "Рыбьи сушила", 17f, 78f);
            Anchor(data, g, "08", "Сухой грот", 27f, 50f);
            Anchor(data, g, "09", "Верхний мост", 57.5f, 14.5f);
            Anchor(data, g, "10", "Нижний мост", 42f, 88f);
            Anchor(data, g, "11", "Запасной фонарь", 68f, 60f);
            Anchor(data, g, "12", "Волчья ложбина", 22f, 34f);
            Anchor(data, g, "13", "Дозорный столб", 87f, 52f);
            Anchor(data, g, "14", "Камышовый причал", 61.5f, 76.5f);
            Anchor(data, g, "15", "Второй огонь", 77f, 23f);
            Anchor(data, g, "16", "Устье в скале", 72f, 32f);
            Anchor(data, g, "17", "Первый рейс", 30f, 87f);
            Anchor(data, g, "18", "Граница соляного тракта", 94f, 23f);

            // Стая из ложбины — только локальная угроза места 12 (бриф §5: штатной
            // связи группы мира и схватки места нет).

            // Побочные места вне сюжетного пути: все виды «Исследования места»
            // и места Базы карты — в бору, на гряде, у полей, в стоке.
            Side(data, g, 44f, 9f, location: "mine");
            Side(data, g, 9f, 47f, location: "knocking_cave");
            // Порядок пещер важен: карточки обычных пещер привязаны к их
            // техническим номерам (gen-cave-1 — водная пещера со вторым выходом
            // на 7 клеток восточнее, под ручьём; gen-cave-3 — третья пещера).
            Side(data, g, 2.5f, 62f, "Пещера у ручья", "place.cave");
            Side(data, g, 68f, 9f, "Пещера под грядой", "place.cave");
            Side(data, g, 6f, 30f, "Сырая пещера", "place.cave", hidden: true);
            Side(data, g, 14f, 18f, "Забытая крипта", "place.underground.crypt", hidden: true);
            Side(data, g, 5f, 71f, "Нора под корнями", "place.burrow");
            Side(data, g, 19f, 58f, "Лесные промыслы", "place.bivouac");
            Side(data, g, 91f, 45f, "Стоянка возчиков", "place.bivouac");
            Side(data, g, 86f, 88f, "Развалины у межи", "place.ruins");
            Side(data, g, 93f, 64f, "Пустой хутор", "place.yard");
            Side(data, g, 80.5f, 66f, "Глухой поворот тракта", "place.combat.road");
            Side(data, g, 45f, 95f, "Брод у стока", "place.combat.ford");
            Side(data, g, 32f, 93f, "Топкая гать", "place.combat.swamp");
            Side(data, g, 6f, 8f, "Пустое село", "place.combat.empty_village");
            Side(data, g, 89f, 77f, "Дальняя пашня", "place.combat.fields");
            Side(data, g, 23f, 13f, "Дегтярные ямы", "place.combat.crafts");
            Side(data, g, 92f, 8f, "Старая вышка", "place.combat.tower", hidden: true);

            data.Commit();
            FixPlacesOnLand(data);
            data.Commit();
            // Тропы к местам, к которым не ведёт дорога или тропа (кнопка
            // «Тропы к местам» редактора).
            AuthoredWorldMapPlaces.TrailsToPlaces(data);
            data.Commit();
            return data;
        }

        // --- Формы местности (проценты листа) ---

        private static readonly Vector2[] LakeShape =
        {
            new Vector2(36f, 21f), new Vector2(45f, 18f), new Vector2(55f, 18.5f), new Vector2(60f, 23f),
            new Vector2(64f, 27f), new Vector2(69f, 30f), new Vector2(72f, 36f), new Vector2(71f, 43f),
            new Vector2(66f, 48f), new Vector2(62f, 52f), new Vector2(60f, 60f), new Vector2(60f, 67f),
            new Vector2(60.5f, 74f), new Vector2(56f, 77f), new Vector2(50f, 79f), new Vector2(44f, 79f),
            new Vector2(39f, 76f), new Vector2(34f, 70f), new Vector2(30.5f, 60f), new Vector2(29.5f, 48f),
            new Vector2(31f, 36f), new Vector2(33f, 27f)
        };

        private static readonly Vector2[] RidgeShape =
        {
            new Vector2(33f, 12f), new Vector2(44f, 5f), new Vector2(55f, 0f), new Vector2(71f, 1f),
            new Vector2(79f, 13f), new Vector2(76f, 17f), new Vector2(66f, 14.5f), new Vector2(57f, 11.5f),
            new Vector2(46f, 13.5f)
        };

        private static bool InLake(float x, float y) => Inside(LakeShape, x, y);

        private static bool InRidge(float x, float y) => Inside(RidgeShape, x, y);

        private static bool InForest(float x, float y)
        {
            if (y > 83f)
                return false;
            float edge = 24.5f + 2.5f * Mathf.Sin(y * 0.35f) + 1.5f * Mathf.Sin(y * 0.13f + 1f);
            if (y < 14f)
                edge = Mathf.Lerp(30f, edge, y / 14f);
            return x < edge;
        }

        private static bool Inside(Vector2[] poly, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        // Гладкий шум 0..1 без зависимостей (детерминированный).
        private static float Noise(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float xf = x - xi, yf = y - yi;
            float u = xf * xf * (3f - 2f * xf), v = yf * yf * (3f - 2f * yf);
            float a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + 1442695040);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
            }
        }

        // --- Помощники ---

        private static AuthoredPoint P(WorldMapHexGrid g, float x, float y) =>
            new AuthoredPoint(g.PercentToPixelX(x), g.PercentToPixelY(y));

        private static List<AuthoredPoint> Points(WorldMapHexGrid g, params (float X, float Y)[] points)
        {
            List<AuthoredPoint> list = new List<AuthoredPoint>();
            foreach ((float x, float y) in points)
                list.Add(P(g, x, y));
            return list;
        }

        private static AuthoredRiver River(WorldMapHexGrid g, string name, float startWidth, float endWidth, params (float X, float Y)[] points) =>
            new AuthoredRiver { Name = name, StartWidth = startWidth, EndWidth = endWidth, Points = Points(g, points) };

        private static void Road(AuthoredWorldMapData data, WorldMapHexGrid g, bool trail, bool avoidWater, params (float X, float Y)[] points) =>
            data.Roads.Add(new AuthoredRoad
            {
                Points = Points(g, points),
                Trail = trail,
                AvoidWater = avoidWater,
                Straightness = trail ? 0.25f : 0.4f
            });

        private static void Village(AuthoredWorldMapData data, WorldMapHexGrid g, string name, float x, float y, int size, string profile)
        {
            WorldMapHexCell cell = g.CellAtPercent(x, y);
            data.Villages.Add(new AuthoredVillage
            {
                Name = name,
                Column = cell.Column,
                Row = cell.Row,
                Size = size,
                ProfileId = profile,
                Family = GeneratedMapSite.FamilyAlongRoad
            });
        }

        private static void Place(AuthoredWorldMapData data, WorldMapHexGrid g, string sheet, float x, float y, string name,
            string description, string kind = "", bool hidden = false, double hours = 1.0, string threat = "", string visual = "")
        {
            data.Places.Add(new AuthoredPlace
            {
                At = P(g, x, y),
                Name = name,
                Description = description,
                ExplorationKindId = kind,
                Hidden = hidden,
                ExplorationHours = hours,
                Threat = threat,
                Visual = visual
            });
        }

        private static void Side(AuthoredWorldMapData data, WorldMapHexGrid g, float x, float y,
            string name = "", string kind = "", bool hidden = false, string location = "")
        {
            data.Places.Add(new AuthoredPlace
            {
                At = P(g, x, y),
                Name = name,
                LocationId = location,
                ExplorationKindId = kind,
                Hidden = hidden,
                ExplorationHours = 1.0
            });
        }

        private static void Anchor(AuthoredWorldMapData data, WorldMapHexGrid g, string sheet, string name, float x, float y) =>
            data.Anchors.Add(new AuthoredAnchor
            {
                Id = Prefix + sheet,
                Name = name,
                Note = "Озеро двух огней, точка листа " + sheet,
                At = P(g, x, y),
                RadiusHexes = 1f
            });

        // Место, деревня или якорь, попавшие на воду/скалу/горы, сдвигаются на
        // ближайшую проходимую клетку суши (бриф §4: «при переносе места на
        // сушу сверить CellCenter»).
        private static void FixPlacesOnLand(AuthoredWorldMapData data)
        {
            WorldMapHexGrid g = data.Grid;
            AuthoredWorldMapLayout layout = AuthoredWorldMapLayout.Compute(data);
            WorldMapMovementRules rules = WorldMapMovementRules.Current;
            bool Ok(int i) => rules.IsTraversable((WorldMapGameplayTerrainType)layout.Terrain[i])
                              && layout.Terrain[i] != (byte)WorldMapGameplayTerrainType.Water;

            int Nearest(int from)
            {
                if (Ok(from))
                    return from;
                bool[] seen = new bool[g.CellCount];
                Queue<int> q = new Queue<int>();
                q.Enqueue(from);
                seen[from] = true;
                while (q.Count > 0)
                {
                    int c = q.Dequeue();
                    if (Ok(c))
                        return c;
                    WorldMapHexCell cell = g.CellAt(c);
                    for (int d = 0; d < 6; d++)
                    {
                        WorldMapHexCell n = cell.Neighbor(d);
                        if (!g.IsInside(n))
                            continue;
                        int ni = g.IndexOf(n);
                        if (seen[ni])
                            continue;
                        seen[ni] = true;
                        q.Enqueue(ni);
                    }
                }
                return from;
            }

            void Move(AuthoredPoint at)
            {
                int index = g.IndexOf(g.CellAtPixel(at.X, at.Y));
                int fixedIndex = Nearest(index);
                if (fixedIndex == index)
                    return;
                g.CellCenter(g.CellAt(fixedIndex), out double x, out double y);
                at.X = (float)x;
                at.Y = (float)y;
            }

            foreach (AuthoredPlace place in data.Places)
                Move(place.At);
            foreach (AuthoredAnchor anchor in data.Anchors)
                Move(anchor.At);
            foreach (AuthoredVillage village in data.Villages)
            {
                WorldMapHexCell cell = new WorldMapHexCell(village.Column, village.Row);
                WorldMapHexCell fixedCell = g.CellAt(Nearest(g.IndexOf(cell)));
                village.Column = fixedCell.Column;
                village.Row = fixedCell.Row;
            }
            WorldMapHexCell start = g.CellAt(Nearest(g.IndexOf(new WorldMapHexCell(data.StartColumn, data.StartRow))));
            data.StartColumn = start.Column;
            data.StartRow = start.Row;
        }
    }
}
