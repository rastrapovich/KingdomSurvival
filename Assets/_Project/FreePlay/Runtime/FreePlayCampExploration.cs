using System.Collections.Generic;

namespace KingdomSurvival.FreePlay
{
    // Вид места «Брошенный лагерь» — пример для «Полигона исследования»: на
    // постоянной карте его нет. Точки — из общего пула «Стоянки и лагеря»,
    // каждая партия раскладывает их случайно; бывшие пять точек примера
    // (кострище, навес с двумя монетами, тюки, привязь, край стоянки с
    // бороздой) — строки этого пула. Тексты — рабочие значения проверки.
    public static class FreePlayCampExploration
    {
        public const string SchemeId = "local.abandoned_camp";
        public const string SilverRowId = "camp.awning.silver";
        public const string EdgeRowId = "camp.edge.drag";
        public const string TrailRowId = "camp.trail.inspect";
        public const int SilverAmount = 2;
        public const int ActionMinutes = 15;
        public const int PointsMin = 5;
        public const int PointsMax = 7;

        public static ExplorationSchemeDefinition CreateScheme()
        {
            return new ExplorationSchemeDefinition
            {
                Id = SchemeId,
                DisplayName = "Стоянка",
                NamePool = new List<string>(FreePlayPlaceKinds.CampNames),
                ModeId = FreePlayContent.ModeId,
                SandboxOnly = true,
                MapArtKind = "place-camp",
                ImageAspect = 1.5f,
                EntryTitle = "Край поляны",
                EntryDescription = "Стоянку бросили недавно: зола ещё пахнет дымом, навес не снят. Людей нет.",
                DefaultActionMinutes = ActionMinutes,
                EmptyResultText = "Вы ничего не нашли.",
                SharedPoolIds = new List<string> { ExplorationPools.Camp },
                PoolPointsMin = PointsMin,
                PoolPointsMax = PointsMax,
                PicturePoolIds = new List<string> { ExplorationPools.Camp }
            };
        }

        private static ExplorationSituationDefinition Row(string id, string title, string label, string description, string result)
        {
            return new ExplorationSituationDefinition
            {
                Id = id, Title = title, LocationId = ExplorationPools.Camp, ActionLabel = label, Description = description, ResultText = result
            };
        }

        public static List<ExplorationSituationDefinition> CreateSituations()
        {
            ExplorationSituationDefinition silver = Row(SilverRowId, "Навес", "Осмотреть навес",
                "Холстина на жердях провисла под росой.", "Из складки навеса выпали две монеты.");
            silver.Effect = ExplorationEffectKind.Money;
            silver.Amount = SilverAmount;
            ExplorationSituationDefinition trail = Row(TrailRowId, "Борозда", "Пойти по борозде",
                "Борозда уходит в подлесок.", "Борозда обрывается у ручья. Дальше следа нет.");
            trail.ParentId = EdgeRowId;
            return new List<ExplorationSituationDefinition>
            {
                Row("camp.fire.empty", "Кострище", "Разгрести золу",
                    "Круг закопчённых камней, холодная зола.", "Под холодной золой ничего нет. Вы ничего не нашли."),
                silver,
                Row("camp.bales.knots", "Тюки", "Перебрать тюки",
                    "Несколько тюков, брошенных как попало.", "Узлы на тюках распущены, а не разрезаны: торопились, но верёвку берегли."),
                Row("camp.tether.post", "Привязь", "Осмотреть привязь",
                    "Колышек коновязи и обрывок верёвки.", "Колышек выдернут, верёвка оборвана, а не отвязана: уходили спешно."),
                Row(EdgeRowId, "Край стоянки", "Пройти вдоль края",
                    "Примятая трава у кустов, дальше — подлесок.", "У края стоянки — борозда, будто что-то тяжёлое волокли в подлесок."),
                trail
            };
        }
    }
}
