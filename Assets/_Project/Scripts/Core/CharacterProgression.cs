using System;
using System.Collections.Generic;

// Канон v1.48 §27 с моделью v1.77 §27.12: общий уровень 1–100 отмечает
// уникально пережитое. Компетенции есть только у Командира и бывают лишь
// освоены (HeroProfileData); ступеней, практики и потолков нет. Командир на
// каждом уровне таблицы наград выбирает награду её категории; боец — каждые
// 3 уровня (особенность или крепость тела).

[Serializable]
public sealed class PersonProgressionData
{
    public string PersonId = string.Empty;
    public int Level = 1;

    // С каким уровнем человек пришёл (§27.8): выборы до него — часть
    // биографии, а не долг перед игроком.
    public int StartingLevel = 1;

    // Весь накопленный общий опыт.
    public int Experience;

    public int ChoicesTaken;
    public int ToughnessChoices;
    // ID взятых вариантов («quality:Strength», «combat:attack», «learn:…»):
    // по ним считаются потолки роста от уровней.
    public List<string> ChosenOptionIds = new List<string>();

    // Особенности с рангом и источником (12Е-2, CharacterFeatureService).
    public List<PersonFeatureData> Features = new List<PersonFeatureData>();

    // Следы развития (12Е-8, ProgressionTraces): какие ситуации засчитаны.
    public List<PersonTraceData> Traces = new List<PersonTraceData>();

    public int CountChosen(string optionId)
    {
        int count = 0;
        if (ChosenOptionIds == null)
            return 0;
        foreach (string id in ChosenOptionIds)
        {
            if (id == optionId)
                count++;
        }
        return count;
    }
}

// Счётчик повторов одного и того же содержания (одинаковый состав врагов)
// — для антифарма §27.4.
[Serializable]
public sealed class ProgressionRepeatData
{
    public string Key = string.Empty;
    public int Count;
}

[Serializable]
public sealed class ProgressionStateData
{
    public List<PersonProgressionData> People = new List<PersonProgressionData>();

    // Применённые источники опыта «источник|человек»: сохранение, загрузка
    // и повтор текста не дублируют опыт (§25.4).
    public List<string> AppliedSources = new List<string>();

    public List<ProgressionRepeatData> Repeats = new List<ProgressionRepeatData>();

    // 12Е-4: особенности и их пределы. Эпохи растут с каждым выходом в поход
    // и каждой ночёвкой — на них держатся «1/поход» и «до лагеря».
    public int ExpeditionEpoch;
    public int CampEpoch;
    public List<FeatureUseData> FeatureUses = new List<FeatureUseData>();
    // Ключи уже обработанных событий: повтор не срабатывает дважды.
    public List<string> HandledFeatureEvents = new List<string>();
    // Последние сработавшие особенности — для показа игроку.
    public List<FeatureActivation> RecentFeatureActivations = new List<FeatureActivation>();
    // 12Е-7: номер последнего срабатывания (растёт, не сбрасывается).
    public int FeatureActivationSequence;

    // 12Е-5: отложенные эффекты особенностей (переброс или +1 следующей
    // проверке, отпереть проверку после нового сведения) и счётчик сцен.
    public List<FeaturePendingData> FeaturePendings = new List<FeaturePendingData>();
    public int SceneCounter;
}

public sealed class ExperienceGain
{
    public string PersonId;
    public string DisplayName;
    public int Amount;
    public int OldLevel;
    public int NewLevel;
    public bool NewChoiceAvailable;
}

public enum DevelopmentOptionKind
{
    // Освоить компетенцию (только Командир).
    Learn,
    // Крепость тела, немного здоровья (бойцы; строго ограничено).
    Toughness,
    // Особенность из каталога (12Е-3): новая или следующий ранг.
    Feature,
    // +1 к характеристике (Командир, не больше потолка от уровней).
    Quality,
    // Боевое улучшение (Командир, в пределах потолков от уровней).
    CombatStat,
    // Запасной вариант, когда у категории нет кандидатов и все потолки
    // достигнуты: уровень засчитан без прибавки.
    Path
}

// Боевое улучшение от уровней Командира (канон v1.77 §27.12.7).
public enum LevelCombatStat
{
    HitPoints,
    Attack,
    Defense,
    Damage,
    Initiative,
    Movement
}

public sealed class DevelopmentOption
{
    public string Id;
    public DevelopmentOptionKind Kind;
    public string CompetencyId;
    public string FeatureId;
    public int FeatureRank;
    public HeroQuality Quality;
    public LevelCombatStat CombatStat;
    public string Title;
    public string Description;
    public bool IsPersonal;
    // Показан, но закрыт: причина в BlockReason (окно повышения уровня).
    public bool Locked;
    public string BlockReason = string.Empty;
}

// Числа прогрессии берутся из действующих правил «Базы развития»
// (ProgressionRules.Current; без базы — рабочие значения по умолчанию
// [РАБОЧЕЕ]). Утверждены потолок 100, выбор каждые 3 уровня и банк 60/40.
public static class CharacterProgression
{
    public const int MaxLevel = ProgressionProfile.LevelCount;

    private static ProgressionRules Rules => ProgressionRules.Current;

    public static int ParticipationPercent => Rules.ParticipationPercent;
    public static int RetreatBankPercent => Rules.RetreatBankPercent;
    public static int ExplorationExperience => Rules.ExplorationExperience;
    public static int ToughnessHitPoints => Rules.ToughnessHitPoints;
    public static int MaxToughnessChoices => Rules.MaxToughnessChoices;

    // Сколько вариантов на показе выбора: первый — 3, каждый следующий этому
    // же человеку на 1 больше, не больше 35 (правила каталога §0.1).
    public static int ChoiceOptionCount(int choicesTaken)
    {
        int first = Math.Max(1, Rules.FirstChoiceOptions);
        int count = first + Math.Max(0, choicesTaken) * Math.Max(0, Rules.ChoiceOptionsGrowth);
        return Math.Max(first, Math.Min(Math.Max(first, Rules.MaxChoiceOptions), count));
    }

    // Кривая Командира (профиль «hero»). У каждого типа персонажа — своя
    // карта развития: ProgressionRules.Current.GetProfile(id).
    public static int ExperienceToNextLevel(int level)
    {
        return Rules.GetProfile(ProgressionRules.HeroProfileId).ExperienceToNextLevel(level);
    }

    public static int TotalExperienceForLevel(int level)
    {
        return Rules.GetProfile(ProgressionRules.HeroProfileId).TotalExperienceForLevel(level);
    }

    public static int LevelForExperience(int experience)
    {
        return Rules.GetProfile(ProgressionRules.HeroProfileId).LevelForExperience(experience);
    }

    public static int RepeatBattlePercent(int previousCount)
    {
        int[] percents = Rules.RepeatBattlePercents;
        if (percents == null || percents.Length == 0)
            return 100;
        int index = Math.Max(0, Math.Min(percents.Length - 1, previousCount));
        return percents[index];
    }

    // «Цена» противника по характеристикам, если карта уровня её не задаёт.
    // Без хода, инициативы, дальности и тегов — как у базового противника.
    public static int EnemyExperience(int maxHitPoints, int attack, int defense, int damage)
    {
        return EnemyExperience(maxHitPoints, attack, defense, damage, 0, 0, 0, null);
    }

    // ПР-12Ж: ход, инициатива и дальность выше базы и каждый боевой тег
    // добавляют к цене. 0 — «не известно», считается базой.
    public static int EnemyExperience(int maxHitPoints, int attack, int defense, int damage,
        int movement, int initiative, int attackRange, IEnumerable<string> tagIds)
    {
        return EnemyExperience(Rules, new UnitCombatStats
        {
            MaxHitPoints = maxHitPoints, Attack = attack, Defense = defense, Damage = damage,
            Movement = movement, Initiative = initiative, AttackRange = attackRange
        }, tagIds);
    }

    // С явными правилами — для окна Базы развития, где правила ещё не
    // назначены в Current.
    public static int EnemyExperience(ProgressionRules rules, UnitCombatStats stats, IEnumerable<string> tagIds)
    {
        rules = rules ?? Rules;
        int maxHitPoints = stats.MaxHitPoints, attack = stats.Attack, defense = stats.Defense, damage = stats.Damage;
        int movement = stats.Movement, initiative = stats.Initiative, attackRange = stats.AttackRange;
        int value = rules.EnemyHitPointWeight * maxHitPoints + rules.EnemyStatWeight * (attack + defense + damage);
        value += rules.EnemyMovementWeight * Math.Max(0, movement - rules.EnemyBaseMovement);
        value += rules.EnemyInitiativeWeight * Math.Max(0, initiative - rules.EnemyBaseInitiative);
        value += rules.EnemyRangeWeight * Math.Max(0, attackRange - rules.EnemyBaseRange);
        if (tagIds != null && rules.EnemyCombatTagIds != null)
        {
            HashSet<string> combatTags = new HashSet<string>(rules.EnemyCombatTagIds, StringComparer.Ordinal);
            HashSet<string> counted = new HashSet<string>(StringComparer.Ordinal);
            foreach (string tagId in tagIds)
            {
                if (tagId != null && combatTags.Contains(tagId) && counted.Add(tagId))
                    value += rules.EnemyCombatTagWeight;
            }
        }
        return Math.Max(0, value);
    }
}
