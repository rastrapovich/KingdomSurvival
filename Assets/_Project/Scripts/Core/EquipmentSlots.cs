using System.Collections.Generic;

// Канон §13.2 (редакция v1.72): у Командира девять ячеек — шлем, оружие 1,
// оружие 2, обувь, плащ, торс, кольцо 1, кольцо 2, амулет; у постоянного
// бойца прежние три — оружие, защита/одежда, особый предмет.
//
// Категория вещи (ItemKind) и конкретная ячейка экземпляра (ItemSlot) —
// разные понятия: оба кольца — одна категория, обе оружейные ячейки
// принимают оружие. Всё, что решает «что куда подходит», — здесь; ItemService
// проверяет по этим правилам, интерфейс показывает их же.
//
// Рабочее правило этапа (до утверждения правил хвата, двуручного оружия,
// щитов и смены оружия — [ОТКРЫТО]): боевые расчёты берут оружие из первой
// ячейки, вещь во второй оружейной ячейке только лежит на месте и боевых
// чисел не меняет.
public static class EquipmentSlots
{
    private static readonly ItemSlot[] Hero =
    {
        ItemSlot.Helmet, ItemSlot.Weapon, ItemSlot.Weapon2, ItemSlot.Boots, ItemSlot.Cloak,
        ItemSlot.Protection, ItemSlot.Ring1, ItemSlot.Ring2, ItemSlot.Amulet
    };

    private static readonly ItemSlot[] Fighter = { ItemSlot.Weapon, ItemSlot.Protection, ItemSlot.Special };

    public static IReadOnlyList<ItemSlot> HeroSlots => Hero;
    public static IReadOnlyList<ItemSlot> FighterSlots => Fighter;

    public static bool IsCommander(GameState state, string personId)
    {
        CommanderData commander = state?.GetSelectedCommander();
        return commander != null && !string.IsNullOrEmpty(personId) && commander.Id == personId;
    }

    // Ячейки человека: у Командира девять, у остальных три.
    public static IReadOnlyList<ItemSlot> SlotsFor(GameState state, string personId)
    {
        return IsCommander(state, personId) ? Hero : Fighter;
    }

    public static bool HasSlot(GameState state, string personId, ItemSlot slot)
    {
        if (slot == ItemSlot.None)
            return false;
        foreach (ItemSlot own in SlotsFor(state, personId))
        {
            if (own == slot)
                return true;
        }
        return false;
    }

    // Основная ячейка категории — для команды без выбранной цели и для
    // засева стартовых комплектов.
    public static ItemSlot PrimarySlot(ItemKind kind)
    {
        switch (kind)
        {
            case ItemKind.Weapon: return ItemSlot.Weapon;
            case ItemKind.Protection: return ItemSlot.Protection;
            case ItemKind.Special: return ItemSlot.Special;
            case ItemKind.Helmet: return ItemSlot.Helmet;
            case ItemKind.Boots: return ItemSlot.Boots;
            case ItemKind.Cloak: return ItemSlot.Cloak;
            case ItemKind.Ring: return ItemSlot.Ring1;
            case ItemKind.Amulet: return ItemSlot.Amulet;
            case ItemKind.Shield: return ItemSlot.Weapon2;
            default: return ItemSlot.None;
        }
    }

    // Принимает ли ячейка вещь этой категории (без учёта владельца).
    public static bool Accepts(ItemSlot slot, ItemKind kind)
    {
        switch (slot)
        {
            case ItemSlot.Weapon: return kind == ItemKind.Weapon;
            case ItemSlot.Weapon2: return kind == ItemKind.Weapon || kind == ItemKind.Shield;
            case ItemSlot.Protection: return kind == ItemKind.Protection;
            case ItemSlot.Special: return kind == ItemKind.Special;
            case ItemSlot.Helmet: return kind == ItemKind.Helmet;
            case ItemSlot.Boots: return kind == ItemKind.Boots;
            case ItemSlot.Cloak: return kind == ItemKind.Cloak;
            case ItemSlot.Ring1:
            case ItemSlot.Ring2: return kind == ItemKind.Ring;
            case ItemSlot.Amulet: return kind == ItemKind.Amulet;
            default: return false;
        }
    }

    // Принимает ли ячейка конкретную вещь: двуручное оружие — только в
    // «Оружие 1» (каталог предметов: занимает обе руки).
    public static bool Accepts(ItemSlot slot, ItemDefinition definition)
    {
        if (definition == null || !Accepts(slot, definition.Kind))
            return false;
        return !(definition.TwoHanded && slot == ItemSlot.Weapon2);
    }

    public static List<ItemSlot> CompatibleSlots(GameState state, string personId, ItemDefinition definition)
    {
        List<ItemSlot> result = new List<ItemSlot>();
        if (definition == null)
            return result;
        foreach (ItemSlot slot in SlotsFor(state, personId))
        {
            if (Accepts(slot, definition))
                result.Add(slot);
        }
        return result;
    }

    // Подходящие ячейки человека для вещи этой категории — в порядке ячеек.
    public static List<ItemSlot> CompatibleSlots(GameState state, string personId, ItemKind kind)
    {
        List<ItemSlot> result = new List<ItemSlot>();
        foreach (ItemSlot slot in SlotsFor(state, personId))
        {
            if (Accepts(slot, kind))
                result.Add(slot);
        }
        return result;
    }

    // Рабочее правило этапа: вторая оружейная ячейка боевых чисел не даёт.
    public static bool AddsCombatStats(ItemSlot slot)
    {
        return slot != ItemSlot.None && slot != ItemSlot.Weapon2;
    }

    // Подпись ячейки. Weapon и Protection у Командира называются
    // «Оружие 1» и «Торс», у бойца — «Оружие» и «Защита».
    public static string Caption(ItemSlot slot, bool commander)
    {
        switch (slot)
        {
            case ItemSlot.Weapon: return commander ? "Оружие 1" : "Оружие";
            case ItemSlot.Weapon2: return "Оружие 2";
            case ItemSlot.Protection: return commander ? "Торс" : "Защита";
            case ItemSlot.Special: return "Особый предмет";
            case ItemSlot.Helmet: return "Шлем";
            case ItemSlot.Boots: return "Обувь";
            case ItemSlot.Cloak: return "Плащ";
            case ItemSlot.Ring1: return "Кольцо 1";
            case ItemSlot.Ring2: return "Кольцо 2";
            case ItemSlot.Amulet: return "Амулет";
            default: return "нет";
        }
    }

    public static string Caption(GameState state, string personId, ItemSlot slot)
    {
        return Caption(slot, IsCommander(state, personId));
    }

    // Что принимает ячейка — словами для подсказок и отказов.
    public static string AcceptsLabel(ItemSlot slot)
    {
        switch (slot)
        {
            case ItemSlot.Weapon: return "оружие";
            case ItemSlot.Weapon2: return "оружие или щит";
            case ItemSlot.Protection: return "доспех или одежду для торса";
            case ItemSlot.Special: return "особый предмет";
            case ItemSlot.Helmet: return "шлем";
            case ItemSlot.Boots: return "пару обуви";
            case ItemSlot.Cloak: return "плащ";
            case ItemSlot.Ring1:
            case ItemSlot.Ring2: return "кольцо";
            case ItemSlot.Amulet: return "амулет";
            default: return "ничего";
        }
    }

    // Стабильный ID ячейки в интерфейсе и UI Конструкторе (Slot_Layout.json).
    public static string LayoutId(ItemSlot slot)
    {
        switch (slot)
        {
            case ItemSlot.Helmet: return "helmet";
            case ItemSlot.Weapon: return "main-hand";
            case ItemSlot.Weapon2: return "off-hand";
            case ItemSlot.Boots: return "boots";
            case ItemSlot.Cloak: return "cloak";
            case ItemSlot.Protection: return "torso";
            case ItemSlot.Ring1: return "ring-1";
            case ItemSlot.Ring2: return "ring-2";
            case ItemSlot.Amulet: return "amulet";
            case ItemSlot.Special: return "special";
            default: return string.Empty;
        }
    }

    // Категория словами — одна подпись для сумки, торговли и Базы предметов.
    public static string KindLabel(ItemKind kind)
    {
        switch (kind)
        {
            case ItemKind.Weapon: return "оружие";
            case ItemKind.Protection: return "защита";
            case ItemKind.Special: return "особое";
            case ItemKind.Story: return "сюжетное";
            case ItemKind.Consumable: return "расходное";
            case ItemKind.TradeGood: return "товар";
            case ItemKind.Helmet: return "шлем";
            case ItemKind.Boots: return "обувь";
            case ItemKind.Cloak: return "плащ";
            case ItemKind.Ring: return "кольцо";
            case ItemKind.Amulet: return "амулет";
            case ItemKind.Shield: return "щит";
            case ItemKind.Supplies: return "общий запас";
            default: return kind.ToString();
        }
    }
}
