using System;
using System.Collections.Generic;

// 01.12.2026 (решения пользователя по брифу LOCATION_BATTLE_ARENAS_ART_BRIEF_RU):
// бой в исследуемом месте идёт на генерируемой арене, как дорожный. Здесь —
// выбор темы и формы поля и постоянный seed: при возвращении в то же место к
// той же схватке поле то же. ID тем и форм — те же, что у генератора арен
// (SandboxArenaThemes / SandboxArenaForms; совпадение проверяет тест).
public static class PlaceArena
{
    // Подземные и закрытые темы (форма поля вырезается, бой в темноте).
    public const string Cave = "cave";
    public const string Lair = "lair";
    public const string Mine = "mine";
    public const string RuinCellar = "ruin_cellar";
    // Открытые руины — обычная тема «Разрушенное городище».
    public const string RuinedHillfort = "ruined_hillfort";
    // Руины без уточнения: по seed — открытые или погреб.
    public const string AnyRuins = "ruins";

    // Выбор автора: (ID, подпись). Пусто — по умолчанию.
    public static readonly (string Id, string Label)[] ThemeChoices =
    {
        ("", "По умолчанию (как у места)"),
        (Cave, "Пещера"),
        (Lair, "Нора"),
        (Mine, "Шахта"),
        (RuinCellar, "Погреб руин"),
        (RuinedHillfort, "Руины открытые (городище)"),
        (AnyRuins, "Руины: открытые или погреб"),
        ("open", "Обычное поле по местности")
    };

    public static readonly (string Id, string Label)[] FormChoices =
    {
        ("", "По умолчанию (случайно)"),
        ("hall", "Зал"),
        ("passage", "Узкий ход"),
        ("throat", "Горловина"),
        ("niche", "Ниша"),
        ("random", "Случайно")
    };

    public static readonly string[] UndergroundThemes = { Cave, Lair, Mine, RuinCellar };

    public static bool IsUnderground(string theme) => Array.IndexOf(UndergroundThemes, theme ?? string.Empty) >= 0;

    // Тема по умолчанию для места: у вида места (схемы) своя, иначе по ID
    // места; пусто — обычное поле по местности.
    public static string DefaultTheme(LocalLocationDefinition location, ExplorationSchemeDefinition scheme)
    {
        if (!string.IsNullOrEmpty(scheme?.ArenaTheme))
            return scheme.ArenaTheme;
        string id = (location?.Id ?? string.Empty).ToLowerInvariant();
        if (id.Contains("mine")) return Mine;
        if (id.Contains("lair") || id.Contains("burrow")) return Lair;
        if (id.Contains("cave")) return Cave;
        if (id.Contains("cellar")) return RuinCellar;
        if (id.Contains("ruin")) return AnyRuins;
        return string.Empty;
    }

    // Итоговая тема: строка этапа → столкновение → вид места. «Обычное поле»
    // и пусто — "" (вызывающий выбирает тему по местности).
    public static string ResolveTheme(string rowTheme, LocalEncounterDefinition encounter, LocalLocationDefinition location,
        ExplorationSchemeDefinition scheme, int seed)
    {
        string theme = !string.IsNullOrEmpty(rowTheme) ? rowTheme
            : !string.IsNullOrEmpty(encounter?.ArenaTheme) ? encounter.ArenaTheme
            : DefaultTheme(location, scheme);
        if (theme == "open")
            return string.Empty;
        if (theme == AnyRuins)
            return (SettlementService.StableHash("ruins:" + seed) & 1u) == 0u ? RuinedHillfort : RuinCellar;
        return theme ?? string.Empty;
    }

    public static string ResolveForm(string rowForm, LocalEncounterDefinition encounter) =>
        !string.IsNullOrEmpty(rowForm) ? rowForm
        : !string.IsNullOrEmpty(encounter?.ArenaForm) ? encounter.ArenaForm
        : "random";

    // Постоянный seed поля: мир партии, место карты, место и схватка.
    public static int Seed(GameState state, LocalLocationDefinition location, LocalEncounterDefinition encounter)
    {
        string place = state?.ActiveExpedition?.LocationId ?? string.Empty;
        uint hash = SettlementService.StableHash((state?.WorldSeed ?? 0) + "|" + place + "|" + (location?.Id ?? string.Empty) + "|" + (encounter?.Id ?? string.Empty));
        return (int)(hash & 0x7fffffffu);
    }

    public static string ThemeLabel(string id)
    {
        foreach ((string choice, string label) in ThemeChoices)
            if (choice == (id ?? string.Empty))
                return label;
        return id;
    }

    public static IEnumerable<string> ThemeIds()
    {
        foreach ((string id, string _) in ThemeChoices)
            yield return id;
    }
}
