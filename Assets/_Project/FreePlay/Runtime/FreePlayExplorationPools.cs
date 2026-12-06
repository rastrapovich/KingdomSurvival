using System.Collections.Generic;

namespace KingdomSurvival.FreePlay
{
    // Правки пользователя 30.11.2026: общие пулы точек исследования по роду
    // места. Каждая новая партия сама выбирает, сколько точек получит вид
    // места, какие строки пулов и где они встанут (ExplorationService.
    // EnsurePlace). Строки правятся в окне «Исследование места»; вещи для
    // находок отмечаются галочкой пула в Базе предметов. Тексты, суммы и веса
    // — [РАБОЧЕЕ], не факты мира: кто и когда вырыл шахты — [ОТКРЫТО].
    public static class FreePlayExplorationPools
    {
        private static ExplorationSituationDefinition Row(string pool, string id, string title, string label, string description,
            string result, ExplorationEffectKind effect = ExplorationEffectKind.ProgressOnly, int amount = 0, int weight = 1)
        {
            return new ExplorationSituationDefinition
            {
                Id = id,
                Title = title,
                LocationId = pool,
                Weight = weight,
                ActionLabel = label,
                Description = description,
                ResultText = result,
                Effect = effect,
                Amount = amount
            };
        }

        // Схватка пула (03.12.2026): противники, поле и тексты — в строке.
        private static ExplorationSituationDefinition Lair(string pool, string id, string title, string label, string description,
            string confirm, string victory, string retreat, string theme, bool required, params ExplorationEnemyEntry[] enemies)
        {
            return new ExplorationSituationDefinition
            {
                Id = id,
                Title = title,
                LocationId = pool,
                Required = required,
                Kind = ExplorationActionKind.Battle,
                ActionLabel = label,
                Description = description,
                ConfirmText = confirm,
                VictoryText = victory,
                RetreatText = retreat,
                ArenaTheme = theme,
                Minutes = 0,
                Enemies = new List<ExplorationEnemyEntry>(enemies)
            };
        }

        public static List<ExplorationSituationDefinition> Cave()
        {
            const string p = ExplorationPools.Cave;
            const ExplorationEffectKind money = ExplorationEffectKind.Money;
            const ExplorationEffectKind item = ExplorationEffectKind.RandomItem;
            return new List<ExplorationSituationDefinition>
            {
                Row(p, "cave.pool.drip", "Капель", "Подставить ладонь",
                    "С потолка мерно капает, на камне выбита ямка.",
                    "Вода ледяная и чистая. Ямку капли точили дольше, чем стоит любая деревня."),
                Row(p, "cave.pool.soot", "Копоть на своде", "Разглядеть копоть",
                    "Свод над нишей чёрный от копоти.",
                    "Здесь жгли лучину, и не раз. Кто-то пережидал тут зиму или погоню."),
                Row(p, "cave.pool.niche", "Сухая ниша", "Пошарить в нише",
                    "Ниша в стене, сухая, будто нарочно выдолбленная.",
                    "В нише, под камнем, лежит забытая вещь: {item}.", item),
                Row(p, "cave.pool.bones", "Обглоданные кости", "Разглядеть кости",
                    "Россыпь костей у стены, белых, обглоданных.",
                    "Кости козьи. Кто-то таскал сюда добычу — и, похоже, давно не возвращался."),
                Row(p, "cave.pool.draft", "Сквозняк", "Пойти на сквозняк",
                    "Из трещины тянет холодным воздухом.",
                    "Трещина узкая, человеку не пролезть. Где-то там другой выход — не для вас."),
                Row(p, "cave.pool.coin", "Блеск под камнем", "Сдвинуть камень",
                    "Под плоским камнем что-то тускло блестит.",
                    "Обрезок серебра, позеленевший с краю. Обронили давно.", money, 1),
                Row(p, "cave.pool.signs", "Царапины на стене", "Разглядеть царапины",
                    "На стене процарапаны черты — рядами, как счёт.",
                    "Счёт дней или мешков — не понять. Последний ряд не закончен."),
                Row(p, "cave.pool.bundle", "Свёрток в расщелине", "Достать свёрток",
                    "В расщелину затолкан свёрток из грубой кожи.",
                    "В свёртке — {item}. Хозяин прятал от сырости и, видно, от людей.", item),
                Row(p, "cave.pool.bats", "Нетопыри", "Посветить вверх",
                    "Под сводом шевелится тёмная гроздь.",
                    "Нетопыри срываются и мечутся над головами. Через миг снова тихо."),
                Row(p, "cave.pool.puddle", "Тёмная лужа", "Прощупать дно",
                    "Лужа во всю ширину хода, дна не видно.",
                    "Глубиной по колено. Мокрые ноги — вся добыча."),
                Lair(p, "cave.pool.den", "Волчье логово", "Пройти к логову",
                    "В глубине хода — подстилка из травы и шерсти, у входа обглоданные кости.",
                    "Риск: в логове волки. Отойти можно: волки останутся, раны у них не заживут.",
                    "Логово пусто: волков больше нет.", "Отряд отошёл. Волки остались в логове.",
                    PlaceArena.Cave, required: false, new ExplorationEnemyEntry { UnitTypeId = "wolf", Level = 1, CountMin = 2, CountMax = 3 })
            };
        }

        public static List<ExplorationSituationDefinition> Camp()
        {
            const string p = ExplorationPools.Camp;
            const ExplorationEffectKind money = ExplorationEffectKind.Money;
            const ExplorationEffectKind item = ExplorationEffectKind.RandomItem;
            return new List<ExplorationSituationDefinition>
            {
                Row(p, "camp.pool.pot", "Котелок", "Заглянуть в котелок",
                    "Котелок висит над холодным костром, крышка придавлена камнем.",
                    "В котелке — недоеденная каша, уже с плесенью. Ели второпях."),
                Row(p, "camp.pool.bedding", "Лежанка из лапника", "Перетряхнуть лапник",
                    "Лапник примят по форме человека.",
                    "Под лапником кто-то спрятал своё: {item}.", item),
                Row(p, "camp.pool.boot", "Один сапог", "Осмотреть сапог",
                    "Сапог стоит у бревна, второго нигде нет.",
                    "В голенище — обрезок серебра, завёрнутый в тряпицу. Носил при себе, а сапог бросил.",
                    money, 1),
                Row(p, "camp.pool.cut", "Срезанная ветка", "Разглядеть срез",
                    "Ветка орешника срезана наискось, свежо.",
                    "Резали ножом, на ходу, для посоха. Ушли туда же, куда и все."),
                Row(p, "camp.pool.bag", "Перемётная сума", "Открыть суму",
                    "Сума брошена у коновязи, ремень порван.",
                    "В суме — {item}. Остальное, видно, унесли.", item),
                Row(p, "camp.pool.mark", "Зарубка на стволе", "Осмотреть зарубку",
                    "На берёзе свежая зарубка на высоте плеча.",
                    "Зарубка смотрит на север. Метка для своих — или для тех, кто пойдёт следом."),
                Row(p, "camp.pool.coins", "Блеск в траве", "Поднять",
                    "В траве у кострища что-то блеснуло.",
                    "Две монеты, чужой чеканки. Обронили и не заметили.",
                    money, 2),
                Row(p, "camp.pool.nothing", "Свёрнутая рогожа", "Развернуть рогожу",
                    "Рогожа скатана и перевязана, будто её собирались унести.",
                    "Внутри — ещё одна рогожа. Вы ничего не нашли.")
            };
        }
    }
}
