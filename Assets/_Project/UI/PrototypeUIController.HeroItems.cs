using System.Collections.Generic;
using KingdomSurvival.ItemDatabase;
using UnityEngine;
using UnityEngine.UIElements;

// ПР-08 (ProjectDocs/PR08_HERO_ITEMS_SPEC.md): вещи на экране героя.
// Бриф исправлений 29.10.2026 (п. 2, 7, 8): вкладка «Снаряжение» — временно
// только Командир (полоса людей скрыта, отряд и его вещи в игре остаются).
// Кукла: портрет в центре, оружие у руки, защита у груди, особый предмет
// отдельно; характеристики сразу под ней. Сумка — сетка квадратных ячеек на
// все места (ItemService.HeroPackSize), отдельная плитка припасов (общий
// ArmySupply, не вещь); дома — сетка кладовой. Клик — выбрать вещь и её
// действия, правая кнопка — окно сведений из Базы предметов. Запасы (золото
// и припасы) — на этом же экране. Все изменения — командами ItemService.
public partial class PrototypeUIController
{
    // Три ячейки бойца (кукла); девять ячеек Командира — HeroEquipment.cs.
    private static readonly ItemSlot[] HeroItemSlots = { ItemSlot.Weapon, ItemSlot.Protection, ItemSlot.Special };
    private const string HeroSuppliesCellId = "supplies";

    private bool heroItemsBound;
    private string heroItemsMessage = string.Empty;
    // Выбранная ячейка: InstanceId вещи или HeroSuppliesCellId.
    private string heroBagSelectedId;

    private readonly VisualElement[] heroItemSlotRoots = new VisualElement[3];
    private readonly VisualElement[] heroItemSlotIcons = new VisualElement[3];
    private readonly Label[] heroItemSlotNames = new Label[3];
    private readonly Label[] heroItemSlotEffects = new Label[3];
    private readonly VisualElement[] heroItemSlotActions = new VisualElement[3];
    private Label heroInventoryTitle;
    private VisualElement heroStoryList;
    private VisualElement heroStorageList;
    private Label heroBagDetailsName;
    private Label heroBagDetailsText;
    private VisualElement heroBagDetailsActions;
    private VisualElement heroHeroGearList;
    private Label heroItemsMessageLabel;
    private Label heroStatesHint;
    private VisualElement heroExperienceTrack;
    private VisualElement heroItemPopup;
    private VisualElement heroItemPopupIcon;
    private Label heroItemPopupName;
    private Label heroItemPopupKind;
    private Label heroItemPopupText;

    private bool BindHeroItems()
    {
        heroInventoryTitle = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-inventory-title");
        heroStoryList = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-inventory-story");
        heroStorageList = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-available");
        heroBagDetailsName = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-bag-details-name");
        heroBagDetailsText = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-bag-details-text");
        heroBagDetailsActions = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-bag-details-actions");
        heroHeroGearList = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-hero-gear-list");
        heroItemsMessageLabel = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-inventory-message");
        heroStatesHint = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-states-hint");
        heroExperienceTrack = interfaceRoot.Q<VisualElement>("hero-screen-experience-track");
        heroItemPopup = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-item-popup");
        heroItemPopupIcon = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-item-popup-icon");
        heroItemPopupName = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-item-popup-name");
        heroItemPopupKind = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-item-popup-kind");
        heroItemPopupText = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-item-popup-text");
        Button popupClose = BindRequiredElement<Button>(interfaceRoot, HeroScreenName, "hero-screen-item-popup-close");

        bool ok = heroInventoryTitle != null && heroStoryList != null && heroStorageList != null &&
                  heroBagDetailsName != null && heroBagDetailsText != null && heroBagDetailsActions != null &&
                  heroHeroGearList != null && heroItemsMessageLabel != null && heroStatesHint != null && heroItemPopup != null &&
                  heroItemPopupIcon != null && heroItemPopupName != null && heroItemPopupKind != null && heroItemPopupText != null &&
                  popupClose != null;

        for (int i = 0; i < 3; i++)
        {
            string prefix = "hero-screen-equipment-slot-" + (i + 1);
            heroItemSlotRoots[i] = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, prefix);
            heroItemSlotIcons[i] = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, prefix + "-icon");
            heroItemSlotNames[i] = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, prefix + "-name");
            heroItemSlotEffects[i] = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, prefix + "-effect");
            heroItemSlotActions[i] = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, prefix + "-actions");
            ok &= heroItemSlotRoots[i] != null && heroItemSlotIcons[i] != null && heroItemSlotNames[i] != null &&
                  heroItemSlotEffects[i] != null && heroItemSlotActions[i] != null;
        }
        ok &= BindHeroEquipment();
        if (!ok)
            return false;

        // ПКМ по надетой вещи — сведения.
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            heroItemSlotRoots[i].RegisterCallback<PointerDownEvent>(evt =>
            {
                ItemInstanceData item = ItemService.Equipped(gameState, HeroItemsTargetPersonId, HeroItemSlots[index]);
                // Надетую вещь бойца можно перетащить в сумку или другую ячейку.
                if (evt.button == 0 && item != null && !(evt.target is Button))
                {
                    BeginHeroEquipmentDragCandidate(evt, item.InstanceId, HeroItemSlots[index]);
                    return;
                }
                if (evt.button != 1)
                    return;
                if (item != null)
                    ShowHeroItemPopup(item);
                evt.StopPropagation();
            });
        }

        popupClose.clicked += HideHeroItemPopup;
        heroItemPopup.RegisterCallback<PointerDownEvent>(evt =>
        {
            if (evt.target == heroItemPopup)
                HideHeroItemPopup();
        });
        heroItemPopup.style.display = DisplayStyle.None;
        heroItemsBound = true;
        return true;
    }

    // Кто в отряде сейчас: дома — все живые Командир и бойцы Дома, в пути —
    // Командир и те, кто ушёл с ним.
    private bool IsHeroItemsCandidate(ResidentState resident)
    {
        if (resident.TravelRole != ResidentTravelRole.Commander && resident.TravelRole != ResidentTravelRole.Combatant)
            return false;
        if (!PeopleService.HasDeparted(gameState))
            return resident.IsMember;
        CommanderData commander = gameState.GetSelectedCommander();
        return (commander != null && commander.Id == resident.PersonId) ||
               PeopleService.IsInExpedition(gameState, resident.PersonId);
    }

    // На кого надевать: выбранный в полосе людей (по умолчанию Командир).
    // Канон §13.2 v1.72: на «Снаряжении» снова можно переключиться на бойца —
    // у него три ячейки, у Командира девять.
    private string HeroItemsTargetPersonId
    {
        get
        {
            CommanderData commander = gameState.GetSelectedCommander();
            if (string.IsNullOrEmpty(heroCardPersonId))
                return commander != null ? commander.Id : null;
            return heroCardPersonId;
        }
    }

    private void RefreshHeroItems()
    {
        if (!heroItemsBound || gameState == null)
            return;

        ItemService.EnsureInventory(gameState);
        RebuildHeroStory();
        RebuildHeroBag();
        RefreshHeroGearSummary();
        RefreshHeroPath();
        heroItemsMessageLabel.text = heroItemsMessage;
    }

    private void FillHeroItemSlot(int index, string personId, ItemSlot slot)
    {
        ItemInstanceData item = ItemService.Equipped(gameState, personId, slot);
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        heroItemSlotActions[index].Clear();
        heroItemSlotRoots[index].EnableInClassList("hero-screen-unit-card-slot--empty", definition == null);
        SetHeroItemIcon(heroItemSlotIcons[index], definition);

        if (definition == null)
        {
            heroItemSlotNames[index].text = "пусто";
            heroItemSlotEffects[index].text = "Надеть — из сумки.";
            return;
        }

        heroItemSlotNames[index].text = definition.Name;
        heroItemSlotEffects[index].text = EffectText(definition);
        string instanceId = item.InstanceId;
        AddHeroItemButton(heroItemSlotActions[index], "Снять", () =>
            RunHeroCardCommand(ItemService.TryUnequip(gameState, instanceId, out string message), message));
    }

    // Изображение вещи из Базы предметов; без него — первая буква названия.
    private static void SetHeroItemIcon(VisualElement icon, ItemDefinition definition)
    {
        icon.Clear();
        Sprite sprite = definition != null ? ItemDatabaseRuntime.Icon(definition.Id) : null;
        icon.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : new StyleBackground(StyleKeyword.None);
        if (definition != null && sprite == null)
        {
            Label letter = new Label(string.IsNullOrEmpty(definition.Name) ? "?" : definition.Name.Substring(0, 1)) { pickingMode = PickingMode.Ignore };
            letter.AddToClassList("hero-bag-cell-letter");
            icon.Add(letter);
        }
    }

    // Сюжетные вещи — метками с описанием по наведению: их нельзя потерять,
    // действий с ними нет.
    private void RebuildHeroStory()
    {
        heroStoryList.Clear();
        CommanderData commander = gameState.GetSelectedCommander();
        if (commander != null)
        {
            foreach (ItemInstanceData item in ItemService.OwnedBy(gameState, commander.Id))
            {
                ItemDefinition definition = ItemCatalog.Find(item.ItemId);
                if (definition != null && definition.IsStory)
                    AddHeroScreenChip(heroStoryList, definition.Name, HeroScreenTraitChipColor, definition.Description);
            }
        }

        if (heroStoryList.childCount == 0)
            AddHeroScreenHint(heroStoryList, "Пока нет — важные для истории вещи появятся здесь, их нельзя потерять.");
    }

    // ------------------------------------------------------------------
    // Сумка: сетка на все места + плитка припасов.
    // ------------------------------------------------------------------

    private void RebuildHeroBag()
    {
        heroStorageList.Clear();
        CommanderData commander = gameState.GetSelectedCommander();
        List<ItemInstanceData> pack = new List<ItemInstanceData>();
        if (commander != null)
        {
            foreach (ItemInstanceData item in ItemService.OwnedBy(gameState, commander.Id))
            {
                ItemDefinition definition = ItemCatalog.Find(item.ItemId);
                if (item.Slot == ItemSlot.None && definition != null && !definition.IsStory)
                    pack.Add(item);
            }
        }
        pack.Sort(CompareHeroBagItems);

        heroInventoryTitle.text = "СУМКА — занято " + pack.Count + " / " + ItemService.HeroPackSize;
        heroStorageList.Add(CreateHeroSuppliesCell());
        for (int i = 0; i < ItemService.HeroPackSize; i++)
            heroStorageList.Add(i < pack.Count ? CreateHeroBagCell(pack[i]) : CreateHeroBagEmptyCell());
        // Вещи сверх мест (старые сохранения) не теряются — тоже в сетке.
        for (int i = ItemService.HeroPackSize; i < pack.Count; i++)
            heroStorageList.Add(CreateHeroBagCell(pack[i]));

        RenderHeroBagDetails();
    }

    private static int CompareHeroBagItems(ItemInstanceData a, ItemInstanceData b)
    {
        ItemDefinition da = ItemCatalog.Find(a.ItemId);
        ItemDefinition db = ItemCatalog.Find(b.ItemId);
        int byKind = ((int)da.Kind).CompareTo((int)db.Kind);
        if (byKind != 0)
            return byKind;
        int byName = string.Compare(da.Name, db.Name, System.StringComparison.CurrentCulture);
        return byName != 0 ? byName : string.CompareOrdinal(a.InstanceId, b.InstanceId);
    }

    private VisualElement CreateHeroBagCell(ItemInstanceData item)
    {
        ItemDefinition definition = ItemCatalog.Find(item.ItemId);
        VisualElement cell = new VisualElement { name = "hero-bag-cell-" + item.InstanceId };
        cell.AddToClassList("hero-bag-cell");
        cell.EnableInClassList("hero-bag-cell--selected", heroBagSelectedId == item.InstanceId);
        cell.EnableInClassList("hero-bag-cell--storage", string.IsNullOrEmpty(item.OwnerPersonId));
        VisualElement icon = new VisualElement { pickingMode = PickingMode.Ignore };
        icon.AddToClassList("hero-bag-cell-icon");
        SetHeroItemIcon(icon, definition);
        cell.Add(icon);
        if (definition.HasUse)
        {
            Label uses = new Label("×" + item.UsesLeft) { pickingMode = PickingMode.Ignore };
            uses.AddToClassList("hero-bag-cell-badge");
            cell.Add(uses);
        }
        cell.tooltip = definition.Name + " — " + HeroItemKindLabel(definition) + ". ПКМ — сведения.";
        string instanceId = item.InstanceId;
        cell.RegisterCallback<PointerDownEvent>(evt =>
        {
            evt.StopPropagation();
            ItemInstanceData current = ItemService.Find(gameState, instanceId);
            if (current == null)
                return;
            if (evt.button == 1)
            {
                ShowHeroItemPopup(current);
                return;
            }
            if (evt.button == 2)
                return;
            heroBagSelectedId = instanceId;
            heroItemsMessage = string.Empty;
            // Бриф правок п. 5: двойной клик надевает пригодную вещь в её
            // слот (прежняя — в сумку, тем же TryEquip с проверкой места).
            // Канон §13.2 v1.72: цель — выбранная подходящая ячейка, иначе
            // первая свободная подходящая. Расходники и неподходящее двойной
            // клик не трогает.
            ItemDefinition currentDefinition = ItemCatalog.Find(current.ItemId);
            string personId = HeroItemsTargetPersonId;
            if (evt.clickCount >= 2)
            {
                if (currentDefinition != null && currentDefinition.IsWearable && !string.IsNullOrEmpty(personId))
                {
                    ItemSlot target = heroEquipmentSelectedSlot != ItemSlot.None &&
                                      EquipmentSlots.HasSlot(gameState, personId, heroEquipmentSelectedSlot) &&
                                      EquipmentSlots.Accepts(heroEquipmentSelectedSlot, currentDefinition)
                        ? heroEquipmentSelectedSlot
                        : ItemService.PreferredSlot(gameState, personId, currentDefinition);
                    if (target == ItemSlot.None)
                        target = currentDefinition.Slot;
                    RunHeroEquipCommand(instanceId, personId, target);
                    return;
                }
            }
            // Надеваемую вещь можно тянуть в ячейку.
            if (currentDefinition != null && currentDefinition.IsWearable)
                BeginHeroEquipmentDragCandidate(evt, instanceId, ItemSlot.None);
            // Выбранная ячейка остаётся целью, только если вещь в неё подходит.
            if (currentDefinition == null || heroEquipmentSelectedSlot == ItemSlot.None ||
                !EquipmentSlots.Accepts(heroEquipmentSelectedSlot, currentDefinition))
                heroEquipmentSelectedSlot = ItemSlot.None;
            RefreshHeroScreen();
        });
        return cell;
    }

    private static VisualElement CreateHeroBagEmptyCell()
    {
        VisualElement cell = new VisualElement();
        cell.AddToClassList("hero-bag-cell");
        cell.AddToClassList("hero-bag-cell--empty");
        return cell;
    }

    // Плитка припасов: тот же ArmySupply, что в походе и торговле; места
    // в сумке не занимает.
    private VisualElement CreateHeroSuppliesCell()
    {
        ItemDefinition supplies = ItemCatalog.SuppliesDefinition;
        VisualElement cell = new VisualElement { name = "hero-bag-cell-supplies" };
        cell.AddToClassList("hero-bag-cell");
        cell.AddToClassList("hero-bag-cell--supplies");
        cell.EnableInClassList("hero-bag-cell--selected", heroBagSelectedId == HeroSuppliesCellId);
        VisualElement icon = new VisualElement { pickingMode = PickingMode.Ignore };
        icon.AddToClassList("hero-bag-cell-icon");
        SetHeroItemIcon(icon, supplies);
        cell.Add(icon);
        Label count = new Label(gameState.ArmySupply.ToString()) { pickingMode = PickingMode.Ignore };
        count.AddToClassList("hero-bag-cell-badge");
        cell.Add(count);
        cell.tooltip = supplies.Name + ": " + gameState.ArmySupply;
        cell.RegisterCallback<PointerDownEvent>(evt =>
        {
            evt.StopPropagation();
            if (evt.button == 1)
            {
                ShowHeroSuppliesPopup();
                return;
            }
            heroBagSelectedId = HeroSuppliesCellId;
            RefreshHeroScreen();
        });
        return cell;
    }

    // Под сеткой — выбранная вещь: что это и что с ней можно сделать.
    private void RenderHeroBagDetails()
    {
        heroBagDetailsActions.Clear();
        if (heroBagSelectedId == HeroSuppliesCellId)
        {
            heroBagDetailsName.text = ItemCatalog.SuppliesDefinition.Name;
            heroBagDetailsText.text = "Общий запас похода. Отряд ест " + gameState.ExpeditionSupplyConsumption +
                                      " в день. Купить и продать — у торговцев в поселениях; дома — панелью запасов.";
            return;
        }
        ItemInstanceData item = string.IsNullOrEmpty(heroBagSelectedId) ? null : ItemService.Find(gameState, heroBagSelectedId);
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        if (definition == null || item.Slot != ItemSlot.None)
        {
            heroBagSelectedId = null;
            if (RenderSelectedHeroEquipmentSlot())
                return;
            heroBagDetailsName.text = "Выберите вещь";
            heroBagDetailsText.text = "Клик — выбрать, правая кнопка — подробные сведения. Вещь можно перетащить в ячейку.";
            return;
        }

        string targetId = HeroItemsTargetPersonId;
        heroBagDetailsName.text = definition.Name + (definition.HasUse ? "  ×" + item.UsesLeft : string.Empty);
        heroBagDetailsText.text = Join(HeroItemKindLabel(definition) + ". " + EffectText(definition), DescribeFit(definition, targetId));
        AddPersonItemActions(heroBagDetailsActions, item, definition, targetId);
        AddItemActions(heroBagDetailsActions, item, definition, !string.IsNullOrEmpty(item.OwnerPersonId));
    }

    private bool FitsHeroPerson(ItemDefinition definition, string personId)
    {
        if (string.IsNullOrEmpty(personId))
            return false;
        if (definition.IsWearable)
            return EquipmentSlots.CompatibleSlots(gameState, personId, definition).Count > 0 &&
                   ItemService.CanUseSlotItem(gameState, personId, definition, out _);
        // 12Т: вещь, которую дают человеку (лечение, отвар), подходит тому,
        // кому она сейчас поможет, — тем же расчётом, что и применение.
        if (definition.HasUse && ItemUseService.NeedsTarget(definition))
        {
            foreach (ItemInstanceData item in ItemService.Get(gameState).Items)
            {
                if (item.ItemId == definition.Id)
                    return ItemUseService.Preview(gameState, item, personId).CanUse;
            }
        }
        return false;
    }

    private static string HeroItemKindLabel(ItemDefinition definition)
    {
        string kind = EquipmentSlots.KindLabel(definition.Kind);
        if (definition.TwoHanded)
            kind += ", двуручное";
        return definition.Artifact ? kind + ", артефакт" : kind;
    }

    // Что вещь значит для выбранного человека: в какие его ячейки она
    // подходит и что в них сейчас (канон §13.2 v1.72).
    private string DescribeFit(ItemDefinition definition, string personId)
    {
        if (string.IsNullOrEmpty(personId) || !definition.IsWearable)
            return string.Empty;
        List<ItemSlot> slots = EquipmentSlots.CompatibleSlots(gameState, personId, definition);
        if (slots.Count == 0)
        {
            ResidentState resident = PeopleService.Find(gameState, personId);
            return "у " + (resident != null ? resident.DisplayName : "него") + " нет ячейки для такой вещи";
        }
        if (!ItemService.CanUseSlotItem(gameState, personId, definition, out string reason))
            return string.IsNullOrEmpty(reason) ? "не подходит" : reason;
        List<string> parts = new List<string>();
        foreach (ItemSlot slot in slots)
        {
            ItemInstanceData current = ItemService.Equipped(gameState, personId, slot);
            ItemDefinition currentDefinition = current != null ? ItemCatalog.Find(current.ItemId) : null;
            parts.Add("«" + EquipmentSlots.Caption(gameState, personId, slot) + "» — " +
                      (currentDefinition != null ? "заменит «" + currentDefinition.Name + "»" : "свободна"));
        }
        return string.Join("; ", parts);
    }

    // Действия с вещью для выбранного человека: надеть (с выбором ячейки,
    // если подходящих две), дать отвар.
    private void AddPersonItemActions(VisualElement parent, ItemInstanceData item, ItemDefinition definition, string personId)
    {
        if (string.IsNullOrEmpty(personId) || !FitsHeroPerson(definition, personId))
            return;

        string instanceId = item.InstanceId;
        if (definition.IsWearable)
        {
            AddHeroEquipTargetButtons(parent, item, definition, personId);
        }
        else if (definition.HasUse && ItemUseService.NeedsTarget(definition))
        {
            AddHeroItemButton(parent, definition.UseLabel, () =>
                RunHeroCardCommand(ItemService.TryUse(gameState, instanceId, personId, out string message), message))
                .AddToClassList("hero-item-button--primary");
        }
    }

    // Общие для отряда действия с вещью: переложить и использовать то, что
    // не требует выбрать человека.
    private void AddItemActions(VisualElement parent, ItemInstanceData item, ItemDefinition definition, bool inPack)
    {
        string instanceId = item.InstanceId;
        if (definition.HasUse && !ItemUseService.NeedsTarget(definition))
        {
            CommanderData commander = gameState.GetSelectedCommander();
            string commanderId = commander != null ? commander.Id : null;
            AddHeroItemButton(parent, definition.UseLabel, () =>
                RunHeroItemCommand(ItemService.TryUse(gameState, instanceId, commanderId, out string message), message));
        }

        if (!inPack)
        {
            AddHeroItemButton(parent, "В сумку", () =>
                RunHeroItemCommand(ItemService.TryTakeToPack(gameState, instanceId, out string message), message));
        }
    }

    // ------------------------------------------------------------------
    // Окно сведений о вещи (правая кнопка): всё, что задано в Базе
    // предметов, — вид, описание, происхождение, механика, применения, цена.
    // ------------------------------------------------------------------

    private void ShowHeroItemPopup(ItemInstanceData item, ItemSlot equippedHeroSlot = ItemSlot.None)
    {
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        if (definition == null || heroItemPopup == null)
            return;
        SetHeroItemIcon(heroItemPopupIcon, definition);
        heroItemPopupIcon.style.display = DisplayStyle.Flex;
        heroItemPopupName.text = definition.Name;
        heroItemPopupKind.text = HeroItemKindLabel(definition) +
                                 (equippedHeroSlot != ItemSlot.None ? " · " + EquipmentSlots.Caption(equippedHeroSlot, true) :
                                     definition.IsWearable ? " · " + SlotCaption(definition) : string.Empty) +
                                 (definition.Unique ? " · одна на мир" : string.Empty);
        heroItemPopupText.text = string.Join("\n\n", ItemInfoLines(definition, item,
            definition.Price > 0 ? "Цена: " + definition.Price + " зол. (торговцы платят меньше)." : "Цены нет."));
        if (equippedHeroSlot == ItemSlot.Weapon2)
            heroItemPopupText.text = "В этой ячейке вещь не даёт боевых чисел. В бою действует «Оружие 1».\n\n" + heroItemPopupText.text;
        heroItemPopup.style.display = DisplayStyle.Flex;
        heroItemPopup.BringToFront();
    }

    // Бриф правок (19 пунктов) п. 6: одинаковые сведения о вещи в сумке,
    // торговле и по ПКМ — описание, «Свойства» (что даёт надетая вещь),
    // «Действие» только у вещи с применением (по её эффектам в данных, а не
    // по названию), затем цена. Пустых разделов нет.
    private static List<string> ItemInfoLines(ItemDefinition definition, ItemInstanceData item, string priceLine)
    {
        List<string> lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(definition.Description))
            lines.Add(definition.Description);
        if (!string.IsNullOrWhiteSpace(definition.Origin))
            lines.Add(definition.Origin);
        if (!definition.Modifier.IsZero)
            lines.Add("Свойства: " + definition.Modifier.Describe() + (definition.Slot != ItemSlot.None ? " — пока надета." : "."));
        if (definition.HasUse)
        {
            string mechanics = ItemUseService.Describe(definition);
            if (!string.IsNullOrEmpty(mechanics))
                lines.Add("Действие: " + mechanics + ".");
            if (item != null)
                lines.Add("Осталось применений: " + item.UsesLeft + " из " + definition.Uses + ".");
        }
        if (definition.UnitTypes != null && definition.UnitTypes.Length > 0)
            lines.Add("Подходит: " + string.Join(", ", definition.UnitTypes) + ".");
        if (!string.IsNullOrEmpty(priceLine))
            lines.Add(priceLine);
        if (definition.IsTradeProtected)
            lines.Add("Не продаётся и не теряется.");
        return lines;
    }

    private void ShowHeroSuppliesPopup()
    {
        if (heroItemPopup == null)
            return;
        ItemDefinition supplies = ItemCatalog.SuppliesDefinition;
        SetHeroItemIcon(heroItemPopupIcon, supplies);
        heroItemPopupIcon.style.display = DisplayStyle.Flex;
        heroItemPopupName.text = supplies.Name;
        heroItemPopupKind.text = "общий запас похода";
        heroItemPopupText.text = supplies.Description + "\n\nСейчас: " + gameState.ArmySupply +
                                 ". Отряд ест " + gameState.ExpeditionSupplyConsumption + " в день.";
        heroItemPopup.style.display = DisplayStyle.Flex;
        heroItemPopup.BringToFront();
    }

    private void HideHeroItemPopup()
    {
        if (heroItemPopup != null)
            heroItemPopup.style.display = DisplayStyle.None;
    }

    // Куда вещь надевается: ячейки героя и бойца.
    private static string SlotCaption(ItemDefinition definition)
    {
        List<string> hero = new List<string>();
        foreach (ItemSlot slot in EquipmentSlots.HeroSlots)
        {
            if (EquipmentSlots.Accepts(slot, definition))
                hero.Add(EquipmentSlots.Caption(slot, true));
        }
        bool fighter = false;
        foreach (ItemSlot slot in EquipmentSlots.FighterSlots)
            fighter |= EquipmentSlots.Accepts(slot, definition);
        if (hero.Count == 0)
            return fighter ? "носит боец" : "не надевается";
        return "ячейки героя: " + string.Join(", ", hero) + (fighter ? "; носит и боец" : string.Empty);
    }

    // Вкладка «Герой»: что на Командире сейчас — все девять ячеек.
    private void RefreshHeroGearSummary()
    {
        heroHeroGearList.Clear();
        CommanderData commander = gameState.GetSelectedCommander();
        if (commander == null)
            return;

        foreach (ItemSlot slot in EquipmentSlots.HeroSlots)
        {
            ItemInstanceData item = ItemService.Equipped(gameState, commander.Id, slot);
            ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
            string effect = definition != null ? EffectText(definition) : string.Empty;
            if (definition != null && !EquipmentSlots.AddsCombatStats(slot))
                effect = Join(effect, "пока без боевых чисел");
            heroHeroGearList.Add(CreateHeroItemRow(
                EquipmentSlots.Caption(slot, true) + ": " + (definition != null ? definition.Name : "пусто"), effect));
        }
    }

    private Button AddHeroItemButton(VisualElement parent, string text, System.Action action)
    {
        Button button = new Button(action) { text = text };
        button.AddToClassList("ks-button");
        button.AddToClassList("hero-item-button");
        parent.Add(button);
        return button;
    }

    private static VisualElement CreateHeroItemRow(string title, string description)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("hero-item-row");
        Label name = new Label(title);
        name.AddToClassList("hero-item-slot-name");
        Label text = new Label(description ?? string.Empty);
        text.AddToClassList("hero-item-slot-effect");
        row.Add(name);
        row.Add(text);
        return row;
    }

    // 12Т: механика вещи — тем же описанием, что в Базе предметов и в
    // магазине (ItemUseService.Describe). Вещи без механики — для историй и
    // проверок «вещь рядом»: показываем её описание.
    private static string EffectText(ItemDefinition definition)
    {
        string mechanics = ItemUseService.Describe(definition);
        if (mechanics.Length > 0)
            return mechanics;
        switch (definition.Id)
        {
            case ItemCatalog.RopeWithHooks: return "У брода и на подъёме — быстрее.";
            case ItemCatalog.HealerBag: return "Нужна лекарю.";
            default: return string.Empty;
        }
    }

    private void RunHeroItemCommand(bool ok, string message)
    {
        heroItemsMessage = message ?? string.Empty;
        if (ok && !string.IsNullOrEmpty(message))
            AddReport(message);
        RefreshInterface();
        RefreshHeroScreen();
    }

    // Состояние словами и последствием (§5 ТЗ).
    private string DescribeCondition(ResidentState person)
    {
        List<string> parts = new List<string>();
        if (person.Injury == ResidentInjury.Recovering)
            parts.Add(WoundRecovery.Describe(person));
        else if (person.HasCombatState && person.CurrentHitPoints < person.MaxHitPoints)
            parts.Add("Рана: " + person.CurrentHitPoints + "/" + person.MaxHitPoints + " HP — лечат отдых, перевязка и мазь.");
        if (person.Exhausted)
            parts.Add("Изнеможён — атака и инициатива ниже; пройдёт после ночи дома.");
        return parts.Count == 0 ? person.DisplayName + ": цел." : person.DisplayName + ": " + string.Join(" ", parts);
    }

    // Канон v1.48 §27: уровень и опыт Командира на вкладке «Герой».
    private void RefreshHeroPath()
    {
        CommanderData commander = gameState.GetSelectedCommander();
        PersonProgressionData record = commander != null ? CharacterProgressionService.Get(gameState, commander.Id) : null;
        if (record == null)
        {
            if (heroExperienceTrack != null)
                heroExperienceTrack.style.display = DisplayStyle.None;
            heroScreenLevelLabel.text = string.Empty;
            heroScreenExperienceLabel.text = string.Empty;
            return;
        }

        CharacterProgressionService.GetLevelProgress(gameState, record, out int current, out int required);
        heroScreenLevelLabel.text = "УР. " + record.Level;
        string progress = required > 0 ? current + " / " + required + " опыта" : "предел пути";
        if (CharacterProgressionService.PendingChoices(gameState, commander.Id) > 0)
            progress += " · ждёт выбор развития";
        heroScreenExperienceLabel.text = progress;
        if (heroExperienceTrack != null)
            heroExperienceTrack.style.display = DisplayStyle.Flex;
        float percent = required > 0 ? Mathf.Clamp01((float)current / required) * 100f : 100f;
        heroScreenExperienceFill.style.width = Length.Percent(percent);
    }
}
