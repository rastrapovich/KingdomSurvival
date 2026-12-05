using System;
using System.Collections.Generic;

// Проверка вида места и строк пулов: дубли ID, пулы и ссылки на сцену,
// схватку и «идёт за», цены и веса, денежный эффект без суммы, хватает ли
// строк. Ошибки — строками для окна редактора, тестов и игры (вид с ошибками
// не открывается — безопасный выход: отряд остаётся снаружи).
public static class ExplorationValidator
{
    public static List<string> Validate(
        ExplorationSchemeDefinition scheme,
        IEnumerable<ExplorationSituationDefinition> situations,
        Func<string, bool> dialogueExists = null)
    {
        List<string> errors = new List<string>();
        if (scheme == null)
        {
            errors.Add("Вида места нет.");
            return errors;
        }
        string where = "«" + (string.IsNullOrWhiteSpace(scheme.DisplayName) ? scheme.Id : scheme.DisplayName) + "»: ";
        if (string.IsNullOrWhiteSpace(scheme.Id))
            errors.Add(where + "нет ID.");
        if (scheme.DefaultActionMinutes < 0)
            errors.Add(where + "отрицательная цена осмотра.");
        if (scheme.ImageAspect <= 0f)
            errors.Add(where + "пропорция рисунка должна быть больше нуля.");
        if (scheme.SharedPoolIds == null || scheme.SharedPoolIds.Count == 0)
            errors.Add(where + "не подключён ни один пул.");
        if (scheme.PoolPointsMin < 1 || scheme.PoolPointsMax < scheme.PoolPointsMin)
            errors.Add(where + "неверное число точек (от " + scheme.PoolPointsMin + " до " + scheme.PoolPointsMax + ").");

        List<ExplorationSituationDefinition> rows = new List<ExplorationSituationDefinition>();
        foreach (ExplorationSituationDefinition situation in situations ?? new List<ExplorationSituationDefinition>())
        {
            if (situation != null && scheme.SharedPoolIds != null && scheme.SharedPoolIds.Exists(situation.InPool))
                rows.Add(situation);
        }
        // Автор может отключить любое число уже подготовленных точек, вплоть до всего пула.
        // Проверка относится к составу базы, а верхнюю границу раскладки задают доступные точки.
        bool inUse = scheme.SandboxOnly || (scheme.WorldLocationIds != null && scheme.WorldLocationIds.Count > 0);
        if (inUse && rows.Count < scheme.PoolPointsMin)
            errors.Add(where + "в пулах " + rows.Count + " авторских точек — меньше наименьшего числа точек (" + scheme.PoolPointsMin + ").");


        errors.AddRange(ValidateSituations(rows, dialogueExists));
        return errors;
    }

    public static List<string> ValidateSituations(IEnumerable<ExplorationSituationDefinition> situations, Func<string, bool> dialogueExists = null)
    {
        List<string> errors = new List<string>();
        List<ExplorationSituationDefinition> rows = new List<ExplorationSituationDefinition>();
        foreach (ExplorationSituationDefinition situation in situations ?? new List<ExplorationSituationDefinition>())
        {
            if (situation != null)
                rows.Add(situation);
        }
        HashSet<string> ids = new HashSet<string>();
        foreach (ExplorationSituationDefinition situation in rows)
        {
            string at = "«" + (string.IsNullOrWhiteSpace(situation.Title) ? situation.Id : situation.Title) + "»: ";
            if (string.IsNullOrWhiteSpace(situation.Id))
                errors.Add(at + "нет ID.");
            else if (!ids.Add(situation.Id))
                errors.Add(at + "повторяется ID.");
            if (string.IsNullOrWhiteSpace(situation.Title))
                errors.Add(at + "нет названия.");
            if (situation.Weight < 0)
                errors.Add(at + "отрицательный вес.");
            if (situation.Minutes < -1)
                errors.Add(at + "отрицательная цена.");
            if (situation.AllowBattleBypass && (situation.Kind != ExplorationActionKind.Battle ||
                situation.BattleBypassMinutes < 0 || string.IsNullOrWhiteSpace(situation.SkipLabel) ||
                string.IsNullOrWhiteSpace(situation.SkipText)))
                errors.Add(at + "для обхода схватки нужны действие, итог и неотрицательная цена.");
            if (situation.PlaceCountMax > 0 && situation.PlaceCountMin > situation.PlaceCountMax)
                errors.Add(at + "«сколько раз в месте» — «от» больше «до».");
            if (!situation.CanRepeatInPlace && (situation.PlaceCountMin > 1 || situation.PlaceCountMax > 1))
                errors.Add(at + "схватка и точка со сценой не повторяются в месте (будет одна).");
            if (string.IsNullOrWhiteSpace(situation.LocationId))
                errors.Add(at + "не выбран пул.");
            ValidateEffect(errors, at, situation);
            if (situation.HasCheck && situation.FailureResult != null && situation.FailureResult.OwnEffect)
                ValidateEffect(errors, at + "при провале: ", situation.WithEffectOf(situation.FailureResult));
            if (situation.HasCheck && situation.SuccessResult != null && situation.SuccessResult.OwnEffect)
                ValidateEffect(errors, at + "при успехе: ", situation.WithEffectOf(situation.SuccessResult));
            bool anyRandomItem = situation.Effect == ExplorationEffectKind.RandomItem;
            List<ExplorationTextVariant> variants = situation.ResultVariants ?? new List<ExplorationTextVariant>();
            for (int i = 0; i < variants.Count; i++)
            {
                ExplorationTextVariant variant = variants[i];
                if (variant == null)
                    continue;
                string variantAt = at + "вариант итога " + (i + 1) + ": ";
                ExplorationSituationDefinition effective = situation.WithEffectOf(variant);
                if (variant.OwnEffect)
                    ValidateEffect(errors, variantAt, effective);
                if (effective.Effect == ExplorationEffectKind.RandomItem)
                    anyRandomItem = true;
                else if (!string.IsNullOrEmpty(variant.Text) && variant.Text.Contains("{item}"))
                    errors.Add(variantAt + "{item} работает только с последствием «случайная вещь пула».");
                if (!string.IsNullOrEmpty(variant.Text) && variant.Text.Contains("{gold}") && effective.Effect != ExplorationEffectKind.Money)
                    errors.Add(variantAt + "{gold} работает только с последствием «деньги».");
            }
            if (!string.IsNullOrEmpty(situation.DialogueId) && dialogueExists != null && !dialogueExists(situation.DialogueId))
                errors.Add(at + "нет сцены " + situation.DialogueId + ".");
            if (situation.HasCheck)
            {
                if (!NarrativeDifficulty.IsInValidRange(situation.CheckDifficulty))
                    errors.Add(at + "сложность проверки вне " + NarrativeDifficulty.MinDifficulty + "–" + NarrativeDifficulty.MaxDifficulty + ".");
                if (situation.Kind == ExplorationActionKind.Battle || !string.IsNullOrEmpty(situation.DialogueId))
                    errors.Add(at + "проверка работает только у точки рассказчика (у сцены и схватки — свои).");
            }
            if (situation.SpendRequiredItem && (string.IsNullOrEmpty(situation.RequiredItemId) ||
                situation.Kind == ExplorationActionKind.Battle || !string.IsNullOrEmpty(situation.DialogueId)))
                errors.Add(at + "снаряжение расходуется действием рассказчика; укажите ID вещи.");
            if (!string.IsNullOrEmpty(situation.FailureBattleId) &&
                (!situation.HasCheck || !rows.Exists(row => row.Id == situation.FailureBattleId &&
                    row.ParentId == situation.Id && row.Kind == ExplorationActionKind.Battle)))
                errors.Add(at + "провал должен запускать дочернюю схватку.");
            ValidateDialogueBattle(errors, at, situation, situation.DialogueBattleId, rows);
            if (situation.AlternateDialogueBattleIds != null)
                foreach (string battleId in situation.AlternateDialogueBattleIds)
                    ValidateDialogueBattle(errors, at, situation, battleId, rows);
            if (situation.Kind == ExplorationActionKind.Battle)
            {
                List<ExplorationEnemyEntry> enemies = situation.Enemies ?? new List<ExplorationEnemyEntry>();
                if (!enemies.Exists(enemy => enemy != null && !string.IsNullOrWhiteSpace(enemy.UnitTypeId)))
                    errors.Add(at + "схватка без противников.");
                foreach (ExplorationEnemyEntry enemy in enemies)
                    if (enemy != null && (enemy.CountMin < 1 || enemy.CountMax < enemy.CountMin))
                        errors.Add(at + "у противника «" + enemy.UnitTypeId + "» неверное число (от " + enemy.CountMin + " до " + enemy.CountMax + ").");
            }
            if (!string.IsNullOrEmpty(situation.ParentId))
            {
                ExplorationSituationDefinition parent = rows.Find(row => row.Id == situation.ParentId);
                if (parent == null)
                    errors.Add(at + "идёт за неизвестной строкой.");
                else if (!situation.AllPools().Exists(parent.InPool))
                    errors.Add(at + "идёт за строкой, у которой нет общего с ней пула.");
            }
            if (!anyRandomItem && !string.IsNullOrEmpty(situation.ResultText) && situation.ResultText.Contains("{item}"))
                errors.Add(at + "{item} в итоге работает только с последствием «случайная вещь пула».");
        }
        return errors;
    }

    private static void ValidateDialogueBattle(List<string> errors, string at, ExplorationSituationDefinition situation,
        string battleId, List<ExplorationSituationDefinition> rows)
    {
        if (!string.IsNullOrEmpty(battleId) &&
            (string.IsNullOrEmpty(situation.DialogueId) || situation.Kind == ExplorationActionKind.Battle ||
                !rows.Exists(row => row.Id == battleId && row.ParentId == situation.Id && row.Kind == ExplorationActionKind.Battle)))
            errors.Add(at + "для запуска боя после сцены укажите диалог и дочернюю схватку «" + battleId + "».");
    }

    // Последствие точки или варианта: нужные поля заполнены, «от» не больше «до».
    private static void ValidateEffect(List<string> errors, string at, ExplorationSituationDefinition effect)
    {
        if (effect.Effect == ExplorationEffectKind.Money && effect.Amount == 0)
            errors.Add(at + "деньги без суммы.");
        if (effect.Effect == ExplorationEffectKind.Money && effect.AmountFactorMax > 0f && effect.AmountFactorMin > effect.AmountFactorMax)
            errors.Add(at + "коэффициент денег «от» больше «до».");
        if ((effect.Effect == ExplorationEffectKind.Item || effect.Effect == ExplorationEffectKind.RandomItem) &&
            effect.ItemCountMax > 0 && effect.ItemCountMin > effect.ItemCountMax)
            errors.Add(at + "количество вещей «от» больше «до».");
        if ((effect.Effect == ExplorationEffectKind.Item || effect.Effect == ExplorationEffectKind.Knowledge ||
             effect.Effect == ExplorationEffectKind.Flag || effect.Effect == ExplorationEffectKind.PlaceFlag ||
             effect.Effect == ExplorationEffectKind.RevealStage) &&
            string.IsNullOrWhiteSpace(effect.EffectParam))
            errors.Add(at + "у последствия не указано, что именно.");
    }
}
