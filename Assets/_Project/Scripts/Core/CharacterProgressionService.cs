using System;
using System.Collections.Generic;
using System.Linq;

// Команды единой прогрессии (канон v1.48 §27). Прогрессируют Командир и
// постоянные бойцы (GameState.Fighters); свита и прочие жители — нет.
public static class CharacterProgressionService
{
    private const string SourceSeparator = "|";

    public static ProgressionStateData EnsureState(GameState state)
    {
        if (state == null)
            throw new ArgumentNullException(nameof(state));
        if (state.Progression == null)
            state.Progression = new ProgressionStateData();
        ProgressionStateData progression = state.Progression;
        if (progression.People == null)
            progression.People = new List<PersonProgressionData>();
        if (progression.AppliedSources == null)
            progression.AppliedSources = new List<string>();
        if (progression.Repeats == null)
            progression.Repeats = new List<ProgressionRepeatData>();
        if (progression.FeatureUses == null)
            progression.FeatureUses = new List<FeatureUseData>();
        if (progression.HandledFeatureEvents == null)
            progression.HandledFeatureEvents = new List<string>();
        if (progression.RecentFeatureActivations == null)
            progression.RecentFeatureActivations = new List<FeatureActivation>();
        if (progression.FeaturePendings == null)
            progression.FeaturePendings = new List<FeaturePendingData>();

        CommanderData hero = state.GetSelectedCommander();
        if (hero != null)
            Get(state, hero.Id);
        if (state.Fighters != null)
        {
            foreach (FighterData fighter in state.Fighters)
            {
                if (fighter != null)
                    Get(state, fighter.Id);
            }
        }
        return progression;
    }

    public static bool IsProgressing(GameState state, string personId)
    {
        if (state == null || string.IsNullOrEmpty(personId))
            return false;
        CommanderData hero = state.GetSelectedCommander();
        return (hero != null && hero.Id == personId) || FindFighter(state, personId) != null;
    }

    // Запись человека; создаётся при первом обращении с уровнем, с которым
    // он пришёл (FighterData.Level — биография, §27.8).
    public static PersonProgressionData Get(GameState state, string personId)
    {
        if (!IsProgressing(state, personId))
            return null;
        if (state.Progression == null)
            state.Progression = new ProgressionStateData();
        if (state.Progression.People == null)
            state.Progression.People = new List<PersonProgressionData>();

        foreach (PersonProgressionData existing in state.Progression.People)
        {
            if (existing != null && existing.PersonId == personId)
                return existing;
        }

        FighterData data = FindPersonData(state, personId);
        ProgressionProfile profile = ProfileFor(state, personId);
        int startingLevel = Math.Max(1, Math.Min(CharacterProgression.MaxLevel,
            Math.Max(data != null ? data.Level : 1, profile.StartingLevel)));
        PersonProgressionData record = new PersonProgressionData
        {
            PersonId = personId,
            Level = startingLevel,
            StartingLevel = startingLevel,
            Experience = profile.TotalExperienceForLevel(startingLevel)
        };
        state.Progression.People.Add(record);
        GrantStartingCompetencies(state, record, profile);
        SyncDisplayedLevel(state, record);
        return record;
    }

    // Профиль развития человека: Командир — «hero», боец — его тип из Базы
    // существ (карта уровней, выборы, стартовые умения, оружие).
    public static ProgressionProfile ProfileFor(GameState state, string personId)
    {
        ProgressionRules rules = ProgressionRules.Current;
        if (IsHero(state, personId))
            return rules.GetProfile(ProgressionRules.HeroProfileId);
        ResidentState resident = PeopleService.Find(state, personId);
        string unitTypeId = resident != null && !string.IsNullOrEmpty(resident.UnitTypeId)
            ? resident.UnitTypeId
            : FindFighter(state, personId)?.UnitTypeId;
        return rules.GetProfile(unitTypeId);
    }

    // ----------------------------------------------------------------
    // Общий опыт
    // ----------------------------------------------------------------

    public static bool WasApplied(GameState state, string sourceId, string personId)
    {
        return state?.Progression?.AppliedSources != null &&
               state.Progression.AppliedSources.Contains(sourceId + SourceSeparator + personId);
    }

    // Один источник — один раз на человека (§25.4). Null — ничего не дано.
    public static ExperienceGain AwardExperience(GameState state, string personId, string sourceId, int amount)
    {
        if (state == null)
            throw new ArgumentNullException(nameof(state));
        if (string.IsNullOrWhiteSpace(sourceId))
            throw new ArgumentException("У источника опыта должен быть устойчивый ID.", nameof(sourceId));

        PersonProgressionData record = Get(state, personId);
        if (record == null || WasApplied(state, sourceId, personId))
            return null;
        ResidentState resident = PeopleService.Find(state, personId);
        if (resident != null && !resident.IsAlive)
            return null;
        ProgressionProfile profile = ProfileFor(state, personId);
        if (!profile.Progresses)
            return null;

        state.Progression.AppliedSources.Add(sourceId + SourceSeparator + personId);
        if (amount <= 0)
            return null;
        // Канон v1.77 §27.12.3: «Наставник» прибавляет бойцу долю опыта.
        amount += FeatureImplementationsFirstBatch.MentorBonus(state, personId, amount);

        int oldLevel = record.Level;
        int pendingBefore = PendingChoices(state, personId);
        int cap = profile.TotalExperienceForLevel(CharacterProgression.MaxLevel);
        int before = record.Experience;
        record.Experience = Math.Min(cap, record.Experience + amount);
        record.Level = Math.Max(record.Level, profile.LevelForExperience(record.Experience));
        SyncDisplayedLevel(state, record);
        int gained = record.Experience - before;
        if (gained <= 0)
            return null;

        return new ExperienceGain
        {
            PersonId = personId,
            DisplayName = DisplayName(state, personId),
            Amount = gained,
            OldLevel = oldLevel,
            NewLevel = record.Level,
            NewChoiceAvailable = PendingChoices(state, personId) > pendingBefore
        };
    }

    // Одно пережитое всеми, кто был рядом: каждый получает свой опыт.
    public static List<ExperienceGain> AwardShared(GameState state, string sourceId, int amount, IEnumerable<string> personIds)
    {
        List<ExperienceGain> gains = new List<ExperienceGain>();
        if (personIds == null)
            return gains;
        foreach (string personId in personIds.Distinct())
        {
            ExperienceGain gain = AwardExperience(state, personId, sourceId, amount);
            if (gain != null)
                gains.Add(gain);
        }
        return gains;
    }

    // Кто сейчас в пути рядом с героем: герой и живые бойцы похода (свита не
    // прогрессирует). ПР-12К: ждущий в лагере у поселения не участвует в
    // том, что происходит внутри, — ни опытом, ни особенностями.
    public static List<string> PartyPersonIds(GameState state)
    {
        List<string> ids = new List<string>();
        CommanderData hero = state?.GetSelectedCommander();
        if (hero != null)
            ids.Add(hero.Id);
        if (state != null && state.HasActiveExpedition && state.ActiveExpedition.FighterIds != null)
        {
            foreach (string fighterId in state.ActiveExpedition.FighterIds)
            {
                ResidentState resident = PeopleService.Find(state, fighterId);
                if ((resident == null || resident.IsAlive) && IsProgressing(state, fighterId) &&
                    !PartyPresence.IsWaitingInCamp(state, fighterId))
                    ids.Add(fighterId);
            }
        }
        return ids;
    }

    // Опыт внутри текущего уровня: сколько набрано и сколько нужно.
    public static void GetLevelProgress(GameState state, PersonProgressionData record, out int current, out int required)
    {
        current = 0;
        required = 0;
        if (record == null || record.Level >= CharacterProgression.MaxLevel)
            return;
        ProgressionProfile profile = ProfileFor(state, record.PersonId);
        current = Math.Max(0, record.Experience - profile.TotalExperienceForLevel(record.Level));
        required = profile.ExperienceToNextLevel(record.Level);
    }

    // ----------------------------------------------------------------
    // Компетенции (канон v1.77 §27.12.2): только у Командира, освоена/нет
    // ----------------------------------------------------------------

    public static bool IsCompetencyMastered(GameState state, string personId, string competencyId)
    {
        CommanderData hero = state?.GetSelectedCommander();
        return hero != null && hero.Id == personId && hero.HeroProfile != null &&
               hero.HeroProfile.IsCompetencyMastered(competencyId);
    }

    // Освоить компетенцию (выбор уровня, обучение, событие). Повторно не
    // выдаётся: false — уже освоена, это не Командир или ID неизвестен.
    public static bool MasterCompetency(GameState state, string personId, string competencyId)
    {
        CommanderData hero = state?.GetSelectedCommander();
        if (hero == null || hero.Id != personId || !NarrativeCompetencyIds.IsKnown(competencyId))
            return false;
        if (hero.HeroProfile == null)
            hero.HeroProfile = new HeroProfileData();
        if (hero.HeroProfile.IsCompetencyMastered(competencyId))
            return false;
        hero.HeroProfile.SetCompetencyMastered(competencyId, true);
        return true;
    }

    // Переключатель для авторского редактора и отладки; в игре игрок
    // освоение сам не снимает.
    public static void SetCompetencyMastered(GameState state, string personId, string competencyId, bool mastered)
    {
        CommanderData hero = state?.GetSelectedCommander();
        if (hero == null || hero.Id != personId || string.IsNullOrWhiteSpace(competencyId))
            return;
        if (hero.HeroProfile == null)
            hero.HeroProfile = new HeroProfileData();
        hero.HeroProfile.SetCompetencyMastered(competencyId, mastered);
    }

    // Освоенные компетенции человека в порядке каталога (у бойцов — пусто).
    public static List<string> KnownCompetencies(GameState state, string personId)
    {
        List<string> result = new List<string>();
        foreach (string competencyId in NarrativeCompetencyIds.Known)
        {
            if (IsCompetencyMastered(state, personId, competencyId))
                result.Add(competencyId);
        }
        return result;
    }

    // Какая компетенция владения оружием подходит удару этого человека.
    public static string WeaponCompetencyFor(GameState state, string personId, bool rangedAttack)
    {
        ProgressionProfile profile = ProfileFor(state, personId);
        string competencyId = rangedAttack ? profile.RangedCompetencyId : profile.MeleeCompetencyId;
        if (!string.IsNullOrWhiteSpace(competencyId))
            return competencyId;
        return rangedAttack ? NarrativeCompetencyIds.Shooting : NarrativeCompetencyIds.ChoppingWeapons;
    }

    // ----------------------------------------------------------------
    // Выбор развития. Командир — на каждом уровне таблицы наград (канон
    // v1.77 §27.12.7), боец — на уровнях выбора (каждые 3).
    // ----------------------------------------------------------------

    public static int PendingChoices(GameState state, string personId)
    {
        PersonProgressionData record = Get(state, personId);
        if (record == null)
            return 0;
        int earned = ProfileFor(state, personId).CountChoiceLevels(record.StartingLevel, record.Level);
        return Math.Max(0, earned - record.ChoicesTaken);
    }

    // Уровень ближайшего невзятого выбора (0 — выбора нет).
    public static int PendingChoiceLevel(GameState state, string personId)
    {
        PersonProgressionData record = Get(state, personId);
        if (record == null || PendingChoices(state, personId) <= 0)
            return 0;
        return ProfileFor(state, personId).NthChoiceLevel(record.StartingLevel, record.ChoicesTaken + 1);
    }

    public static LevelReward PendingReward(GameState state, string personId)
    {
        int level = PendingChoiceLevel(state, personId);
        return level > 0 ? ProfileFor(state, personId).RewardAt(level) : LevelReward.None;
    }

    // Доступные варианты текущего выбора (их можно взять).
    public static List<DevelopmentOption> GetChoiceOptions(GameState state, string personId)
    {
        return GetChoicePresentation(state, personId).Where(option => !option.Locked).ToList();
    }

    // Все варианты для окна повышения: доступные и закрытые с причиной.
    public static List<DevelopmentOption> GetChoicePresentation(GameState state, string personId)
    {
        List<DevelopmentOption> options = new List<DevelopmentOption>();
        PersonProgressionData record = Get(state, personId);
        if (record == null || PendingChoices(state, personId) <= 0)
            return options;
        if (!IsHero(state, personId))
            return FighterOptions(state, personId, record);

        LevelReward reward = PendingReward(state, personId);
        foreach (LevelReward category in FallbackChain(reward))
        {
            List<DevelopmentOption> built = HeroOptions(state, personId, record, category);
            if (!built.Any(option => !option.Locked))
                continue;
            if (category != reward)
            {
                foreach (DevelopmentOption option in built)
                    option.Description = "Замена: у награды «" + RewardLabel(reward) + "» сейчас нет доступных вариантов. " + option.Description;
                // Закрытые варианты исходной категории тоже видны: игрок
                // понимает, что откроется позже.
                built.AddRange(HeroOptions(state, personId, record, reward).Where(option => option.Locked));
            }
            return built;
        }
        options.Add(new DevelopmentOption
        {
            Id = "path",
            Kind = DevelopmentOptionKind.Path,
            Title = "Пройденный путь",
            Description = "Все доступные награды уровня уже взяты до предела. Уровень засчитан; следующий принесёт новое."
        });
        return options;
    }

    public static string RewardLabel(LevelReward reward)
    {
        switch (reward)
        {
            case LevelReward.MajorFeature: return "Значимая особенность";
            case LevelReward.MinorFeature: return "Малая особенность";
            case LevelReward.Competency: return "Освоение компетенции";
            case LevelReward.CombatStat: return "Боевое улучшение";
            case LevelReward.Quality: return "Характеристика";
            default: return "Без награды";
        }
    }

    // Чем заменить награду без кандидатов (канон v1.77 §27.12.7).
    private static IEnumerable<LevelReward> FallbackChain(LevelReward reward)
    {
        yield return reward;
        switch (reward)
        {
            case LevelReward.MajorFeature:
                yield return LevelReward.MinorFeature;
                yield return LevelReward.CombatStat;
                yield return LevelReward.Quality;
                break;
            case LevelReward.Competency:
                yield return LevelReward.MinorFeature;
                yield return LevelReward.CombatStat;
                yield return LevelReward.Quality;
                break;
            case LevelReward.MinorFeature:
                yield return LevelReward.CombatStat;
                yield return LevelReward.Quality;
                break;
            case LevelReward.CombatStat:
                yield return LevelReward.Quality;
                yield return LevelReward.MinorFeature;
                break;
            case LevelReward.Quality:
                yield return LevelReward.CombatStat;
                yield return LevelReward.MinorFeature;
                break;
        }
    }

    private static List<DevelopmentOption> HeroOptions(GameState state, string personId, PersonProgressionData record, LevelReward category)
    {
        switch (category)
        {
            case LevelReward.Competency: return CompetencyOptions(state, personId);
            case LevelReward.Quality: return QualityOptions(state, record);
            case LevelReward.CombatStat: return CombatOptions(record);
            case LevelReward.MajorFeature: return FeatureOptions(state, personId, record, major: true);
            case LevelReward.MinorFeature: return FeatureOptions(state, personId, record, major: false);
            default: return new List<DevelopmentOption>();
        }
    }

    private static List<DevelopmentOption> CompetencyOptions(GameState state, string personId)
    {
        ProgressionProfile profile = ProfileFor(state, personId);
        IReadOnlyList<string> known = NarrativeCompetencyIds.Known;
        IReadOnlyList<string> catalog = profile.ChoiceCompetencies != null && profile.ChoiceCompetencies.Count > 0
            ? profile.ChoiceCompetencies.Where(id => known.Contains(id)).ToList()
            : known;
        List<DevelopmentOption> options = new List<DevelopmentOption>();
        foreach (string competencyId in catalog)
        {
            if (IsCompetencyMastered(state, personId, competencyId))
                continue;
            options.Add(new DevelopmentOption
            {
                Id = "learn:" + competencyId,
                Kind = DevelopmentOptionKind.Learn,
                CompetencyId = competencyId,
                Title = "Освоить: " + NarrativeCompetencyLabels.GetLabel(competencyId),
                Description = NarrativeCompetencyLabels.GetDescription(competencyId) + " " + NarrativeCompetencyLabels.GetEffect(competencyId)
            });
        }
        return options;
    }

    private static List<DevelopmentOption> QualityOptions(GameState state, PersonProgressionData record)
    {
        HeroProfileData hero = state.GetSelectedCommander()?.HeroProfile ?? new HeroProfileData();
        int cap = Math.Max(0, ProgressionRules.Current.LevelQualityCap);
        List<DevelopmentOption> options = new List<DevelopmentOption>();
        foreach (HeroQuality quality in Enum.GetValues(typeof(HeroQuality)))
        {
            string id = "quality:" + quality;
            int value = hero.GetQuality(quality);
            int taken = record.CountChosen(id);
            string label = NarrativeQualityLabels.GetLabel(quality);
            DevelopmentOption option = new DevelopmentOption
            {
                Id = id,
                Kind = DevelopmentOptionKind.Quality,
                Quality = quality,
                Title = label + " " + value + " → " + (value + 1),
                Description = NarrativeQualityLabels.GetDescription(quality) + " Каждая единица меняет шанс проверки на 1/12."
            };
            if (value >= HeroProfileData.MaxQualityValue)
                Lock(option, label + " уже " + HeroProfileData.MaxQualityValue + " — предел.");
            else if (taken >= cap)
                Lock(option, "От уровней можно поднять не больше чем на +" + cap + ".");
            options.Add(option);
        }
        return options;
    }

    private static List<DevelopmentOption> CombatOptions(PersonProgressionData record)
    {
        ProgressionRules rules = ProgressionRules.Current;
        List<DevelopmentOption> options = new List<DevelopmentOption>();
        foreach (LevelCombatStat stat in Enum.GetValues(typeof(LevelCombatStat)))
        {
            string id = CombatOptionId(stat);
            int step = CombatStep(stat, rules);
            int cap = CombatCap(stat, rules);
            int taken = record.CountChosen(id) * step;
            DevelopmentOption option = new DevelopmentOption
            {
                Id = id,
                Kind = DevelopmentOptionKind.CombatStat,
                CombatStat = stat,
                Title = CombatLabel(stat) + " +" + step,
                Description = "Сейчас от уровней: +" + taken + " из +" + cap + "."
            };
            if (taken + step > cap)
                Lock(option, "Предел роста от уровней: +" + cap + ".");
            options.Add(option);
        }
        return options;
    }

    private static List<DevelopmentOption> FeatureOptions(GameState state, string personId, PersonProgressionData record, bool major)
    {
        List<DevelopmentOption> available = new List<DevelopmentOption>();
        List<DevelopmentOption> locked = new List<DevelopmentOption>();
        foreach (TraitCatalogEntry entry in ProgressionCatalog.Current.Traits)
        {
            if (entry == null || entry.Major != major)
                continue;
            DevelopmentOption option = FeatureOption(state, personId, entry, out string blockReason);
            if (option != null)
            {
                available.Add(option);
                continue;
            }
            if (string.IsNullOrEmpty(blockReason))
                continue;
            DevelopmentOption closed = BaseFeatureOption(state, personId, entry, null);
            if (closed == null)
                continue;
            Lock(closed, blockReason);
            locked.Add(closed);
        }
        int limit = CharacterProgression.ChoiceOptionCount(record.ChoicesTaken);
        List<DevelopmentOption> result = available.Take(limit).ToList();
        result.AddRange(locked);
        return result;
    }

    // Боец: каждые 3 уровня — особенности и крепость тела (компетенций нет).
    private static List<DevelopmentOption> FighterOptions(GameState state, string personId, PersonProgressionData record)
    {
        List<DevelopmentOption> personal = new List<DevelopmentOption>();
        List<DevelopmentOption> neutral = new List<DevelopmentOption>();
        if (record.ToughnessChoices < CharacterProgression.MaxToughnessChoices)
        {
            neutral.Add(new DevelopmentOption
            {
                Id = "toughness",
                Kind = DevelopmentOptionKind.Toughness,
                Title = "Крепость тела: +" + CharacterProgression.ToughnessHitPoints + " к здоровью",
                Description = "Тело привыкло к дороге и ударам. Можно выбрать не больше " +
                              CharacterProgression.MaxToughnessChoices + " раз (сейчас " +
                              record.ToughnessChoices + ")."
            });
        }
        List<DevelopmentOption> locked = new List<DevelopmentOption>();
        foreach (TraitCatalogEntry entry in ProgressionCatalog.Current.Traits)
        {
            DevelopmentOption option = FeatureOption(state, personId, entry, out string blockReason);
            if (option == null)
            {
                // Закрытые требованиями — видны с причиной (канон v1.77 §27.12.8).
                DevelopmentOption closed = string.IsNullOrEmpty(blockReason) ? null : BaseFeatureOption(state, personId, entry, null);
                if (closed != null)
                {
                    Lock(closed, blockReason);
                    locked.Add(closed);
                }
                continue;
            }
            if (option.IsPersonal)
                personal.Add(option);
            else
                neutral.Add(option);
        }

        List<DevelopmentOption> options = new List<DevelopmentOption>();
        int limit = CharacterProgression.ChoiceOptionCount(record.ChoicesTaken);
        List<List<DevelopmentOption>> buckets = new List<List<DevelopmentOption>> { personal, neutral };
        while (options.Count < limit && buckets.Any(bucket => bucket.Count > 0))
        {
            foreach (List<DevelopmentOption> bucket in buckets)
            {
                if (options.Count >= limit || bucket.Count == 0)
                    continue;
                options.Add(bucket[0]);
                bucket.RemoveAt(0);
            }
        }
        if (options.Count == 0)
        {
            options.Add(new DevelopmentOption
            {
                Id = "path",
                Kind = DevelopmentOptionKind.Path,
                Title = "Пройденный путь",
                Description = "Доступных вариантов нет. Уровень засчитан."
            });
        }
        options.AddRange(locked);
        return options;
    }

    private static void Lock(DevelopmentOption option, string reason)
    {
        option.Locked = true;
        option.BlockReason = reason ?? string.Empty;
    }

    public static string CombatOptionId(LevelCombatStat stat)
    {
        switch (stat)
        {
            case LevelCombatStat.HitPoints: return "combat:hp";
            case LevelCombatStat.Attack: return "combat:attack";
            case LevelCombatStat.Defense: return "combat:defense";
            case LevelCombatStat.Damage: return "combat:damage";
            case LevelCombatStat.Initiative: return "combat:initiative";
            default: return "combat:movement";
        }
    }

    public static string CombatLabel(LevelCombatStat stat)
    {
        switch (stat)
        {
            case LevelCombatStat.HitPoints: return "Здоровье";
            case LevelCombatStat.Attack: return "Атака";
            case LevelCombatStat.Defense: return "Защита";
            case LevelCombatStat.Damage: return "Урон";
            case LevelCombatStat.Initiative: return "Инициатива";
            default: return "Движение";
        }
    }

    private static int CombatStep(LevelCombatStat stat, ProgressionRules rules)
    {
        return stat == LevelCombatStat.HitPoints ? Math.Max(1, rules.LevelHitPointStep) : 1;
    }

    private static int CombatCap(LevelCombatStat stat, ProgressionRules rules)
    {
        switch (stat)
        {
            case LevelCombatStat.HitPoints: return rules.LevelHitPointCap;
            case LevelCombatStat.Attack: return rules.LevelAttackCap;
            case LevelCombatStat.Defense: return rules.LevelDefenseCap;
            case LevelCombatStat.Damage: return rules.LevelDamageCap;
            case LevelCombatStat.Initiative: return rules.LevelInitiativeCap;
            default: return rules.LevelMovementCap;
        }
    }

    // Прибавка боевых показателей от выбранных боевых улучшений уровня.
    public static StatModifier LevelCombatBonus(GameState state, string personId)
    {
        StatModifier bonus = default;
        PersonProgressionData record = state?.Progression?.People?.FirstOrDefault(entry => entry != null && entry.PersonId == personId);
        if (record == null)
            return bonus;
        ProgressionRules rules = ProgressionRules.Current;
        bonus.MaxHitPoints = Math.Min(rules.LevelHitPointCap, record.CountChosen(CombatOptionId(LevelCombatStat.HitPoints)) * Math.Max(1, rules.LevelHitPointStep));
        bonus.Attack = Math.Min(rules.LevelAttackCap, record.CountChosen(CombatOptionId(LevelCombatStat.Attack)));
        bonus.Defense = Math.Min(rules.LevelDefenseCap, record.CountChosen(CombatOptionId(LevelCombatStat.Defense)));
        bonus.Damage = Math.Min(rules.LevelDamageCap, record.CountChosen(CombatOptionId(LevelCombatStat.Damage)));
        bonus.Initiative = Math.Min(rules.LevelInitiativeCap, record.CountChosen(CombatOptionId(LevelCombatStat.Initiative)));
        bonus.Movement = Math.Min(rules.LevelMovementCap, record.CountChosen(CombatOptionId(LevelCombatStat.Movement)));
        return bonus;
    }

    // Вариант «особенность» для показа выбора или null, если её сейчас
    // нельзя взять. blockReason непуст, когда мешают только требования —
    // такую особенность окно показывает закрытой.
    public static DevelopmentOption FeatureOption(GameState state, string personId, TraitCatalogEntry entry)
    {
        return FeatureOption(state, personId, entry, out _);
    }

    public static DevelopmentOption FeatureOption(GameState state, string personId, TraitCatalogEntry entry, out string blockReason)
    {
        blockReason = null;
        if (!IsOfferable(state, personId, entry, out _))
            return null;
        // 12Е-8: след на ступени «характерно» открывает особенность вместо
        // требования и делает её личным вариантом.
        TraceDefinition trace = ProgressionTraces.OpeningTrace(state, personId, entry.Id);
        if (trace == null && !RequirementsMet(state, personId, entry))
        {
            blockReason = "Нужно: " + DescribeRequirements(state, personId, entry, unmetOnly: true) + ".";
            return null;
        }
        return BaseFeatureOption(state, personId, entry, trace);
    }

    private static bool IsOfferable(GameState state, string personId, TraitCatalogEntry entry, out int owned)
    {
        owned = 0;
        if (entry == null || entry.Status != FeatureStatus.Active || entry.Id == CharacterFeatureService.ToughnessId)
            return false;
        if ((entry.Sources & FeatureSource.LevelChoice) == 0 || !ProgressionFeatureImplementations.IsImplemented(entry.Id))
            return false;
        if (!CharacterFeatureService.CanOwn(state, personId, entry, out _))
            return false;
        owned = CharacterFeatureService.GetRank(state, personId, entry.Id);
        if (owned >= entry.RankCount)
            return false;
        // Следующий ранг без кода не предлагается; особенности на проверках —
        // только Командиру, пока проверки проходит он один.
        if (owned + 1 > ProgressionFeatureImplementations.ImplementedRankCount(entry.Id))
            return false;
        if (ProgressionFeatureImplementations.IsCommanderChecksOnly(entry.Id) && !IsHero(state, personId))
            return false;
        if (owned == 0 && IsExcluded(state, personId, entry))
            return false;
        return true;
    }

    private static DevelopmentOption BaseFeatureOption(GameState state, string personId, TraitCatalogEntry entry, TraceDefinition trace)
    {
        if (!IsOfferable(state, personId, entry, out int owned))
            return null;
        int rank = owned + 1;
        string title = owned == 0
            ? "Особенность: " + (entry.RankCount > 1 ? entry.RankName(1) : entry.Name)
            : "Усилить: " + entry.RankName(owned) + " → " + entry.RankName(rank);
        string effect = rank <= entry.Ranks.Count ? entry.Ranks[rank - 1].Effect : entry.Description;
        string requirements = entry.Requirements.Count > 0 ? DescribeRequirements(state, personId, entry, unmetOnly: false) : string.Empty;
        return new DevelopmentOption
        {
            Id = "feature:" + entry.Id,
            Kind = DevelopmentOptionKind.Feature,
            FeatureId = entry.Id,
            FeatureRank = rank,
            Title = title,
            Description = effect + (trace != null
                ? " Открыта следом: «" + trace.Name + "»."
                : requirements.Length > 0 ? " Требования: " + requirements + "." : string.Empty),
            IsPersonal = owned > 0 || entry.Requirements.Count > 0 || trace != null
        };
    }

    // Требования записи (канон v1.77 §27.12.8): компетенция освоена (у
    // бойцов компетенций нет), характеристика ≥ значения (только Командир),
    // другая особенность ≥ ранга, уровень ≥ значения, известный факт мира.
    public static bool RequirementsMet(GameState state, string personId, TraitCatalogEntry entry)
    {
        if (entry == null || entry.Requirements.Count == 0)
            return true;
        bool any = false;
        bool all = true;
        foreach (FeatureRequirement requirement in entry.Requirements)
        {
            bool met = RequirementMet(state, personId, requirement);
            any |= met;
            all &= met;
        }
        return entry.RequirementsAnyOf ? any : all;
    }

    public static bool RequirementMet(GameState state, string personId, FeatureRequirement requirement)
    {
        if (requirement == null)
            return true;
        switch (requirement.Kind)
        {
            case FeatureRequirementKind.Competency:
                return IsCompetencyMastered(state, personId, requirement.Id);
            case FeatureRequirementKind.Quality:
            {
                HeroProfileData hero = IsHero(state, personId) ? state.GetSelectedCommander()?.HeroProfile : null;
                return hero != null && Enum.TryParse(requirement.Id, out HeroQuality quality) &&
                       hero.GetQuality(quality) >= requirement.Value;
            }
            case FeatureRequirementKind.Level:
                return (Get(state, personId)?.Level ?? 0) >= requirement.Value;
            case FeatureRequirementKind.WorldFact:
                return state?.Narrative != null && !string.IsNullOrWhiteSpace(requirement.Id) &&
                       ((state.Narrative.Flags != null && state.Narrative.Flags.Contains(requirement.Id)) ||
                        (state.Narrative.Knowledge != null && state.Narrative.Knowledge.Contains(requirement.Id)));
            default:
                return CharacterFeatureService.GetRank(state, personId, requirement.Id) >= Math.Max(1, requirement.Value);
        }
    }

    // Текст требований: «Щит и строй (освоена), Стойкость 6, уровень 15».
    public static string DescribeRequirements(GameState state, string personId, TraitCatalogEntry entry, bool unmetOnly)
    {
        List<string> parts = new List<string>();
        foreach (FeatureRequirement requirement in entry.Requirements)
        {
            if (requirement == null || (unmetOnly && RequirementMet(state, personId, requirement)))
                continue;
            parts.Add(RequirementLabel(requirement));
        }
        return string.Join(entry.RequirementsAnyOf ? " или " : ", ", parts);
    }

    public static string RequirementLabel(FeatureRequirement requirement)
    {
        switch (requirement.Kind)
        {
            case FeatureRequirementKind.Competency:
                return NarrativeCompetencyLabels.GetLabel(requirement.Id) + " (освоена)";
            case FeatureRequirementKind.Quality:
                return Enum.TryParse(requirement.Id, out HeroQuality quality)
                    ? NarrativeQualityLabels.GetLabel(quality) + " " + requirement.Value
                    : requirement.Id + " " + requirement.Value;
            case FeatureRequirementKind.Level:
                return "уровень " + requirement.Value;
            case FeatureRequirementKind.WorldFact:
                return "знание «" + requirement.Id + "»";
            default:
                TraitCatalogEntry feature = ProgressionCatalog.Current.FindTrait(requirement.Id);
                string name = feature != null ? feature.Name : requirement.Id;
                return requirement.Value > 1 ? name + " " + TraitCatalogEntry.RomanRank(requirement.Value) : name;
        }
    }

    private static bool IsExcluded(GameState state, string personId, TraitCatalogEntry entry)
    {
        foreach (string id in entry.ExcludesIds)
        {
            if (CharacterFeatureService.Has(state, personId, id))
                return true;
        }
        foreach (OwnedFeature owned in CharacterFeatureService.GetFeatures(state, personId))
        {
            if (owned.Entry != null && owned.Entry.ExcludesIds.Contains(entry.Id))
                return true;
        }
        return false;
    }

    public static bool TryApplyChoice(GameState state, string personId, string optionId, out string message)
    {
        message = string.Empty;
        PersonProgressionData record = Get(state, personId);
        if (record == null || PendingChoices(state, personId) <= 0)
        {
            message = "Выбора развития сейчас нет.";
            return false;
        }

        DevelopmentOption option = GetChoiceOptions(state, personId).FirstOrDefault(candidate => candidate.Id == optionId);
        if (option == null)
        {
            message = "Этот вариант сейчас недоступен.";
            return false;
        }

        string name = DisplayName(state, personId);
        switch (option.Kind)
        {
            case DevelopmentOptionKind.Learn:
                if (!MasterCompetency(state, personId, option.CompetencyId))
                {
                    message = "Эта компетенция уже освоена.";
                    return false;
                }
                message = name + ": освоено — " + NarrativeCompetencyLabels.GetLabel(option.CompetencyId) + ".";
                break;
            case DevelopmentOptionKind.Quality:
            {
                HeroProfileData hero = state.GetSelectedCommander().HeroProfile;
                int value = hero.GetQuality(option.Quality) + 1;
                hero.SetQuality(option.Quality, value);
                message = name + ": " + NarrativeQualityLabels.GetLabel(option.Quality) + " " + value + ".";
                break;
            }
            case DevelopmentOptionKind.CombatStat:
                message = name + ": " + option.Title + ".";
                break;
            case DevelopmentOptionKind.Toughness:
                record.ToughnessChoices++;
                message = name + ": крепость тела, +" + CharacterProgression.ToughnessHitPoints + " к здоровью.";
                break;
            case DevelopmentOptionKind.Feature:
                if (!CharacterFeatureService.Grant(state, personId, option.FeatureId, option.FeatureRank, FeatureSource.LevelChoice, null, out message, chronicle: false))
                    return false;
                break;
            case DevelopmentOptionKind.Path:
                message = name + ": уровень засчитан.";
                break;
        }

        record.ChoicesTaken++;
        record.ChosenOptionIds.Add(option.Id);
        if (option.Kind == DevelopmentOptionKind.Toughness || option.Kind == DevelopmentOptionKind.CombatStat)
            ItemService.RefreshMaxHitPoints(state, personId);
        Chronicle.Record(state, "development." + personId + "." + record.ChoicesTaken, "Развитие", message);
        return true;
    }

    // Добавка к здоровью от крепости тела (бойцы) и боевых улучшений уровня.
    public static int BonusMaxHitPoints(GameState state, string personId)
    {
        PersonProgressionData record = state?.Progression?.People?.FirstOrDefault(entry => entry != null && entry.PersonId == personId);
        if (record == null)
            return 0;
        return record.ToughnessChoices * CharacterProgression.ToughnessHitPoints + LevelCombatBonus(state, personId).MaxHitPoints;
    }

    // ----------------------------------------------------------------
    // Повторы (антифарм)
    // ----------------------------------------------------------------

    public static int RepeatCount(GameState state, string key)
    {
        ProgressionRepeatData entry = state?.Progression?.Repeats?.FirstOrDefault(repeat => repeat != null && repeat.Key == key);
        return entry != null ? entry.Count : 0;
    }

    public static void IncrementRepeat(GameState state, string key)
    {
        EnsureState(state);
        ProgressionRepeatData entry = state.Progression.Repeats.FirstOrDefault(repeat => repeat != null && repeat.Key == key);
        if (entry == null)
        {
            entry = new ProgressionRepeatData { Key = key };
            state.Progression.Repeats.Add(entry);
        }
        entry.Count++;
    }

    // ----------------------------------------------------------------
    // Текст для донесений
    // ----------------------------------------------------------------

    public static List<string> DescribeLevelUps(IEnumerable<ExperienceGain> gains)
    {
        List<string> lines = new List<string>();
        foreach (ExperienceGain gain in gains ?? Enumerable.Empty<ExperienceGain>())
        {
            if (gain == null || gain.NewLevel <= gain.OldLevel)
                continue;
            lines.Add(gain.DisplayName + " — уровень " + gain.NewLevel +
                      (gain.NewChoiceAvailable ? ", ждёт выбор развития (экран героя)." : "."));
        }
        return lines;
    }

    public static string DescribeShared(string title, IList<ExperienceGain> gains)
    {
        if (gains == null || gains.Count == 0)
            return string.Empty;
        List<string> parts = gains.Select(gain => gain.DisplayName + " +" + gain.Amount).ToList();
        List<string> lines = new List<string> { title + ": " + string.Join(", ", parts) + " опыта." };
        lines.AddRange(DescribeLevelUps(gains));
        return string.Join(" ", lines);
    }

    // ----------------------------------------------------------------

    private static bool IsHero(GameState state, string personId)
    {
        CommanderData hero = state?.GetSelectedCommander();
        return hero != null && hero.Id == personId;
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
                return i;
        }
        return list.Count;
    }

    // Командир приходит с освоенными компетенциями профиля (канон v1.77
    // §27.12.2); у бойцов компетенций нет. Освоенное не снимается.
    private static void GrantStartingCompetencies(GameState state, PersonProgressionData record, ProgressionProfile profile)
    {
        if (profile?.StartingCompetencies == null || !IsHero(state, record.PersonId))
            return;
        foreach (string competencyId in profile.StartingCompetencies)
        {
            if (!string.IsNullOrWhiteSpace(competencyId))
                MasterCompetency(state, record.PersonId, competencyId);
        }
    }

    private static void SyncDisplayedLevel(GameState state, PersonProgressionData record)
    {
        FighterData data = FindPersonData(state, record.PersonId);
        if (data != null)
            data.Level = record.Level;
    }

    private static FighterData FindPersonData(GameState state, string personId)
    {
        CommanderData hero = state.GetSelectedCommander();
        if (hero != null && hero.Id == personId)
            return hero;
        return FindFighter(state, personId);
    }

    private static FighterData FindFighter(GameState state, string personId)
    {
        if (state?.Fighters == null)
            return null;
        foreach (FighterData fighter in state.Fighters)
        {
            if (fighter != null && fighter.Id == personId)
                return fighter;
        }
        return null;
    }

    public static string DisplayName(GameState state, string personId)
    {
        ResidentState resident = PeopleService.Find(state, personId);
        if (resident != null && !string.IsNullOrEmpty(resident.DisplayName))
            return resident.DisplayName;
        FighterData data = FindPersonData(state, personId);
        return data != null ? data.Name : personId;
    }
}
