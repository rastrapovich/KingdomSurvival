using System;
using System.Collections.Generic;

// Проверка схемы места и строк «Ситуаций исследования»: дубли ID, ссылки на
// место/этап/диалог/встречу, достижимость от входа, цены и веса, скрытые
// точки без раскрытия, денежный эффект без суммы. Ошибки — строками для окна
// редактора, тестов и игры (место с ошибками не открывается — безопасный
// выход: отряд остаётся снаружи).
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
            errors.Add("Схемы нет.");
            return errors;
        }
        string where = "«" + (string.IsNullOrWhiteSpace(scheme.DisplayName) ? scheme.Id : scheme.DisplayName) + "»: ";
        if (string.IsNullOrWhiteSpace(scheme.Id))
            errors.Add(where + "у схемы нет ID.");
        if (scheme.DefaultActionMinutes < 0)
            errors.Add(where + "отрицательная цена осмотра по умолчанию.");
        if (scheme.ImageAspect <= 0f)
            errors.Add(where + "пропорция рисунка должна быть больше нуля.");

        HashSet<string> stageIds = new HashSet<string>();
        foreach (ExplorationStageDefinition stage in scheme.Stages)
        {
            if (stage == null || string.IsNullOrWhiteSpace(stage.Id))
            {
                errors.Add(where + "этап без ID.");
                continue;
            }
            if (!stageIds.Add(stage.Id))
                errors.Add(where + "дубль ID этапа " + stage.Id + ".");
        }

        ExplorationStageDefinition entry = scheme.FindStage(scheme.EntryStageId);
        if (string.IsNullOrWhiteSpace(scheme.EntryStageId) || entry == null)
            errors.Add(where + "не задан вход (начальная точка).");

        List<ExplorationSituationDefinition> rows = new List<ExplorationSituationDefinition>();
        foreach (ExplorationSituationDefinition situation in situations ?? new List<ExplorationSituationDefinition>())
        {
            if (situation != null)
                rows.Add(situation);
        }
        HashSet<string> revealedBySituation = new HashSet<string>();
        foreach (ExplorationSituationDefinition situation in rows)
        {
            if (situation.Effect == ExplorationEffectKind.RevealStage && situation.LocationId == scheme.Id)
                revealedBySituation.Add(situation.EffectParam);
        }

        LocalLocationDefinition battleLocation = string.IsNullOrEmpty(scheme.LocalLocationId) ? null : LocalLocationCatalog.Find(scheme.LocalLocationId);
        if (!string.IsNullOrEmpty(scheme.LocalLocationId) && battleLocation == null)
            errors.Add(where + "нет исследуемого места боя " + scheme.LocalLocationId + ".");

        foreach (ExplorationStageDefinition stage in scheme.Stages)
        {
            if (stage == null || string.IsNullOrWhiteSpace(stage.Id))
                continue;
            string at = where + "этап " + stage.Id + ": ";
            if (stage.X < 0f || stage.X > 1f || stage.Y < 0f || stage.Y > 1f)
                errors.Add(at + "точка вне рисунка (доли 0…1).");
            foreach (string from in stage.LinkedFrom ?? new List<string>())
            {
                if (!stageIds.Contains(from))
                    errors.Add(at + "связь от неизвестного этапа " + from + ".");
            }
            if (stage.HiddenAtStart && stage != entry && (stage.RevealWhen?.Conditions == null || stage.RevealWhen.Conditions.Count == 0) &&
                !revealedBySituation.Contains(stage.Id))
                errors.Add(at + "скрытая точка без условия раскрытия.");

            HashSet<string> actionIds = new HashSet<string>();
            foreach (ExplorationActionDefinition action in stage.Actions)
            {
                if (action == null || string.IsNullOrWhiteSpace(action.Id))
                {
                    errors.Add(at + "действие без ID.");
                    continue;
                }
                if (!actionIds.Add(action.Id))
                    errors.Add(at + "дубль ID действия " + action.Id + ".");
                if (action.Minutes < -1)
                    errors.Add(at + "отрицательная цена действия " + action.Id + ".");
                if (action.Kind == ExplorationActionKind.Battle)
                {
                    if (battleLocation == null || battleLocation.FindEncounter(action.EncounterId) == null)
                        errors.Add(at + "неверная ссылка на встречу " + action.EncounterId + ".");
                }
                else if (!string.IsNullOrEmpty(action.SituationId))
                {
                    ExplorationSituationDefinition linked = rows.Find(row => row.Id == action.SituationId);
                    if (linked == null)
                        errors.Add(at + "нет ситуации " + action.SituationId + ".");
                    else if (linked.LocationId != scheme.Id || !linked.AllowsStage(stage.Id))
                        errors.Add(at + "ситуация " + action.SituationId + " назначена другому месту или этапу.");
                }
            }
        }

        // Достижимость от входа по связям.
        if (entry != null)
        {
            HashSet<string> reached = new HashSet<string> { entry.Id };
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (ExplorationStageDefinition stage in scheme.Stages)
                {
                    if (stage == null || reached.Contains(stage.Id) || stage.LinkedFrom == null)
                        continue;
                    if (stage.LinkedFrom.Exists(reached.Contains))
                    {
                        reached.Add(stage.Id);
                        grew = true;
                    }
                }
            }
            foreach (ExplorationStageDefinition stage in scheme.Stages)
            {
                if (stage != null && !string.IsNullOrWhiteSpace(stage.Id) && !reached.Contains(stage.Id))
                    errors.Add(where + "этап " + stage.Id + " недостижим от входа.");
            }
        }

        errors.AddRange(ValidateSituations(rows.FindAll(row => row.LocationId == scheme.Id), scheme, dialogueExists));
        return errors;
    }

    // Строки таблицы: общие проверки и ссылки на схему своего места.
    public static List<string> ValidateSituations(
        IEnumerable<ExplorationSituationDefinition> situations,
        ExplorationSchemeDefinition scheme,
        Func<string, bool> dialogueExists = null)
    {
        List<string> errors = new List<string>();
        HashSet<string> ids = new HashSet<string>();
        foreach (ExplorationSituationDefinition situation in situations ?? new List<ExplorationSituationDefinition>())
        {
            if (situation == null)
                continue;
            string at = "Ситуация " + (string.IsNullOrWhiteSpace(situation.Id) ? "(без ID)" : situation.Id) + ": ";
            if (string.IsNullOrWhiteSpace(situation.Id))
                errors.Add(at + "нет ID.");
            else if (!ids.Add(situation.Id))
                errors.Add(at + "дубль ID.");
            if (situation.Weight < 0)
                errors.Add(at + "отрицательный вес.");
            if (situation.Minutes < -1)
                errors.Add(at + "отрицательная цена.");
            if (situation.Mode == ExplorationSituationMode.Pool && situation.Minutes >= 0)
                errors.Add(at + "у строки пула своя цена: у одной команды одна цена — задайте её действию.");
            if (situation.Effect == ExplorationEffectKind.Money && situation.Amount == 0)
                errors.Add(at + "денежный эффект без суммы.");
            if ((situation.Effect == ExplorationEffectKind.Item || situation.Effect == ExplorationEffectKind.Knowledge ||
                 situation.Effect == ExplorationEffectKind.Flag || situation.Effect == ExplorationEffectKind.RevealStage) &&
                string.IsNullOrWhiteSpace(situation.EffectParam))
                errors.Add(at + "эффект без параметра.");
            if (!string.IsNullOrEmpty(situation.DialogueId) && dialogueExists != null && !dialogueExists(situation.DialogueId))
                errors.Add(at + "нет диалога " + situation.DialogueId + ".");
            if (string.IsNullOrWhiteSpace(situation.LocationId))
                errors.Add(at + "не назначена локация.");
            if (scheme != null && situation.LocationId == scheme.Id)
            {
                if (!string.IsNullOrEmpty(situation.StageId) && scheme.FindStage(situation.StageId) == null)
                    errors.Add(at + "нет этапа " + situation.StageId + ".");
                foreach (string stageId in situation.AllowedStageIds ?? new List<string>())
                {
                    if (scheme.FindStage(stageId) == null)
                        errors.Add(at + "нет этапа " + stageId + ".");
                }
                if (situation.Effect == ExplorationEffectKind.RevealStage && scheme.FindStage(situation.EffectParam) == null)
                    errors.Add(at + "раскрывает неизвестный этап " + situation.EffectParam + ".");
            }
        }
        return errors;
    }
}
