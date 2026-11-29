using System.Collections.Generic;

namespace KingdomSurvival.FreePlay
{
    // Бриф 30.11.2026, §5: технический пример «Брошенный лагерь» — второй
    // вид схемы: пять независимых точек выше входа, доступных сразу, в любом
    // порядке, и одна скрытая, которую раскрывает находка у края стоянки.
    // Только для сцены «Полигон исследования»: на постоянной карте его нет —
    // закрепление и история требуют отдельной авторской работы. Тексты и цены
    // — рабочие значения проверки, не факты мира.
    public static class FreePlayCampExploration
    {
        public const string SchemeId = "local.abandoned_camp";
        public const string EntryStageId = "camp.entry";
        public const string FireStageId = "camp.fire";
        public const string AwningStageId = "camp.awning";
        public const string BalesStageId = "camp.bales";
        public const string TetherStageId = "camp.tether";
        public const string EdgeStageId = "camp.edge";
        public const string TrailStageId = "camp.trail";

        public const string SearchActionId = "search";
        public const string SilverSituationId = "camp.awning.silver";
        public const int SilverAmount = 2;
        public const int ActionMinutes = 15;

        private static ExplorationStageDefinition Point(string id, string title, float x, float y, string description, string situationId, string label)
        {
            ExplorationStageDefinition stage = new ExplorationStageDefinition
            {
                Id = id,
                Title = title,
                X = x,
                Y = y,
                LinkedFrom = new List<string> { EntryStageId },
                Description = description
            };
            stage.Actions.Add(new ExplorationActionDefinition { Id = SearchActionId, Label = label, SituationId = situationId });
            return stage;
        }

        public static ExplorationSchemeDefinition CreateScheme()
        {
            ExplorationSchemeDefinition scheme = new ExplorationSchemeDefinition
            {
                Id = SchemeId,
                DisplayName = "Брошенный лагерь",
                ModeId = FreePlayContent.ModeId,
                SandboxOnly = true,
                ImageAspect = 1.5f,
                PlaceholderArt = true,
                EntryStageId = EntryStageId,
                DefaultActionMinutes = ActionMinutes,
                EmptyResultText = "Вы ничего не нашли."
            };
            scheme.Stages.Add(new ExplorationStageDefinition
            {
                Id = EntryStageId,
                Title = "Край поляны",
                ShortName = "Вход",
                X = 0.5f,
                Y = 0.9f,
                CountsForProgress = false,
                Description = "Стоянку бросили недавно: зола ещё пахнет дымом, навес не снят. Людей нет. Осмотреть можно что угодно и в любом порядке."
            });
            scheme.Stages.Add(Point(FireStageId, "Кострище", 0.14f, 0.56f, "Круг закопчённых камней, холодная зола.", "camp.fire.empty", "Разгрести золу"));
            scheme.Stages.Add(Point(AwningStageId, "Навес", 0.32f, 0.34f, "Холстина на жердях провисла под росой.", SilverSituationId, "Осмотреть навес"));
            ExplorationStageDefinition bales = Point(BalesStageId, "Тюки", 0.5f, 0.52f, "Несколько тюков, брошенных как попало.", string.Empty, "Перебрать тюки");
            bales.LimitText = "Что попадётся — не угадать заранее.";
            scheme.Stages.Add(bales);
            scheme.Stages.Add(Point(TetherStageId, "Привязь", 0.68f, 0.34f, "Колышек коновязи и обрывок верёвки.", "camp.tether.post", "Осмотреть привязь"));
            scheme.Stages.Add(Point(EdgeStageId, "Край стоянки", 0.86f, 0.56f, "Примятая трава у кустов, дальше — подлесок.", "camp.edge.drag", "Пройти вдоль края"));

            ExplorationStageDefinition trail = Point(TrailStageId, "Борозда", 0.9f, 0.2f, "Борозда уходит в подлесок.", "camp.trail.inspect", "Пойти по борозде");
            trail.LinkedFrom = new List<string> { EdgeStageId };
            trail.HiddenAtStart = true;
            scheme.Stages.Add(trail);
            return scheme;
        }

        public static List<ExplorationSituationDefinition> CreateSituations()
        {
            return new List<ExplorationSituationDefinition>
            {
                new ExplorationSituationDefinition
                {
                    Id = "camp.fire.empty", Title = "Пустое кострище", LocationId = SchemeId, StageId = FireStageId,
                    Teaser = "Холодная зола", ResultText = "Под холодной золой ничего нет. Вы ничего не нашли.",
                    AuthorNote = "Пустой осмотр: только вклад в прогресс."
                },
                new ExplorationSituationDefinition
                {
                    Id = SilverSituationId, Title = "Монеты в складке навеса", LocationId = SchemeId, StageId = AwningStageId,
                    Teaser = "Складки холстины", ResultText = "Из складки навеса выпали две монеты.",
                    Effect = ExplorationEffectKind.Money, Amount = SilverAmount,
                    AuthorNote = "Однократное начисление через NarrativeEffect.ChangeArmyGold; валюта — как в интерфейсе («зол.»)."
                },
                new ExplorationSituationDefinition
                {
                    Id = "camp.bales.knots", Title = "Тюки: распущенные узлы", LocationId = SchemeId, StageId = BalesStageId,
                    Mode = ExplorationSituationMode.Pool, Weight = 1,
                    ResultText = "Узлы на тюках распущены, а не разрезаны: торопились, но верёвку берегли."
                },
                new ExplorationSituationDefinition
                {
                    Id = "camp.bales.hay", Title = "Тюки: сено", LocationId = SchemeId, StageId = BalesStageId,
                    Mode = ExplorationSituationMode.Pool, Weight = 1,
                    ResultText = "Тюки перерыты. Внутри — только сено для постели. Вы ничего не нашли."
                },
                new ExplorationSituationDefinition
                {
                    Id = "camp.tether.post", Title = "Привязь: спешный уход", LocationId = SchemeId, StageId = TetherStageId,
                    ResultText = "Колышек выдернут, верёвка оборвана, а не отвязана: уходили спешно."
                },
                new ExplorationSituationDefinition
                {
                    Id = "camp.edge.drag", Title = "Край: борозда", LocationId = SchemeId, StageId = EdgeStageId,
                    ResultText = "У края стоянки — борозда, будто что-то тяжёлое волокли в подлесок.",
                    Effect = ExplorationEffectKind.RevealStage, EffectParam = TrailStageId,
                    AuthorNote = "Тестовая скрытая точка: раскрывает «Борозду»."
                },
                new ExplorationSituationDefinition
                {
                    Id = "camp.trail.inspect", Title = "Борозда: обрыв следа", LocationId = SchemeId, StageId = TrailStageId,
                    ResultText = "Борозда обрывается у ручья. Дальше следа нет."
                }
            };
        }
    }
}
