using System.Collections.Generic;

namespace KingdomSurvival.FreePlay
{
    // Вид места «Старая шахта» (правки пользователя 30.11.2026): не конкретная
    // локация, а образец для похожих мест. Своих веток и точек у вида нет —
    // каждая партия набирает точки из общего пула «Шахты и выработки» и
    // раскладывает их случайно. Сюда же перенесены четыре прежних дела шахты
    // свободной игры (отвалы, крепь, следы и логово, сухой забой): это строки
    // пула, обязательные только у места карты «mine» — прежние сцены Базы
    // диалогов, флаги истории «Сухая шахта», бой mine.lair на поле
    // old_mine_01 и записи прежних партий. Тексты — [РАБОЧЕЕ]; кто вырыл
    // шахту — [ОТКРЫТО].
    public static class FreePlayMineExploration
    {
        public const string SchemeId = "local.old_mine";
        public const string BackgroundResource = "ExplorationArt/old_mine";
        public const string StoryPlaceId = FreePlayMineStory.LocationId;

        public const string DumpsRowId = "mine.dumps.search";
        public const string MarkRowId = "mine.mark.inspect";
        public const string SignsRowId = "mine.signs.listen";
        public const string LairRowId = "mine.lair";
        public const string FaceRowId = "mine.face.inspect";

        public const int ActionMinutes = 15;
        // Точек на схеме (без входа): 16–20 по просьбе пользователя.
        public const int PointsMin = 16;
        public const int PointsMax = 20;

        private static NarrativeConditionGroup Flag(string flag, bool negate = false) => new NarrativeConditionGroup
        {
            Conditions = new List<NarrativeCondition>
            {
                new NarrativeCondition { Type = NarrativeConditionType.FlagSet, StringParam = flag, Negate = negate }
            }
        };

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
                WorldLocationIds = new List<string> { StoryPlaceId },
                LocalLocationId = FreePlayMineLocal.LocalLocationId,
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

        private static List<ExplorationTextVariant> IronTexts() => new List<ExplorationTextVariant>
        {
            new ExplorationTextVariant
            {
                When = Flag(FreePlayMineStory.Flags.IronDumps),
                Text = "Под ржавчиной нашлась добрая полоса железа на три-четыре поковки. Находка записана в Хронику."
            },
            new ExplorationTextVariant { Text = "Железо в отвалах рассыпалось рыжей чешуёй — годного не нашлось." }
        };

        private static List<ExplorationTextVariant> MarkTexts() => new List<ExplorationTextVariant>
        {
            new ExplorationTextVariant
            {
                When = Flag(FreePlayMineStory.Flags.Mark),
                Text = "На скобах одно клеймо: два угла, вписанные один в другой. Кто-то метил своё железо, чтобы его узнавали."
            },
            new ExplorationTextVariant
            {
                Text = "Клеймо — два угла, вписанные один в другой. Без знающего глаза это просто царапины; вернуться можно с подходящей подготовкой."
            }
        };

        // Прежние дела шахты свободной игры — строки общего пула шахт,
        // обязательные у места карты «mine».
        public static List<ExplorationSituationDefinition> CreateSituations()
        {
            List<string> place = new List<string> { StoryPlaceId };
            return new List<ExplorationSituationDefinition>
            {
                new ExplorationSituationDefinition
                {
                    Id = DumpsRowId, Title = "Отвалы", LocationId = ExplorationPools.Mine, Required = true, PlaceIds = new List<string>(place),
                    Description = "Заросшие иван-чаем отвалы, из них торчит старое железо: где скоба, где обух.",
                    ActionLabel = "Перебрать отвалы",
                    DialogueId = FreePlayMineLocal.DumpsDialogueId,
                    ResultVariants = IronTexts(),
                    CompletedWhen = Flag(FreePlayMineStory.Flags.Entered),
                    LegacyInteractionId = FreePlayMineLocal.DumpsObjectId,
                    AuthorNote = "Прежняя сцена: Наблюдательность 13. Железо и Хроника — флагом freeplay.mine.iron_dumps."
                },
                new ExplorationSituationDefinition
                {
                    Id = MarkRowId, Title = "Старая крепь", LocationId = ExplorationPools.Mine, Required = true, PlaceIds = new List<string>(place),
                    Description = "Кованые скобы в старой крепи. На каждой что-то выбито.",
                    ActionLabel = "Осмотреть скобы",
                    DialogueId = FreePlayMineLocal.MarkDialogueId,
                    ResultVariants = MarkTexts(),
                    RepeatUntilFlag = FreePlayMineStory.Flags.Mark,
                    CompletedWhen = Flag(FreePlayMineStory.Flags.Mark),
                    AuthorNote = "Клеймо читает Остафий или одна своя попытка Расследования; пока не прочитано, к скобам можно вернуться."
                },
                new ExplorationSituationDefinition
                {
                    Id = SignsRowId, Title = "Следы у прохода", LocationId = ExplorationPools.Mine, Required = true, PlaceIds = new List<string>(place),
                    Description = "Проход в дальнюю штольню. Свод держится, пол сухой, а из темноты тянет теплом, как из хлева.",
                    ActionLabel = "Прислушаться",
                    DialogueId = FreePlayMineLocal.SignsDialogueId,
                    ResultText = "У прохода свежие следы, крупные, в две цепочки. Из глубины тянет теплом и зверем.",
                    LegacyInteractionId = FreePlayMineLocal.SignsObjectId,
                    AuthorNote = "Подсказка о зверях перед схваткой (OLD_DND_CLASSICS_ADAPTATION.md §12)."
                },
                new ExplorationSituationDefinition
                {
                    Id = LairRowId, Title = "Дальняя штольня", LocationId = ExplorationPools.Mine, Required = true, PlaceIds = new List<string>(place),
                    ParentId = SignsRowId, Kind = ExplorationActionKind.Battle,
                    Description = "Штольня уходит в глубину. Пахнет зверем, на полу — клочья шерсти.",
                    ActionLabel = "Войти в штольню",
                    EncounterId = FreePlayMineLocal.LairEncounterId,
                    Minutes = 0,
                    ConfirmText = "Риск: в штольне звери, и, похоже, не один. Бой начнётся сразу за проходом. " +
                                  "Отойти можно: звери вернутся в логово, но раны у них останутся.",
                    VictoryText = "Дальняя штольня очищена от зверей. В глубине — сухой забой.",
                    RetreatText = "Отряд отошёл к выходу. Звери остались в дальней штольне — туда можно вернуться.",
                    CompletedWhen = Flag(FreePlayMineStory.Flags.LairCleared),
                    AuthorNote = "Прежний бой mine.lair на поле old_mine_01; сцена логова перед боем."
                },
                new ExplorationSituationDefinition
                {
                    Id = FaceRowId, Title = "Сухой забой", LocationId = ExplorationPools.Mine, Required = true, PlaceIds = new List<string>(place),
                    ParentId = LairRowId, RevealWhen = Flag(FreePlayMineStory.Flags.LairCleared),
                    Description = "За логовом штольня сухая и тихая. В глубине — забой.",
                    ActionLabel = "Осмотреть забой",
                    ResultVariants = new List<ExplorationTextVariant>
                    {
                        new ExplorationTextVariant
                        {
                            When = Flag(FreePlayMineStory.Flags.LairCleared),
                            Text = "Сухой забой и железо, сложенное аккуратно, будто его оставили до завтра. Находка уже в Хронике — «Логово в штольне»."
                        }
                    },
                    ResultText = "Сухой забой. Пусто.",
                    LegacyInteractionId = FreePlayMineLocal.FaceObjectId,
                    AuthorNote = "Железо и запись Хроники дала победа (FreePlayMineStory.BattleApplied); здесь только осмотр."
                }
            };
        }
    }
}
