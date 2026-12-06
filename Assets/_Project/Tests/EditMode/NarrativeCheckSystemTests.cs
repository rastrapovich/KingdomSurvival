using System.Collections.Generic;
using NUnit.Framework;

public sealed class NarrativeCheckSystemTests
{
    private static NarrativeEvaluationContext NewContext(HeroProfileData hero = null, NarrativeStateData state = null)
    {
        return new NarrativeEvaluationContext(hero ?? new HeroProfileData(), state ?? new NarrativeStateData());
    }

    [Test]
    public void HeroProfile_Quality_Is_Clamped_To_1_10()
    {
        HeroProfileData hero = new HeroProfileData();

        hero.SetQuality(HeroQuality.Strength, 0);
        Assert.AreEqual(1, hero.GetQuality(HeroQuality.Strength));

        hero.SetQuality(HeroQuality.Strength, 99);
        Assert.AreEqual(10, hero.GetQuality(HeroQuality.Strength));

        hero.SetQuality(HeroQuality.Strength, 7);
        Assert.AreEqual(7, hero.GetQuality(HeroQuality.Strength));
    }

    [Test]
    public void HeroProfile_Competency_Is_Mastered_Or_Not()
    {
        HeroProfileData hero = new HeroProfileData();

        hero.SetCompetency(NarrativeCompetencyIds.Fieldcraft, -3);
        Assert.AreEqual(0, hero.GetCompetency(NarrativeCompetencyIds.Fieldcraft));
        Assert.IsFalse(hero.IsCompetencyMastered(NarrativeCompetencyIds.Fieldcraft));

        hero.SetCompetency(NarrativeCompetencyIds.Fieldcraft, 99);
        Assert.AreEqual(1, hero.GetCompetency(NarrativeCompetencyIds.Fieldcraft));
        Assert.IsTrue(hero.IsCompetencyMastered(NarrativeCompetencyIds.Fieldcraft));
    }

    [Test]
    public void ContextModifier_Is_Clamped_To_Minus3_Plus3()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "ctx_clamp",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            Difficulty = NarrativeDifficulty.Ordinary
        };
        spec.ModifierRules.Add(new NarrativeContextModifierRule { SourceId = "a", Label = "A", Value = 3 });
        spec.ModifierRules.Add(new NarrativeContextModifierRule { SourceId = "b", Label = "B", Value = 3 });
        spec.ModifierRules.Add(new NarrativeContextModifierRule { SourceId = "c", Label = "C", Value = 3 });

        NarrativeCheckMathBreakdown breakdown = NarrativeCheckResolver.ComputeBreakdown(spec, NewContext(hero));

        Assert.AreEqual(9, breakdown.RawContextModifier);
        Assert.AreEqual(NarrativeCheckMath.MaxContextModifier, breakdown.AppliedContextModifier);
    }

    [Test]
    public void PassiveCheck_Succeeds_On_Exact_Equality()
    {
        HeroProfileData hero = new HeroProfileData();
        hero.SetQuality(HeroQuality.Instinct, 5);
        hero.SetCompetencyMastered(NarrativeCompetencyIds.Fieldcraft, true);

        // Освоенная компетенция — преимущество: 8 (база) + 5 = 13 == сложность.
        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "passive_exact",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            CompetencyId = NarrativeCompetencyIds.Fieldcraft,
            Difficulty = 13
        };

        NarrativeCheckResult result = NarrativeCheckResolver.ResolvePassive(spec, NewContext(hero));

        Assert.AreEqual(13, result.Total);
        Assert.IsTrue(result.Success);
        Assert.IsFalse(result.HasDice);
        Assert.AreEqual(NarrativeCheckEdge.Advantage, result.Edge);
    }

    // Канон v1.77 §27.12.4: D12, натуральная 1 — провал, 12 — успех,
    // шанс активной проверки всегда в пределах 1/12…11/12.
    [TestCase(-5, 11.0 / 12.0)]
    [TestCase(1, 11.0 / 12.0)]
    [TestCase(2, 11.0 / 12.0)]
    [TestCase(7, 6.0 / 12.0)]
    [TestCase(12, 1.0 / 12.0)]
    [TestCase(13, 1.0 / 12.0)]
    [TestCase(40, 1.0 / 12.0)]
    public void ActiveProbability_Matches_D12_With_Naturals(int requiredRoll, double expected)
    {
        Assert.That(NarrativeProbabilityTable.GetSuccessProbability(requiredRoll), Is.EqualTo(expected).Within(1e-9));
    }

    [Test]
    public void D12_Has_Twelve_Equal_Outcomes()
    {
        for (int required = -3; required <= 16; required++)
        {
            int faces = 0;
            for (int die = 1; die <= 12; die++)
                faces += NarrativeProbabilityTable.IsSuccessfulFace(die, required) ? 1 : 0;
            Assert.AreEqual(faces, NarrativeProbabilityTable.SuccessfulFaces(required), "required " + required);
            Assert.That(faces, Is.InRange(1, 11));
        }
    }

    // 144 пары: преимущество — больший кубик, помеха — меньший, без суммирования.
    [Test]
    public void D12_Advantage_And_Disadvantage_Match_144_Pairs()
    {
        for (int required = -2; required <= 15; required++)
        {
            int advantage = 0, disadvantage = 0;
            for (int a = 1; a <= 12; a++)
            {
                for (int b = 1; b <= 12; b++)
                {
                    Assert.AreEqual(System.Math.Max(a, b), NarrativeProbabilityTable.KeptDie(a, b, NarrativeCheckEdge.Advantage));
                    Assert.AreEqual(System.Math.Min(a, b), NarrativeProbabilityTable.KeptDie(a, b, NarrativeCheckEdge.Disadvantage));
                    if (NarrativeProbabilityTable.IsSuccessfulFace(System.Math.Max(a, b), required)) advantage++;
                    if (NarrativeProbabilityTable.IsSuccessfulFace(System.Math.Min(a, b), required)) disadvantage++;
                }
            }
            Assert.That(NarrativeProbabilityTable.GetSuccessProbability(required, NarrativeCheckEdge.Advantage), Is.EqualTo(advantage / 144.0).Within(1e-9));
            Assert.That(NarrativeProbabilityTable.GetSuccessProbability(required, NarrativeCheckEdge.Disadvantage), Is.EqualTo(disadvantage / 144.0).Within(1e-9));
        }
    }

    [Test]
    public void Natural12_Succeeds_And_Natural1_Fails_Regardless_Of_Bonus()
    {
        HeroProfileData hero = new HeroProfileData();
        hero.SetQuality(HeroQuality.Dexterity, 10);
        NarrativeEvaluationContext context = NewContext(hero);
        NarrativeCheckSpec impossible = new NarrativeCheckSpec { CheckId = "nat12", Kind = NarrativeCheckKind.ActiveDecisive, Quality = HeroQuality.Dexterity, Difficulty = 40 };
        NarrativeCheckSpec trivial = new NarrativeCheckSpec { CheckId = "nat1", Kind = NarrativeCheckKind.ActiveDecisive, Quality = HeroQuality.Dexterity, Difficulty = 2 };

        NarrativeCheckResult natural12 = NarrativeCheckResolver.BuildRolledResult(impossible, 1,
            NarrativeCheckResolver.ComputeBreakdown(impossible, context), 12, 0, new List<NarrativeAppliedModifierSnapshot>());
        NarrativeCheckResult natural1 = NarrativeCheckResolver.BuildRolledResult(trivial, 1,
            NarrativeCheckResolver.ComputeBreakdown(trivial, context), 1, 0, new List<NarrativeAppliedModifierSnapshot>());

        Assert.IsTrue(natural12.Success);
        Assert.IsTrue(natural12.IsNaturalSuccess);
        Assert.IsFalse(natural1.Success);
        Assert.IsTrue(natural1.IsNaturalFailure);
    }

    [Test]
    public void Mastered_Competency_Gives_Advantage_And_Keeps_Higher_Die()
    {
        HeroProfileData hero = new HeroProfileData();
        hero.SetQuality(HeroQuality.Instinct, 5);
        hero.SetCompetencyMastered(NarrativeCompetencyIds.Fieldcraft, true);
        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "adv_keep", Kind = NarrativeCheckKind.ActiveDecisive,
            Quality = HeroQuality.Instinct, CompetencyId = NarrativeCompetencyIds.Fieldcraft, Difficulty = 13
        };
        NarrativeCheckMathBreakdown breakdown = NarrativeCheckResolver.ComputeBreakdown(spec, NewContext(hero));

        NarrativeCheckResult result = NarrativeCheckResolver.BuildRolledResult(spec, 1, breakdown, 3, 9, new List<NarrativeAppliedModifierSnapshot>());

        Assert.AreEqual(NarrativeCheckEdge.Advantage, breakdown.Edge);
        Assert.AreEqual(5, breakdown.Bonus, "компетенция не прибавляется числом");
        Assert.AreEqual(9, result.KeptDie);
        Assert.AreEqual(14, result.Total);
        Assert.IsTrue(result.Success);
    }

    [Test]
    public void Advantage_And_Disadvantage_Cancel_Out()
    {
        HeroProfileData hero = new HeroProfileData();
        hero.SetCompetencyMastered(NarrativeCompetencyIds.Fieldcraft, true);
        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "edge_cancel", Kind = NarrativeCheckKind.ActiveDecisive,
            Quality = HeroQuality.Instinct, CompetencyId = NarrativeCompetencyIds.Fieldcraft, Difficulty = 13
        };
        spec.ModifierRules.Add(new NarrativeContextModifierRule { SourceId = "fog", Label = "Туман", Edge = NarrativeCheckEdge.Disadvantage });

        NarrativeCheckMathBreakdown breakdown = NarrativeCheckResolver.ComputeBreakdown(spec, NewContext(hero));

        Assert.AreEqual(NarrativeCheckEdge.None, breakdown.Edge);
        Assert.AreEqual(NarrativeCheckMath.PassiveBase, NarrativeCheckMath.PassiveBaseFor(breakdown.Edge));
    }

    [Test]
    public void Passive_Bases_Are_7_8_5()
    {
        Assert.AreEqual(7, NarrativeCheckMath.PassiveBaseFor(NarrativeCheckEdge.None));
        Assert.AreEqual(8, NarrativeCheckMath.PassiveBaseFor(NarrativeCheckEdge.Advantage));
        Assert.AreEqual(5, NarrativeCheckMath.PassiveBaseFor(NarrativeCheckEdge.Disadvantage));
    }

    [Test]
    public void DeterministicRandom_Same_Seed_CheckId_Attempt_Gives_Same_Dice()
    {
        NarrativeDeterministicRandom.RollD12Pair(42, "check_a", 1, 0, out int firstA, out int firstB);
        NarrativeDeterministicRandom.RollD12Pair(42, "check_a", 1, 0, out int secondA, out int secondB);

        Assert.AreEqual(firstA, secondA);
        Assert.AreEqual(firstB, secondB);
    }

    [Test]
    public void DeterministicRandom_D12_Stays_In_Range_And_Covers_All_Faces()
    {
        bool[] seen = new bool[13];
        for (int i = 0; i < 600; i++)
        {
            NarrativeDeterministicRandom.RollD12Pair(i, "range_" + (i % 7), 1 + i % 3, i % 2, out int a, out int b);
            Assert.That(a, Is.InRange(1, 12));
            Assert.That(b, Is.InRange(1, 12));
            seen[a] = seen[b] = true;
        }
        for (int face = 1; face <= 12; face++)
            Assert.IsTrue(seen[face], "грань " + face);
    }

    [Test]
    public void DeterministicRandom_New_Attempt_Gets_New_Roll_Key()
    {
        ulong seedAttempt1 = NarrativeDeterministicRandom.ComputeSeed(42, "check_a", 1);
        ulong seedAttempt2 = NarrativeDeterministicRandom.ComputeSeed(42, "check_a", 2);

        Assert.AreNotEqual(seedAttempt1, seedAttempt2);
    }

    // Мир, где у первой попытки нет натуральной 12 (на D12 она спасает любую проверку).
    private static int SeedWithoutNatural12(string checkId, int attempt = 1)
    {
        for (int seed = 1; ; seed++)
        {
            NarrativeDeterministicRandom.RollD12Pair(seed, checkId, attempt, 0, out int die, out _);
            if (die != NarrativeCheckMath.NaturalSuccess)
                return seed;
        }
    }

    private static NarrativeCheckSpec MakeGuaranteedFailSpec(string checkId, NarrativeCheckKind kind)
    {
        // Максимальный бонус (10 + 3) с любым кубиком, кроме натуральной 12,
        // меньше сложности — провал, если мир выбран без натуральной 12.
        return new NarrativeCheckSpec
        {
            CheckId = checkId,
            Kind = kind,
            Quality = HeroQuality.Dexterity,
            Difficulty = NarrativeDifficulty.Legendary + 8
        };
    }

    [Test]
    public void ActiveReturnable_Locks_After_Failure()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeStateData state = new NarrativeStateData();
        NarrativeEvaluationContext context = NewContext(hero, state);
        NarrativeCheckSpec spec = MakeGuaranteedFailSpec("returnable_lock", NarrativeCheckKind.ActiveReturnable);

        int seed = SeedWithoutNatural12("returnable_lock");
        NarrativeCheckAttempt first = NarrativeCheckResolver.TryResolveActive(spec, context, worldSeed: seed);
        Assert.AreEqual(NarrativeCheckAttemptOutcome.Resolved, first.Outcome);
        Assert.IsFalse(first.Result.Success);
        Assert.IsTrue(state.IsCheckLocked("returnable_lock"));

        NarrativeCheckAttempt second = NarrativeCheckResolver.TryResolveActive(spec, context, worldSeed: seed);
        Assert.AreEqual(NarrativeCheckAttemptOutcome.Blocked, second.Outcome);
    }

    [Test]
    public void UnlockCheck_Allows_Next_Attempt()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeStateData state = new NarrativeStateData();
        NarrativeEvaluationContext context = NewContext(hero, state);
        NarrativeCheckSpec spec = MakeGuaranteedFailSpec("returnable_unlock", NarrativeCheckKind.ActiveReturnable);

        int seed = SeedWithoutNatural12("returnable_unlock");
        NarrativeCheckResolver.TryResolveActive(spec, context, worldSeed: seed);
        Assert.IsTrue(state.IsCheckLocked("returnable_unlock"));

        state.UnlockCheck("returnable_unlock");
        Assert.IsFalse(state.IsCheckLocked("returnable_unlock"));

        NarrativeCheckAttempt third = NarrativeCheckResolver.TryResolveActive(spec, context, worldSeed: seed);
        Assert.AreEqual(NarrativeCheckAttemptOutcome.Resolved, third.Outcome);
        Assert.AreEqual(2, third.Result.AttemptNumber);
    }

    [Test]
    public void ActiveDecisive_Does_Not_Repeat()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeStateData state = new NarrativeStateData();
        NarrativeEvaluationContext context = NewContext(hero, state);
        NarrativeCheckSpec spec = MakeGuaranteedFailSpec("decisive_once", NarrativeCheckKind.ActiveDecisive);

        NarrativeCheckAttempt first = NarrativeCheckResolver.TryResolveActive(spec, context, worldSeed: 7);
        Assert.AreEqual(NarrativeCheckAttemptOutcome.Resolved, first.Outcome);

        state.UnlockCheck("decisive_once");
        NarrativeCheckAttempt second = NarrativeCheckResolver.TryResolveActive(spec, context, worldSeed: 999);
        Assert.AreEqual(NarrativeCheckAttemptOutcome.AlreadyDecided, second.Outcome);
        Assert.AreSame(first.Result, second.Result);
    }

    [Test]
    public void Effect_Is_Applied_Only_Once()
    {
        NarrativeStateData state = new NarrativeStateData();
        NarrativeEvaluationContext context = NewContext(state: state);
        NarrativeEffect effect = new NarrativeEffect
        {
            EffectExecutionId = "grant_relation_once",
            Type = NarrativeEffectType.ChangeRelation,
            StringParam = "miller",
            IntParam = 5
        };

        effect.Apply(context);
        effect.Apply(context);

        Assert.AreEqual(5, state.GetRelation("miller"));
    }

    // §20 инструкции по визуализации проверок, пункты 5-6: в snapshot
    // попадают только реально сработавшие модификаторы.
    [Test]
    public void AppliedModifiers_Snapshot_Contains_Only_Rules_Whose_Condition_Passed()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeStateData state = new NarrativeStateData();
        state.SetFlag("hunter_present");
        NarrativeEvaluationContext context = NewContext(hero, state);

        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "chk_snapshot_filter",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            Difficulty = NarrativeDifficulty.Ordinary
        };
        spec.ModifierRules.Add(new NarrativeContextModifierRule
        {
            SourceId = "companion_hunter",
            Label = "Охотник рядом",
            Value = 1,
            Condition = new NarrativeConditionGroup
            {
                Conditions = new List<NarrativeCondition>
                {
                    new NarrativeCondition { Type = NarrativeConditionType.FlagSet, StringParam = "hunter_present" }
                }
            }
        });
        spec.ModifierRules.Add(new NarrativeContextModifierRule
        {
            SourceId = "heavy_rain",
            Label = "Сильный дождь",
            Value = -1,
            Condition = new NarrativeConditionGroup
            {
                Conditions = new List<NarrativeCondition>
                {
                    new NarrativeCondition { Type = NarrativeConditionType.FlagSet, StringParam = "rain_active" }
                }
            }
        });

        NarrativeCheckResult result = NarrativeCheckResolver.ResolvePassive(spec, context);

        Assert.AreEqual(1, result.AppliedModifiers.Count);
        Assert.AreEqual("companion_hunter", result.AppliedModifiers[0].SourceId);
        Assert.AreEqual("Охотник рядом", result.AppliedModifiers[0].Label);
        Assert.AreEqual(1, result.AppliedModifiers[0].Value);
    }

    // §20, пункт 7: сырая сумма и применённое (ограниченное ±3) значение
    // должны отображаться по-разному, а не совпадать.
    [Test]
    public void RawContextModifier_And_AppliedContextModifier_Differ_When_Clamped()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeStateData state = new NarrativeStateData();
        NarrativeEvaluationContext context = NewContext(hero, state);

        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "chk_snapshot_clamp",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            Difficulty = NarrativeDifficulty.Ordinary
        };
        spec.ModifierRules.Add(new NarrativeContextModifierRule { SourceId = "a", Label = "A", Value = 2 });
        spec.ModifierRules.Add(new NarrativeContextModifierRule { SourceId = "b", Label = "B", Value = 2 });
        spec.ModifierRules.Add(new NarrativeContextModifierRule { SourceId = "c", Label = "C", Value = 1 });

        NarrativeCheckResult result = NarrativeCheckResolver.ResolvePassive(spec, context);
        NarrativeCheckPresentationData presentation = NarrativeCheckPresentationBuilder.Build(spec, result);

        Assert.AreEqual(5, presentation.RawContextModifier);
        Assert.AreEqual(3, presentation.AppliedContextModifier);
        Assert.AreNotEqual(presentation.RawContextModifier, presentation.AppliedContextModifier);
    }

    // §20, пункт 4: качество и компетенция должны попасть в расшифровку
    // с правильными подписями и значениями.
    [Test]
    public void Presentation_Exposes_Quality_And_Competency_With_Correct_Values()
    {
        HeroProfileData hero = new HeroProfileData();
        hero.SetQuality(HeroQuality.Instinct, 7);
        hero.SetCompetencyMastered(NarrativeCompetencyIds.Fieldcraft, true);
        NarrativeStateData state = new NarrativeStateData();
        NarrativeEvaluationContext context = NewContext(hero, state);

        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "chk_presentation_values",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            CompetencyId = NarrativeCompetencyIds.Fieldcraft,
            Difficulty = NarrativeDifficulty.Ordinary
        };

        NarrativeCheckResult result = NarrativeCheckResolver.ResolvePassive(spec, context);
        NarrativeCheckPresentationData presentation = NarrativeCheckPresentationBuilder.Build(spec, result);

        Assert.AreEqual("Чутьё", presentation.QualityLabel);
        Assert.AreEqual(7, presentation.QualityValue);
        Assert.IsTrue(presentation.HasCompetency);
        Assert.AreEqual("Следопытство", presentation.CompetencyLabel);
        Assert.AreEqual(1, presentation.CompetencyValue);
        Assert.AreEqual(NarrativeCheckEdge.Advantage, presentation.Edge);
        Assert.AreEqual(8, presentation.PassiveBase);
    }

    // §20, пункт 8: tooltip обязан показывать снимок фактического расчёта,
    // а не пересчитывать проверку заново по изменившемуся состоянию мира.
    [Test]
    public void Presentation_Snapshot_Is_Unaffected_By_Later_World_State_Change()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeStateData state = new NarrativeStateData();

        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "chk_snapshot_frozen",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            Difficulty = NarrativeDifficulty.Ordinary
        };
        spec.ModifierRules.Add(new NarrativeContextModifierRule
        {
            SourceId = "companion_hunter",
            Label = "Охотник рядом",
            Value = 2,
            Condition = new NarrativeConditionGroup
            {
                Conditions = new List<NarrativeCondition>
                {
                    new NarrativeCondition { Type = NarrativeConditionType.CompanionPresent, StringParam = "hunter" }
                }
            }
        });

        NarrativeEvaluationContext contextWithHunter = new NarrativeEvaluationContext(
            hero, state, presentCompanionIds: new[] { "hunter" });
        NarrativeCheckResult result = NarrativeCheckResolver.ResolvePassive(spec, contextWithHunter);
        NarrativeCheckPresentationData presentation = NarrativeCheckPresentationBuilder.Build(spec, result);

        Assert.AreEqual(1, presentation.AppliedModifiers.Count);
        Assert.AreEqual(2, presentation.AppliedModifiers[0].Value);

        // Охотник ушёл из отряда — мир изменился уже после расчёта.
        NarrativeEvaluationContext contextWithoutHunter = NewContext(hero, state);
        NarrativeCheckMathBreakdown recomputed = NarrativeCheckResolver.ComputeBreakdown(spec, contextWithoutHunter);
        Assert.AreEqual(0, recomputed.AppliedModifiers.Count);

        // Старый снимок не пересчитался вслед за миром.
        Assert.AreEqual(1, presentation.AppliedModifiers.Count);
        Assert.AreEqual(2, presentation.AppliedModifiers[0].Value);
        Assert.AreEqual(result.Total, presentation.Total);
    }

    // §20, пункт 13: внутренние ID (SourceId, CompetencyId) никогда не
    // должны попадать в текст, который видит игрок.
    [Test]
    public void PlayerFacing_Breakdown_Text_Never_Contains_Internal_Ids()
    {
        HeroProfileData hero = new HeroProfileData();
        hero.SetCompetencyMastered(NarrativeCompetencyIds.Fieldcraft, true);
        NarrativeStateData state = new NarrativeStateData();

        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "check_dam_waterflow_01",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            CompetencyId = NarrativeCompetencyIds.Fieldcraft,
            Difficulty = NarrativeDifficulty.Ordinary
        };
        spec.ModifierRules.Add(new NarrativeContextModifierRule
        {
            SourceId = "companion_hunter",
            Label = "Охотник рядом",
            Value = 1,
            Condition = new NarrativeConditionGroup()
        });

        NarrativeEvaluationContext context = NewContext(hero, state);
        NarrativeCheckResult result = NarrativeCheckResolver.ResolvePassive(spec, context);
        NarrativeCheckPresentationData presentation = NarrativeCheckPresentationBuilder.Build(spec, result);

        string sourceLabel = NarrativeCheckPresentationBuilder.BuildSourceLabel(presentation);
        string breakdown = NarrativeCheckPresentationText.BuildFullBreakdown(presentation);

        Assert.IsFalse(sourceLabel.Contains(NarrativeCompetencyIds.Fieldcraft));
        Assert.IsFalse(breakdown.Contains("check_dam_waterflow_01"));
        Assert.IsFalse(breakdown.Contains("companion_hunter"));
        Assert.IsFalse(breakdown.Contains(NarrativeCompetencyIds.Fieldcraft));
        StringAssert.Contains("Охотник рядом", breakdown);
        StringAssert.Contains("Следопытство", breakdown);
    }

    // §20, пункт 15: hover/повторная сборка presentation читает уже готовый
    // результат и не запускает проверку заново — Build() не принимает
    // NarrativeEvaluationContext и не создаёт новую попытку в истории.
    [Test]
    public void PresentationBuilder_Build_Does_Not_Reresolve_The_Check()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeStateData state = new NarrativeStateData();
        NarrativeCheckSpec spec = new NarrativeCheckSpec
        {
            CheckId = "chk_no_reresolve",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            Difficulty = NarrativeDifficulty.Ordinary
        };

        NarrativeCheckResult result = NarrativeCheckResolver.ResolvePassive(spec, NewContext(hero, state));
        Assert.AreEqual(1, state.FindHistory("chk_no_reresolve").Attempts.Count);

        NarrativeCheckPresentationData first = NarrativeCheckPresentationBuilder.Build(spec, result);
        NarrativeCheckPresentationData second = NarrativeCheckPresentationBuilder.Build(spec, result);

        Assert.AreEqual(1, state.FindHistory("chk_no_reresolve").Attempts.Count);
        Assert.AreEqual(first.Total, second.Total);
        Assert.AreEqual(first.Success, second.Success);
    }

    // Инструкция "новое отображение пассивных наблюдений и проверок", §2/§8:
    // "СУЖДЕНИЕ" для проверки только качеством, "ЧУТЬЁ + СЛЕДОПЫТСТВО" —
    // качество + компетенция. UI добавляет двоеточие и УСПЕХ/ПРОВАЛ поверх
    // этой строки — сама BuildSourceLabel не должна меняться под это.
    [Test]
    public void BuildSourceLabel_QualityOnly_Vs_QualityPlusCompetency()
    {
        HeroProfileData hero = new HeroProfileData();
        NarrativeStateData state = new NarrativeStateData();

        NarrativeCheckSpec qualityOnly = new NarrativeCheckSpec
        {
            CheckId = "chk_quality_only",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Judgment,
            Difficulty = NarrativeDifficulty.Ordinary
        };
        NarrativeCheckResult qualityOnlyResult = NarrativeCheckResolver.ResolvePassive(qualityOnly, NewContext(hero, state));
        string qualityOnlyLabel = NarrativeCheckPresentationBuilder.BuildSourceLabel(
            NarrativeCheckPresentationBuilder.Build(qualityOnly, qualityOnlyResult));
        Assert.AreEqual("Суждение", qualityOnlyLabel);

        NarrativeCheckSpec qualityPlusCompetency = new NarrativeCheckSpec
        {
            CheckId = "chk_quality_plus_competency",
            Kind = NarrativeCheckKind.Passive,
            Quality = HeroQuality.Instinct,
            CompetencyId = NarrativeCompetencyIds.Fieldcraft,
            Difficulty = NarrativeDifficulty.Ordinary
        };
        NarrativeCheckResult combinedResult = NarrativeCheckResolver.ResolvePassive(qualityPlusCompetency, NewContext(hero, state));
        string combinedLabel = NarrativeCheckPresentationBuilder.BuildSourceLabel(
            NarrativeCheckPresentationBuilder.Build(qualityPlusCompetency, combinedResult));
        Assert.AreEqual("Чутьё + Следопытство", combinedLabel);
    }
}
