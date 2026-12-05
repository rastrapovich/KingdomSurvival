using System.Collections.Generic;

namespace KingdomSurvival.FreePlay
{
    // Общие виды мест (правки пользователя 30.11.2026): не конкретные места,
    // а образцы с общими настройками — Шахта, Пещера, Нора, Стоянка, Лагерь,
    // Руины, Брошенный двор. У каждого — свой пул встреч, набор картинок фона
    // и пул названий: конкретное место получает случайное название из пула.
    // Шахта и Стоянка — прежние виды (FreePlayMineExploration,
    // FreePlayCampExploration; их ID сохранены ради сохранений). Названия и
    // числа — [РАБОЧЕЕ], не факты мира.
    public static class FreePlayPlaceKinds
    {
        public static readonly List<string> MineNames = new List<string>
        {
            "Старая шахта", "Заброшенная выработка", "Сухая штольня", "Медная яма", "Брошенная копь", "Рудник у сланцевой гряды"
        };

        public static readonly List<string> CampNames = new List<string>
        {
            "Брошенная стоянка", "Ночлег у дороги", "Стоянка обоза", "Охотничья стоянка", "Кострище у брода"
        };

        private static ExplorationSchemeDefinition Kind(string id, string name, List<string> pools, string pictures, List<string> names,
            string artKind = "", params string[] mapKinds)
        {
            return new ExplorationSchemeDefinition
            {
                MapKinds = new List<string>(mapKinds),
                MapArtKind = artKind,
                Id = id,
                DisplayName = name,
                ModeId = FreePlayContent.ModeId,
                ImageAspect = 1.5f,
                EntryTitle = "Вход",
                EntryDescription = "Отряд остановился у края. Что-то видно сразу, остальное откроется, когда осмотритесь.",
                DefaultActionMinutes = 15,
                EmptyResultText = "Вы ничего не нашли.",
                SharedPoolIds = pools,
                PicturePoolIds = new List<string> { pictures },
                PoolPointsMin = 6,
                PoolPointsMax = 8,
                NamePool = names
            };
        }

        public static List<ExplorationSchemeDefinition> CreateKinds()
        {
            List<ExplorationSchemeDefinition> kinds = CreateKindList();
            // 01.12.2026: поле боя схваток вида (генерируемая арена); лагерь и
            // двор — обычная арена по местности.
            foreach (ExplorationSchemeDefinition kind in kinds)
            {
                kind.ArenaTheme = kind.Id == "place.cave" ? PlaceArena.Cave
                    : kind.Id == "place.burrow" ? PlaceArena.Lair
                    : kind.Id == "place.ruins" ? PlaceArena.AnyRuins
                    : string.Empty;
                if (kind.Id == "place.cave")
                {
                    kind.PoolExtraSlots = 18;
                    kind.SecondaryExitColumns = 7;
                    kind.BackgroundResource = "BattlefieldDatabase/ExplorationLocations/cave";
                }
                else if (kind.Id == "place.bivouac")
                    kind.PoolExtraSlots = 10;
                else if (kind.Id == "place.yard")
                {
                    kind.BackgroundResource = "BattlefieldDatabase/ExplorationLocations/yard";
                    kind.PicturePoolIds.Clear();
                }
            }
            return kinds;
        }

        private static List<ExplorationSchemeDefinition> CreateKindList()
        {
            return new List<ExplorationSchemeDefinition>
            {
                Kind("place.cave", "Пещера", new List<string> { ExplorationPools.Cave }, ExplorationPools.Cave,
                    new List<string> { "Пещера у ручья", "Сырая пещера", "Каменный провал", "Волчья пещера", "Грот под обрывом" }, "cave", "cave"),
                Kind("place.burrow", "Нора", new List<string> { ExplorationPools.Burrow, ExplorationPools.Cave }, "pics.burrow",
                    new List<string> { "Барсучья нора", "Глубокая нора", "Лисья нора под корнями", "Логово в овраге" }, "lair", "lair"),
                Kind("place.bivouac", "Лагерь", new List<string> { ExplorationPools.Bivouac, ExplorationPools.Camp }, "pics.bivouac",
                    new List<string> { "Брошенный лагерь", "Лагерь углежогов", "Стан лесорубов", "Покинутый табор" }, "place-bivouac"),
                Kind("place.ruins", "Руины", new List<string> { ExplorationPools.Ruins }, ExplorationPools.Ruins,
                    new List<string> { "Развалины сторожки", "Обгорелые срубы", "Старое городище", "Развалины водяной мельницы" }, "ruins", "ruins", "hillfort"),
                Kind("place.yard", "Брошенный двор", new List<string> { ExplorationPools.Yard }, "pics.yard",
                    new List<string> { "Брошенный двор", "Пустой хутор", "Двор у старой дороги", "Заколоченная изба" }, "abandoned-yard", "abandoned-yard", "abandoned-village")
            };
        }
    }
}
