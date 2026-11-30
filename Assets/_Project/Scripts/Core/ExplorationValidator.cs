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
        int usable = rows.FindAll(row => row.Enabled).Count;
        // Вид, ещё не назначенный ни на одно место, пустым пулом не ошибка: его наполняют.
        bool inUse = scheme.SandboxOnly || (scheme.WorldLocationIds != null && scheme.WorldLocationIds.Count > 0);
        if (inUse && usable < scheme.PoolPointsMin)
            errors.Add(where + "в пулах " + usable + " включённых строк — меньше наименьшего числа точек (" + scheme.PoolPointsMin + ").");

        LocalLocationDefinition battle = string.IsNullOrEmpty(scheme.LocalLocationId) ? null : LocalLocationCatalog.Find(scheme.LocalLocationId);
        if (!string.IsNullOrEmpty(scheme.LocalLocationId) && battle == null)
            errors.Add(where + "нет поля боя " + scheme.LocalLocationId + ".");
        foreach (ExplorationSituationDefinition row in rows)
        {
            if (!ExplorationService.IsBattle(row) || !row.Enabled)
                continue;
            bool forThisPlace = row.PlaceIds == null || row.PlaceIds.Count == 0 || scheme.WorldLocationIds.Exists(row.PlaceIds.Contains);
            if (forThisPlace && (battle == null || battle.FindEncounter(row.EncounterId) == null))
                errors.Add(where + "у схватки «" + row.Title + "» нет столкновения на поле боя вида.");
        }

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
            if (string.IsNullOrWhiteSpace(situation.LocationId))
                errors.Add(at + "не выбран пул.");
            if (situation.Effect == ExplorationEffectKind.Money && situation.Amount == 0)
                errors.Add(at + "деньги без суммы.");
            if (situation.Effect == ExplorationEffectKind.Money && situation.AmountFactorMax > 0f && situation.AmountFactorMin > situation.AmountFactorMax)
                errors.Add(at + "коэффициент денег «от» больше «до».");
            if ((situation.Effect == ExplorationEffectKind.Item || situation.Effect == ExplorationEffectKind.RandomItem) &&
                situation.ItemCountMax > 0 && situation.ItemCountMin > situation.ItemCountMax)
                errors.Add(at + "количество вещей «от» больше «до».");
            if ((situation.Effect == ExplorationEffectKind.Item || situation.Effect == ExplorationEffectKind.Knowledge ||
                 situation.Effect == ExplorationEffectKind.Flag || situation.Effect == ExplorationEffectKind.RevealStage) &&
                string.IsNullOrWhiteSpace(situation.EffectParam))
                errors.Add(at + "у последствия не указано, что именно.");
            if (!string.IsNullOrEmpty(situation.DialogueId) && dialogueExists != null && !dialogueExists(situation.DialogueId))
                errors.Add(at + "нет сцены " + situation.DialogueId + ".");
            if (situation.HasCheck)
            {
                if (!NarrativeDifficulty.IsInValidRange(situation.CheckDifficulty))
                    errors.Add(at + "сложность проверки вне " + NarrativeDifficulty.MinDifficulty + "–" + NarrativeDifficulty.MaxDifficulty + ".");
                if (situation.Kind == ExplorationActionKind.Battle || !string.IsNullOrEmpty(situation.DialogueId))
                    errors.Add(at + "проверка работает только у точки рассказчика (у сцены и схватки — свои).");
            }
            if (situation.Kind == ExplorationActionKind.Battle && string.IsNullOrWhiteSpace(situation.EncounterId))
                errors.Add(at + "схватка без столкновения.");
            if (!string.IsNullOrEmpty(situation.ParentId))
            {
                ExplorationSituationDefinition parent = rows.Find(row => row.Id == situation.ParentId);
                if (parent == null)
                    errors.Add(at + "идёт за неизвестной строкой.");
                else if (!situation.AllPools().Exists(parent.InPool))
                    errors.Add(at + "идёт за строкой, у которой нет общего с ней пула.");
            }
            if (situation.Effect != ExplorationEffectKind.RandomItem && situation.Effect != ExplorationEffectKind.Find &&
                !string.IsNullOrEmpty(situation.ResultText) && situation.ResultText.Contains("{item}"))
                errors.Add(at + "{item} в итоге работает только с последствиями «случайная вещь пула» и «находка».");
            if (situation.Effect == ExplorationEffectKind.Find)
            {
                bool item = situation.FindItemOn && situation.FindItemWeight > 0;
                bool gold = situation.FindGoldOn && situation.FindGoldWeight > 0;
                bool nothing = situation.FindNothingOn && situation.FindNothingWeight > 0;
                if (!item && !gold && !nothing)
                    errors.Add(at + "у находки не включён ни один исход.");
                if (gold && situation.Amount == 0)
                    errors.Add(at + "у находки включено золото без суммы.");
                if (situation.AmountFactorMax > 0f && situation.AmountFactorMin > situation.AmountFactorMax)
                    errors.Add(at + "коэффициент денег «от» больше «до».");
                if (situation.ItemCountMax > 0 && situation.ItemCountMin > situation.ItemCountMax)
                    errors.Add(at + "количество вещей «от» больше «до».");
            }
        }
        return errors;
    }
}
