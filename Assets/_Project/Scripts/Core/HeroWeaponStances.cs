using System;

// 07.12.2026: вид оружия вещи — по нему выбирается стойка Командира (набор
// анимаций боя). Порядок значений сериализуется — новые только в конец.
public enum WeaponStyle
{
    // По названию и признаку «Двуручное» (HeroWeaponStances.EffectiveStyle).
    Auto,
    // Своей стойки нет: фигура типа (ополченец).
    None,
    Sword,
    Axe,
    Greatsword,
    Bow
}

// Стойки Командира: какое оружие у него в «Оружии 1» и есть ли щит. Только
// для героя — бойцы и существа остаются на наборах своих типов. Какой набор
// анимаций соответствует стойке, решает База анимаций (таблица стоек).
public static class HeroWeaponStances
{
    public const string Sword = "sword";
    public const string SwordShield = "sword_shield";
    public const string Axe = "axe";
    public const string AxeShield = "axe_shield";
    public const string Greatsword = "greatsword";
    public const string Bow = "bow";

    public static readonly string[] All = { Sword, SwordShield, Axe, AxeShield, Greatsword, Bow };

    public static string Title(string stanceId)
    {
        switch (stanceId)
        {
            case Sword: return "Меч";
            case SwordShield: return "Меч и щит";
            case Axe: return "Топор";
            case AxeShield: return "Топор и щит";
            case Greatsword: return "Двуручный меч";
            case Bow: return "Лук";
            default: return "Без стойки";
        }
    }

    public static string StyleTitle(WeaponStyle style)
    {
        switch (style)
        {
            case WeaponStyle.Auto: return "Авто";
            case WeaponStyle.None: return "Нет своей стойки";
            case WeaponStyle.Sword: return "Меч";
            case WeaponStyle.Axe: return "Топор";
            case WeaponStyle.Greatsword: return "Двуручный меч";
            case WeaponStyle.Bow: return "Лук";
            default: return style.ToString();
        }
    }

    // Заданный вид или вывод «Авто»: меч, сабля, палаш, клинок — меч
    // (двуручный — двуручный меч); топор и секира — топор (двуручные своей
    // стойки не имеют); лук — лук; арбалет и прочее — без стойки.
    public static WeaponStyle EffectiveStyle(ItemDefinition definition)
    {
        if (definition == null || definition.Kind != ItemKind.Weapon)
            return WeaponStyle.None;
        if (definition.WeaponStyle != WeaponStyle.Auto)
            return definition.WeaponStyle;

        string name = (definition.Name ?? string.Empty).ToLowerInvariant();
        if (Contains(name, "арбалет") || Contains(name, "самострел"))
            return WeaponStyle.None;
        if (Contains(name, "лук") || Contains(name, "лучок"))
            return WeaponStyle.Bow;
        if (Contains(name, "двуручн"))
            return WeaponStyle.Greatsword;
        if (Contains(name, "меч") || Contains(name, "сабл") || Contains(name, "палаш") || Contains(name, "клинок"))
            return definition.TwoHanded ? WeaponStyle.Greatsword : WeaponStyle.Sword;
        if (Contains(name, "топор") || Contains(name, "секир"))
            return definition.TwoHanded ? WeaponStyle.None : WeaponStyle.Axe;
        return WeaponStyle.None;
    }

    // Пусто — своей стойки нет (оружия нет или вид «без стойки»).
    public static string Resolve(GameState state, string personId)
    {
        if (state == null || string.IsNullOrEmpty(personId))
            return string.Empty;
        ItemDefinition main = null;
        foreach (ItemInstanceData item in ItemService.OwnedBy(state, personId))
        {
            if (item.Slot == ItemSlot.Weapon)
            {
                main = ItemCatalog.Find(item.ItemId);
                break;
            }
        }
        return FromWeapon(main, CombatStatsAssembler.HasShieldInHand(state, personId));
    }

    public static string FromWeapon(ItemDefinition mainWeapon, bool shieldInHand)
    {
        switch (EffectiveStyle(mainWeapon))
        {
            case WeaponStyle.Sword: return shieldInHand ? SwordShield : Sword;
            case WeaponStyle.Axe: return shieldInHand ? AxeShield : Axe;
            case WeaponStyle.Greatsword: return Greatsword;
            case WeaponStyle.Bow: return Bow;
            default: return string.Empty;
        }
    }

    private static bool Contains(string text, string part)
    {
        return text.IndexOf(part, StringComparison.Ordinal) >= 0;
    }
}
