using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public enum NarrativeCheckKind
{
    Passive,
    ActiveReturnable,
    ActiveDecisive
}

// Именованные значения сложности под D12 (канон v1.77 §27.12.9; при
// характеристике 5 без преимущества: 7 — 92%, 10 — 67%, 13 — 42%, 15 — 25%,
// 17 и выше — только натуральная 12). Промежуточные значения разрешены.
public static class NarrativeDifficulty
{
    public const int Obvious = 7;
    public const int Simple = 10;
    public const int Ordinary = 13;
    public const int Demanding = 15;
    public const int Hard = 17;
    public const int VeryHard = 19;
    public const int Exceptional = 21;
    public const int Legendary = 23;

    // Любое целое от 5 до 23, шаг 1 (решение пользователя 07.12.2026).
    public const int MinDifficulty = 5;
    public const int MaxDifficulty = Legendary;

    public static int Clamp(int difficulty)
    {
        return difficulty < MinDifficulty ? MinDifficulty : difficulty > MaxDifficulty ? MaxDifficulty : difficulty;
    }

    public static bool IsInValidRange(int difficulty)
    {
        return difficulty >= MinDifficulty && difficulty <= MaxDifficulty;
    }
}

// Канон v1.77 §27.12.4: преимущество — больший из двух D12, помеха —
// меньший; оба сразу — один D12. Источники не накапливаются.
public enum NarrativeCheckEdge
{
    None,
    Advantage,
    Disadvantage
}

public static class NarrativeCheckMath
{
    public const int MinContextModifier = -3;
    public const int MaxContextModifier = 3;

    // Единый кубик игры — D12 (канон v1.77 §27.12.4).
    public const int DieSides = 12;
    public const int NaturalFailure = 1;
    public const int NaturalSuccess = 12;

    // Пассивная проверка без броска: база + характеристика + модификатор.
    // Числа — рабочие значения Базы развития (7 / 8 / 5).
    public static int PassiveBase => ProgressionRules.Current.PassiveBase;

    public static int PassiveBaseFor(NarrativeCheckEdge edge)
    {
        ProgressionRules rules = ProgressionRules.Current;
        switch (edge)
        {
            case NarrativeCheckEdge.Advantage: return rules.PassiveAdvantageBase;
            case NarrativeCheckEdge.Disadvantage: return rules.PassiveDisadvantageBase;
            default: return rules.PassiveBase;
        }
    }

    // Итог источников: есть оба вида — отмена (один кубик).
    public static NarrativeCheckEdge CombineEdges(int advantageSources, int disadvantageSources)
    {
        bool advantage = advantageSources > 0;
        bool disadvantage = disadvantageSources > 0;
        if (advantage == disadvantage)
            return NarrativeCheckEdge.None;
        return advantage ? NarrativeCheckEdge.Advantage : NarrativeCheckEdge.Disadvantage;
    }

    public static int ClampQuality(int value)
    {
        return Clamp(value, HeroProfileData.MinQualityValue, HeroProfileData.MaxQualityValue);
    }

    // Компетенция освоена (1) или нет (0) — канон v1.77 §27.12.2.
    public static int ClampCompetency(int value)
    {
        return Clamp(value, 0, 1);
    }

    public static int ClampContextModifier(int value)
    {
        return Clamp(value, MinContextModifier, MaxContextModifier);
    }

    private static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}

// Точные вероятности D12 без симуляции: 12 исходов одного кубика,
// 144 упорядоченные пары для преимущества и помехи. Натуральная 12 —
// автоуспех, натуральная 1 — автопровал (канон v1.77 §27.12.4).
public static class NarrativeProbabilityTable
{
    // Успешна ли грань kept при нужном броске requiredRoll (= сложность −
    // бонус): 12 всегда, 1 никогда, иначе kept ≥ requiredRoll.
    public static bool IsSuccessfulFace(int kept, int requiredRoll)
    {
        if (kept >= NarrativeCheckMath.NaturalSuccess)
            return true;
        if (kept <= NarrativeCheckMath.NaturalFailure)
            return false;
        return kept >= requiredRoll;
    }

    // Сколько из 12 граней дают успех (от 1 до 11).
    public static int SuccessfulFaces(int requiredRoll)
    {
        int count = 0;
        for (int face = 1; face <= NarrativeCheckMath.DieSides; face++)
        {
            if (IsSuccessfulFace(face, requiredRoll))
                count++;
        }
        return count;
    }

    public static double GetSuccessProbability(int requiredRoll)
    {
        return GetSuccessProbability(requiredRoll, NarrativeCheckEdge.None);
    }

    public static double GetSuccessProbability(int requiredRoll, NarrativeCheckEdge edge)
    {
        double p = SuccessfulFaces(requiredRoll) / (double)NarrativeCheckMath.DieSides;
        switch (edge)
        {
            case NarrativeCheckEdge.Advantage: return 1.0 - (1.0 - p) * (1.0 - p);
            case NarrativeCheckEdge.Disadvantage: return p * p;
            default: return p;
        }
    }

    // Какой кубик идёт в итог: больший при преимуществе, меньший при помехе,
    // первый — без них. Кубики не суммируются.
    public static int KeptDie(int dieOne, int dieTwo, NarrativeCheckEdge edge)
    {
        switch (edge)
        {
            case NarrativeCheckEdge.Advantage: return Math.Max(dieOne, dieTwo);
            case NarrativeCheckEdge.Disadvantage: return Math.Min(dieOne, dieTwo);
            default: return dieOne;
        }
    }
}

// Стабильный детерминированный ГПСЧ. Не использует UnityEngine.Random,
// общий System.Random или string.GetHashCode() (нестабилен между
// платформами/запусками) — только FNV-1a по UTF8-байтам и SplitMix64.
public static class NarrativeDeterministicRandom
{
    public static ulong ComputeSeed(int worldSeed, string checkId, int attemptNumber)
    {
        string key =
            worldSeed.ToString(CultureInfo.InvariantCulture) + "|" +
            (checkId ?? string.Empty) + "|" +
            attemptNumber.ToString(CultureInfo.InvariantCulture);
        return Fnv1a64(key);
    }

    // Два независимых D12 из устойчивого потока попытки. pairIndex 0 —
    // бросок, 1 — переброс (следующие значения того же потока): перезагрузка
    // не меняет ни бросок, ни переброс (канон v1.77 §27.12.4). Второй кубик
    // бросается всегда, а идёт в дело только при преимуществе или помехе.
    public static void RollD12Pair(int worldSeed, string checkId, int attemptNumber, int pairIndex, out int dieOne, out int dieTwo)
    {
        ulong state = ComputeSeed(worldSeed, checkId, attemptNumber);
        for (int skip = 0; skip < Math.Max(0, pairIndex) * 2; skip++)
            NextSplitMix64(ref state);
        dieOne = 1 + (int)(NextSplitMix64(ref state) % NarrativeCheckMath.DieSides);
        dieTwo = 1 + (int)(NextSplitMix64(ref state) % NarrativeCheckMath.DieSides);
    }

    private static ulong Fnv1a64(string text)
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;

        ulong hash = offsetBasis;
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        for (int i = 0; i < bytes.Length; i++)
        {
            hash ^= bytes[i];
            hash *= prime;
        }
        return hash;
    }

    private static ulong NextSplitMix64(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}

// Контекстный модификатор с условием применения (§5): применяется, только
// если Condition выполняется в текущем NarrativeEvaluationContext.
[Serializable]
public sealed class NarrativeContextModifierRule
{
    public string SourceId = string.Empty;
    public string Label = string.Empty;
    public int Value;
    // Ситуация может дать преимущество или помеху вместо числа (или вместе).
    public NarrativeCheckEdge Edge;
    public NarrativeConditionGroup Condition = new NarrativeConditionGroup();

    public bool IsApplicable(NarrativeEvaluationContext context)
    {
        return Condition == null || Condition.Evaluate(context);
    }
}

// Неизменяемый снимок одного реально сработавшего контекстного
// модификатора в момент расчёта проверки. Хранится в NarrativeCheckResult
// (не в NarrativeCheckSpec/NarrativeContextModifierRule), потому что
// игровое состояние к моменту показа tooltip могло уже измениться — см.
// §8 инструкции по визуализации проверок ("tooltip обязан показывать
// снимок фактического расчёта, а не пересчитывать его заново").
[Serializable]
public sealed class NarrativeAppliedModifierSnapshot
{
    public string SourceId = string.Empty;
    public string Label = string.Empty;
    public int Value;
    public NarrativeCheckEdge Edge;

    public NarrativeAppliedModifierSnapshot()
    {
    }

    public NarrativeAppliedModifierSnapshot(string sourceId, string label, int value,
        NarrativeCheckEdge edge = NarrativeCheckEdge.None)
    {
        SourceId = sourceId ?? string.Empty;
        Label = label ?? string.Empty;
        Value = value;
        Edge = edge;
    }
}

[Serializable]
public sealed class NarrativeCheckSpec
{
    public string CheckId = string.Empty;
    public NarrativeCheckKind Kind;
    public HeroQuality Quality;

    // Пусто — компетенция не участвует в проверке.
    public string CompetencyId = string.Empty;

    public int Difficulty = NarrativeDifficulty.Ordinary;
    public List<NarrativeContextModifierRule> ModifierRules = new List<NarrativeContextModifierRule>();
    public bool OncePerExplorationPlace;

    public NarrativeCheckSpec ForPlace(GameState state)
    {
        if (!OncePerExplorationPlace || !ExplorationService.IsActive(state))
            return this;
        NarrativeCheckSpec check = (NarrativeCheckSpec)MemberwiseClone();
        check.CheckId = ExplorationService.PlaceKey(state, ExplorationService.ActiveScheme(state)) + ":" + CheckId;
        return check;
    }
}

// Competency — 1, если компетенция проверки освоена (даёт преимущество, а не
// число). Bonus = характеристика + модификатор (канон v1.77 §27.12.4).
public readonly struct NarrativeCheckMathBreakdown
{
    public readonly int Quality;
    public readonly int Competency;
    public readonly int RawContextModifier;
    public readonly int AppliedContextModifier;
    public readonly int Bonus;
    public readonly int AdvantageSources;
    public readonly int DisadvantageSources;
    public readonly NarrativeCheckEdge Edge;
    public readonly IReadOnlyList<NarrativeContextModifierRule> AppliedModifiers;

    public NarrativeCheckMathBreakdown(
        int quality,
        int competency,
        int rawContextModifier,
        int appliedContextModifier,
        IReadOnlyList<NarrativeContextModifierRule> appliedModifiers,
        int advantageSources = 0,
        int disadvantageSources = 0)
    {
        Quality = quality;
        Competency = competency;
        RawContextModifier = rawContextModifier;
        AppliedContextModifier = appliedContextModifier;
        Bonus = quality + appliedContextModifier;
        AdvantageSources = advantageSources;
        DisadvantageSources = disadvantageSources;
        Edge = NarrativeCheckMath.CombineEdges(advantageSources, disadvantageSources);
        AppliedModifiers = appliedModifiers;
    }
}

public enum NarrativeCheckForcedOutcome
{
    None,
    ForceSuccess,
    ForceFailure
}

public enum NarrativeCheckAttemptOutcome
{
    Resolved,
    Blocked,
    AlreadyDecided
}

public sealed class NarrativeCheckAttempt
{
    public NarrativeCheckAttemptOutcome Outcome;
    public NarrativeCheckResult Result;
    public string BlockReason;
}

// Единственная точка математики и учёта состояния проверок. Условия,
// текст и переходы (диалоги/Encounter) сюда не входят — см. §7-§8.
public static class NarrativeCheckResolver
{
    public static NarrativeCheckMathBreakdown ComputeBreakdown(NarrativeCheckSpec spec, NarrativeEvaluationContext context)
    {
        if (spec == null)
            throw new ArgumentNullException(nameof(spec));
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        int quality = context.Hero.GetQuality(spec.Quality);
        int competency = string.IsNullOrWhiteSpace(spec.CompetencyId)
            ? 0
            : context.Hero.GetCompetency(spec.CompetencyId);

        // Применимая освоенная компетенция — источник преимущества.
        int advantage = competency > 0 ? 1 : 0;
        int disadvantage = 0;
        int rawContext = 0;
        List<NarrativeContextModifierRule> applied = new List<NarrativeContextModifierRule>();
        if (spec.ModifierRules != null)
        {
            for (int i = 0; i < spec.ModifierRules.Count; i++)
            {
                NarrativeContextModifierRule rule = spec.ModifierRules[i];
                if (rule == null || !rule.IsApplicable(context))
                    continue;

                rawContext += rule.Value;
                CountEdge(rule, ref advantage, ref disadvantage);
                applied.Add(rule);
            }
        }

        // 12Е-5: прибавки от особенностей (например, Зацепка) — как контекстные
        // модификаторы, чтобы их было видно в разборе проверки.
        List<NarrativeContextModifierRule> featureRules = new List<NarrativeContextModifierRule>();
        FeatureCheckHooks.CollectModifiers(spec, context, featureRules);
        foreach (NarrativeContextModifierRule rule in featureRules)
        {
            rawContext += rule.Value;
            CountEdge(rule, ref advantage, ref disadvantage);
            applied.Add(rule);
        }

        int appliedContext = NarrativeCheckMath.ClampContextModifier(rawContext);
        return new NarrativeCheckMathBreakdown(quality, competency, rawContext, appliedContext, applied, advantage, disadvantage);
    }

    private static void CountEdge(NarrativeContextModifierRule rule, ref int advantage, ref int disadvantage)
    {
        if (rule.Edge == NarrativeCheckEdge.Advantage)
            advantage++;
        else if (rule.Edge == NarrativeCheckEdge.Disadvantage)
            disadvantage++;
    }

    // Пассивная проверка — детерминированный порог без броска и без
    // натуральных исходов: база (7 / 8 / 5 по преимуществу) + бонус.
    public static NarrativeCheckResult ResolvePassive(NarrativeCheckSpec spec, NarrativeEvaluationContext context)
    {
        RequireKind(spec, NarrativeCheckKind.Passive);
        NarrativeCheckMathBreakdown breakdown = ComputeBreakdown(spec, context);
        int total = NarrativeCheckMath.PassiveBaseFor(breakdown.Edge) + breakdown.Bonus;
        bool success = total >= spec.Difficulty;

        NarrativeCheckResult result = new NarrativeCheckResult(
            spec.CheckId,
            attemptNumber: 1,
            success,
            dieOne: 0,
            dieTwo: 0,
            breakdown.Quality,
            breakdown.Competency,
            breakdown.RawContextModifier,
            breakdown.AppliedContextModifier,
            total,
            spec.Difficulty,
            appliedModifiers: BuildAppliedModifierSnapshots(breakdown.AppliedModifiers),
            edge: breakdown.Edge);

        context.State.RecordCheckResult(NarrativeCheckKind.Passive, result);
        return result;
    }

    // Копия реально сработавших правил в момент расчёта — см. каммент
    // NarrativeAppliedModifierSnapshot. Список правил (NarrativeContextModifierRule)
    // сам по себе не сериализуется в результат: только неизменяемый снимок.
    private static List<NarrativeAppliedModifierSnapshot> BuildAppliedModifierSnapshots(
        IReadOnlyList<NarrativeContextModifierRule> appliedModifiers)
    {
        List<NarrativeAppliedModifierSnapshot> snapshots = new List<NarrativeAppliedModifierSnapshot>();
        if (appliedModifiers == null)
            return snapshots;

        for (int i = 0; i < appliedModifiers.Count; i++)
        {
            NarrativeContextModifierRule rule = appliedModifiers[i];
            if (rule == null)
                continue;

            snapshots.Add(new NarrativeAppliedModifierSnapshot(rule.SourceId, rule.Label, rule.Value, rule.Edge));
        }

        return snapshots;
    }

    public static double GetActiveSuccessProbability(NarrativeCheckSpec spec, NarrativeEvaluationContext context)
    {
        RequireActiveKind(spec);
        NarrativeCheckMathBreakdown breakdown = ComputeBreakdown(spec, context);
        int requiredRoll = spec.Difficulty - breakdown.Bonus;
        return NarrativeProbabilityTable.GetSuccessProbability(requiredRoll, breakdown.Edge);
    }

    // Итог броска: выбранный кубик + бонус; натуральные 12 и 1 решают сами.
    public static NarrativeCheckResult BuildRolledResult(NarrativeCheckSpec spec, int attemptNumber,
        NarrativeCheckMathBreakdown breakdown, int dieOne, int dieTwo,
        List<NarrativeAppliedModifierSnapshot> appliedModifiers)
    {
        int kept = NarrativeProbabilityTable.KeptDie(dieOne, dieTwo, breakdown.Edge);
        int total = kept + breakdown.Bonus;
        bool success = NarrativeProbabilityTable.IsSuccessfulFace(kept, spec.Difficulty - breakdown.Bonus);
        return new NarrativeCheckResult(
            spec.CheckId,
            attemptNumber,
            success,
            dieOne,
            breakdown.Edge == NarrativeCheckEdge.None ? 0 : dieTwo,
            breakdown.Quality,
            breakdown.Competency,
            breakdown.RawContextModifier,
            breakdown.AppliedContextModifier,
            total,
            spec.Difficulty,
            appliedModifiers: appliedModifiers,
            edge: breakdown.Edge);
    }

    // Проверяет, можно ли прямо сейчас совершить попытку, не тратя её и не
    // трогая состояние. Используется для построения списка доступных/
    // заблокированных вариантов (§12) без побочных эффектов.
    public static NarrativeCheckAttemptOutcome PeekAvailability(
        NarrativeCheckSpec spec,
        NarrativeStateData state,
        out NarrativeCheckResult existingResult,
        out string blockReason)
    {
        RequireActiveKind(spec);
        if (state == null)
            throw new ArgumentNullException(nameof(state));

        existingResult = null;
        blockReason = null;

        NarrativeCheckHistoryEntry history = state.FindHistory(spec.CheckId);

        if (spec.Kind == NarrativeCheckKind.ActiveDecisive && history != null && history.Attempts.Count > 0)
        {
            existingResult = history.LatestResult;
            return NarrativeCheckAttemptOutcome.AlreadyDecided;
        }

        if (spec.Kind == NarrativeCheckKind.ActiveReturnable && history != null && history.IsLocked)
        {
            blockReason = "Проверка заблокирована после провала и ждёт разблокировки.";
            return NarrativeCheckAttemptOutcome.Blocked;
        }

        return NarrativeCheckAttemptOutcome.Resolved;
    }

    public static NarrativeCheckAttempt TryResolveActive(
        NarrativeCheckSpec spec,
        NarrativeEvaluationContext context,
        int worldSeed)
    {
        return ResolveActiveCore(spec, context, worldSeed, NarrativeCheckForcedOutcome.None);
    }

    // Только для авторского Preview в редакторе. Игровой runtime обязан
    // вызывать только TryResolveActive — см. §13/§20 (тест "игровой runtime
    // не содержит режима принудительного результата").
    public static NarrativeCheckAttempt TryResolveActiveForPreview(
        NarrativeCheckSpec spec,
        NarrativeEvaluationContext context,
        int worldSeed,
        NarrativeCheckForcedOutcome forcedOutcome)
    {
        return ResolveActiveCore(spec, context, worldSeed, forcedOutcome);
    }

    private static NarrativeCheckAttempt ResolveActiveCore(
        NarrativeCheckSpec spec,
        NarrativeEvaluationContext context,
        int worldSeed,
        NarrativeCheckForcedOutcome forcedOutcome)
    {
        RequireActiveKind(spec);
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        NarrativeCheckAttemptOutcome peek = PeekAvailability(spec, context.State, out NarrativeCheckResult existingResult, out string blockReason);
        if (peek == NarrativeCheckAttemptOutcome.AlreadyDecided)
            return new NarrativeCheckAttempt { Outcome = peek, Result = existingResult };
        if (peek == NarrativeCheckAttemptOutcome.Blocked)
            return new NarrativeCheckAttempt { Outcome = peek, BlockReason = blockReason };

        NarrativeCheckHistoryEntry history = context.State.FindHistory(spec.CheckId);
        int attemptNumber = (history?.Attempts.Count ?? 0) + 1;
        NarrativeCheckMathBreakdown breakdown = ComputeBreakdown(spec, context);
        List<NarrativeAppliedModifierSnapshot> appliedModifiers = BuildAppliedModifierSnapshots(breakdown.AppliedModifiers);

        NarrativeCheckResult result;
        if (forcedOutcome == NarrativeCheckForcedOutcome.None)
        {
            NarrativeDeterministicRandom.RollD12Pair(worldSeed, spec.CheckId, attemptNumber, 0, out int dieOne, out int dieTwo);
            result = BuildRolledResult(spec, attemptNumber, breakdown, dieOne, dieTwo, appliedModifiers);
        }
        else
        {
            bool success = forcedOutcome == NarrativeCheckForcedOutcome.ForceSuccess;
            result = new NarrativeCheckResult(
                spec.CheckId,
                attemptNumber,
                success,
                dieOne: 0,
                dieTwo: 0,
                breakdown.Quality,
                breakdown.Competency,
                breakdown.RawContextModifier,
                breakdown.AppliedContextModifier,
                total: breakdown.Bonus,
                spec.Difficulty,
                isForcedByPreview: true,
                appliedModifiers: appliedModifiers,
                edge: breakdown.Edge);
        }

        context.State.RecordCheckResult(spec.Kind, result);

        // Канон v1.77 §27.12.2: практики больше нет — применение компетенции
        // остаётся следом в фактах мира и Хронике, а не шкалой роста.

        // 12Е-4/12Е-5: отложенные перебросы и особенности Командира узнают о
        // решённой проверке; результат — окончательный, после перебросов.
        if (forcedOutcome == NarrativeCheckForcedOutcome.None && context.GameState != null)
            result = FeatureCheckHooks.AfterResolved(spec, context, result);

        return new NarrativeCheckAttempt { Outcome = NarrativeCheckAttemptOutcome.Resolved, Result = result };
    }

    private static void RequireActiveKind(NarrativeCheckSpec spec)
    {
        if (spec == null)
            throw new ArgumentNullException(nameof(spec));
        if (spec.Kind != NarrativeCheckKind.ActiveReturnable && spec.Kind != NarrativeCheckKind.ActiveDecisive)
        {
            throw new ArgumentException(
                "Ожидалась активная проверка (ActiveReturnable/ActiveDecisive), получено: " + spec.Kind,
                nameof(spec));
        }
    }

    private static void RequireKind(NarrativeCheckSpec spec, NarrativeCheckKind expected)
    {
        if (spec == null)
            throw new ArgumentNullException(nameof(spec));
        if (spec.Kind != expected)
        {
            throw new ArgumentException(
                "Ожидался тип проверки " + expected + ", получено: " + spec.Kind,
                nameof(spec));
        }
    }
}
