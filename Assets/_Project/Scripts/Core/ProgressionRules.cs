using System;
using System.Collections.Generic;

// Данные прогрессии, которые настраиваются в «Базе развития»
// (Assets/_Project/ProgressionDatabase). Ядро не знает про Unity: база
// собирает ProgressionRules/ProgressionCatalog и назначает их в Current при
// запуске игры. Без базы (EditMode-тесты, редакторские окна) действуют
// значения по умолчанию — ровно те, что описаны в DEVELOPMENT_STATUS.md.
//
// Канон v1.48 §27: общий уровень 1–100, значимый выбор каждые 3 уровня,
// боевой банк 60/40, уровень сам не раздувает характеристики. База может
// отклониться от этих чисел — окно базы показывает такие отклонения.

// Награда уровня в таблице наград Командира (канон v1.77 §27.12.7): на
// уровне игрок выбирает из кандидатов этой категории. None — без награды.
public enum LevelReward
{
    None,
    MajorFeature,
    MinorFeature,
    Competency,
    CombatStat,
    Quality
}

// Один уровень карты развития типа персонажа.
public sealed class ProgressionLevel
{
    // Опыт от этого уровня до следующего (на 100-м — 0).
    public int ExperienceToNext;

    // На этом уровне человек получает значимый выбор развития (бойцы).
    public bool Choice;

    // Категория награды уровня (таблица наград Командира). Уровень с
    // наградой тоже ждёт выбора игрока.
    public LevelReward Reward;

    // Прибавка к характеристикам при достижении уровня (накопительно).
    public StatModifier Bonus;

    // Сколько опыта даёт победа над существом этого типа и уровня;
    // 0 — считается формулой по его характеристикам.
    public int BattleExperience;

    public string Note = string.Empty;

    public ProgressionLevel Clone()
    {
        return new ProgressionLevel
        {
            ExperienceToNext = ExperienceToNext,
            Choice = Choice,
            Reward = Reward,
            Bonus = Bonus,
            BattleExperience = BattleExperience,
            Note = Note ?? string.Empty
        };
    }
}

// Профиль развития: Командир («hero») или тип персонажа из Базы существ
// (guard, archer, forest_beast…) — ключ совпадает с ID типа.
public sealed class ProgressionProfile
{
    public const int LevelCount = 100;

    public string Id = string.Empty;
    public string DisplayName = string.Empty;

    // Человек этого типа копит опыт и растёт (Командир, постоянные бойцы).
    // Существа имеют уровень как силу противника, но опыт не копят.
    public bool Progresses = true;

    // С каким уровнем приходит новый человек этого типа (§27.8).
    public int StartingLevel = 1;

    // Какую компетенцию развивает удар вблизи и издалека.
    public string MeleeCompetencyId = NarrativeCompetencyIds.ChoppingWeapons;
    public string RangedCompetencyId = NarrativeCompetencyIds.Shooting;

    // Освоенные компетенции, с которыми приходит Командир (канон v1.77
    // §27.12.2: компетенции есть только у Командира).
    public List<string> StartingCompetencies = new List<string>();

    // Из каких компетенций строятся варианты освоения; пусто — весь каталог.
    public List<string> ChoiceCompetencies = new List<string>();

    public ProgressionLevel[] Levels = CreateDefaultLevels();

    public ProgressionLevel GetLevel(int level)
    {
        int index = Math.Max(1, Math.Min(LevelCount, level)) - 1;
        if (Levels == null || index >= Levels.Length || Levels[index] == null)
            return DefaultLevel(index + 1);
        return Levels[index];
    }

    public int ExperienceToNextLevel(int level)
    {
        if (level >= LevelCount)
            return 0;
        return Math.Max(1, GetLevel(level).ExperienceToNext);
    }

    public int TotalExperienceForLevel(int level)
    {
        int clamped = Math.Max(1, Math.Min(LevelCount, level));
        long total = 0;
        for (int current = 1; current < clamped; current++)
            total += ExperienceToNextLevel(current);
        return (int)Math.Min(int.MaxValue, total);
    }

    public int LevelForExperience(int experience)
    {
        int level = 1;
        long total = 0;
        while (level < LevelCount)
        {
            total += ExperienceToNextLevel(level);
            if (experience < total)
                break;
            level++;
        }
        return level;
    }

    public bool IsChoiceLevel(int level)
    {
        if (level < 1 || level > LevelCount)
            return false;
        ProgressionLevel entry = GetLevel(level);
        return entry.Choice || entry.Reward != LevelReward.None;
    }

    // Категория награды уровня; уровень выбора без категории — значимый
    // выбор (особенность или крепость тела у бойцов).
    public LevelReward RewardAt(int level)
    {
        if (level < 1 || level > LevelCount)
            return LevelReward.None;
        ProgressionLevel entry = GetLevel(level);
        if (entry.Reward != LevelReward.None)
            return entry.Reward;
        return entry.Choice ? LevelReward.MajorFeature : LevelReward.None;
    }

    // N-й (с 1) уровень выбора после уровня fromExclusive; 0 — такого нет.
    public int NthChoiceLevel(int fromExclusive, int n)
    {
        int found = 0;
        for (int level = Math.Max(1, fromExclusive + 1); level <= LevelCount; level++)
        {
            if (!IsChoiceLevel(level))
                continue;
            found++;
            if (found == n)
                return level;
        }
        return 0;
    }

    // Сколько уровней выбора в промежутке (fromExclusive, toInclusive].
    public int CountChoiceLevels(int fromExclusive, int toInclusive)
    {
        int count = 0;
        for (int level = Math.Max(1, fromExclusive + 1); level <= Math.Min(LevelCount, toInclusive); level++)
        {
            if (IsChoiceLevel(level))
                count++;
        }
        return count;
    }

    public int NextChoiceLevel(int level)
    {
        for (int next = level + 1; next <= LevelCount; next++)
        {
            if (IsChoiceLevel(next))
                return next;
        }
        return 0;
    }

    // Накопленная прибавка характеристик на уровне (все уровни ≤ level).
    public StatModifier CumulativeBonus(int level)
    {
        StatModifier total = default;
        for (int current = 1; current <= Math.Min(LevelCount, level); current++)
        {
            StatModifier bonus = GetLevel(current).Bonus;
            total.MaxHitPoints += bonus.MaxHitPoints;
            total.Attack += bonus.Attack;
            total.Defense += bonus.Defense;
            total.Damage += bonus.Damage;
            total.Movement += bonus.Movement;
            total.Initiative += bonus.Initiative;
            total.AttackRange += bonus.AttackRange;
        }
        return total;
    }

    // Рабочая кривая по умолчанию: 100 опыта на 1-м уровне, +25 за каждый
    // следующий; выбор каждые 3 уровня; прибавок нет.
    public static ProgressionLevel DefaultLevel(int level)
    {
        return new ProgressionLevel
        {
            ExperienceToNext = level >= LevelCount ? 0 : 100 + 25 * (level - 1),
            Choice = level % 3 == 0
        };
    }

    public static ProgressionLevel[] CreateDefaultLevels()
    {
        ProgressionLevel[] levels = new ProgressionLevel[LevelCount];
        for (int i = 0; i < LevelCount; i++)
            levels[i] = DefaultLevel(i + 1);
        return levels;
    }

    // Рабочий бюджет таблицы наград Командира на 99 повышений (канон v1.77
    // §27.12.7): значимая особенность каждые 3 уровня (33); остальные 66
    // уровней равномерно чередуют компетенцию (18), малую особенность (26),
    // боевое улучшение (12) и характеристику (10).
    public static readonly LevelReward[] HeroRewardBudgetKinds =
        { LevelReward.Competency, LevelReward.MinorFeature, LevelReward.CombatStat, LevelReward.Quality };
    public static readonly int[] HeroRewardBudgetCounts = { 18, 26, 12, 10 };

    // Индекс — номер уровня (0 и 1 — None).
    public static LevelReward[] DefaultHeroRewards()
    {
        LevelReward[] rewards = new LevelReward[LevelCount + 1];
        List<int> plain = new List<int>();
        for (int level = 2; level <= LevelCount; level++)
        {
            if (level % 3 == 0)
                rewards[level] = LevelReward.MajorFeature;
            else
                plain.Add(level);
        }
        int total = 0;
        foreach (int count in HeroRewardBudgetCounts)
            total += count;
        int[] assigned = new int[HeroRewardBudgetCounts.Length];
        for (int i = 0; i < plain.Count; i++)
        {
            // Наибольший недобор к равномерной доле; при равенстве — порядок
            // списка (компетенция первой).
            int best = -1;
            double bestDeficit = double.MinValue;
            for (int kind = 0; kind < HeroRewardBudgetCounts.Length; kind++)
            {
                if (assigned[kind] >= HeroRewardBudgetCounts[kind])
                    continue;
                double deficit = (double)HeroRewardBudgetCounts[kind] * (i + 1) / Math.Max(1, total) - assigned[kind];
                if (deficit > bestDeficit + 1e-9)
                {
                    bestDeficit = deficit;
                    best = kind;
                }
            }
            if (best < 0)
                break;
            assigned[best]++;
            rewards[plain[i]] = HeroRewardBudgetKinds[best];
        }
        return rewards;
    }

    public static ProgressionLevel[] CreateDefaultHeroLevels()
    {
        ProgressionLevel[] levels = CreateDefaultLevels();
        LevelReward[] rewards = DefaultHeroRewards();
        for (int i = 0; i < LevelCount; i++)
        {
            levels[i].Reward = rewards[i + 1];
            levels[i].Choice = levels[i].Reward == LevelReward.MajorFeature;
        }
        return levels;
    }
}

public sealed class ProgressionRules
{
    public const string HeroProfileId = "hero";

    private static ProgressionRules current;

    public static ProgressionRules Current
    {
        get => current ?? (current = CreateDefault());
        set => current = value;
    }

    // Боевой банк (§27.2): доля участия, остальное — реальный вклад.
    public int ParticipationPercent = 60;
    public int RetreatBankPercent = 50;
    // Повтор боя против того же состава: 1-й, 2-й, 3-й… раз.
    public int[] RepeatBattlePercents = { 100, 50, 25, 10, 5 };

    // «Цена» противника по характеристикам, если в карте уровня не задана.
    public int EnemyHitPointWeight = 5;
    public int EnemyStatWeight = 10;

    // ПР-12Ж [РАБОЧЕЕ]: подвижность, ранний ход, дальность и боевые теги
    // тоже делают противника опаснее. Считается превышение над базой.
    public int EnemyMovementWeight = 5;
    public int EnemyInitiativeWeight = 3;
    public int EnemyRangeWeight = 10;
    public int EnemyCombatTagWeight = 15;
    public int EnemyBaseMovement = 3;
    public int EnemyBaseInitiative = 3;
    public int EnemyBaseRange = 1;
    public string[] EnemyCombatTagIds = { "combat.ranged", "role.defender", "trait.armored", "trait.human_slayer", "trait.beast_slayer" };

    // Канон v1.77 §27.12.4: пассивная проверка без броска — база 7, при
    // преимуществе 8, при помехе 5 (округлённые ожидания D12) [РАБОЧЕЕ].
    public int PassiveBase = 7;
    public int PassiveAdvantageBase = 8;
    public int PassiveDisadvantageBase = 5;

    // Канон v1.77 §27.12.6: освоенная боевая компетенция в своём контексте —
    // +1 к атаке (оружие) или к защите (щит) [РАБОЧЕЕ].
    public int CompetencyAttackBonus = 1;
    public int CompetencyDefenseBonus = 1;

    // Канон v1.77 §27.12.3: «Наставник» — прибавка к опыту бойцов в походе.
    public int MentorExperiencePercent = 10;

    // Канон v1.77 §27.12.7: потолки роста Командира от уровней [РАБОЧЕЕ].
    public int LevelQualityCap = 3;
    public int LevelHitPointStep = 2;
    public int LevelHitPointCap = 10;
    public int LevelAttackCap = 2;
    public int LevelDefenseCap = 2;
    public int LevelDamageCap = 1;
    public int LevelInitiativeCap = 1;
    public int LevelMovementCap = 1;

    // Источники общего опыта вне боя.
    public int ExplorationExperience = 30;
    public int EncounterReactionExperience;
    public int EncounterMicroExperience;
    public int EncounterShortExperience = 20;
    public int EncounterStandardExperience = 40;
    public int EncounterComplexExperience = 80;
    public int EncounterQuestSeedExperience = 30;

    // Нейтральный вариант выбора «Крепость тела».
    public int ToughnessHitPoints = 2;
    public int MaxToughnessChoices = 3;

    // Показ выбора развития: 3 → 4 → … → 35 карточек (каталог §0.1).
    public int FirstChoiceOptions = 3;
    public int ChoiceOptionsGrowth = 1;
    public int MaxChoiceOptions = 35;

    // 12Е-8: следы развития — сколько разных боёв до «замечено» и
    // «характерно» (решение автора 28.09.2026, числа рабочие).
    public int TraceNoticedSituations = 1;
    public int TraceCharacteristicSituations = 3;

    private readonly Dictionary<string, ProgressionProfile> profiles = new Dictionary<string, ProgressionProfile>(StringComparer.Ordinal);

    public IEnumerable<ProgressionProfile> Profiles => profiles.Values;

    public void SetProfile(ProgressionProfile profile)
    {
        if (profile == null || string.IsNullOrWhiteSpace(profile.Id))
            throw new ArgumentException("У профиля развития должен быть ID.", nameof(profile));
        profiles[profile.Id] = profile;
    }

    public bool HasProfile(string id)
    {
        return !string.IsNullOrEmpty(id) && profiles.ContainsKey(id);
    }

    // Профиль типа; для неизвестного типа — профиль по умолчанию (создаётся
    // один раз и дальше тот же).
    public ProgressionProfile GetProfile(string id)
    {
        string key = string.IsNullOrWhiteSpace(id) ? "default" : id;
        if (profiles.TryGetValue(key, out ProgressionProfile profile))
            return profile;
        profile = CreateDefaultProfile(key);
        profiles[key] = profile;
        return profile;
    }

    public static ProgressionRules CreateDefault()
    {
        ProgressionRules rules = new ProgressionRules();
        rules.SetProfile(CreateDefaultProfile(HeroProfileId));
        foreach (string id in new[] { "guard", "archer", "healer", "spearman", "scout", "militia" })
            rules.SetProfile(CreateDefaultProfile(id));
        return rules;
    }

    // Профиль по умолчанию: рабочая кривая. Командир получает таблицу наград
    // по уровням; у бойцов компетенций нет (канон v1.77 §27.12.3) — выбор
    // каждые 3 уровня (особенность или крепость тела).
    public static ProgressionProfile CreateDefaultProfile(string id)
    {
        ProgressionProfile profile = new ProgressionProfile { Id = id ?? string.Empty };
        if (id == HeroProfileId)
        {
            profile.DisplayName = "Командир";
            profile.Levels = ProgressionProfile.CreateDefaultHeroLevels();
        }
        else if (id == "spearman")
        {
            profile.MeleeCompetencyId = NarrativeCompetencyIds.Spearcraft;
        }
        return profile;
    }
}

// Перечни качеств, особенностей и компетенций с названиями и описаниями.
public sealed class QualityCatalogEntry
{
    public HeroQuality Quality;
    public string Name = string.Empty;
    public string Description = string.Empty;
}

public sealed class CompetencyCatalogEntry
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public string Description = string.Empty;
    // Чем помогает освоенная компетенция (показывается в карточке героя).
    public string Effect = string.Empty;
    // Связанная характеристика — для перевода старых требований ступени
    // особенностей (канон v1.77 §27.12.8) и подсказок.
    public HeroQuality Quality;
}

public sealed class ProgressionCatalog
{
    private static ProgressionCatalog current;

    public static ProgressionCatalog Current
    {
        get => current ?? (current = CreateDefault());
        set => current = value;
    }

    public readonly List<QualityCatalogEntry> Qualities = new List<QualityCatalogEntry>();
    public readonly List<TraitCatalogEntry> Traits = new List<TraitCatalogEntry>();
    public readonly List<CompetencyCatalogEntry> Competencies = new List<CompetencyCatalogEntry>();

    public QualityCatalogEntry FindQuality(HeroQuality quality)
    {
        foreach (QualityCatalogEntry entry in Qualities)
        {
            if (entry != null && entry.Quality == quality)
                return entry;
        }
        return null;
    }

    public TraitCatalogEntry FindTrait(string id)
    {
        foreach (TraitCatalogEntry entry in Traits)
        {
            if (entry != null && entry.Id == id)
                return entry;
        }
        return null;
    }

    public CompetencyCatalogEntry FindCompetency(string id)
    {
        foreach (CompetencyCatalogEntry entry in Competencies)
        {
            if (entry != null && entry.Id == id)
                return entry;
        }
        return null;
    }

    public static ProgressionCatalog CreateDefault()
    {
        ProgressionCatalog catalog = new ProgressionCatalog();
        AddQuality(catalog, HeroQuality.Strength, "Сила", "Физическое воздействие.");
        AddQuality(catalog, HeroQuality.Dexterity, "Сноровка", "Координация, точность и скорость.");
        AddQuality(catalog, HeroQuality.Fortitude, "Стойкость", "Здоровье и физические лишения.");
        AddQuality(catalog, HeroQuality.Instinct, "Чутьё", "Наблюдение, следы и опасность.");
        AddQuality(catalog, HeroQuality.Judgment, "Суждение", "Анализ, планирование и интерпретация.");
        AddQuality(catalog, HeroQuality.Character, "Характер", "Сила личности, влияние и сопротивление давлению.");

        // Рабочий каталог особенностей, приёмов и приказов
        // (FEATURES_REFERENCES_ADAPTATION.md) и прежние особенности игры.
        ProgressionFeatureDefaults.AddTo(catalog.Traits);

        // Первый базовый каталог компетенций — канон v1.49 §27.11.
        AddCompetency(catalog, NarrativeCompetencyIds.Fieldcraft, "Следопытство", "Читать следы и изменения местности.", HeroQuality.Instinct);
        AddCompetency(catalog, NarrativeCompetencyIds.Stealth, "Скрытное движение", "Незаметно двигаться, наблюдать и выбирать подход.", HeroQuality.Dexterity);
        AddCompetency(catalog, NarrativeCompetencyIds.Hunting, "Охота", "Понимать зверя и добывать его.", HeroQuality.Instinct);
        AddCompetency(catalog, NarrativeCompetencyIds.Craft, "Ремесло", "Разобраться, как сделана вещь или механизм, починить или обойти проблему.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Healing, "Лечение", "Помощь раненым и больным.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Household, "Хозяйство", "Практическое знание жизни поселения.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Trade, "Торговое дело", "Понимать ценность, дефицит и движение вещей.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Negotiation, "Переговоры", "Добиваться решения через разговор.", HeroQuality.Character);
        AddCompetency(catalog, NarrativeCompetencyIds.CustomAndLaw, "Обычай и право", "Понимать человеческие правила, обязательства и принятый порядок.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Lore, "Предания", "Работать с устной памятью людей.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Rites, "Обрядовое знание", "Понимать устройство обрядовых действий и табу.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.ChoppingWeapons, "Рубящее оружие", "Владение топорами, мечами и близкими по принципу видами оружия.", HeroQuality.Strength);
        AddCompetency(catalog, NarrativeCompetencyIds.Shooting, "Стрельба", "Владение дистанционным оружием.", HeroQuality.Dexterity);
        AddCompetency(catalog, NarrativeCompetencyIds.ShieldAndLine, "Щит и строй", "Защищаться не только самому, но и как часть группы.", HeroQuality.Fortitude);
        AddCompetency(catalog, NarrativeCompetencyIds.Herbalism, "Травничество", "Понимать свойства растений, природных веществ и следы их воздействия.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Spearcraft, "Копейное дело", "Владение копьями и родственными видами оружия.", HeroQuality.Strength);
        AddCompetency(catalog, NarrativeCompetencyIds.Observation, "Наблюдательность", "Замечать значимые детали в людях, предметах и обстановке.", HeroQuality.Instinct);
        AddCompetency(catalog, NarrativeCompetencyIds.Insight, "Проницательность", "Понимать скрытый смысл, причины, связи и несоответствия.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Fishing, "Рыбацкое дело", "Знать воду как источник промысла: рыбу, снасти, места лова, необычный улов.", HeroQuality.Instinct);
        AddCompetency(catalog, NarrativeCompetencyIds.Forestry, "Лесное дело", "Понимать лес как место труда, ресурсов и опасностей.", HeroQuality.Fortitude);
        AddCompetency(catalog, NarrativeCompetencyIds.Livestock, "Скотное дело", "Понимать домашних животных, их состояние, поведение и роль в хозяйстве.", HeroQuality.Instinct);
        AddCompetency(catalog, NarrativeCompetencyIds.Farming, "Земельное дело", "Понимать поля, почву, урожай и последствия изменений земли или воды.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Building, "Строительное дело", "Разбираться в больших сооружениях, их повреждениях и восстановлении.", HeroQuality.Judgment);
        AddCompetency(catalog, NarrativeCompetencyIds.Investigation, "Расследование", "Связывать отдельные факты в последовательность событий и проверяемую версию.", HeroQuality.Judgment);

        // Канон v1.77 §27.12.8: требования ступеней → освоенные компетенции.
        foreach (TraitCatalogEntry trait in catalog.Traits)
        {
            FeatureRequirementMigration.Convert(trait, catalog);
            trait.Major = FeatureRequirementMigration.DefaultMajor(trait);
        }
        return catalog;
    }

    private static void AddQuality(ProgressionCatalog catalog, HeroQuality quality, string name, string description)
    {
        catalog.Qualities.Add(new QualityCatalogEntry { Quality = quality, Name = name, Description = description });
    }

    private static void AddCompetency(ProgressionCatalog catalog, string id, string name, string description, HeroQuality quality)
    {
        catalog.Competencies.Add(new CompetencyCatalogEntry
        {
            Id = id, Name = name, Description = description, Quality = quality, Effect = DefaultEffect(id)
        });
    }

    // Эффект освоенной компетенции по канону v1.77 §27.12.4–27.12.6.
    public static string DefaultEffect(string competencyId)
    {
        const string checks = "Преимущество в проверках, где она применима (больший из двух D12).";
        switch (competencyId)
        {
            case NarrativeCompetencyIds.ChoppingWeapons:
            case NarrativeCompetencyIds.Spearcraft:
            case NarrativeCompetencyIds.Shooting:
                return checks + " В бою +1 к атаке с подходящим оружием в руке.";
            case NarrativeCompetencyIds.ShieldAndLine:
                return checks + " В бою +1 к защите со щитом.";
            default:
                return checks;
        }
    }
}
