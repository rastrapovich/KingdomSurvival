using System.Collections.Generic;

namespace KingdomSurvival.FreePlay
{
    // Вид места «Шахта» (правки пользователя 30.11 и 03.12.2026): общий вид,
    // как пещера, нора, лагерь, стоянка, руины и двор. Своих веток нет —
    // партия набирает точки из пула «Шахты» (FreePlayExplorationPools) и
    // раскладывает их случайно. Прежнее конкретное место «Старая шахта» (его
    // локальная карта, история, сцены и бой на поле old_mine_01) удалено по
    // решению пользователя. ID вида сохранён: на него ссылаются база и карта.
    public static class FreePlayMineExploration
    {
        public const string SchemeId = "local.old_mine";
        public const string BackgroundResource = "ExplorationArt/old_mine";
        // Место авторской карты с этим видом (вход в «Полигоне исследования»).
        public const string MapPlaceId = "mine";

        public const int ActionMinutes = 15;
        public const int PointsMin = 16;
        public const int PointsMax = 20;

        public static ExplorationSchemeDefinition CreateScheme()
        {
            return new ExplorationSchemeDefinition
            {
                Id = SchemeId,
                DisplayName = "Шахта",
                MapKinds = new List<string> { "mine" },
                MapArtKind = "mine",
                ArenaTheme = PlaceArena.Mine,
                NamePool = new List<string>(FreePlayPlaceKinds.MineNames),
                ModeId = FreePlayContent.ModeId,
                WorldLocationIds = new List<string> { MapPlaceId },
                BackgroundResource = BackgroundResource,
                ImageAspect = 1.5f,
                EntryTitle = "Вход в шахту",
                EntryDescription = "Устье старой шахты в сланцевом склоне: дощатая рама над входом, у входа — битый камень и заросшие отвалы. " +
                                   "Вокруг немало брошенного — что-то видно сразу, остальное откроется, когда осмотритесь.",
                DefaultActionMinutes = ActionMinutes,
                EmptyResultText = "Вы ничего не нашли.",
                SharedPoolIds = new List<string> { ExplorationPools.Mine },
                PoolPointsMin = PointsMin,
                PoolPointsMax = PointsMax,
                PicturePoolIds = new List<string> { ExplorationPools.Mine }
            };
        }
    }
}
