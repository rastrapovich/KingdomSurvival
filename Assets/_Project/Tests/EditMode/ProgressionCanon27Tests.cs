using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

// Канон v1.48 §27 (+ §§25.4, 26.1, каталог v1.49 §27.11): уровень 1–100,
// выбор каждые 3 уровня, единый боевой банк 60/40 без награды за последний
// удар, практика компетенций отдельно от общего опыта, антифарм, наставник.
public sealed class ProgressionCanon27Tests
{
    private sealed class FixedStats : IUnitStatsProvider
    {
        public bool TryGetCombatStats(string unitTypeId, out UnitCombatStats stats)
        {
            stats = new UnitCombatStats { MaxHitPoints = 20, Attack = 2, Defense = 2, Damage = 3, Movement = 3, Initiative = 3, AttackRange = unitTypeId == "archer" ? 4 : 1 };
            return !string.IsNullOrEmpty(unitTypeId);
        }
    }

    private IUnitStatsProvider previousProvider;

    [SetUp]
    public void SetUp()
    {
        ProgressionRules.Current = ProgressionRules.CreateDefault();
        ProgressionCatalog.Current = ProgressionCatalog.CreateDefault();
        previousProvider = GameState.UnitStatsProvider;
        GameState.UnitStatsProvider = new FixedStats();
    }

    [TearDown]
    public void TearDown()
    {
        ProgressionRules.Current = ProgressionRules.CreateDefault();
        ProgressionCatalog.Current = ProgressionCatalog.CreateDefault();
        GameState.UnitStatsProvider = previousProvider;
    }

    private static GameState OnTheRoad(params string[] fighters)
    {
        GameState state = new CampaignSetup { WorldSeed = 20260926 }.CreateCampaign();
        TestPeople.AdmitAll(state);
        state.ArmySupply = 50;
        LocationData target = state.Locations.First(location => !location.IsWaypoint);
        Assert.IsTrue(state.TryStartExpedition(target.Id, fighters.ToList(), out string message), message);
        state.ActiveExpedition.RouteIndex = 1;
        return state;
    }

    private static string Hero(GameState state) => state.GetSelectedCommander().Id;

    private static CampaignBattleEnemyRecord Beast(int hp = 10, int attack = 2, int defense = 1, int damage = 3, string typeId = "forest_beast")
    {
        return new CampaignBattleEnemyRecord { UnitTypeId = typeId, MaxHitPoints = hp, Attack = attack, Defense = defense, Damage = damage, Defeated = true };
    }

    private static CampaignBattleResult Battle(GameState state, string id, CampaignBattleOutcome outcome,
        IEnumerable<CampaignBattleContribution> contributions, params CampaignBattleEnemyRecord[] enemies)
    {
        CampaignBattleResult result = new CampaignBattleResult { BattleId = id, Outcome = outcome, Rounds = 2 };
        foreach (CampaignBattleContribution contribution in contributions)
        {
            result.Contributions.Add(contribution);
            result.Survivors.Add(new CampaignBattleSurvivor { PersonId = contribution.PersonId, HitPoints = 20 });
        }
        result.Enemies.AddRange(enemies);
        return result;
    }

    // ------------------------------------------------------------------
    // Кривая уровней

    [Test]
    public void Curve_Level1To100_WithCap()
    {
        Assert.AreEqual(0, CharacterProgression.TotalExperienceForLevel(1));
        Assert.AreEqual(100, CharacterProgression.TotalExperienceForLevel(2));
        Assert.AreEqual(225, CharacterProgression.TotalExperienceForLevel(3));
        Assert.AreEqual(131175, CharacterProgression.TotalExperienceForLevel(100));
        Assert.AreEqual(1, CharacterProgression.LevelForExperience(99));
        Assert.AreEqual(2, CharacterProgression.LevelForExperience(100));
        Assert.AreEqual(100, CharacterProgression.LevelForExperience(int.MaxValue / 2));
        Assert.AreEqual(0, CharacterProgression.ExperienceToNextLevel(100));
    }

    [Test]
    public void Experience_OneSourceOncePerPerson_LevelSyncedToRoster()
    {
        GameState state = OnTheRoad("garrick");
        ExperienceGain first = CharacterProgressionService.AwardExperience(state, "garrick", "test.source", 120);
        Assert.IsNotNull(first);
        Assert.AreEqual(2, first.NewLevel);
        Assert.IsNull(CharacterProgressionService.AwardExperience(state, "garrick", "test.source", 120), "Повтор источника не даёт опыта.");
        Assert.AreEqual(2, state.Fighters.First(f => f.Id == "garrick").Level, "Карточка состава видит тот же уровень.");
        Assert.IsNotNull(CharacterProgressionService.AwardExperience(state, Hero(state), "test.source", 10), "XP героя и бойца учитываются отдельно.");
    }

    [Test]
    public void Retinue_DoesNotProgress()
    {
        GameState state = new CampaignSetup { WorldSeed = 1 }.CreateCampaign();
        TestPeople.AdmitAll(state);
        Assert.IsNull(CharacterProgressionService.AwardExperience(state, "lada", "test.source", 500));
    }

    // ------------------------------------------------------------------
    // Банк боя 60/40

    [Test]
    public void Distribute_CanonExample_500()
    {
        List<BattleExperienceShare> shares = BattleExperience.Distribute(500,
            new[] { "miroslav", "ostafiy", "volchek", "radovan", "fighter" },
            new[] { 25, 20, 30, 20, 5 });
        CollectionAssert.AreEqual(new[] { 60, 60, 60, 60, 60 }, shares.Select(s => s.Participation).ToArray());
        CollectionAssert.AreEqual(new[] { 50, 40, 60, 40, 10 }, shares.Select(s => s.Contribution).ToArray());
        CollectionAssert.AreEqual(new[] { 110, 100, 120, 100, 70 }, shares.Select(s => s.Total).ToArray());
    }

    [Test]
    public void Distribute_PartySizeDoesNotGrowBank_NoRoundingLoss()
    {
        Assert.AreEqual(500, BattleExperience.Distribute(500, new[] { "a", "b" }, new[] { 1, 0 }).Sum(s => s.Total));
        Assert.AreEqual(500, BattleExperience.Distribute(500, new[] { "a", "b", "c", "d", "e" }, new[] { 3, 0, 0, 1, 0 }).Sum(s => s.Total));
        Assert.AreEqual(7, BattleExperience.Distribute(7, new[] { "a", "b", "c" }, new[] { 1, 1, 1 }).Sum(s => s.Total));

        List<BattleExperienceShare> idle = BattleExperience.Distribute(100, new[] { "a", "b" }, new[] { 0, 0 });
        Assert.AreEqual(idle[0].Total, idle[1].Total, "Без вклада 40% делятся поровну, а не пропадают.");
    }

    [Test]
    public void Battle_AwardsBank_OnlyOnce_TakenDamageIsNotContribution()
    {
        GameState state = OnTheRoad("garrick");
        string hero = Hero(state);
        CampaignBattleResult result = Battle(state, "test.bank", CampaignBattleOutcome.Victory, new[]
        {
            new CampaignBattleContribution { PersonId = hero, DamageDealt = 30, UsedMeleeAttack = true },
            // Гаррик только принимал удары — вклада нет, участие есть.
            new CampaignBattleContribution { PersonId = "garrick" }
        }, Beast(), Beast(), Beast(18, 4, 3, 5));
        int bank = BattleExperience.ComputeBank(result.Enemies);
        Assert.AreEqual(430, bank);

        List<string> notes = new List<string>();
        CampaignBattleBridge.ApplyResult(state, result, new List<string>(), notes);

        PersonProgressionData heroRecord = CharacterProgressionService.Get(state, hero);
        PersonProgressionData garrick = CharacterProgressionService.Get(state, "garrick");
        Assert.AreEqual(129 + 172, heroRecord.Experience, "Участие 258/2 + весь вклад 172.");
        Assert.AreEqual(129, garrick.Experience - CharacterProgression.TotalExperienceForLevel(garrick.StartingLevel));
        Assert.IsTrue(notes.Any(n => n.StartsWith("Опыт боя")), string.Join(" | ", notes));

        CampaignBattleBridge.ApplyResult(state, result, new List<string>());
        Assert.AreEqual(301, heroRecord.Experience, "Повторное применение итога не дублирует опыт.");
    }

    [Test]
    public void Battle_SameEnemiesAgain_TeachLess_RetreatHalves()
    {
        GameState state = OnTheRoad();
        string hero = Hero(state);
        CampaignBattleContribution[] solo = { new CampaignBattleContribution { PersonId = hero, DamageDealt = 10 } };

        CampaignBattleBridge.ApplyResult(state, Battle(state, "test.first", CampaignBattleOutcome.Victory, solo, Beast()), new List<string>());
        int afterFirst = CharacterProgressionService.Get(state, hero).Experience;
        Assert.AreEqual(110, afterFirst);

        CampaignBattleBridge.ApplyResult(state, Battle(state, "test.second", CampaignBattleOutcome.Victory, solo, Beast()), new List<string>());
        int afterSecond = CharacterProgressionService.Get(state, hero).Experience;
        Assert.AreEqual(55, afterSecond - afterFirst, "Тот же состав противников — вдвое меньше.");

        CampaignBattleBridge.ApplyResult(state, Battle(state, "test.retreat", CampaignBattleOutcome.Retreat, solo, Beast(14, 3, 2, 4, "forest_beast_strong")), new List<string>());
        int bank = CharacterProgression.EnemyExperience(14, 3, 2, 4);
        Assert.AreEqual(bank / 2, CharacterProgressionService.Get(state, hero).Experience - afterSecond, "Отход — половина банка.");
    }

    [Test]
    public void Battle_HeroFell_NoExperience()
    {
        GameState state = OnTheRoad("garrick");
        string hero = Hero(state);
        CampaignBattleResult result = Battle(state, "test.fell", CampaignBattleOutcome.Defeat,
            new[] { new CampaignBattleContribution { PersonId = "garrick", DamageDealt = 5 } }, Beast());
        result.FallenPersonIds.Add(hero);
        result.Contributions.Add(new CampaignBattleContribution { PersonId = hero });
        CampaignBattleBridge.ApplyResult(state, result, new List<string>());
        PersonProgressionData garrick = CharacterProgressionService.Get(state, "garrick");
        Assert.AreEqual(CharacterProgression.TotalExperienceForLevel(garrick.StartingLevel), garrick.Experience);
    }

    // ------------------------------------------------------------------
    // Компетенции (канон v1.77 §27.12.2): только у Командира, освоена/нет

    [Test]
    public void Battle_DoesNotMasterCompetencies()
    {
        GameState state = OnTheRoad("torvin", "garrick");
        string hero = Hero(state);
        CampaignBattleResult result = Battle(state, "test.no_practice", CampaignBattleOutcome.Victory, new[]
        {
            new CampaignBattleContribution { PersonId = hero, DamageDealt = 8, UsedMeleeAttack = true },
            new CampaignBattleContribution { PersonId = "garrick", DamagePrevented = 3 }
        }, Beast());
        CampaignBattleBridge.ApplyResult(state, result, new List<string>());

        Assert.IsFalse(CharacterProgressionService.IsCompetencyMastered(state, hero, NarrativeCompetencyIds.ChoppingWeapons),
            "От применения компетенция сама не осваивается.");
        Assert.IsEmpty(CharacterProgressionService.KnownCompetencies(state, "garrick"), "У бойцов компетенций нет.");
    }

    [Test]
    public void MasterCompetency_OnlyHero_OnlyOnce()
    {
        GameState state = OnTheRoad("garrick");
        string hero = Hero(state);
        string id = NarrativeCompetencyIds.Observation;

        Assert.IsTrue(CharacterProgressionService.MasterCompetency(state, hero, id));
        Assert.IsFalse(CharacterProgressionService.MasterCompetency(state, hero, id), "Второй раз не выдаётся.");
        Assert.AreEqual(1, state.GetSelectedCommander().HeroProfile.GetCompetency(id), "Освоение — в HeroProfile, его читают проверки.");
        Assert.IsFalse(CharacterProgressionService.MasterCompetency(state, "garrick", id), "Бойцу компетенцию не освоить.");
        Assert.IsFalse(CharacterProgressionService.MasterCompetency(state, hero, "unknown_competency"));
    }

    [Test]
    public void ActiveCheck_DoesNotMasterCompetency()
    {
        GameState state = OnTheRoad();
        CommanderData hero = state.GetSelectedCommander();
        NarrativeEvaluationContext context = new NarrativeEvaluationContext(hero.HeroProfile, state.Narrative, gameState: state);
        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "test.no_practice_check",
            Kind = NarrativeCheckKind.ActiveReturnable,
            Quality = HeroQuality.Instinct,
            CompetencyId = NarrativeCompetencyIds.Investigation,
            Difficulty = NarrativeDifficulty.Hard
        };

        NarrativeCheckResolver.TryResolveActive(spec, context, 1);
        Assert.IsFalse(CharacterProgressionService.IsCompetencyMastered(state, hero.Id, NarrativeCompetencyIds.Investigation));
    }

    [Test]
    public void NarrativeEffect_TeachCompetency_MastersForHero()
    {
        GameState state = OnTheRoad();
        CommanderData hero = state.GetSelectedCommander();
        NarrativeEvaluationContext context = new NarrativeEvaluationContext(hero.HeroProfile, state.Narrative, gameState: state);
        new NarrativeEffect { EffectExecutionId = "test.teach", Type = NarrativeEffectType.TeachCompetency, StringParam = NarrativeCompetencyIds.Herbalism }
            .Apply(context);
        Assert.IsTrue(CharacterProgressionService.IsCompetencyMastered(state, hero.Id, NarrativeCompetencyIds.Herbalism));
    }

    // ------------------------------------------------------------------
    // Награды уровней Командира (канон v1.77 §27.12.7)

    [Test]
    public void HeroRewardTable_MajorEveryThird_AndBudget()
    {
        LevelReward[] rewards = ProgressionProfile.DefaultHeroRewards();
        Dictionary<LevelReward, int> counts = new Dictionary<LevelReward, int>();
        for (int level = 2; level <= ProgressionProfile.LevelCount; level++)
        {
            Assert.AreEqual(level % 3 == 0, rewards[level] == LevelReward.MajorFeature, "уровень " + level);
            counts[rewards[level]] = counts.TryGetValue(rewards[level], out int value) ? value + 1 : 1;
        }
        Assert.AreEqual(LevelReward.None, rewards[1]);
        Assert.AreEqual(33, counts[LevelReward.MajorFeature]);
        Assert.AreEqual(18, counts[LevelReward.Competency]);
        Assert.AreEqual(26, counts[LevelReward.MinorFeature]);
        Assert.AreEqual(12, counts[LevelReward.CombatStat]);
        Assert.AreEqual(10, counts[LevelReward.Quality]);
    }

    [Test]
    public void HeroLevelUp_CompetencyReward_MastersChosenCompetency()
    {
        GameState state = OnTheRoad();
        string hero = Hero(state);
        ProgressionProfile profile = CharacterProgressionService.ProfileFor(state, hero);
        int level = 2;
        while (profile.RewardAt(level) != LevelReward.Competency)
            level++;
        CharacterProgressionService.AwardExperience(state, hero, "test.lvl", CharacterProgression.TotalExperienceForLevel(level));
        // Предыдущие награды — тем, что доступно.
        while (CharacterProgressionService.PendingChoiceLevel(state, hero) < level)
        {
            DevelopmentOption any = CharacterProgressionService.GetChoiceOptions(state, hero).First();
            Assert.IsTrue(CharacterProgressionService.TryApplyChoice(state, hero, any.Id, out string skipped), skipped);
        }

        Assert.AreEqual(LevelReward.Competency, CharacterProgressionService.PendingReward(state, hero));
        DevelopmentOption learn = CharacterProgressionService.GetChoiceOptions(state, hero).First(o => o.Kind == DevelopmentOptionKind.Learn);
        Assert.IsTrue(CharacterProgressionService.TryApplyChoice(state, hero, learn.Id, out string message), message);
        Assert.IsTrue(CharacterProgressionService.IsCompetencyMastered(state, hero, learn.CompetencyId));
        Assert.IsFalse(CharacterProgressionService.GetChoicePresentation(state, hero)
            .Any(o => o.Kind == DevelopmentOptionKind.Learn && o.CompetencyId == learn.CompetencyId), "Освоенная больше не предлагается.");
    }

    [Test]
    public void FighterChoice_EveryThreeLevels_ToughnessOrFeature_NoCompetencies()
    {
        GameState state = OnTheRoad("torvin");
        Assert.AreEqual(0, CharacterProgressionService.PendingChoices(state, "torvin"));
        CharacterProgressionService.AwardExperience(state, "torvin", "test.level3", CharacterProgression.TotalExperienceForLevel(3));
        Assert.AreEqual(3, CharacterProgressionService.Get(state, "torvin").Level);
        Assert.AreEqual(1, CharacterProgressionService.PendingChoices(state, "torvin"));

        List<DevelopmentOption> options = CharacterProgressionService.GetChoiceOptions(state, "torvin");
        Assert.IsTrue(options.Any(o => o.Kind == DevelopmentOptionKind.Toughness));
        Assert.IsFalse(options.Any(o => o.Kind == DevelopmentOptionKind.Learn), "У бойцов компетенций нет.");

        Assert.IsTrue(CharacterProgressionService.TryApplyChoice(state, "torvin", "toughness", out string message), message);
        Assert.AreEqual(0, CharacterProgressionService.PendingChoices(state, "torvin"));
        Assert.IsFalse(CharacterProgressionService.TryApplyChoice(state, "torvin", "toughness", out _), "Второй выбор — только через 3 уровня.");
    }

    [Test]
    public void FighterToughness_RaisesMaxHitPoints_Limited()
    {
        GameState state = OnTheRoad("torvin");
        int before = CombatStatsAssembler.Compute(state, "torvin").Final.MaxHitPoints;
        CharacterProgressionService.AwardExperience(state, "torvin", "test.lvl", CharacterProgression.TotalExperienceForLevel(12));
        Assert.AreEqual(4, CharacterProgressionService.PendingChoices(state, "torvin"));

        for (int i = 0; i < CharacterProgression.MaxToughnessChoices; i++)
            Assert.IsTrue(CharacterProgressionService.TryApplyChoice(state, "torvin", "toughness", out string message), message);
        Assert.AreEqual(before + CharacterProgression.MaxToughnessChoices * CharacterProgression.ToughnessHitPoints,
            CombatStatsAssembler.Compute(state, "torvin").Final.MaxHitPoints);
        Assert.IsFalse(CharacterProgressionService.GetChoiceOptions(state, "torvin").Any(o => o.Kind == DevelopmentOptionKind.Toughness),
            "Здоровье растёт очень ограниченно.");
    }

    [Test]
    public void NewcomerWithPastLife_NoBacklogOfChoices()
    {
        GameState state = new CampaignSetup { WorldSeed = 2 }.CreateCampaign();
        TestPeople.AdmitAll(state);
        state.Fighters.Add(new FighterData("veteran", "Ветеран", "Дружинник", 7, 3, "guard"));
        PersonProgressionData record = CharacterProgressionService.Get(state, "veteran");
        Assert.AreEqual(7, record.Level);
        Assert.AreEqual(0, CharacterProgressionService.PendingChoices(state, "veteran"), "Прошлые выборы — часть биографии.");
        Assert.IsEmpty(CharacterProgressionService.KnownCompetencies(state, "veteran"));
    }

    // ------------------------------------------------------------------
    // Боевые числа растут от владения, а не от уровня

    [Test]
    public void CombatStats_FromMasteredWeaponCompetency_NotFromLevel()
    {
        GameState state = OnTheRoad();
        string hero = Hero(state);
        int attack = CombatStatsAssembler.Compute(state, hero).Final.Attack;
        CharacterProgressionService.AwardExperience(state, hero, "test.big", 50000);
        Assert.AreEqual(attack, CombatStatsAssembler.Compute(state, hero).Final.Attack, "Уровень не раздувает числа.");

        CharacterProgressionService.MasterCompetency(state, hero, CharacterProgressionService.WeaponCompetencyFor(state, hero, false));
        Assert.AreEqual(attack + ProgressionRules.Current.CompetencyAttackBonus, CombatStatsAssembler.Compute(state, hero).Final.Attack);
    }

    // ------------------------------------------------------------------
    // Эффекты и сохранение

    [Test]
    public void NarrativeEffect_GrantExperience_OncePerExecutionId()
    {
        GameState state = OnTheRoad("garrick");
        CommanderData hero = state.GetSelectedCommander();
        NarrativeEvaluationContext context = new NarrativeEvaluationContext(hero.HeroProfile, state.Narrative, gameState: state);
        NarrativeEffect effect = new NarrativeEffect { EffectExecutionId = "test.effect.xp", Type = NarrativeEffectType.GrantExperience, IntParam = 40 };
        effect.Apply(context);
        effect.Apply(context);
        Assert.AreEqual(40, CharacterProgressionService.Get(state, hero.Id).Experience);
        Assert.AreEqual(40, CharacterProgressionService.Get(state, "garrick").Experience -
                            CharacterProgression.TotalExperienceForLevel(CharacterProgressionService.Get(state, "garrick").StartingLevel));
    }

    [Test]
    public void SaveLoad_KeepsProgression_AndDoesNotReAward()
    {
        GameState state = OnTheRoad("garrick");
        string hero = Hero(state);
        CharacterProgressionService.AwardExperience(state, hero, "test.saved", 250);
        CharacterProgressionService.MasterCompetency(state, hero, NarrativeCompetencyIds.ShieldAndLine);

        GameState restored = CampaignSaveService.RestoreCampaign(
            JsonUtility.FromJson<CampaignSaveData>(JsonUtility.ToJson(CampaignSaveService.ExportCampaign(state))));

        Assert.AreEqual(3, CharacterProgressionService.Get(restored, hero).Level);
        Assert.AreEqual(CharacterProgressionService.PendingChoices(state, hero), CharacterProgressionService.PendingChoices(restored, hero));
        Assert.IsTrue(CharacterProgressionService.IsCompetencyMastered(restored, hero, NarrativeCompetencyIds.ShieldAndLine));
        Assert.IsNull(CharacterProgressionService.AwardExperience(restored, hero, "test.saved", 250), "Загрузка не открывает источник заново.");
    }

    [Test]
    public void OldSaveWithoutProgression_GetsDefaults()
    {
        GameState state = new CampaignSetup { WorldSeed = 3 }.CreateCampaign();
        TestPeople.AdmitAll(state);
        state.Progression = null;
        GameState restored = CampaignSaveService.RestoreCampaign(CampaignSaveService.ExportCampaign(state));
        Assert.IsNotNull(restored.Progression);
        Assert.AreEqual(1, CharacterProgressionService.Get(restored, Hero(restored)).Level);
    }

    [Test]
    public void Catalog_Has24CanonCompetencies_WithLabels()
    {
        Assert.AreEqual(24, NarrativeCompetencyIds.Known.Count);
        Assert.AreEqual(24, NarrativeCompetencyIds.Known.Distinct().Count());
        Assert.AreEqual("Копейное дело", NarrativeCompetencyLabels.GetLabel(NarrativeCompetencyIds.Spearcraft));
        Assert.AreEqual("Следопытство", NarrativeCompetencyLabels.GetLabel(NarrativeCompetencyIds.Fieldcraft));
        foreach (string id in NarrativeCompetencyIds.Known)
        {
            Assert.AreNotEqual(id, NarrativeCompetencyLabels.GetLabel(id), id);
            Assert.IsNotEmpty(NarrativeCompetencyLabels.GetDescription(id), id);
        }
    }

    // ------------------------------------------------------------------
    // Карты развития из «Базы развития» (профили типов)

    private static ProgressionProfile EditProfile(string id)
    {
        ProgressionProfile profile = ProgressionRules.Current.GetProfile(id);
        return profile;
    }

    [Test]
    public void Profile_OwnCurve_PerCharacterType()
    {
        ProgressionProfile archer = EditProfile("archer");
        for (int level = 1; level < ProgressionProfile.LevelCount; level++)
            archer.Levels[level - 1].ExperienceToNext = 50;

        GameState state = OnTheRoad("edric", "garrick");
        CharacterProgressionService.AwardExperience(state, "edric", "test.curve", 150);
        CharacterProgressionService.AwardExperience(state, "garrick", "test.curve", 150);
        Assert.AreEqual(4, CharacterProgressionService.Get(state, "edric").Level, "У лучника своя кривая: 50 на уровень.");
        Assert.AreEqual(2, CharacterProgressionService.Get(state, "garrick").Level, "У гвардейца — кривая по умолчанию.");
    }

    [Test]
    public void Profile_ChoiceLevels_FromMap()
    {
        ProgressionProfile guard = EditProfile("guard");
        for (int level = 1; level <= ProgressionProfile.LevelCount; level++)
            guard.Levels[level - 1].Choice = level % 2 == 0;

        GameState state = OnTheRoad("garrick");
        CharacterProgressionService.AwardExperience(state, "garrick", "test.choices", guard.TotalExperienceForLevel(4));
        Assert.AreEqual(4, CharacterProgressionService.Get(state, "garrick").Level);
        Assert.AreEqual(2, CharacterProgressionService.PendingChoices(state, "garrick"), "Выбор на 2-м и 4-м уровнях.");
    }

    [Test]
    public void Profile_LevelBonuses_AddToCombatStats()
    {
        ProgressionProfile spearman = EditProfile("spearman");
        spearman.Levels[1].Bonus = new StatModifier { Attack = 1, MaxHitPoints = 3 };

        GameState state = OnTheRoad("torvin");
        UnitCombatStats before = CombatStatsAssembler.Compute(state, "torvin").Final;
        CharacterProgressionService.AwardExperience(state, "torvin", "test.bonus", spearman.TotalExperienceForLevel(2));
        AssembledCombatStats after = CombatStatsAssembler.Compute(state, "torvin");
        Assert.AreEqual(before.Attack + 1, after.Final.Attack);
        Assert.AreEqual(before.MaxHitPoints + 3, after.Final.MaxHitPoints);
        Assert.IsTrue(after.Sources.Any(source => source.StartsWith("Уровень 2")), string.Join(" | ", after.Sources));
    }

    [Test]
    public void Profile_StartingCompetencies_OnlyForHero_AndWeapon_FromMap()
    {
        ProgressionProfile archer = EditProfile("archer");
        archer.StartingCompetencies.Clear();
        archer.StartingCompetencies.Add(NarrativeCompetencyIds.Hunting);
        archer.RangedCompetencyId = NarrativeCompetencyIds.Hunting;
        EditProfile(ProgressionRules.HeroProfileId).StartingCompetencies.Add(NarrativeCompetencyIds.Herbalism);

        GameState state = OnTheRoad("edric");
        Assert.IsEmpty(CharacterProgressionService.KnownCompetencies(state, "edric"), "Бойцу стартовые компетенции не выдаются.");
        Assert.IsTrue(CharacterProgressionService.IsCompetencyMastered(state, Hero(state), NarrativeCompetencyIds.Herbalism));
        Assert.AreEqual(NarrativeCompetencyIds.Hunting, CharacterProgressionService.WeaponCompetencyFor(state, "edric", true));
    }

    [Test]
    public void Profile_NotProgressing_GetsNoExperience()
    {
        EditProfile("healer").Progresses = false;
        GameState state = OnTheRoad("marta");
        Assert.IsNull(CharacterProgressionService.AwardExperience(state, "marta", "test.none", 500));
    }

    [Test]
    public void EnemyValue_FromMapLevel_OrFormula()
    {
        ProgressionProfile beast = EditProfile("forest_beast");
        beast.Levels[4].BattleExperience = 999;
        Assert.AreEqual(999, BattleExperience.EnemyValue(new CampaignBattleEnemyRecord { UnitTypeId = "forest_beast", Level = 5, MaxHitPoints = 10, Attack = 2, Defense = 1, Damage = 3 }));
        Assert.AreEqual(110, BattleExperience.EnemyValue(new CampaignBattleEnemyRecord { UnitTypeId = "forest_beast", Level = 1, MaxHitPoints = 10, Attack = 2, Defense = 1, Damage = 3 }),
            "0 в карте — цена по формуле общих правил.");
    }

    // ПР-12Ж: ход, инициатива, дальность и боевые теги входят в цену.
    // Числа — «Прототипный каталог 24» (BESTIARY_COMBAT_PASSPORTS.md).
    [Test]
    public void EnemyValue_CountsMobilityRangeAndCombatTags()
    {
        CampaignBattleEnemyRecord Record(string id, int hp, int a, int d, int dmg, int mv, int ini, int rng, params string[] tags) =>
            new CampaignBattleEnemyRecord
            {
                UnitTypeId = id, MaxHitPoints = hp, Attack = a, Defense = d, Damage = dmg,
                Movement = mv, Initiative = ini, AttackRange = rng, TagIds = tags.ToList()
            };

        CampaignBattleEnemyRecord treshchotka = Record("treshchotka", 8, 3, 0, 3, 4, 8, 5, "combat.ranged");
        CampaignBattleEnemyRecord kamnespin = Record("kamnespin", 16, 2, 3, 3, 2, 2, 1, "trait.armored", "role.defender");
        Assert.AreEqual(175, BattleExperience.EnemyValue(treshchotka));
        Assert.AreEqual(190, BattleExperience.EnemyValue(kamnespin));
        Assert.Greater(BattleExperience.EnemyValue(treshchotka), CharacterProgression.EnemyExperience(8, 3, 0, 3), "Снайпер дороже прежней формулы.");
        Assert.Greater(BattleExperience.EnemyValue(kamnespin), CharacterProgression.EnemyExperience(16, 2, 3, 3), "Броня и Защитник дороже прежней формулы.");
        Assert.AreEqual(139, BattleExperience.EnemyValue(Record("wolf", 10, 3, 1, 3, 5, 6, 1, "species.beast")), "Происхождение не считается.");
        Assert.AreEqual(295, BattleExperience.EnemyValue(Record("chernolob", 28, 5, 4, 5, 3, 2, 1, "species.beast", "trait.armored", "trait.armored")),
            "Один тег считается один раз.");

        // Веса — из правил.
        ProgressionRules.Current.EnemyRangeWeight = 0;
        ProgressionRules.Current.EnemyCombatTagWeight = 0;
        Assert.AreEqual(120, BattleExperience.EnemyValue(treshchotka));
    }

    [Test]
    public void Catalog_RenamesFlowToLabels()
    {
        ProgressionCatalog.Current.FindCompetency(NarrativeCompetencyIds.Spearcraft).Name = "Копьё";
        ProgressionCatalog.Current.FindQuality(HeroQuality.Instinct).Name = "Нюх";
        ProgressionCatalog.Current.Traits.Add(new TraitCatalogEntry { Id = "test_trait", Name = "Проба", Description = "Описание" });
        Assert.AreEqual("Копьё", NarrativeCompetencyLabels.GetLabel(NarrativeCompetencyIds.Spearcraft));
        Assert.AreEqual("Нюх", NarrativeQualityLabels.GetLabel(HeroQuality.Instinct));
        Assert.AreEqual("Проба", NarrativeTraitLabels.GetLabel("test_trait"));
        Assert.Contains("test_trait", NarrativeTraitIds.Known.ToList());
    }
}
