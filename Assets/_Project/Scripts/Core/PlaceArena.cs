using System;

// Поле боя схватки в исследуемом месте (решения пользователя 01.12 и
// 03.12.2026): генерируемая арена, как у дорожного боя. Тему задаёт строка
// точки, иначе вид места (ExplorationSchemeDefinition.ArenaTheme); форма
// подземного поля — строка точки, иначе случайно. ID тем и форм — те же, что
// у генератора арен (SandboxArenaThemes / SandboxArenaForms; совпадение
// проверяет тест).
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
    // Обычное поле по местности под местом на карте.
    public const string Open = "open";

    // Выбор автора: (ID, подпись). Пусто — по умолчанию.
    public static readonly (string Id, string Label)[] ThemeChoices =
    {
        ("", "По умолчанию (как у вида места)"),
        (Cave, "Пещера"),
        (Lair, "Нора"),
        (Mine, "Шахта"),
        (RuinCellar, "Погреб руин"),
        (RuinedHillfort, "Руины открытые (городище)"),
        (AnyRuins, "Руины: открытые или погреб"),
        ("forest_edge", "Лесная опушка"),
        ("dry_glade", "Сухая поляна"),
        ("bog_glade", "Болотная поляна"),
        ("ford", "Берег и брод"),
        ("ford_bridge", "Берег с мостом"),
        ("rocky_slope", "Каменистый склон"),
        (Open, "Обычное поле по местности")
    };

    // У вида места пусто означает «обычное поле по местности».
    public static readonly (string Id, string Label)[] KindThemeChoices =
    {
        ("", "Обычное поле по местности"),
        (Cave, "Пещера"),
        (Lair, "Нора"),
        (Mine, "Шахта"),
        (RuinCellar, "Погреб руин"),
        (RuinedHillfort, "Руины открытые (городище)"),
        (AnyRuins, "Руины: открытые или погреб"),
        ("forest_edge", "Лесная опушка"),
        ("dry_glade", "Сухая поляна"),
        ("bog_glade", "Болотная поляна"),
        ("ford", "Берег и брод"),
        ("ford_bridge", "Берег с мостом"),
        ("rocky_slope", "Каменистый склон")
    };

    public static readonly (string Id, string Label)[] FormChoices =
    {
        ("", "Случайно"),
        ("hall", "Зал"),
        ("passage", "Узкий ход"),
        ("throat", "Горловина"),
        ("niche", "Ниша")
    };

    public static readonly string[] UndergroundThemes = { Cave, Lair, Mine, RuinCellar };

    public static bool IsUnderground(string theme) => Array.IndexOf(UndergroundThemes, theme ?? string.Empty) >= 0;

    // Итоговая тема: строка точки → вид места. «Обычное поле» и пусто — ""
    // (вызывающий выбирает тему по местности).
    public static string ResolveTheme(string rowTheme, ExplorationSchemeDefinition scheme, int seed)
    {
        string theme = !string.IsNullOrEmpty(rowTheme) ? rowTheme : scheme?.ArenaTheme ?? string.Empty;
        if (theme == Open)
            return string.Empty;
        if (theme == AnyRuins)
            return (SettlementService.StableHash("ruins:" + seed) & 1u) == 0u ? RuinedHillfort : RuinCellar;
        return theme;
    }

    public static string Label((string Id, string Label)[] choices, string id)
    {
        foreach ((string choice, string label) in choices)
            if (choice == (id ?? string.Empty))
                return label;
        return id;
    }
}
