using System.Collections.Generic;

namespace KingdomSurvival.FreePlay
{
    // Бриф 30.11.2026: Старая шахта — первый перенос на текстовое
    // исследование. Четыре прежних взаимодействия (отвалы, крепь, признаки и
    // логово, сухой забой) идут через те же сцены Базы диалогов и флаги
    // истории «Сухая шахта» (FreePlayMineStory); бой — прежнее столкновение
    // mine.lair на поле old_mine_01 (FreePlayMineLocal). ID состояния
    // совпадает с локальной картой — прежние DoneInteractionIds и
    // ResolvedEncounterIds читаются как есть. Тексты и цены — [РАБОЧЕЕ];
    // кто вырыл шахту — [ОТКРЫТО].
    //
    // Точки стоят на деталях рисунка «Старая шахта на сланцевом склоне»
    // (1536×1024): вход — тропа под устьем, отвалы — груда битого камня,
    // крепь — левая стойка рамы, штольня — тёмное устье, забой — выше него.
    public static class FreePlayMineExploration
    {
        public const string SchemeId = FreePlayMineLocal.LocalLocationId;
        public const string BackgroundResource = "ExplorationArt/old_mine";

        public const string EntryStageId = "mine.entry";
        public const string DumpsStageId = "mine.dumps";
        public const string MarkStageId = "mine.mark";
        public const string ShaftStageId = "mine.shaft";
        public const string FaceStageId = "mine.face";

        public const string DumpsActionId = "mine.dumps.search";
        public const string MarkActionId = "mine.mark.inspect";
        public const string ListenActionId = "mine.shaft.listen";
        public const string EnterShaftActionId = "mine.shaft.enter";
        public const string FaceActionId = "mine.face.inspect";

        public const string DumpsSituationId = "mine.dumps.search";
        public const string MarkSituationId = "mine.mark.inspect";
        public const string SignsSituationId = "mine.signs.listen";
        public const string FaceSituationId = "mine.face.inspect";

        public const int ActionMinutes = 15;

        private static NarrativeConditionGroup Flag(string flag, bool negate = false) => new NarrativeConditionGroup
        {
            Conditions = new List<NarrativeCondition>
            {
                new NarrativeCondition { Type = NarrativeConditionType.FlagSet, StringParam = flag, Negate = negate }
            }
        };

        private static List<ExplorationTextVariant> IronTexts() => new List<ExplorationTextVariant>
        {
            new ExplorationTextVariant
            {
                When = Flag(FreePlayMineStory.Flags.IronDumps),
                Text = "Под ржавчиной нашлась добрая полоса железа на три-четыре поковки. Находка записана в Хронику."
            },
            new ExplorationTextVariant
            {
                Text = "Железо в отвалах рассыпалось рыжей чешуёй — годного не нашлось."
            }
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

        public static ExplorationSchemeDefinition CreateScheme()
        {
            ExplorationSchemeDefinition scheme = new ExplorationSchemeDefinition
            {
                Id = SchemeId,
                DisplayName = "Старая шахта",
                ModeId = FreePlayContent.ModeId,
                WorldLocationId = FreePlayMineStory.LocationId,
                LocalLocationId = FreePlayMineLocal.LocalLocationId,
                BackgroundResource = BackgroundResource,
                ImageAspect = 1.5f,
                PlaceholderArt = false,
                EntryStageId = EntryStageId,
                DefaultActionMinutes = ActionMinutes,
                EmptyResultText = "Вы ничего не нашли."
            };

            scheme.Stages.Add(new ExplorationStageDefinition
            {
                Id = EntryStageId,
                Title = "Вход в шахту",
                ShortName = "Вход",
                X = 0.27f,
                Y = 0.92f,
                CountsForProgress = false,
                Description = "Устье старой шахты в сланцевом склоне: дощатая рама над входом, у входа — битый камень и заросшие отвалы. " +
                              "Штольни сухие, как и говорили. Отсюда три дела: отвалы, старая крепь и проход в дальнюю штольню."
            });

            ExplorationStageDefinition dumps = new ExplorationStageDefinition
            {
                Id = DumpsStageId,
                Title = "Отвалы",
                X = 0.41f,
                Y = 0.73f,
                LinkedFrom = new List<string> { EntryStageId },
                Description = "Заросшие иван-чаем отвалы, из них торчит старое железо: где скоба, где обух.",
                LimitText = "Перебрать можно один раз — что рассыплется, то рассыплется.",
                CompletedWhen = Flag(FreePlayMineStory.Flags.Entered),
                CompletedTexts = IronTexts()
            };
            dumps.Actions.Add(new ExplorationActionDefinition
            {
                Id = DumpsActionId,
                Label = "Перебрать отвалы",
                SituationId = DumpsSituationId,
                LegacyInteractionId = FreePlayMineLocal.DumpsObjectId
            });
            scheme.Stages.Add(dumps);

            ExplorationStageDefinition mark = new ExplorationStageDefinition
            {
                Id = MarkStageId,
                Title = "Старая крепь",
                ShortName = "Крепь",
                X = 0.145f,
                Y = 0.6f,
                LinkedFrom = new List<string> { EntryStageId },
                Description = "Кованые скобы в старой крепи у входа. На каждой что-то выбито.",
                LimitText = "Клеймо читает знающий глаз: спутник, разбирающийся в метках, или одна своя попытка Расследования.",
                CompletedWhen = Flag(FreePlayMineStory.Flags.Mark),
                CompletedTexts = MarkTexts()
            };
            mark.Actions.Add(new ExplorationActionDefinition
            {
                Id = MarkActionId,
                Label = "Осмотреть скобы",
                SituationId = MarkSituationId,
                // Пока клеймо не прочитано, к скобам можно вернуться; вклад —
                // за первый состоявшийся осмотр.
                RepeatUntilFlag = FreePlayMineStory.Flags.Mark
            });
            scheme.Stages.Add(mark);

            ExplorationStageDefinition shaft = new ExplorationStageDefinition
            {
                Id = ShaftStageId,
                Title = "Дальняя штольня",
                ShortName = "Штольня",
                X = 0.235f,
                Y = 0.665f,
                LinkedFrom = new List<string> { EntryStageId },
                Description = "Проход в глубину. Свод держится, пол сухой.",
                RiskText = "Из темноты тянет теплом, как из хлева.",
                LimitText = "Сюда можно и не ходить: отвалы и крепь от штольни не зависят.",
                CompletedWhen = Flag(FreePlayMineStory.Flags.LairCleared),
                CompletedTexts = new List<ExplorationTextVariant>
                {
                    new ExplorationTextVariant { Text = "Дальняя штольня очищена от зверей." }
                }
            };
            shaft.Actions.Add(new ExplorationActionDefinition
            {
                Id = ListenActionId,
                Label = "Прислушаться",
                SituationId = SignsSituationId,
                CompletesStage = false,
                LegacyInteractionId = FreePlayMineLocal.SignsObjectId,
                AvailableWhen = Flag(FreePlayMineStory.Flags.LairCleared, true)
            });
            shaft.Actions.Add(new ExplorationActionDefinition
            {
                Id = EnterShaftActionId,
                Label = "Войти в штольню",
                Kind = ExplorationActionKind.Battle,
                EncounterId = FreePlayMineLocal.LairEncounterId,
                Minutes = ActionMinutes,
                ConfirmText = "Риск: в штольне звери, и, похоже, не один. Бой начнётся сразу за проходом. " +
                              "Отойти можно: звери вернутся в логово, но раны у них останутся.",
                VictoryText = "Дальняя штольня очищена от зверей. В глубине — сухой забой.",
                RetreatText = "Отряд отошёл к выходу. Звери остались в дальней штольне — туда можно вернуться."
            });
            scheme.Stages.Add(shaft);

            ExplorationStageDefinition face = new ExplorationStageDefinition
            {
                Id = FaceStageId,
                Title = "Сухой забой",
                ShortName = "Забой",
                X = 0.25f,
                Y = 0.3f,
                LinkedFrom = new List<string> { ShaftStageId },
                HiddenAtStart = true,
                RevealWhen = Flag(FreePlayMineStory.Flags.LairCleared),
                Description = "За логовом штольня сухая и тихая. В глубине — забой."
            };
            face.Actions.Add(new ExplorationActionDefinition
            {
                Id = FaceActionId,
                Label = "Осмотреть забой",
                SituationId = FaceSituationId,
                LegacyInteractionId = FreePlayMineLocal.FaceObjectId
            });
            scheme.Stages.Add(face);
            return scheme;
        }

        public static List<ExplorationSituationDefinition> CreateSituations()
        {
            return new List<ExplorationSituationDefinition>
            {
                new ExplorationSituationDefinition
                {
                    Id = DumpsSituationId,
                    Title = "Отвалы: старое железо",
                    LocationId = SchemeId,
                    StageId = DumpsStageId,
                    Teaser = "Старое железо в отвалах",
                    DialogueId = FreePlayMineLocal.DumpsDialogueId,
                    ResultVariants = IronTexts(),
                    AuthorNote = "Прежняя сцена: Наблюдательность 13, тот же CheckId. Железо и Хроника — флагом freeplay.mine.iron_dumps."
                },
                new ExplorationSituationDefinition
                {
                    Id = MarkSituationId,
                    Title = "Крепь: клеймо на скобах",
                    LocationId = SchemeId,
                    StageId = MarkStageId,
                    Teaser = "Клеймо на скобах",
                    DialogueId = FreePlayMineLocal.MarkDialogueId,
                    ResultVariants = MarkTexts(),
                    AuthorNote = "Остафий читает при присутствии; своя попытка Расследования одна (условие сцены)."
                },
                new ExplorationSituationDefinition
                {
                    Id = SignsSituationId,
                    Title = "Штольня: признаки зверей",
                    LocationId = SchemeId,
                    StageId = ShaftStageId,
                    Teaser = "Признаки опасности",
                    DialogueId = FreePlayMineLocal.SignsDialogueId,
                    ResultText = "У прохода свежие следы, крупные, в две цепочки. Из глубины тянет теплом и зверем.",
                    AuthorNote = "Подсказка о зверях перед развилкой (OLD_DND_CLASSICS_ADAPTATION.md §12). Вклада не даёт."
                },
                new ExplorationSituationDefinition
                {
                    Id = FaceSituationId,
                    Title = "Сухой забой",
                    LocationId = SchemeId,
                    StageId = FaceStageId,
                    Teaser = "Забой за логовом",
                    ResultVariants = new List<ExplorationTextVariant>
                    {
                        new ExplorationTextVariant
                        {
                            When = Flag(FreePlayMineStory.Flags.LairCleared),
                            Text = "Сухой забой и железо, сложенное аккуратно, будто его оставили до завтра. Находка уже в Хронике — «Логово в штольне»."
                        }
                    },
                    ResultText = "Сухой забой. Пусто.",
                    AuthorNote = "Железо и запись Хроники дала победа (FreePlayMineStory.BattleApplied); здесь только осмотр."
                }
            };
        }
    }
}
