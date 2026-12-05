using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.BattlefieldDatabase.Editor
{
    // «Озеро двух огней» [РАБОЧЕЕ, черновик 06.12.2026] — сюжет первого региона
    // как данные «Исследования места»: у каждой точки листа 01 свой вид места
    // (lake2.*) со своим пулом и карточками. Правится в окне «Исследование
    // места»; карточки и целые виды можно удалять. Связи между местами —
    // флаги lake2.* и сведения lake2.k.* (условия «Видна, когда»).
    //
    // Команда ниже — одноразовая служебная заливка черновика: она ЗАМЕНЯЕТ
    // только записи с префиксом lake2 (виды, пулы, карточки); остальная база
    // не трогается. После правок автора повторно не запускать.
    public static class LakeOfTwoLightsContent
    {
        public const string Prefix = "lake2.";
        public const string ModeId = "freeplay.home_region";
        public const string Rope = "item.rope_with_hooks";

        // Флаги истории.
        public static class F
        {
            public const string Asked = "lake2.asked";
            public const string BrotherFound = "lake2.brother_found";
            public const string Pact = "lake2.outcome.pact";
            public const string OneRun = "lake2.outcome.one_run";
            public const string Force = "lake2.outcome.force";
            public const string VowQuietPier = "lake2.vow.quiet_pier";
            public const string VowNoNight = "lake2.vow.no_night";
            public const string SlitPassed = "lake2.slit.passed";
            public const string SlitOpen = "lake2.slit.open";
            public const string Returned = "lake2.returned";
            public const string Seen17 = "lake2.consequence.seen17";
        }

        // Сведения (вкладка «Сведения» журнала — названия в FreePlayLakeStory).
        public static class K
        {
            public const string NotchesFound = "lake2.k.notches_found";
            public const string NotchesMeaning = "lake2.k.notches_meaning";
            public const string FerryTrace = "lake2.k.ferry_trace";
            public const string FirstChange = "lake2.k.first_change";
            public const string RopeTrace = "lake2.k.rope_trace";
            public const string SavvaRecord = "lake2.k.savva_record";
            public const string Reflection = "lake2.k.reflection";
            public const string LanternHint = "lake2.k.lantern_hint";
            public const string Soot = "lake2.k.soot";
            public const string SecondEntry = "lake2.k.second_entry";
            public const string TarredCord = "lake2.k.tarred_cord";
            public const string DryMark = "lake2.k.dry_mark";
            public const string PatrolOrder = "lake2.k.patrol_order";
            public const string LanternSeen = "lake2.k.lantern_seen";
            public const string Meaning = "lake2.k.meaning";
            public const string ShiftTally = "lake2.k.shift_tally";
            public const string PairedNotches = "lake2.k.paired_notches";
            public const string Ring = "lake2.k.ring";
            public const string Vow = "lake2.k.vow";
            public const string BoatTally = "lake2.k.boat_tally";
        }

        [MenuItem("Kingdom Survival/Карта/Служебно: залить черновик сюжета «Озеро двух огней»", priority = 301)]
        private static void ApplyFromMenu()
        {
            if (!EditorUtility.DisplayDialog("Черновик сюжета «Озеро двух огней»",
                    "Команда заменит в Базе «Исследования места» все виды, пулы и карточки с префиксом lake2 " +
                    "черновым вариантом. Остальная база не меняется.\n\nПравки автора в записях lake2 будут потеряны.",
                    "Заменить", "Отмена"))
                return;
            Debug.Log(Apply());
        }

        public static void ApplyBatch()
        {
            string report = Apply();
            Debug.Log(report);
            Console.WriteLine(report);
        }

        public static string Apply()
        {
            ExplorationDatabaseAsset asset = AssetDatabase.LoadAssetAtPath<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.AssetPath);
            if (asset == null)
                return "Нет базы исследования: " + ExplorationDatabaseAsset.AssetPath;
            Undo.RecordObject(asset, "Озеро двух огней — сюжет");
            Builder b = new Builder();
            Build(b);
            asset.schemes.RemoveAll(s => s != null && s.Id.StartsWith(Prefix, StringComparison.Ordinal));
            asset.pools.RemoveAll(p => p != null && p.Id.StartsWith("pool." + Prefix, StringComparison.Ordinal));
            asset.situations.RemoveAll(r => r != null && r.Id.StartsWith(Prefix, StringComparison.Ordinal));
            asset.schemes.AddRange(b.Schemes);
            asset.pools.AddRange(b.Pools);
            asset.situations.AddRange(b.Rows);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return $"[LakeOfTwoLights] сюжет: видов {b.Schemes.Count}, карточек {b.Rows.Count}";
        }

        // ------------------------------------------------------------------
        // Построитель
        // ------------------------------------------------------------------

        public sealed class Builder
        {
            public readonly List<ExplorationSchemeDefinition> Schemes = new List<ExplorationSchemeDefinition>();
            public readonly List<ExplorationPoolDefinition> Pools = new List<ExplorationPoolDefinition>();
            public readonly List<ExplorationSituationDefinition> Rows = new List<ExplorationSituationDefinition>();
            private ExplorationSchemeDefinition current;
            private string pool;

            public void Scheme(string key, string name, string background, string mapArt, string arena, string entryTitle, string entry,
                params string[] names)
            {
                pool = "pool." + Prefix + key;
                current = new ExplorationSchemeDefinition
                {
                    Id = Prefix + key,
                    DisplayName = name,
                    ModeId = ModeId,
                    BackgroundResource = background,
                    ImageAspect = 1.5f,
                    EntryTitle = entryTitle,
                    EntryDescription = entry,
                    DefaultActionMinutes = 15,
                    EmptyResultText = "Больше здесь ничего не нашлось.",
                    SharedPoolIds = new List<string> { pool },
                    MapArtKind = mapArt,
                    ArenaTheme = arena,
                    NamePool = names.Length > 0 ? names.ToList() : new List<string> { name },
                    PoolExtraSlots = 8
                };
                Schemes.Add(current);
                Pools.Add(new ExplorationPoolDefinition { Id = pool, Name = "Озеро двух огней: " + name });
            }

            public void SecondExit(float columns, float rows)
            {
                current.SecondaryExitColumns = columns;
                current.SecondaryExitRows = rows;
            }

            public ExplorationSituationDefinition Row(string key, string title, string description, string action, string result,
                string parent = "", ExplorationParentOutcome outcome = ExplorationParentOutcome.Explored)
            {
                ExplorationSituationDefinition row = new ExplorationSituationDefinition
                {
                    Id = current.Id + "." + key,
                    Title = title,
                    Enabled = true,
                    LocationId = pool,
                    Required = true,
                    ParentId = string.IsNullOrEmpty(parent) ? string.Empty : current.Id + "." + parent,
                    ParentOutcome = outcome,
                    AtEntrance = string.IsNullOrEmpty(parent),
                    Description = description,
                    ActionLabel = action,
                    ResultText = result,
                    SkipLabel = "Пойти дальше"
                };
                Rows.Add(row);
                int count = Rows.Count(r => r.LocationId == pool);
                current.PoolPointsMin = current.PoolPointsMax = count;
                return row;
            }
        }

        // --- Помощники строк ---

        private static ExplorationSituationDefinition Effect(this ExplorationSituationDefinition row, ExplorationEffectKind kind, string param = "", int amount = 0)
        {
            row.Effect = kind;
            row.EffectParam = param;
            row.Amount = amount;
            return row;
        }

        private static ExplorationSituationDefinition Flag(this ExplorationSituationDefinition row, string flag) => row.Effect(ExplorationEffectKind.Flag, flag);

        private static ExplorationSituationDefinition Know(this ExplorationSituationDefinition row, string id) => row.Effect(ExplorationEffectKind.Knowledge, id);

        private static ExplorationSituationDefinition Chronicle(this ExplorationSituationDefinition row) => row.Effect(ExplorationEffectKind.Chronicle);

        private static ExplorationSituationDefinition Minutes(this ExplorationSituationDefinition row, int minutes)
        {
            row.Minutes = minutes;
            return row;
        }

        private static ExplorationSituationDefinition Reveal(this ExplorationSituationDefinition row, NarrativeConditionGroup when)
        {
            row.RevealWhen = when;
            return row;
        }

        private static ExplorationSituationDefinition Check(this ExplorationSituationDefinition row, string competency, HeroQuality quality,
            int difficulty, string success, string failure)
        {
            row.HasCheck = true;
            row.CheckCompetencyId = competency;
            row.CheckQuality = quality;
            row.CheckDifficulty = difficulty;
            row.SuccessText = success;
            row.FailureText = failure;
            return row;
        }

        private static ExplorationSituationDefinition OnSuccess(this ExplorationSituationDefinition row, ExplorationEffectKind kind, string param, int amount = 0)
        {
            row.SuccessResult = new ExplorationTextVariant { OwnEffect = true, Effect = kind, EffectParam = param, Amount = amount };
            return row;
        }

        private static ExplorationSituationDefinition OnFailure(this ExplorationSituationDefinition row, ExplorationEffectKind kind, string param, int amount = 0)
        {
            row.FailureResult = new ExplorationTextVariant { OwnEffect = true, Effect = kind, EffectParam = param, Amount = amount };
            return row;
        }

        private static ExplorationSituationDefinition Variant(this ExplorationSituationDefinition row, NarrativeConditionGroup when, string text)
        {
            row.ResultVariants.Add(new ExplorationTextVariant { When = when, Text = text });
            return row;
        }

        private static ExplorationSituationDefinition Skip(this ExplorationSituationDefinition row, string label, string text)
        {
            row.SkipLabel = label;
            row.SkipText = text;
            return row;
        }

        private static NarrativeCondition Has(string flag, bool negate = false) =>
            new NarrativeCondition { Type = NarrativeConditionType.FlagSet, StringParam = flag, Negate = negate };

        private static NarrativeCondition Knows(string id, bool negate = false) =>
            new NarrativeCondition { Type = NarrativeConditionType.KnowledgeKnown, StringParam = id, Negate = negate };

        private static NarrativeConditionGroup All(params NarrativeCondition[] conditions) =>
            new NarrativeConditionGroup { Combinator = NarrativeConditionCombinator.All, Conditions = conditions.ToList() };

        private static NarrativeConditionGroup Any(params NarrativeCondition[] conditions) =>
            new NarrativeConditionGroup { Combinator = NarrativeConditionCombinator.Any, Conditions = conditions.ToList() };

        private static NarrativeConditionGroup Unresolved() =>
            All(Has(F.BrotherFound), Has(F.Pact, true), Has(F.OneRun, true), Has(F.Force, true));

        private static NarrativeConditionGroup Resolved() => Any(Has(F.Pact), Has(F.OneRun), Has(F.Force));

        private const string Bg = "BattlefieldDatabase/ExplorationLocations/";
        // Свой знак карты, а не «cave»: технические номера пещер (gen-cave-N), к
        // которым привязаны карточки обычных пещер, не сдвигаются. Рисунок
        // места на карте — поле «Рисунок» места (Cave_Entrance_A).
        private const string CaveArt = "lake2-cave";

        // ------------------------------------------------------------------
        // Содержание
        // ------------------------------------------------------------------

        public static void Build(Builder b)
        {
            // 01 · Берестовый Усть — пристань Ульяны.
            b.Scheme("pier", "Пристань Берестового Устья", Bg + "river", "place-crafts", "ford", "Пристань",
                "Мостки над ручьём, вытащенные на берег долблёнки. Одна лодка перевёрнута, у неё возится женщина с паклей.");
            b.Row("ulyana", "Ульяна у пустой лодки",
                "Женщина конопатит лодку, которая никуда не плывёт. На борту — две свежие зарубки, одна над другой.",
                "Заговорить",
                "— Это Нежданова лодка, брата моего, — Ульяна не поднимает головы. — Сама пришла: ветром прибило, пустую. " +
                "Зарубки он резал, когда ходил на тот берег. Две — значит, видел два огня на мысу. А раньше всегда был один.\n\n" +
                "Она кивает на север, за бор: — Рыбьи сушила — его последняя остановка, там его сети. Оттуда видно мыс. " +
                "Найди его. Живого или нет — найди.")
                .Flag(F.Asked).Minutes(10);
            b.Row("promise", "Обещание", "Ульяна ждёт ответа и делает вид, что не ждёт.", "Пообещать найти брата",
                "Ульяна кивает и снова берётся за паклю. Пообещали найти Неждана, перевозчика из Берестового Устья: " +
                "лодку прибило пустой, на борту две зарубки — два огня на мысу. Начать с Рыбьих сушил к северу.",
                "ulyana").Chronicle().Minutes(5);
            b.Row("notches", "Ещё раз о зарубках",
                "На сушилах нашлись такие же зарубки. Ульяна знает, как брат их резал.", "Показать Ульяне",
                "— Левая сторона — наш берег, правая — тот. Верхняя зарубка — смена дозора, — Ульяна проводит ногтем. " +
                "— Он считал не огни, он считал, кто их зажигает. Если смен две, значит, жгут двое и каждый своё.")
                .Reveal(All(Knows(K.NotchesFound), Knows(K.NotchesMeaning, true))).Know(K.NotchesMeaning).Minutes(10);
            b.Row("return", "Вернуться к Ульяне",
                "Ульяна видит вас издали и откладывает паклю.", "Рассказать, чем кончилось",
                "Ульяна слушает молча.")
                .Reveal(Resolved())
                .Variant(All(Has(F.Pact)), "— Живой, — говорит Ульяна, будто пробует слово на вкус. — И лодки теперь пойдут по уговору, " +
                    "не по огню. Тогда первый груз выбирай ты: соль в Солёные Дворы или лён из Льняного. Чей возьмём — тот берег и запомнит, кто первым повёз.")
                .Variant(All(Has(F.OneRun)), "— Значит, рейс в долг, — Ульяна загибает палец. — Один, за брата. Недёшево, но люди дороже лодки. " +
                    "Долг надо отдать при первой подходящей встрече у пристани — у Первого рейса уже ждут того, кому обещано.")
                .Variant(All(Has(F.Force)), "— Живой, — Ульяна долго молчит. — Только смены у лодки теперь нет: артель ушла, " +
                    "а возы пошли кругом, сухим объездом. Брата вы мне вернули. А дорогу между берегами придётся сшивать заново.")
                .Flag(F.Returned).Minutes(15);
            b.Row("first_cargo", "Первый груз", "Ульяна ждёт, пока вы решите, чей груз пойдёт первым.", "Решить",
                "Ульяна запомнила, кто вернул брата и как. Первый груз после истории с двумя огнями пойдёт по вашему слову.",
                "return").Chronicle().Minutes(5);

            // 02 · Жерново — свидетель первого изменения огня.
            b.Scheme("coal", "Угольные ямы Жернова", Bg + "yard", "place-crafts", "dry_glade", "Ямы",
                "Дымные ямы у околицы. Углежог сидит на чурбаке спиной к озеру — так ему виднее мыс в отражении.");
            b.Row("witness", "Углежог у ямы", "Старик щурится на озеро и не торопится говорить с чужими.", "Спросить про огни на мысу",
                "— Месяц назад огонь на мысу мигнул и раздвоился, — углежог сплёвывает в золу. — Один остался где был, на городище. " +
                "Второй встал правее, над водой, где старая сторожка. Я подумал — к пожару. А это, выходит, к лодкам.")
                .Know(K.FirstChange).Minutes(15);
            b.Row("notches", "Спросить о зарубках", "Углежог видел, как Неждан резал свои зарубки, пока ждал попутчиков.",
                "Показать зарубки",
                "— Сторона и смена, — старик стучит пальцем по колену: раз, два. — Неждан всё хотел понять, кто зажигает второй. " +
                "Говорил: днём фонарь один, а ночью у него два лица.")
                .Reveal(All(Knows(K.NotchesFound), Knows(K.NotchesMeaning, true))).Know(K.NotchesMeaning).Minutes(10);

            // 03 · Головань — зверолов.
            b.Scheme("trapper", "Двор зверолова в Головани", Bg + "yard", "place-crafts", "forest_edge", "Двор",
                "Над двором сушатся шкурки и бочки с дёгтем. Зверолов чинит силок, верёвки у него на каждом гвозде.");
            b.Row("trapper", "Зверолов", "Зверолов меряет вас взглядом, как зверя у силка.", "Расспросить",
                "— Верёвку с крюком я видел у грота над тропой, засмолённую, лодочную. Значит, кто-то лазил наверх, на сухую кромку. " +
                "А дозор на Верхнем мосту меняется к вечеру: утром воз, вечером люди. Кто хочет пройти тихо — идёт в сумерки.")
                .Know(K.RopeTrace).Minutes(15);
            b.Row("rope", "Попросить верёвку", "На гвозде висит моток с кованым крюком.", "Попросить",
                "— Бери, — зверолов снимает моток. — Только верни, если жив останешься. А не останешься — так и не жалко.",
                "trapper").Effect(ExplorationEffectKind.Item, Rope).Minutes(5);
            b.Row("meaning", "Зверолов о двух огнях",
                "Вы рассказываете про копоть на городище и парные зарубки. Зверолов слушает и кивает раньше, чем вы закончите.",
                "Спросить, что это значит",
                "— Первый огонь — от мели, это все знают: видишь — не суйся. А второй лодочники жгут, когда первый врёт, " +
                "когда вода упала и мель вылезла в другом месте. Второй показывает рабочий вход — в скале под сторожкой есть ход к воде.")
                .Reveal(Any(Knows(K.Soot), Knows(K.PairedNotches))).Know(K.Meaning).Minutes(15);

            // 04 · Солёные Дворы — Ратша.
            b.Scheme("salt", "Соляной амбар", Bg + "yard", "place-crafts", "dry_glade", "Амбар",
                "У амбара складывают мешки соли под навес. Ратша, приказчик, ругается с возчиком и заодно со всеми.");
            b.Row("sack", "Помочь с мешком", "Мешок порвался, соль течёт в грязь, возчик делает вид, что не его.", "Подставить плечо",
                "Мешок спасли наполовину. Ратша бурчит что-то похожее на благодарность и отсыпает горсть серебра за труды: " +
                "— Теперь хоть есть с кем поговорить по-людски.")
                .Effect(ExplorationEffectKind.Money, string.Empty, 3).Minutes(20);
            b.Row("ratsha", "Ратша о сигнале", "Ратша считает мешки и огни одинаково — с подозрением.", "Спросить про огни",
                "— Второй огонь — не наш, — Ратша загибает пальцы. — Наш один, на городище. Хочешь знать, кто жжёт второй, " +
                "спроси Савву у Дозорного столба: он смены режет на дощечке, у него всё записано. Скажи, что от меня, — пустит.")
                .Know(K.SavvaRecord).Minutes(15);

            // 05 · Льняное — хозяйка сушила.
            b.Scheme("linen", "Сушило Льняного", Bg + "fields", "place-fields", "dry_glade", "Сушило",
                "Лён сохнет на вешалах до самого берега. Хозяйка сушила знает каждую травинку на этом поле и каждый огонь на том.");
            b.Row("hostess", "Хозяйка сушила", "Хозяйка отводит снопы, чтобы показать вам воду.", "Спросить про огни",
                "— Смотри по воде, — хозяйка показывает на отражение. — Огонь на мысу должен лечь вон к тем камням. А ложится правее. " +
                "Значит, горит не на городище, а на скале у сторожки.")
                .Know(K.Reflection).Minutes(15);
            b.Row("lantern", "Устройство фонаря", "У хозяйки есть свой фонарь — старый, дорожный.", "Попросить объяснить",
                "— У дозорного фонаря две светильни и заслонка с прорезью, — хозяйка показывает на пальцах. — Повернул — горит один, " +
                "повернул ещё — два. Запасной такой стоит в сарайке у тропы к Дозорному столбу.",
                "hostess").Know(K.LanternHint).Minutes(10);

            // 06 · Городище на мысу.
            b.Scheme("cape", "Городище на мысу", Bg + "outpost", "ruins", "ruined_hillfort", "Вал",
                "Старый вал зарос малинником. С мыса видно всё озеро и сторожку на скале правее.", "Городище на мысу");
            b.Row("soot", "Копоть с озёрной стороны", "Брёвна закопчены только с той стороны, что смотрит на воду.", "Осмотреть копоть",
                "Копоть свежая и жирная, от масла, а не от лучины. Огонь здесь жгли подолгу и прикрывали со стороны берега — " +
                "чтобы видели только с воды.")
                .Know(K.Soot).Minutes(15);
            b.Row("door", "Забитая дверь", "Дверь в сруб заколочена крест-накрест, гвозди новые.", "Осмотреть",
                "Заколотили недавно и без злобы — чтобы не лазили дети. Внутри пусто, только запах масла.").Minutes(10);
            b.Row("stand", "Гнездо от стойки", "У стены — гнездо в камне, где стояла стойка для фонаря.", "Осмотреть",
                "Стойку вынули и унесли. Тот, кто зажигал огонь здесь, теперь зажигает его в другом месте — правее, над водой.")
                .Know(K.Soot).Minutes(10);
            b.Row("second_entry", "Примета второго входа", "С вала видна скала под сторожкой.", "Присмотреться",
                "Под сторожкой, у самой воды, скала треснула. У трещины натоптано, а на камне — те же парные зарубки. " +
                "Похоже, к сторожке есть второй ход — снизу, от сухой площадки у скалы.")
                .Know(K.SecondEntry).Minutes(15);

            // 07 · Рыбьи сушила.
            b.Scheme("drying", "Рыбьи сушила", Bg + "river", "place-crafts", "forest_edge", "Сушила",
                "Жерди с вяленой рыбой, мухи, запах соли. Сушила пусты, но сети развешаны так, будто хозяин отлучился на минуту.");
            b.Row("net", "Чужая сеть",
                "Одна сеть висит не на своём шесте, а на столбе, где привязывают лодку. На столбе вырезаны зарубки.", "Разобрать зарубки",
                "Зарубки такие же, как на лодке Неждана: парами, слева и справа.")
                .Check(NarrativeCompetencyIds.Fieldcraft, HeroQuality.Instinct, NarrativeDifficulty.Simple,
                    "Зарубки — не счёт огней. Левая сторона столба — свой берег, правая — чужой, верхний ряд — смена. " +
                    "Неждан отмечал, кто и с какой стороны зажигал огонь.",
                    "Зарубки явно что-то значат, но что — не понять. Ульяна в Берестовом Устье или кто-нибудь в Жернове должны знать, как брат их резал.")
                .Know(K.NotchesFound).OnSuccess(ExplorationEffectKind.Knowledge, K.NotchesMeaning).Minutes(20);
            b.Row("ferry", "След перевозчика", "На глине у воды — след волока: лодку тащили к воде, а не от неё.", "Осмотреть",
                "Неждан ушёл отсюда сам, на лодке, к мысу — след уходит прямо в воду. Чужих следов нет. " +
                "Можно вернуться к Ульяне или идти дальше берегом.")
                .Know(K.FerryTrace).Minutes(10);

            // 08 · Сухой грот (скрытое место).
            b.Scheme("grotto", "Сухой грот", Bg + "cave", CaveArt, "cave", "Вход",
                "Щель в скальном лбу над тропой. Внутри сухо, тепло и пахнет дымом.");
            b.Row("lodging", "Ночлежка", "Лапник, кострище, сухие ветки про запас.", "Осмотреть",
                "Ночевали двое, недавно. Ушли без спешки — кострище залито водой, а не затоптано.").Minutes(10);
            b.Row("cord", "Засмолённая бечева", "Из щели в камне торчит обрывок бечевы.", "Вытянуть",
                "Бечева лодочная, засмолённая — такой вяжут сети и чалят лодки. Её тянули наверх, на сухую кромку.")
                .Know(K.TarredCord).Minutes(10);
            b.Row("mark", "Метка сухой кромки", "На стене углём — стрелка и волнистая черта.", "Разобрать",
                "Старая метка лодочников: сухая кромка, обход воды. Стрелка смотрит в бор, к Волчьей ложбине, — " +
                "через неё идёт короткая тропа на Головань.")
                .Know(K.DryMark).Minutes(10);

            // 09 · Верхний мост.
            b.Scheme("upper_bridge", "Верхний мост", Bg + "road", "place-toll", "ford_bridge", "Мост",
                "Бревенчатый мост через приток. Утром по нему идёт воз, к вечеру меняется дозор. Сейчас у перил скучают двое с копьями.");
            b.Row("toll", "Досмотр на мосту", "— Залог за проход, — говорит старший. — Лодки считаем, людей считаем. Порядок такой.",
                "Сослаться на старую меру",
                "Дозорные переглядываются.")
                .Check(NarrativeCompetencyIds.CustomAndLaw, HeroQuality.Character, NarrativeDifficulty.Ordinary,
                    "— По старой мере пеший с мостовой не платит, — напоминаете вы. Старший морщится, но пропускает и между делом " +
                    "выбалтывает порядок: смена к вечеру, ночью на мосту один, а второй уходит к сторожке на скале.",
                    "Старший слушает, кивает и всё равно берёт залог. Проход открыт, но кошель легче.")
                .OnSuccess(ExplorationEffectKind.Knowledge, K.PatrolOrder).OnFailure(ExplorationEffectKind.Money, string.Empty, -3)
                .Skip("Не связываться", "Мост не единственный: ниже, у стока, есть Нижний мост, там не досматривают.")
                .Minutes(15);

            // 11 · Запасной фонарь.
            b.Scheme("lantern", "Запасной фонарь", Bg + "fields", "place-crafts", "dry_glade", "Сарайка",
                "Сарайка у тропы. На полке — дозорный фонарь, тяжёлый, с двумя светильнями.");
            b.Row("lantern", "Фонарь с двумя фитилями",
                "Фитили разведены в разные стороны, между ними — железная заслонка с прорезью. В пазу заслонки — две стёртые отметины.",
                "Разобраться в заслонке",
                "Заслонка ходит туго.")
                .Check(NarrativeCompetencyIds.Craft, HeroQuality.Judgment, NarrativeDifficulty.Ordinary,
                    "В одном положении заслонка закрывает правый фитиль — горит один огонь, «не подходи, мель». Во втором — " +
                    "прорезь открывает оба, и свет ложится правее, как у сторожки: «здесь вход». Два огня — два разных сигнала.",
                    "Как устроена заслонка — понятно, а что значат два положения — нет. Савва у Дозорного столба наверняка знает.")
                .Know(K.LanternSeen).OnSuccess(ExplorationEffectKind.Knowledge, K.Meaning).Minutes(20);

            // 12 · Волчья ложбина.
            b.Scheme("wolf_hollow", "Волчья ложбина", Bg + "cave", "lair", "lair", "Край ложбины",
                "Сырая ложбина в бору. Пахнет рыбой и зверем: кто-то носит сюда выброшенный с сушил улов.");
            b.Row("signs", "Следы на подходе", "Рыбьи головы, кости, свежие следы — крупные, много.", "Осмотреть следы",
                "Стая небольшая — три-четыре зверя. Ходят на выброшенную рыбу. Тропа на Головань идёт через лежбище; " +
                "можно обойти ложбину по склону, это дольше.").Minutes(10);
            ExplorationSituationDefinition pack = b.Row("pack", "Стая у лежбища",
                "Волки подняли головы и не уходят.", "К бою", string.Empty, "signs");
            pack.Kind = ExplorationActionKind.Battle;
            pack.Enemies = new List<ExplorationEnemyEntry> { new ExplorationEnemyEntry { UnitTypeId = "wolf", Level = 1, CountMin = 3, CountMax = 4 } };
            pack.ArenaTheme = "lair";
            pack.AllowRetreat = true;
            pack.AllowBattleBypass = true;
            pack.BattleBypassMinutes = 45;
            pack.SkipLabel = "Обойти по склону";
            pack.SkipText = "Обошли ложбину по склону, не тревожа стаю. Дольше, зато целы.";
            pack.ConfirmText = "Стая у лежбища. Драться?";
            pack.VictoryText = "Стая разогнана. За лежбищем тропа свободна.";
            pack.RetreatText = "Отступили. Волки не преследуют, но и тропу не отдали.";
            b.Row("beyond", "За лежбищем", "За лежбищем — старое кострище и брошенная котомка.", "Осмотреть",
                "В котомке — немного серебра и сухари. Тропа дальше ведёт к Голованю.", "pack", ExplorationParentOutcome.Completed)
                .Effect(ExplorationEffectKind.Money, string.Empty, 4).Minutes(10);

            // 13 · Дозорный столб — Савва.
            b.Scheme("watch_post", "Дозорный столб", Bg + "outpost", "place-watchyard", "ruined_hillfort", "Столб",
                "Столб с лестницей и навесом над льняным полем. Наверху сидит Савва и режет дощечку.");
            b.Row("savva", "Савва и дощечка", "Дощечка вся в зарубках: смены, по дням.", "Поговорить с Саввой",
                "— Две зарубки — две смены, — Савва показывает. — Моя и та, что на скале. Я жгу первый, на городище, когда вода низкая. " +
                "А как лодки пошли к сторожке, они там стали жечь свой.")
                .Know(K.ShiftTally).Minutes(15);
            b.Row("meaning", "Что значат огни", "Савва достаёт бересту с короткой записью.", "Спросить прямо",
                "— «Один огонь — мель, обходи. Два — вход в скале, правь к сторожке», — читает Савва по складам. — Это старый уговор лодочников. " +
                "Только второй огонь жгут теперь чужие, артель. И лодки, что к ним ходят, назад не всегда возвращаются.",
                "savva").Know(K.Meaning).Minutes(10);

            // 14 · Камышовый причал (скрытое место).
            b.Scheme("reed_pier", "Камышовый причал", Bg + "river", "place-swamp", "bog_glade", "Причал",
                "Тумба в камышах, тихая вода. Здесь не шумят: даже лягушки замолкают, когда подходишь.");
            b.Row("bollard", "Тумба с парными зарубками", "Тумба старая, на ней — парные зарубки, как на лодке Неждана.", "Осмотреть",
                "Здесь чалились лодки, ходившие к сторожке. Зарубки — те же сторона и смена. Со дна, сквозь воду, виден просвет в скале у мыса.")
                .Know(K.PairedNotches).Minutes(10)
                .Variant(All(Has(F.VowQuietPier)), "Причал тих, как и обещано: снасти лежат свёрнутыми, кольцо обмотано. Хозяин омута доволен — вода стоит ровно.")
                .Variant(All(Has(F.VowNoNight)), "Ночных лодок больше нет. На тумбе свежая зарубка — поперечная, «закрыто».");
            b.Row("ring", "Кольцо в тряпке", "Железное кольцо на тумбе туго обмотано тканью.", "Размотать",
                "Под тряпкой — кольцо, натёртое до блеска. Если звякнуть им о тумбу, звук уходит по воде далеко. " +
                "Тряпку намотали не от ржавчины: здесь не хотят, чтобы железо звенело над водой.")
                .Know(K.Ring).Minutes(10);

            // 15 · Второй огонь — главная сцена.
            b.Scheme("second_fire", "Второй огонь", Bg + "outpost", "place-tower", "ruined_hillfort", "Ворота сторожки",
                "Деревянная сторожка на скальном выступе над водой, под ней — старое каменное основание. " +
                "За воротами голоса и запах масла.", "Второй огонь");
            // Второй выход — к Устью в скале (16): смещение от входа 15 в ширинах клетки
            // и шагах ряда. Двигаете 15 или 16 на карте — поправьте здесь («Второй выход»
            // вида в «Исследовании места»); «Проверка» Редактора карты покажет ошибку.
            b.SecondExit(-8.2f, 9.9f);
            b.Row("traces", "Следы огня", "Под навесом — бочонок масла, фитили, закопчённая стойка.", "Осмотреть",
                "Стойка та самая, с городища. Здесь жгут второй огонь. На стойке — парные зарубки смен.").Minutes(10);
            b.Row("gate", "Разговор за воротами", "За воротами ждут, пока вы заговорите первыми.", "Окликнуть",
                "Ворота приоткрывают артельщики — четверо, с топорами за поясом. Неждан у них: живой, связанный, злой. " +
                "— Он видел, куда мы водим лодки, — говорит старший. — Отпустим — побежит к старосте, начнутся разбирательства. " +
                "До ближайшего рейса посидит у нас.")
                .Flag(F.BrotherFound).Minutes(15);
            b.Row("pact", "Договориться за оба берега",
                "Вы знаете, что значат огни. С этим можно говорить об общем проходе, а не о выкупе.", "Предложить уговор",
                "Старший артели слушает.", "gate")
                .Reveal(All(Has(F.BrotherFound), Has(F.Pact, true), Has(F.OneRun, true), Has(F.Force, true), Knows(K.Meaning)))
                .Check(NarrativeCompetencyIds.Negotiation, HeroQuality.Character, NarrativeDifficulty.Ordinary,
                    "— Один огонь — мель, два — вход, и знают это оба берега, — говорите вы. — Не надо прятать то, что все уже поняли. " +
                    "Старший долго молчит, потом развязывает Неждана: — Пусть ходят по уговору. Оба берега.",
                    "Старший качает головой: — Слова. Берегу нужны лодки, а не слова. Можно выкупить его обещанием рейса или уйти.")
                .OnSuccess(ExplorationEffectKind.Flag, F.Pact).Minutes(20);
            b.Row("one_run", "Обещать один рейс", "Артели нужен груз, а не пленник.", "Пообещать рейс",
                "— Один рейс, — повторяет старший. — Ваша лодка, наш груз, без вопросов. Идёт. Неждана развязывают; " +
                "он трёт запястья и смотрит на вас так, будто вы продали его лодку.", "gate")
                .Reveal(Unresolved()).Flag(F.OneRun).Minutes(10);
            ExplorationSituationDefinition fight = b.Row("fight", "К бою", "Артельщики держатся за топоры.", "К бою", string.Empty, "gate");
            fight.Kind = ExplorationActionKind.Battle;
            fight.RevealWhen = Unresolved();
            fight.Enemies = new List<ExplorationEnemyEntry>
            {
                new ExplorationEnemyEntry { UnitTypeId = "militia", Level = 1, CountMin = 2, CountMax = 2 },
                new ExplorationEnemyEntry { UnitTypeId = "spearman", Level = 1, CountMin = 1, CountMax = 1 }
            };
            fight.ArenaTheme = "ruined_hillfort";
            fight.AllowRetreat = true;
            fight.ConfirmText = "Артель не отдаст Неждана без драки. Начать бой?";
            fight.VictoryText = "Артельщики разбежались по скале. Неждан свободен.";
            fight.RetreatText = "Отступили от сторожки. Неждан остался у артели; вернуться можно позже.";
            b.Row("free", "Вывести Неждана", "Неждан сидит у стены, верёвка разрезана.", "Увести с собой",
                "Неждан встаёт, держась за стену. — Лодку жалко, — говорит он вместо спасибо. — И смену. Без них переправа встанет.",
                "fight", ExplorationParentOutcome.Completed).Flag(F.Force).Minutes(10);
            b.Row("vow", "Кольцо и железный звук",
                "Внизу под сторожкой кто-то звякнул железом — и вода у скалы пошла кругами.", "Спросить, почему здесь боятся звона",
                "— Хозяин омута не любит железа над водой, — неохотно говорит старший. — Шумишь — топит лодки, тихо — пропускает. " +
                "Мы поклялись ему: или причал в камышах остаётся тихим, или ночью лодки не ходят. Решать тому, кто теперь отвечает за проход.",
                "gate")
                .Variant(All(Knows(K.Ring)), "Вы вспоминаете кольцо в тряпке на Камышовом причале. — Видели, значит, — кивает старший. " +
                    "— Хозяин омута не любит железа над водой. Мы поклялись ему: или причал в камышах тихий, или ночью лодки не ходят. Выбирай.")
                .Know(K.Vow).Minutes(10);
            b.Row("vow_quiet", "Оставить причал тихим", "Причал в камышах останется местом без звона и шума.", "Дать слово",
                "Вы обещаете за тех, кто будет ходить после: на Камышовом причале не звенеть железом, снасти держать в ткани. " +
                "Старший кладёт ладонь на камень основания, будто передаёт кому-то слово. Под скалой что-то сдвигается.",
                "vow").Reveal(All(Has(F.VowNoNight, true))).Flag(F.VowQuietPier).Minutes(5);
            b.Row("vow_night", "Прекратить ночные рейсы", "Лодки будут ходить только днём.", "Дать слово",
                "Вы обещаете: ночью к сторожке лодки больше не ходят. Старший гасит фитиль второго огня. Под скалой что-то сдвигается.",
                "vow").Reveal(All(Has(F.VowQuietPier, true))).Flag(F.VowNoNight).Minutes(5);
            b.Row("slit", "Щель под сторожкой",
                "После обета внизу открылась щель — узкая, в мокром камне. Без верёвки туда не спуститься.", "Спуститься по верёвке",
                "Камень скользкий.")
                .Reveal(Any(Has(F.VowQuietPier), Has(F.VowNoNight)))
                .Check(NarrativeCompetencyIds.Stealth, HeroQuality.Dexterity, NarrativeDifficulty.Demanding,
                    "Вы спускаетесь тихо, не задев железом камень. Щель выводит к засову, который держит ход изнутри.",
                    "Верёвка сорвалась с выступа, вы едва удержались. Короткий ход остаётся закрыт; обычный выход из сторожки — к Солёным Дворам.")
                .OnSuccess(ExplorationEffectKind.Flag, F.SlitPassed).Skip("Не рисковать", "Щель подождёт. Из сторожки и так есть дорога.")
                .Minutes(20);
            ExplorationSituationDefinition slitRow = b.Rows[b.Rows.Count - 1];
            slitRow.RequiredItemId = Rope;
            slitRow.SpendRequiredItem = false;
            ExplorationSituationDefinition passage = b.Row("passage", "Короткий ход", "За засовом — сухой ход к Устью в скале.", "Отодвинуть засов",
                "Засов поддался. Ход ведёт вниз, к сухой площадке у скалы, а оттуда тропа выходит на дорогу у мыса.",
                "slit", ExplorationParentOutcome.Succeeded).Flag(F.SlitOpen).Minutes(10);
            passage.OpensSecondaryExit = true;

            // 16 · Устье в скале (скрытое место; выход второго хода 15).
            b.Scheme("rock_mouth", "Устье в скале", Bg + "cave", CaveArt, "rocky_slope", "Площадка",
                "Сухая площадка у скалы. В камне — узкая щель.");
            b.Row("slit", "Щель в скале", "Щель уходит под сторожку.", "Осмотреть щель",
                "Щель заложена изнутри засовом. Ход явно ведёт под сторожку на скале; открыть его можно только оттуда.")
                .Variant(All(Has(F.SlitOpen)), "Засов отодвинут изнутри. Ход свободен — до сторожки второго огня рукой подать.")
                .Know(K.SecondEntry).Minutes(10);

            // 17 · Первый рейс — последствия.
            b.Scheme("first_run", "Первый рейс", Bg + "river", "place-road", "ford", "Площадка",
                "Причальная площадка у дороги к Нижнему мосту.");
            b.Row("empty", "Пустая площадка", "Колья для чалки, весло без лодки.", "Осмотреть",
                "Лодок нет. Пока не ясно, кто будет ходить через озеро, здесь никто не ждёт.").Minutes(5);
            b.Row("after", "Новый порядок у лодки", "У площадки что-то изменилось.", "Подойти",
                "У площадки новые люди.")
                .Reveal(Resolved())
                .Variant(All(Has(F.Pact), Has(F.VowQuietPier)), "Новая лодочная смена: двое с одного берега, двое с другого. " +
                    "Порядок прохода вырезан на столбе. В камыши, к тихому причалу, не ходят — снасти обмотаны тканью.")
                .Variant(All(Has(F.Pact), Has(F.VowNoNight)), "Новая лодочная смена ходит по уговору — только днём. " +
                    "К ночи весла складывают под навес, и на мысу горит один огонь.")
                .Variant(All(Has(F.Pact)), "Новая лодочная смена с обоих берегов, порядок прохода вырезан на столбе.")
                .Variant(All(Has(F.OneRun)), "У пристани ждёт человек из артели с тюками. — Обещанный рейс, — говорит он. — Когда пойдём? " +
                    "Следующая перевозка — по отдельному уговору.")
                .Variant(All(Has(F.Force)), "Лодки нет, смены нет. Мимо идёт воз — кругом, сухим объездом через Нижний мост. " +
                    "Возчик ворчит: пока Ульяна не наберёт людей, так и будут ездить.")
                .Flag(F.Seen17).Minutes(10);

            // 18 · Граница соляного тракта — зацепка на следующий регион.
            b.Scheme("salt_border", "Граница соляного тракта", Bg + "road", "place-toll", "dry_glade", "Пост",
                "Пограничный пост у тракта: шлагбаум-жердь, изба, у двери — знак сборщика.");
            b.Row("post", "Устное предписание", "Сборщик читает наизусть, не глядя в бересту.", "Выслушать",
                "«Лодки считать, перевозчиков записывать, чужих огней не жечь». Предписание новое, и сборщик сам не знает, " +
                "откуда оно пришло. Говорят, за трактом лодки уже считают по головам.")
                .Know(K.BoatTally).Minutes(10);
            b.Row("hook", "Знак сборщика", "На двери — вырезанный знак: весло и соляной ковш.", "Запомнить знак",
                "Знак сборщика с соляного тракта. Учёт лодок начался не здесь — его принесли из-за границы.", "post").Chronicle().Minutes(5);
        }
    }
}
