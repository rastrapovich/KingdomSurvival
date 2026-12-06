using System;
using System.Collections.Generic;

// Канон v1.77 §27.12.8: перевод старых требований ступени компетенции в
// бинарную модель. Таблица утверждена пользователем 06.12.2026
// (ProjectDocs/D12_COMPETENCY_MIGRATION_TABLES_RU.md):
// ступень 1–2 → освоена; 3 → освоена + связанная характеристика ≥ 6;
// 4+ → освоена + характеристика ≥ 7 + уровень ≥ 15. Требования через «или»
// получают только «освоена». У особенностей «только боец» требование
// компетенции снимается: компетенций у бойцов нет до системы тегов.
public static class FeatureRequirementMigration
{
    public const int ThirdRankQuality = 6;
    public const int FourthRankQuality = 7;
    public const int FourthRankLevel = 15;

    // True — запись изменилась. Повторный вызов ничего не меняет.
    public static bool Convert(TraitCatalogEntry entry, ProgressionCatalog catalog)
    {
        if (entry == null)
            return false;
        bool changed = false;
        if (entry.Owner == FeatureOwner.Fighter)
        {
            int removed = entry.Requirements.RemoveAll(requirement => requirement != null && requirement.Kind == FeatureRequirementKind.Competency);
            return removed > 0;
        }

        Dictionary<HeroQuality, int> qualities = new Dictionary<HeroQuality, int>();
        int level = 0;
        foreach (FeatureRequirement requirement in entry.Requirements)
        {
            if (requirement == null || requirement.Kind != FeatureRequirementKind.Competency || requirement.Value <= 1)
                continue;
            int rank = requirement.Value;
            requirement.Value = 1;
            changed = true;
            if (entry.RequirementsAnyOf)
                continue;
            HeroQuality quality = QualityFor(requirement.Id, catalog);
            int needed = rank >= 4 ? FourthRankQuality : rank == 3 ? ThirdRankQuality : 0;
            if (needed > 0)
                qualities[quality] = Math.Max(qualities.TryGetValue(quality, out int current) ? current : 0, needed);
            if (rank >= 4)
                level = FourthRankLevel;
        }

        foreach (KeyValuePair<HeroQuality, int> pair in qualities)
        {
            FeatureRequirement existing = entry.Requirements.Find(requirement => requirement != null &&
                requirement.Kind == FeatureRequirementKind.Quality && requirement.Id == pair.Key.ToString());
            if (existing != null)
                existing.Value = Math.Max(existing.Value, pair.Value);
            else
                entry.Requirements.Add(new FeatureRequirement { Kind = FeatureRequirementKind.Quality, Id = pair.Key.ToString(), Value = pair.Value });
        }
        if (level > 0)
        {
            FeatureRequirement existing = entry.Requirements.Find(requirement => requirement != null && requirement.Kind == FeatureRequirementKind.Level);
            if (existing != null)
                existing.Value = Math.Max(existing.Value, level);
            else
                entry.Requirements.Add(new FeatureRequirement { Kind = FeatureRequirementKind.Level, Id = "level", Value = level });
        }
        return changed;
    }

    // Значимая по умолчанию: есть требования (специализация), мастерская
    // вершина или открывает приём. Автор переключает в «Базе развития».
    public static bool DefaultMajor(TraitCatalogEntry entry)
    {
        if (entry == null)
            return false;
        return entry.Requirements.Count > 0 || entry.Kind == FeatureKind.Mastery || entry.Kind == FeatureKind.OpensTechnique ||
               entry.RankCount > 1;
    }

    public static HeroQuality QualityFor(string competencyId, ProgressionCatalog catalog)
    {
        CompetencyCatalogEntry competency = catalog?.FindCompetency(competencyId);
        return competency != null ? competency.Quality : HeroQuality.Judgment;
    }
}
