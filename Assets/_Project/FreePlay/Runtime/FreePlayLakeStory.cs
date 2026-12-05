namespace KingdomSurvival.FreePlay
{
    // «Озеро двух огней» [РАБОЧЕЕ, черновик 06.12.2026] — первый регион
    // (бриф KingdomSurvival_Lake_of_Two_Lights). Весь сюжет — данные
    // «Исследования места»: виды lake2.* и их карточки (флаги lake2.*,
    // сведения lake2.k.*). Код делает только то, чего данные пока не умеют:
    // «Дело» в журнале и названия сведений для вкладки «Сведения».
    // Удалить историю целиком: виды lake2.* в «Исследовании места», места
    // на карте и этот файл (с вызовом из FreePlayContent).
    public static class FreePlayLakeStory
    {
        public const string GoalId = "lake2.goal";

        public static class Flags
        {
            public const string Asked = "lake2.asked";
            public const string BrotherFound = "lake2.brother_found";
            public const string Pact = "lake2.outcome.pact";
            public const string OneRun = "lake2.outcome.one_run";
            public const string Force = "lake2.outcome.force";
            public const string Returned = "lake2.returned";
            public const string SlitOpen = "lake2.slit.open";
        }

        private static readonly (string Id, string Title, KnowledgeCertainty Certainty)[] Knowledge =
        {
            ("lake2.k.notches_found", "Зарубки Неждана", KnowledgeCertainty.Observation),
            ("lake2.k.notches_meaning", "Зарубки: сторона берега и смена", KnowledgeCertainty.Established),
            ("lake2.k.ferry_trace", "Неждан ушёл с сушил к мысу сам", KnowledgeCertainty.Observation),
            ("lake2.k.first_change", "Огонь на мысу раздвоился месяц назад", KnowledgeCertainty.Rumor),
            ("lake2.k.rope_trace", "Лодочная верёвка у грота; дозор меняется к вечеру", KnowledgeCertainty.Rumor),
            ("lake2.k.savva_record", "Смены огня записывает Савва у Дозорного столба", KnowledgeCertainty.Rumor),
            ("lake2.k.reflection", "Отражение огня смещено к сторожке", KnowledgeCertainty.Observation),
            ("lake2.k.lantern_hint", "Дозорный фонарь: две светильни и заслонка", KnowledgeCertainty.Rumor),
            ("lake2.k.soot", "Копоть на городище: огонь жгли для воды", KnowledgeCertainty.Observation),
            ("lake2.k.second_entry", "Под сторожкой — второй ход в скале", KnowledgeCertainty.Observation),
            ("lake2.k.tarred_cord", "Засмолённая бечева у Сухого грота", KnowledgeCertainty.Observation),
            ("lake2.k.dry_mark", "Метка сухой кромки: обход через Волчью ложбину", KnowledgeCertainty.Observation),
            ("lake2.k.patrol_order", "Порядок дозора на Верхнем мосту", KnowledgeCertainty.Established),
            ("lake2.k.lantern_seen", "Запасной фонарь с двумя фитилями", KnowledgeCertainty.Observation),
            ("lake2.k.meaning", "Первый огонь — мель, второй — вход в скале", KnowledgeCertainty.Established),
            ("lake2.k.shift_tally", "Две смены огня: Саввы и артели", KnowledgeCertainty.Established),
            ("lake2.k.paired_notches", "Парные зарубки на Камышовом причале", KnowledgeCertainty.Observation),
            ("lake2.k.ring", "Кольцо в тряпке: над водой не звенят", KnowledgeCertainty.Observation),
            ("lake2.k.vow", "Обет Хозяину омута", KnowledgeCertainty.Established),
            ("lake2.k.boat_tally", "На соляном тракте начали считать лодки", KnowledgeCertainty.Rumor)
        };

        public static void Register()
        {
            foreach ((string id, string title, KnowledgeCertainty certainty) in Knowledge)
                KnowledgeCatalog.Register(new KnowledgeEntry { Id = id, Title = title, Certainty = certainty });
        }

        private static bool Has(GameState state, string flag) => state?.Narrative != null && state.Narrative.HasFlag(flag);

        public static JournalGoalViewData BuildGoal(GameState state)
        {
            if (!Has(state, Flags.Asked))
                return null;
            string step;
            string stage = "search";
            JournalGoalState goalState = JournalGoalState.Active;
            bool resolved = Has(state, Flags.Pact) || Has(state, Flags.OneRun) || Has(state, Flags.Force);
            if (Has(state, Flags.Returned))
            {
                stage = "returned";
                step = "Неждан вернулся домой. Ульяна знает, чем кончилось у второго огня.";
                goalState = JournalGoalState.Completed;
            }
            else if (resolved)
            {
                stage = "resolved";
                step = "Неждан свободен. Вернуться к Ульяне на пристань Берестового Устья.";
            }
            else if (Has(state, Flags.BrotherFound))
            {
                stage = "found";
                step = "Неждан жив: его держит артель в сторожке второго огня. Договориться, выкупить или отбить.";
            }
            else
                step = "Найти Неждана. Начать с Рыбьих сушил к северу от пристани; на мысу горят два огня.";
            return new JournalGoalViewData
            {
                Id = GoalId,
                Title = "Брат Ульяны",
                Description = "Лодку перевозчика Неждана прибило к пристани пустой. На борту — две зарубки: два огня на мысу.",
                CurrentStep = step,
                RevisionId = GoalId + "." + stage,
                Category = JournalGoalCategory.Main,
                State = goalState
            };
        }
    }
}
