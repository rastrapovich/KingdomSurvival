using System;
using System.Collections.Generic;

// ПР-08: все изменения вещей — атомарными командами с причиной отказа.
// Один предмет — один экземпляр: передача меняет владельца, а не копирует.
// Канон v1.59: кладовой исходного Дома нет — у каждой вещи есть владелец;
// находка без владельца попадает в сумку героя.
public static class ItemService
{
    // Решение пользователя 24.10.2026 (PR08_HERO_ITEMS_SPEC §0.8): сумка
    // вмещает много вещей; прежний рабочий лимит был 4.
    public const int HeroPackSize = 30;
    public const string StartingKitGrant = "pr08.grant.starting_kit";

    // Стартовое снаряжение героя (§7 ТЗ с правкой §0.4).
    private static readonly string[] HeroKit = { ItemCatalog.Sword, ItemCatalog.PaddedCoat };

    public static InventoryData Get(GameState state)
    {
        if (state.Inventory == null)
            state.Inventory = new InventoryData();
        if (state.Inventory.Items == null)
            state.Inventory.Items = new List<ItemInstanceData>();
        if (state.Inventory.AppliedGrants == null)
            state.Inventory.AppliedGrants = new List<string>();
        return state.Inventory;
    }

    // Новая партия и загрузка: стартовый набор героя один раз, сюжетные
    // метки NarrativeState.Items — в вещи героя. Идемпотентно — можно
    // вызывать часто.
    public static void EnsureInventory(GameState state)
    {
        if (state?.People == null)
            return;

        InventoryData inventory = Get(state);
        if (!inventory.AppliedGrants.Contains(StartingKitGrant))
        {
            inventory.AppliedGrants.Add(StartingKitGrant);
            CommanderData commander = state.GetSelectedCommander();
            if (commander != null)
            {
                foreach (string itemId in HeroKit)
                    Equip(state, Create(state, itemId, commander.Id));
            }
        }

        SyncStoryItems(state);
        NormalizeEquipment(state);
        RefreshAllMaxHitPoints(state);
    }

    // Канон §13.2 v1.72: раскладка по ячейкам. Старые сохранения уже лежат
    // правильно для оружия (Weapon — «Оружие 1») и защиты (Protection —
    // «Торс»): числа ячеек не менялись. Здесь — то, что не подходит
    // владельцу: особый предмет Командира, вещь не своей категории, двойное
    // занятие ячейки. Такая вещь садится в свободную подходящую ячейку, а если
    // её нет — остаётся при владельце неэкипированной (у Командира — в сумке,
    // даже сверх лимита: при миграции вещи не теряются; обычные ограничения
    // на добавление вещей продолжают действовать). Идемпотентно.
    public static void NormalizeEquipment(GameState state)
    {
        if (state?.Inventory?.Items == null || state.GetSelectedCommander() == null)
            return;

        HashSet<string> taken = new HashSet<string>(StringComparer.Ordinal);
        List<ItemInstanceData> misplaced = new List<ItemInstanceData>();
        foreach (ItemInstanceData item in state.Inventory.Items)
        {
            if (item == null || item.Slot == ItemSlot.None)
                continue;
            ItemDefinition definition = ItemCatalog.Find(item.ItemId);
            if (definition == null)
                continue;
            bool fits = !string.IsNullOrEmpty(item.OwnerPersonId) &&
                        EquipmentSlots.HasSlot(state, item.OwnerPersonId, item.Slot) &&
                        EquipmentSlots.Accepts(item.Slot, definition) &&
                        taken.Add(item.OwnerPersonId + "|" + (int)item.Slot);
            if (!fits)
                misplaced.Add(item);
        }

        foreach (ItemInstanceData item in misplaced)
        {
            ItemDefinition definition = ItemCatalog.Find(item.ItemId);
            item.Slot = ItemSlot.None;
            if (string.IsNullOrEmpty(item.OwnerPersonId))
                continue;
            foreach (ItemSlot slot in EquipmentSlots.CompatibleSlots(state, item.OwnerPersonId, definition))
            {
                if (taken.Add(item.OwnerPersonId + "|" + (int)slot))
                {
                    item.Slot = slot;
                    break;
                }
            }
        }

        // Двуручное оружие в первой руке героя: вторая рука свободна.
        string commanderId = state.GetSelectedCommander().Id;
        ItemInstanceData main = Equipped(state, commanderId, ItemSlot.Weapon);
        ItemDefinition mainDefinition = main != null ? ItemCatalog.Find(main.ItemId) : null;
        if (mainDefinition != null && mainDefinition.TwoHanded)
        {
            ItemInstanceData offHand = Equipped(state, commanderId, ItemSlot.Weapon2);
            if (offHand != null)
                offHand.Slot = ItemSlot.None;
        }
    }

    // Сюжетная метка из диалогов/исходов главы становится вещью у героя.
    public static void SyncStoryItems(GameState state)
    {
        if (state?.Narrative?.Items == null)
            return;
        CommanderData commander = state.GetSelectedCommander();
        if (commander == null)
            return;

        InventoryData inventory = Get(state);
        foreach (string itemId in state.Narrative.Items)
        {
            ItemDefinition definition = ItemCatalog.Find(itemId);
            if (definition == null)
                continue;
            if (definition.IsStory)
            {
                if (FindFirst(state, itemId) == null)
                    Create(state, itemId, commander.Id);
                continue;
            }
            // 12Т: обычная вещь из эффекта GrantItem выдаётся один раз —
            // проданная или израсходованная не появляется снова.
            string grant = "narrative.item." + itemId;
            if (inventory.AppliedGrants.Contains(grant))
                continue;
            inventory.AppliedGrants.Add(grant);
            if (FindFirst(state, itemId) == null)
                Create(state, itemId, commander.Id);
        }
    }

    // Однократная выдача находки (grantId — стабильный ID операции).
    public static ItemInstanceData GrantOnce(GameState state, string grantId, string itemId, string ownerPersonId)
    {
        InventoryData inventory = Get(state);
        if (inventory.AppliedGrants.Contains(grantId))
            return null;
        ItemInstanceData item = Create(state, itemId, ownerPersonId ?? string.Empty);
        inventory.AppliedGrants.Add(grantId);
        return item;
    }

    public static bool HasGrant(GameState state, string grantId)
    {
        return Get(state).AppliedGrants.Contains(grantId);
    }

    // 12Т: новая вещь из магазинного остатка — новый уникальный в партии
    // InstanceId выдаётся только при фактической покупке.
    public static ItemInstanceData CreateInstance(GameState state, string itemId, string ownerPersonId)
    {
        return Create(state, itemId, ownerPersonId);
    }

    // 12Т: вещь переходит к торговцу целиком — экземпляр с прежним
    // InstanceId и зарядами покидает инвентарь партии (выкуп вернёт его же).
    public static bool Detach(GameState state, ItemInstanceData item)
    {
        if (item == null)
            return false;
        string owner = item.OwnerPersonId;
        item.Slot = ItemSlot.None;
        bool removed = Get(state).Items.Remove(item);
        if (removed && !string.IsNullOrEmpty(owner))
            RefreshMaxHitPoints(state, owner);
        return removed;
    }

    // 12Т: выкупленный экземпляр возвращается в сумку героя как был.
    public static void Attach(GameState state, ItemInstanceData item, string ownerPersonId)
    {
        item.OwnerPersonId = ownerPersonId ?? string.Empty;
        item.Slot = ItemSlot.None;
        Get(state).Items.Add(item);
    }

    private static ItemInstanceData Create(GameState state, string itemId, string ownerPersonId)
    {
        ItemDefinition definition = ItemCatalog.Find(itemId);
        if (definition == null)
            throw new ArgumentException("Неизвестная вещь: " + itemId, nameof(itemId));
        if (definition.IsSupplyResource)
            throw new ArgumentException("Припасы выдаются как общий запас.", nameof(itemId));

        InventoryData inventory = Get(state);
        // Находка без владельца — герою (кладовой нет).
        if (string.IsNullOrEmpty(ownerPersonId))
            ownerPersonId = state.GetSelectedCommander()?.Id;
        ItemInstanceData instance = new ItemInstanceData
        {
            InstanceId = "item." + inventory.NextNumber.ToString("0000"),
            ItemId = itemId,
            OwnerPersonId = ownerPersonId ?? string.Empty,
            Slot = ItemSlot.None,
            UsesLeft = definition.Uses
        };
        inventory.NextNumber++;
        inventory.Items.Add(instance);
        return instance;
    }

    // Засев комплекта: в первую свободную подходящую ячейку владельца; если
    // такой нет, вещь остаётся при нём.
    private static void Equip(GameState state, ItemInstanceData instance)
    {
        ItemDefinition definition = ItemCatalog.Find(instance.ItemId);
        if (definition == null || !definition.IsWearable)
            return;
        foreach (ItemSlot slot in EquipmentSlots.CompatibleSlots(state, instance.OwnerPersonId, definition))
        {
            if (Equipped(state, instance.OwnerPersonId, slot) == null)
            {
                instance.Slot = slot;
                return;
            }
        }
    }

    // Снаряжение принятого человека (CharacterTemplate.KitItemIds) — один
    // раз на человека; вещи с местом надеваются, остальные лежат при нём.
    public static void GrantKit(GameState state, string personId, IEnumerable<string> itemIds)
    {
        if (state == null || string.IsNullOrEmpty(personId) || itemIds == null)
            return;
        InventoryData inventory = Get(state);
        string grant = "kit." + personId;
        if (inventory.AppliedGrants.Contains(grant))
            return;
        inventory.AppliedGrants.Add(grant);
        foreach (string itemId in itemIds)
        {
            if (ItemCatalog.Find(itemId) != null)
                Equip(state, Create(state, itemId, personId));
        }
        RefreshMaxHitPoints(state, personId);
    }

    // ------------------------------------------------------------------
    // Запросы
    // ------------------------------------------------------------------

    public static ItemInstanceData Find(GameState state, string instanceId)
    {
        foreach (ItemInstanceData item in Get(state).Items)
        {
            if (item.InstanceId == instanceId)
                return item;
        }
        return null;
    }

    public static ItemInstanceData FindFirst(GameState state, string itemId)
    {
        foreach (ItemInstanceData item in Get(state).Items)
        {
            if (item.ItemId == itemId)
                return item;
        }
        return null;
    }

    public static List<ItemInstanceData> OwnedBy(GameState state, string personId)
    {
        List<ItemInstanceData> result = new List<ItemInstanceData>();
        foreach (ItemInstanceData item in Get(state).Items)
        {
            if (item.OwnerPersonId == (personId ?? string.Empty))
                result.Add(item);
        }
        return result;
    }

    public static ItemInstanceData Equipped(GameState state, string personId, ItemSlot slot)
    {
        foreach (ItemInstanceData item in Get(state).Items)
        {
            if (item.OwnerPersonId == personId && item.Slot == slot && slot != ItemSlot.None)
                return item;
        }
        return null;
    }

    // Сумма эффектов надетого — по тем же правилам, что CombatStatsAssembler:
    // вторая оружейная ячейка боевых чисел не даёт.
    public static StatModifier EquippedModifier(GameState state, string personId)
    {
        StatModifier total = new StatModifier();
        foreach (ItemInstanceData item in Get(state).Items)
        {
            if (item.OwnerPersonId != personId || !EquipmentSlots.AddsCombatStats(item.Slot))
                continue;
            ItemDefinition definition = ItemCatalog.Find(item.ItemId);
            if (definition == null)
                continue;
            total.MaxHitPoints += definition.Modifier.MaxHitPoints;
            total.Attack += definition.Modifier.Attack;
            total.Defense += definition.Modifier.Defense;
            total.Damage += definition.Modifier.Damage;
            total.Movement += definition.Modifier.Movement;
            total.Initiative += definition.Modifier.Initiative;
            total.AttackRange += definition.Modifier.AttackRange;
        }
        return total;
    }

    // Сумка героя: его неэкипированные несюжетные вещи.
    public static int HeroPackCount(GameState state)
    {
        CommanderData commander = state.GetSelectedCommander();
        if (commander == null)
            return 0;
        int count = 0;
        foreach (ItemInstanceData item in OwnedBy(state, commander.Id))
        {
            ItemDefinition definition = ItemCatalog.Find(item.ItemId);
            if (item.Slot == ItemSlot.None && definition != null && !definition.IsStory)
                count++;
        }
        return count;
    }

    // Кто сейчас рядом с героем: в пути — присутствующий отряд, на стоянке —
    // все живые люди партии.
    private static bool IsWithHero(GameState state, string personId)
    {
        ResidentState resident = PeopleService.Find(state, personId);
        if (resident == null || !resident.IsAlive)
            return false;
        if (PeopleService.HasDeparted(state))
        {
            // 12Т: оставленный в лагере у поселения не рядом с командиром —
            // его вещи не участвуют в сцене, торговле и снаряжении внутри.
            if (PartyPresence.IsWaitingInCamp(state, personId))
                return false;
            CommanderData commander = state.GetSelectedCommander();
            return (commander != null && commander.Id == personId) ||
                   PeopleService.IsInExpedition(state, personId);
        }
        return resident.IsMember;
    }

    public static bool IsWithHeroPublic(GameState state, string personId) => IsWithHero(state, personId);

    public static bool IsReachable(GameState state, ItemInstanceData item)
    {
        if (item == null)
            return false;
        return !string.IsNullOrEmpty(item.OwnerPersonId) && IsWithHero(state, item.OwnerPersonId);
    }

    // Вещи «рядом» для условий ItemPresent и модификаторов проверок — у тех,
    // кто рядом с героем. Прежние сюжетные метки NarrativeState.Items
    // учитываются всегда.
    public static List<string> GetPresentItemIds(GameState state)
    {
        List<string> ids = new List<string>();
        if (state?.Narrative?.Items != null)
            ids.AddRange(state.Narrative.Items);
        if (state?.Inventory?.Items == null)
            return ids;

        foreach (ItemInstanceData item in state.Inventory.Items)
        {
            if (IsReachable(state, item) && !ids.Contains(item.ItemId))
                ids.Add(item.ItemId);
        }
        return ids;
    }

    public static bool IsPresent(GameState state, string itemId)
    {
        return GetPresentItemIds(state).Contains(itemId);
    }

    public static ItemInstanceData FindReachable(GameState state, string itemId)
    {
        return state?.Inventory?.Items?.Find(item => item != null && item.ItemId == itemId && IsReachable(state, item));
    }

    public static bool CanUseSlotItem(GameState state, string personId, ItemDefinition definition, out string reason)
    {
        reason = string.Empty;
        ResidentState resident = PeopleService.Find(state, personId);
        if (resident == null || !resident.IsAlive)
        {
            reason = "Этого человека нет среди живых.";
            return false;
        }
        if (resident.TravelRole != ResidentTravelRole.Commander && resident.TravelRole != ResidentTravelRole.Combatant)
        {
            reason = resident.AgeGroup == ResidentAgeGroup.Child
                ? resident.DisplayName + " — ребёнок: снаряжение не для него."
                : resident.DisplayName + " не воюет — снаряжение ему ни к чему.";
            return false;
        }
        if (definition.UnitTypes != null && definition.UnitTypes.Length > 0 &&
            Array.IndexOf(definition.UnitTypes, resident.UnitTypeId) < 0)
        {
            reason = definition.Name + " — для стрелков; " + resident.DisplayName + " с ним не управится.";
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------
    // Команды
    // ------------------------------------------------------------------

    // Надеть вещь на человека в основную подходящую ячейку: первую свободную,
    // а если все заняты — первую по порядку (прежнее поведение «Надеть»).
    public static bool TryEquip(GameState state, string instanceId, string personId, out string message)
    {
        ItemInstanceData item = Find(state, instanceId);
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        ItemSlot slot = definition != null ? PreferredSlot(state, personId, definition) : ItemSlot.None;
        if (definition != null && slot == ItemSlot.None)
            slot = definition.Slot;
        return TryEquip(state, instanceId, personId, slot, out message);
    }

    // Куда наденется вещь без явной цели: первая свободная подходящая ячейка
    // человека, иначе первая подходящая; None — подходящих нет.
    public static ItemSlot PreferredSlot(GameState state, string personId, ItemDefinition definition)
    {
        if (definition == null || !definition.IsWearable)
            return ItemSlot.None;
        List<ItemSlot> slots = EquipmentSlots.CompatibleSlots(state, personId, definition);
        foreach (ItemSlot slot in slots)
        {
            if (Equipped(state, personId, slot) == null)
                return slot;
        }
        return slots.Count > 0 ? slots[0] : ItemSlot.None;
    }

    // Что произойдёт при надевании в выбранную ячейку. Одна проверка для
    // команды, подсветки цели при перетаскивании и подсказок интерфейса.
    public sealed class EquipPlan
    {
        public bool Allowed;
        public string Reason = string.Empty;
        public ItemInstanceData Item;
        public ItemDefinition Definition;
        public string PersonId;
        public ItemSlot Slot;
        // Уже лежит в этой ячейке — делать нечего.
        public bool AlreadyThere;
        // Вещь, которую снимут из ячейки, и куда она уйдёт.
        public ItemInstanceData Replaced;
        public ItemDefinition ReplacedDefinition;
        // Обмен: снятая вещь садится в прежнюю ячейку новой (тот же человек).
        public ItemSlot ReplacedToSlot = ItemSlot.None;
        // Иначе — неэкипированной к этому человеку (Командир — в сумку).
        public string ReplacedToOwner = string.Empty;
        public string ReplacedDestination = string.Empty;
        // Двуручное оружие в первую руку: вещь из второй руки — в сумку героя.
        public ItemInstanceData FreedOffHand;
        public ItemDefinition FreedOffHandDefinition;
    }

    public static EquipPlan PlanEquip(GameState state, string instanceId, string personId, ItemSlot slot)
    {
        EquipPlan plan = new EquipPlan { PersonId = personId, Slot = slot };
        ItemInstanceData item = Find(state, instanceId);
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        plan.Item = item;
        plan.Definition = definition;
        if (definition == null)
            return Deny(plan, "Такой вещи нет.");
        if (!definition.IsWearable)
            return Deny(plan, definition.Name + " не надевают.");

        ResidentState resident = PeopleService.Find(state, personId);
        string who = resident != null ? resident.DisplayName : personId;
        string caption = EquipmentSlots.Caption(state, personId, slot);
        if (!EquipmentSlots.HasSlot(state, personId, slot))
            return Deny(plan, slot == ItemSlot.None
                ? definition.Name + ": для неё нет ячейки."
                : "У " + who + " нет ячейки «" + caption + "».");
        if (!EquipmentSlots.Accepts(slot, definition.Kind))
            return Deny(plan, "«" + caption + "» принимает " + EquipmentSlots.AcceptsLabel(slot) +
                              ", а " + definition.Name + " — " + EquipmentSlots.KindLabel(definition.Kind) + ".");
        if (!EquipmentSlots.Accepts(slot, definition))
            return Deny(plan, definition.Name + " — двуручное оружие: его берут в «Оружие 1», вторая рука при этом свободна.");
        if (!IsReachable(state, item) || !IsWithHero(state, personId))
            return Deny(plan, "Вещь и человек должны быть рядом.");
        if (!CanUseSlotItem(state, personId, definition, out string reason))
            return Deny(plan, reason);

        if (item.OwnerPersonId == personId && item.Slot == slot)
        {
            plan.Allowed = true;
            plan.AlreadyThere = true;
            return plan;
        }

        // Каталог предметов: двуручное оружие занимает обе руки. Во вторую
        // руку при двуручном в первой ничего не взять; двуручное в первую
        // руку освобождает вторую (вещь оттуда — в сумку героя).
        if (slot == ItemSlot.Weapon2)
        {
            ItemInstanceData main = Equipped(state, personId, ItemSlot.Weapon);
            ItemDefinition mainDefinition = main != null ? ItemCatalog.Find(main.ItemId) : null;
            if (main != null && main != item && mainDefinition != null && mainDefinition.TwoHanded)
                return Deny(plan, "Вторая рука занята: «" + mainDefinition.Name + "» — двуручное оружие.");
        }
        if (definition.TwoHanded && slot == ItemSlot.Weapon && EquipmentSlots.HasSlot(state, personId, ItemSlot.Weapon2))
        {
            ItemInstanceData offHand = Equipped(state, personId, ItemSlot.Weapon2);
            if (offHand != null && offHand != item)
            {
                plan.FreedOffHand = offHand;
                plan.FreedOffHandDefinition = ItemCatalog.Find(offHand.ItemId);
            }
        }

        CommanderData commander = state.GetSelectedCommander();
        int toHeroPack = plan.FreedOffHand != null ? 1 : 0;
        ItemInstanceData previous = Equipped(state, personId, slot);
        string previousName = string.Empty;
        if (previous != null)
        {
            plan.Replaced = previous;
            plan.ReplacedDefinition = ItemCatalog.Find(previous.ItemId);
            previousName = plan.ReplacedDefinition != null ? plan.ReplacedDefinition.Name : previous.ItemId;

            // Перестановка между своими ячейками: снятая вещь встаёт на место
            // переносимой, если та ячейка её принимает.
            if (item.OwnerPersonId == personId && item.Slot != ItemSlot.None &&
                EquipmentSlots.Accepts(item.Slot, plan.ReplacedDefinition))
            {
                plan.ReplacedToSlot = item.Slot;
                plan.ReplacedDestination = "в «" + EquipmentSlots.Caption(state, personId, item.Slot) + "»";
            }
            else
            {
                // Иначе — туда, откуда пришла новая (если она лежала у
                // кого-то), или в сумку героя.
                string sourceOwner = item.Slot == ItemSlot.None ? item.OwnerPersonId : null;
                string owner = string.IsNullOrEmpty(sourceOwner) ? commander?.Id : sourceOwner;
                plan.ReplacedToOwner = owner ?? string.Empty;
                bool toHero = commander != null && owner == commander.Id;
                if (toHero)
                    toHeroPack++;
                ResidentState ownerResident = PeopleService.Find(state, owner);
                plan.ReplacedDestination = toHero
                    ? "в сумку героя"
                    : "к " + (ownerResident != null ? ownerResident.DisplayName : owner);
            }
        }

        // Сумка — с учётом места, которое освободит перекладываемая вещь.
        if (toHeroPack > 0 && commander != null)
        {
            int packAfter = HeroPackCount(state) + toHeroPack;
            if (item.OwnerPersonId == commander.Id && item.Slot == ItemSlot.None)
                packAfter--;
            if (packAfter > HeroPackSize)
            {
                string what = previousName.Length > 0 ? previousName
                    : plan.FreedOffHandDefinition != null ? plan.FreedOffHandDefinition.Name : "вещь";
                return Deny(plan, "Сумка героя полна: «" + what + "» некуда снять. Сначала освободите место.");
            }
        }

        plan.Allowed = true;
        return plan;
    }

    private static EquipPlan Deny(EquipPlan plan, string reason)
    {
        plan.Allowed = false;
        plan.Reason = string.IsNullOrEmpty(reason) ? "Сюда нельзя." : reason;
        return plan;
    }

    // Надеть вещь в выбранную ячейку. При отказе ни одна вещь не двигается.
    public static bool TryEquip(GameState state, string instanceId, string personId, ItemSlot slot, out string message)
    {
        EquipPlan plan = PlanEquip(state, instanceId, personId, slot);
        if (!plan.Allowed)
        {
            message = plan.Reason;
            return false;
        }
        if (plan.AlreadyThere)
        {
            message = string.Empty;
            return true;
        }

        ItemInstanceData item = plan.Item;
        string sourceOwner = item.OwnerPersonId;
        if (plan.Replaced != null)
        {
            if (plan.ReplacedToSlot != ItemSlot.None)
            {
                plan.Replaced.Slot = plan.ReplacedToSlot;
            }
            else
            {
                plan.Replaced.OwnerPersonId = plan.ReplacedToOwner;
                plan.Replaced.Slot = ItemSlot.None;
            }
        }

        if (plan.FreedOffHand != null)
            plan.FreedOffHand.Slot = ItemSlot.None;

        item.OwnerPersonId = personId;
        item.Slot = slot;
        RefreshMaxHitPoints(state, personId);
        if (!string.IsNullOrEmpty(sourceOwner) && sourceOwner != personId)
            RefreshMaxHitPoints(state, sourceOwner);
        if (plan.Replaced != null && !string.IsNullOrEmpty(plan.ReplacedToOwner) && plan.ReplacedToOwner != personId)
            RefreshMaxHitPoints(state, plan.ReplacedToOwner);

        ResidentState resident = PeopleService.Find(state, personId);
        message = (resident != null ? resident.DisplayName : personId) + ": " + plan.Definition.Name +
                  " — «" + EquipmentSlots.Caption(state, personId, slot) + "».";
        if (plan.Replaced != null && plan.ReplacedDefinition != null)
            message += " " + plan.ReplacedDefinition.Name + " — " + plan.ReplacedDestination + ".";
        if (plan.FreedOffHand != null && plan.FreedOffHandDefinition != null)
            message += " " + plan.FreedOffHandDefinition.Name + " — в сумку героя: двуручное оружие занимает обе руки.";
        if (slot == ItemSlot.Weapon2)
            message += " Во второй руке боевых чисел пока не даёт.";
        return true;
    }

    // Снять — в сумку героя.
    public static bool TryUnequip(GameState state, string instanceId, out string message)
    {
        ItemInstanceData item = Find(state, instanceId);
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        if (definition == null || item.Slot == ItemSlot.None)
        {
            message = "Эта вещь не надета.";
            return false;
        }
        if (!IsReachable(state, item))
        {
            message = "Эта вещь сейчас не рядом.";
            return false;
        }

        string owner = item.OwnerPersonId;
        if (!TryPlaceUnequipped(state, item, null, null, out message))
            return false;
        RefreshMaxHitPoints(state, owner);
        message = definition.Name + " — в сумке героя.";
        return true;
    }

    // Взять в сумку героя у человека рядом.
    public static bool TryTakeToPack(GameState state, string instanceId, out string message)
    {
        ItemInstanceData item = Find(state, instanceId);
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        CommanderData commander = state.GetSelectedCommander();
        if (definition == null || commander == null)
        {
            message = "Такой вещи нет.";
            return false;
        }
        if (!IsReachable(state, item))
        {
            message = "Эта вещь сейчас не рядом.";
            return false;
        }
        if (item.OwnerPersonId == commander.Id && item.Slot == ItemSlot.None)
        {
            message = string.Empty;
            return true;
        }
        if (!definition.IsStory && HeroPackCount(state) >= HeroPackSize)
        {
            message = "Сумка героя полна: не больше " + HeroPackSize + " вещей.";
            return false;
        }

        string owner = item.OwnerPersonId;
        item.OwnerPersonId = commander.Id;
        item.Slot = ItemSlot.None;
        if (!string.IsNullOrEmpty(owner))
            RefreshMaxHitPoints(state, owner);
        message = definition.Name + " — в сумке героя.";
        return true;
    }

    // Использовать расходуемую вещь: эффекты — из «Базы предметов»
    // (ItemUseService), без разбора по ItemId.
    public static bool TryUse(GameState state, string instanceId, string targetPersonId, out string message)
    {
        return ItemUseService.TryUse(state, instanceId, targetPersonId, out message);
    }

    // Человек погиб: его вещи переходят к герою.
    public static void OnPersonDied(GameState state, string personId)
    {
        if (state?.Inventory?.Items == null)
            return;
        CommanderData commander = state.GetSelectedCommander();
        foreach (ItemInstanceData item in state.Inventory.Items)
        {
            if (item.OwnerPersonId != personId)
                continue;
            item.OwnerPersonId = commander != null && commander.Id != personId ? commander.Id : string.Empty;
            item.Slot = ItemSlot.None;
        }
    }

    private static bool TryPlaceUnequipped(GameState state, ItemInstanceData item, string preferredOwner,
        ItemInstanceData incoming, out string message)
    {
        message = string.Empty;
        CommanderData commander = state.GetSelectedCommander();
        string owner = string.IsNullOrEmpty(preferredOwner) ? commander?.Id : preferredOwner;

        if (!string.IsNullOrEmpty(owner) && commander != null && owner == commander.Id)
        {
            int packAfter = HeroPackCount(state) + 1;
            if (incoming != null && incoming.OwnerPersonId == commander.Id && incoming.Slot == ItemSlot.None)
                packAfter--;
            if (packAfter > HeroPackSize)
            {
                message = "Сумка героя полна: сначала освободите место.";
                return false;
            }
        }

        item.OwnerPersonId = owner ?? string.Empty;
        item.Slot = ItemSlot.None;
        return true;
    }

    // ------------------------------------------------------------------
    // Максимум HP зависит от вещей и качеств (CombatStatsAssembler).
    // ------------------------------------------------------------------

    public static void RefreshAllMaxHitPoints(GameState state)
    {
        foreach (ResidentState resident in PeopleService.All(state))
            RefreshMaxHitPoints(state, resident.PersonId);
    }

    public static void RefreshMaxHitPoints(GameState state, string personId)
    {
        ResidentState resident = PeopleService.Find(state, personId);
        if (resident == null || !resident.HasCombatState || !resident.IsAlive)
            return;

        int newMax = CombatStatsAssembler.Compute(state, personId).Final.MaxHitPoints;
        if (newMax <= 0 || newMax == resident.MaxHitPoints)
            return;

        bool wasFull = resident.CurrentHitPoints >= resident.MaxHitPoints;
        resident.MaxHitPoints = newMax;
        resident.CurrentHitPoints = wasFull ? newMax : Math.Min(resident.CurrentHitPoints, newMax);
    }
}
