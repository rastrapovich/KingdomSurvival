using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

// ПР-08 (ProjectDocs/PR08_HERO_ITEMS_SPEC.md §10): вещи с владельцем,
// единая сборка боевых чисел, изнеможение, припасы остаются у отряда.
public sealed class ItemsPr08Tests
{
    private sealed class FixedStats : IUnitStatsProvider
    {
        public bool TryGetCombatStats(string unitTypeId, out UnitCombatStats stats)
        {
            stats = new UnitCombatStats { MaxHitPoints = 20, Attack = 2, Defense = 2, Damage = 3, Movement = 3, Initiative = 3, AttackRange = 1 };
            return !string.IsNullOrEmpty(unitTypeId);
        }
    }

    private IUnitStatsProvider previousProvider;
    private ItemCatalogData previousCatalog;

    [SetUp]
    public void SetUp()
    {
        previousProvider = GameState.UnitStatsProvider;
        GameState.UnitStatsProvider = new FixedStats();
        previousCatalog = ItemCatalog.Current;
    }

    [TearDown]
    public void TearDown()
    {
        GameState.UnitStatsProvider = previousProvider;
        ItemCatalog.Current = previousCatalog;
    }

    private static GameState NewGame()
    {
        GameState state = new CampaignSetup { WorldSeed = 20260925 }.CreateCampaign();
        TestPeople.AdmitAll(state);
        state.ArmySupply = 100;
        return state;
    }

    private static string HeroId(GameState state) => state.GetSelectedCommander().Id;

    private static ItemInstanceData Equipped(GameState state, string personId, ItemSlot slot)
    {
        return ItemService.Equipped(state, personId, slot);
    }

    private static string ItemIdOf(ItemInstanceData item) => item != null ? item.ItemId : null;

    private static void Depart(GameState state, IEnumerable<string> fighters)
    {
        LocationData target = state.Locations.First(location => !location.IsWaypoint);
        Assert.IsTrue(state.TryStartExpedition(target.Id, fighters.ToList(), out string message), message);
        WorldMapNavigation.AdvanceRouteByCells(state.ActiveExpedition, 1);
        state.ActiveExpedition.LastTravelPoints.Clear();
    }

    // --- Стартовый набор ---

    [Test]
    public void StartingKit_EquippedOnce_NoStoreroom()
    {
        GameState state = NewGame();
        Assert.AreEqual(ItemCatalog.Sword, ItemIdOf(Equipped(state, HeroId(state), ItemSlot.Weapon)));
        Assert.AreEqual(ItemCatalog.PaddedCoat, ItemIdOf(Equipped(state, HeroId(state), ItemSlot.Protection)));
        Assert.AreEqual(ItemCatalog.SwordAndShield, ItemIdOf(Equipped(state, "garrick", ItemSlot.Weapon)));
        Assert.AreEqual(ItemCatalog.MailShirt, ItemIdOf(Equipped(state, "garrick", ItemSlot.Protection)));
        Assert.AreEqual(ItemCatalog.HealerBag, ItemIdOf(Equipped(state, "marta", ItemSlot.Special)));
        // Канон v1.59: кладовой Дома нет — у каждой вещи есть владелец.
        Assert.IsFalse(state.Inventory.Items.Any(i => string.IsNullOrEmpty(i.OwnerPersonId)));

        int count = state.Inventory.Items.Count;
        ItemService.EnsureInventory(state);
        ItemService.EnsureInventory(state);
        Assert.AreEqual(count, state.Inventory.Items.Count, "Стартовый набор — один раз.");
    }

    // --- Сборка боевых чисел ---

    [Test]
    public void Assembler_TemplatePlusItems_AndMaxHpFollows()
    {
        GameState state = NewGame();
        UnitCombatStats garrick = CombatStatsAssembler.Compute(state, "garrick").Final;
        Assert.AreEqual(5, garrick.Defense, "Шаблон 2 + щит 1 + кольчуга 2.");
        Assert.AreEqual(2, garrick.Initiative, "Кольчуга −1 инициатива.");

        AssembledCombatStats edric = CombatStatsAssembler.Compute(state, "edric");
        Assert.AreEqual(3, edric.Final.Attack);
        Assert.AreEqual(22, edric.Final.MaxHitPoints);
        Assert.AreEqual(22, PeopleService.Find(state, "edric").MaxHitPoints, "Максимум HP человека = собранный.");
        Assert.IsTrue(edric.Sources.Any(s => s.StartsWith("Лук")));
    }

    [Test]
    public void Assembler_HeroQualities_ApplyByThresholds()
    {
        GameState state = NewGame();
        HeroProfileData profile = state.GetSelectedCommander().HeroProfile;
        UnitCombatStats before = CombatStatsAssembler.Compute(state, HeroId(state)).Final;

        profile.SetQuality(HeroQuality.Strength, 7);
        profile.SetQuality(HeroQuality.Fortitude, 7);
        profile.SetQuality(HeroQuality.Dexterity, 7);
        UnitCombatStats after = CombatStatsAssembler.Compute(state, HeroId(state)).Final;

        Assert.AreEqual(before.Damage + 1, after.Damage);
        Assert.AreEqual(before.MaxHitPoints + 4, after.MaxHitPoints);
        Assert.AreEqual(before.Initiative + 1, after.Initiative);
    }

    [Test]
    public void BattleRequest_CarriesAssembledStats()
    {
        GameState state = NewGame();
        Depart(state, new[] { "garrick" });
        CampaignBattleRequest request = CampaignBattleBridge.CreateRequest(state, "test");
        CampaignBattleParticipant garrick = request.Participants.Single(p => p.PersonId == "garrick");

        Assert.IsTrue(garrick.HasAssembledStats);
        Assert.AreEqual(CombatStatsAssembler.Compute(state, "garrick").Final.Defense, garrick.Defense);
        Assert.AreEqual(5, garrick.Defense);
    }

    // --- Команды ---

    [Test]
    public void Equip_SwapsPreviousToHeroPack_OneCopyEach()
    {
        GameState state = NewGame();
        ItemInstanceData mail = ItemService.GrantOnce(state, "test.mail", ItemCatalog.MailShirt, HeroId(state));
        int total = state.Inventory.Items.Count;

        Assert.IsTrue(ItemService.TryEquip(state, mail.InstanceId, "torvin", out string message), message);
        Assert.AreEqual(ItemCatalog.MailShirt, ItemIdOf(Equipped(state, "torvin", ItemSlot.Protection)));
        Assert.IsTrue(ItemService.OwnedBy(state, HeroId(state)).Any(i => i.ItemId == ItemCatalog.PaddedCoat && i.Slot == ItemSlot.None),
            "Стёганка ушла туда, откуда пришла кольчуга, — в сумку героя.");
        Assert.AreEqual(total, state.Inventory.Items.Count, "Передача не копирует вещь.");
        Assert.AreEqual(4, CombatStatsAssembler.Compute(state, "torvin").Final.Defense);
    }

    [Test]
    public void Equip_WrongRoleOrNonFighter_Rejected()
    {
        GameState state = NewGame();
        ItemInstanceData bow = ItemService.GrantOnce(state, "test.bow", ItemCatalog.Bow, HeroId(state));

        Assert.IsFalse(ItemService.TryEquip(state, bow.InstanceId, "torvin", out string message));
        StringAssert.Contains("для стрелков", message);
        Assert.IsFalse(ItemService.TryEquip(state, bow.InstanceId, "ostafiy", out message));
        StringAssert.Contains("не воюет", message);
        Assert.IsTrue(ItemService.TryEquip(state, bow.InstanceId, "edric", out message), message);
    }

    [Test]
    public void Departed_OnlyPartyItemsPresent()
    {
        GameState state = NewGame();
        Depart(state, new[] { "garrick" });
        ItemInstanceData spear = ItemService.OwnedBy(state, "torvin").Single(i => i.ItemId == ItemCatalog.Spear);

        Assert.IsFalse(ItemService.TryTakeToPack(state, spear.InstanceId, out string message));
        Assert.AreEqual("Эта вещь сейчас не рядом.", message);
        List<string> present = ItemService.GetPresentItemIds(state);
        CollectionAssert.Contains(present, ItemCatalog.SwordAndShield, "Вещи отряда рядом.");
        CollectionAssert.DoesNotContain(present, ItemCatalog.Spear, "Копьё Торвина не в походе.");
    }

    [Test]
    public void Unequip_InExpedition_GoesToHeroPack_PackLimited()
    {
        GameState state = NewGame();
        Depart(state, new[] { "garrick", "edric", "torvin", "agnessa" });

        foreach (string id in new[] { "garrick", "edric", "torvin", "agnessa" })
        {
            ItemInstanceData protection = Equipped(state, id, ItemSlot.Protection);
            Assert.IsTrue(ItemService.TryUnequip(state, protection.InstanceId, out string message), message);
        }
        Assert.AreEqual(4, ItemService.HeroPackCount(state), "Снятое в пути — в сумку героя.");

        // Сумка вмещает много, но не бесконечно: добить до предела.
        for (int i = ItemService.HeroPackCount(state); i < ItemService.HeroPackSize; i++)
            ItemService.GrantOnce(state, "test.fill." + i, ItemCatalog.DriedFish, HeroId(state));
        Assert.AreEqual(ItemService.HeroPackSize, ItemService.HeroPackCount(state));

        ItemInstanceData weapon = Equipped(state, "garrick", ItemSlot.Weapon);
        Assert.IsFalse(ItemService.TryUnequip(state, weapon.InstanceId, out string full));
        StringAssert.Contains("Сумка героя полна", full);
        Assert.IsNotNull(Equipped(state, "garrick", ItemSlot.Weapon), "Отказ ничего не меняет.");
    }

    [Test]
    public void RemovedCampaignItem_InNarrative_IsNotCreated()
    {
        // Канон v1.59: вещи удалённой кампании сняты с каталога — их метка в
        // старом состоянии сюжета не превращается в вещь.
        GameState state = NewGame();
        int count = state.Inventory.Items.Count;
        state.Narrative.GrantItem("chapter01.item.seven_tooth_gauge");
        ItemService.SyncStoryItems(state);

        Assert.IsNull(ItemCatalog.Find("chapter01.item.seven_tooth_gauge"));
        Assert.AreEqual(count, state.Inventory.Items.Count);
    }

    [Test]
    public void DeadFighter_ItemsGoToHero()
    {
        GameState state = NewGame();
        PeopleService.MarkDead(state, "garrick", "test");
        Assert.IsTrue(ItemService.OwnedBy(state, HeroId(state)).Any(i => i.ItemId == ItemCatalog.SwordAndShield));
        Assert.IsTrue(ItemService.OwnedBy(state, HeroId(state)).Any(i => i.ItemId == ItemCatalog.MailShirt));
        Assert.AreEqual(0, ItemService.OwnedBy(state, "garrick").Count);
    }

    [Test]
    public void Consumables_DriedFishInExpedition_HerbsOnExhausted()
    {
        GameState state = NewGame();
        ItemInstanceData fish = ItemService.GrantOnce(state, "test.fish", ItemCatalog.DriedFish, HeroId(state));
        ItemInstanceData herbs = ItemService.GrantOnce(state, "test.herbs", ItemCatalog.BitterInfusion, HeroId(state));

        Assert.IsFalse(ItemService.TryUse(state, fish.InstanceId, null, out string message), "Дома рыбу в дорогу не едят.");
        Depart(state, new[] { "garrick" });
        int supply = state.ArmySupply;
        for (int i = 0; i < 3; i++)
            Assert.IsTrue(ItemService.TryUse(state, fish.InstanceId, null, out message), message);
        Assert.AreEqual(supply + 6, state.ArmySupply);
        Assert.IsNull(ItemService.Find(state, fish.InstanceId), "Израсходованная вещь исчезает.");

        Assert.IsFalse(ItemService.TryUse(state, herbs.InstanceId, "garrick", out message));
        StringAssert.Contains("не изнеможён", message);
        PeopleService.Find(state, "garrick").Exhausted = true;
        Assert.IsTrue(ItemService.TryUse(state, herbs.InstanceId, "garrick", out message), message);
        Assert.IsFalse(PeopleService.Find(state, "garrick").Exhausted);
        Assert.IsNull(ItemService.Find(state, herbs.InstanceId), "Отвар на один раз.");
    }

    // --- Изнеможение ---

    [Test]
    public void Exhaustion_LowersStats()
    {
        GameState state = NewGame();
        ResidentState garrick = PeopleService.Find(state, "garrick");
        UnitCombatStats before = CombatStatsAssembler.Compute(state, "garrick").Final;
        garrick.Exhausted = true;
        UnitCombatStats tired = CombatStatsAssembler.Compute(state, "garrick").Final;
        Assert.AreEqual(before.Attack - 1, tired.Attack);
        Assert.AreEqual(before.Initiative - 1, tired.Initiative);
    }

    // --- Сохранение и возвращение ---

    [Test]
    public void SaveLoad_KeepsInventoryAndExhaustion_NoDuplicateKit()
    {
        GameState state = NewGame();
        ItemInstanceData mail = ItemService.GrantOnce(state, "test.mail", ItemCatalog.MailShirt, HeroId(state));
        Assert.IsTrue(ItemService.TryEquip(state, mail.InstanceId, "torvin", out string message), message);
        PeopleService.Find(state, "edric").Exhausted = true;
        int total = state.Inventory.Items.Count;

        string json = JsonUtility.ToJson(CampaignSaveService.ExportCampaign(state));
        GameState restored = CampaignSaveService.RestoreCampaign(JsonUtility.FromJson<CampaignSaveData>(json));

        Assert.AreEqual(total, restored.Inventory.Items.Count);
        Assert.AreEqual(ItemCatalog.MailShirt, ItemIdOf(Equipped(restored, "torvin", ItemSlot.Protection)));
        Assert.IsTrue(PeopleService.Find(restored, "edric").Exhausted);
    }

    [Test]
    public void OldSave_WithoutInventory_GetsStartingKitOnce()
    {
        GameState state = NewGame();
        state.Inventory = null;
        string json = JsonUtility.ToJson(CampaignSaveService.ExportCampaign(state));
        GameState restored = CampaignSaveService.RestoreCampaign(JsonUtility.FromJson<CampaignSaveData>(json));

        Assert.AreEqual(ItemCatalog.Sword, ItemIdOf(Equipped(restored, HeroId(restored), ItemSlot.Weapon)));
        int count = restored.Inventory.Items.Count;
        ItemService.EnsureInventory(restored);
        Assert.AreEqual(count, restored.Inventory.Items.Count);
    }

    // --- Девять ячеек героя (канон §13.2 v1.72) ---

    private const string TestRing = "test.ring";
    private const string TestHelmet = "test.helmet";
    private const string TestShield = "test.shield";

    // Минимальные экземпляры категорий, которых пока нет в базе.
    private static void UseEquipmentTestCatalog()
    {
        List<ItemDefinition> definitions = ItemCatalog.DefaultDefinitions();
        definitions.Add(new ItemDefinition { Id = TestRing, Name = "Медное кольцо", Kind = ItemKind.Ring, Modifier = new StatModifier { Defense = 1 } });
        definitions.Add(new ItemDefinition { Id = TestHelmet, Name = "Шелом", Kind = ItemKind.Helmet, Modifier = new StatModifier { MaxHitPoints = 1 } });
        definitions.Add(new ItemDefinition { Id = TestShield, Name = "Круглый щит", Kind = ItemKind.Shield, Modifier = new StatModifier { Defense = 2 } });
        ItemCatalog.Current = new ItemCatalogData(definitions);
    }

    private static GameState NewEquipmentGame()
    {
        UseEquipmentTestCatalog();
        return NewGame();
    }

    [Test]
    public void Slots_HeroHasNine_FighterThree()
    {
        GameState state = NewEquipmentGame();
        Assert.AreEqual(9, EquipmentSlots.SlotsFor(state, HeroId(state)).Count);
        CollectionAssert.AreEqual(
            new[] { "Шлем", "Оружие 1", "Оружие 2", "Обувь", "Плащ", "Торс", "Кольцо 1", "Кольцо 2", "Амулет" },
            EquipmentSlots.SlotsFor(state, HeroId(state)).Select(slot => EquipmentSlots.Caption(state, HeroId(state), slot)).ToArray());
        CollectionAssert.AreEqual(new[] { ItemSlot.Weapon, ItemSlot.Protection, ItemSlot.Special }, EquipmentSlots.SlotsFor(state, "garrick").ToArray());
        // Числа сериализованных значений прежние.
        Assert.AreEqual(1, (int)ItemSlot.Weapon);
        Assert.AreEqual(2, (int)ItemSlot.Protection);
        Assert.AreEqual(3, (int)ItemSlot.Special);
        Assert.AreEqual(5, (int)ItemKind.TradeGood);
    }

    [Test]
    public void TwoWeapons_IndependentSlots_SecondAddsNoStats()
    {
        GameState state = NewEquipmentGame();
        string hero = HeroId(state);
        UnitCombatStats before = CombatStatsAssembler.Compute(state, hero).Final;
        ItemInstanceData axe = ItemService.GrantOnce(state, "test.axe", ItemCatalog.Axe, hero);

        Assert.IsTrue(ItemService.TryEquip(state, axe.InstanceId, hero, ItemSlot.Weapon2, out string message), message);
        Assert.AreEqual(ItemCatalog.Sword, ItemIdOf(Equipped(state, hero, ItemSlot.Weapon)), "Оружие 1 не тронуто.");
        Assert.AreEqual(ItemCatalog.Axe, ItemIdOf(Equipped(state, hero, ItemSlot.Weapon2)));
        UnitCombatStats after = CombatStatsAssembler.Compute(state, hero).Final;
        Assert.AreEqual(before.Attack, after.Attack, "Оружие 2 само по себе не меняет атаку.");
        Assert.AreEqual(before.Damage, after.Damage, "Топор во второй руке урон не прибавляет.");
        Assert.IsTrue(ItemService.EquippedModifier(state, hero).Damage == 0);

        // Замена во второй ячейке меняет только её; снятое — в сумку.
        ItemInstanceData spear = ItemService.GrantOnce(state, "test.spear", ItemCatalog.Knife, hero);
        ItemService.EquipPlan plan = ItemService.PlanEquip(state, spear.InstanceId, hero, ItemSlot.Weapon2);
        Assert.IsTrue(plan.Allowed, plan.Reason);
        Assert.AreSame(axe, plan.Replaced, "План называет снимаемую вещь.");
        Assert.AreEqual("в сумку героя", plan.ReplacedDestination);
        Assert.IsTrue(ItemService.TryEquip(state, spear.InstanceId, hero, ItemSlot.Weapon2, out message), message);
        Assert.AreEqual(ItemCatalog.Sword, ItemIdOf(Equipped(state, hero, ItemSlot.Weapon)));
        Assert.AreEqual(ItemSlot.None, axe.Slot);
        Assert.AreEqual(hero, axe.OwnerPersonId);

        // BattleSandbox получает те же числа.
        Depart(state, new[] { "garrick" });
        CampaignBattleRequest request = CampaignBattleBridge.CreateRequest(state, "test");
        CampaignBattleParticipant heroUnit = request.Participants.Single(p => p.PersonId == hero);
        Assert.AreEqual(CombatStatsAssembler.Compute(state, hero).Final.Attack, heroUnit.Attack);
        Assert.AreEqual(before.Attack, heroUnit.Attack);
    }

    [Test]
    public void OwnSlots_MoveSwapsCompatibleItems()
    {
        GameState state = NewEquipmentGame();
        string hero = HeroId(state);
        ItemInstanceData sword = Equipped(state, hero, ItemSlot.Weapon);
        ItemInstanceData axe = ItemService.GrantOnce(state, "test.axe", ItemCatalog.Axe, hero);
        Assert.IsTrue(ItemService.TryEquip(state, axe.InstanceId, hero, ItemSlot.Weapon2, out string message), message);

        Assert.IsTrue(ItemService.TryEquip(state, axe.InstanceId, hero, ItemSlot.Weapon, out message), message);
        Assert.AreEqual(ItemSlot.Weapon, axe.Slot);
        Assert.AreEqual(ItemSlot.Weapon2, sword.Slot, "Меч встал на место топора.");

        // Щит в «Оружие 1» не встаёт: при переносе меча во вторую руку щит
        // уходит в сумку.
        ItemInstanceData shield = ItemService.GrantOnce(state, "test.shield", TestShield, hero);
        Assert.IsFalse(ItemService.TryEquip(state, shield.InstanceId, hero, ItemSlot.Weapon, out message));
        StringAssert.Contains("«Оружие 1»", message);
        Assert.IsTrue(ItemService.TryEquip(state, shield.InstanceId, hero, out message), message);
        Assert.AreEqual(ItemSlot.Weapon2, shield.Slot, "Щит — только во вторую руку.");
        Assert.AreEqual(ItemSlot.None, sword.Slot, "Меч из второй руки ушёл в сумку.");
        Assert.AreEqual(ItemCatalog.Find(ItemCatalog.PaddedCoat).Modifier.Defense, ItemService.EquippedModifier(state, hero).Defense,
            "Щит во второй руке пока без боевых чисел: защита — только от стёганки.");
    }

    [Test]
    public void TwoRings_SameType_EachCountedOnce()
    {
        GameState state = NewEquipmentGame();
        string hero = HeroId(state);
        int defense = CombatStatsAssembler.Compute(state, hero).Final.Defense;
        ItemInstanceData first = ItemService.GrantOnce(state, "test.ring.1", TestRing, hero);
        ItemInstanceData second = ItemService.GrantOnce(state, "test.ring.2", TestRing, hero);

        Assert.IsTrue(ItemService.TryEquip(state, first.InstanceId, hero, out string message), message);
        Assert.AreEqual(ItemSlot.Ring1, first.Slot, "Без цели — в первую свободную.");
        Assert.IsTrue(ItemService.TryEquip(state, second.InstanceId, hero, ItemSlot.Ring2, out message), message);
        Assert.AreEqual(ItemSlot.Ring1, first.Slot);
        Assert.AreEqual(ItemSlot.Ring2, second.Slot);
        Assert.AreEqual(defense + 2, CombatStatsAssembler.Compute(state, hero).Final.Defense);

        // Одно кольцо — одна ячейка: перенос в другую освобождает прежнюю.
        Assert.IsTrue(ItemService.TryUnequip(state, second.InstanceId, out message), message);
        Assert.IsTrue(ItemService.TryEquip(state, first.InstanceId, hero, ItemSlot.Ring2, out message), message);
        Assert.IsNull(Equipped(state, hero, ItemSlot.Ring1));
        Assert.AreSame(first, Equipped(state, hero, ItemSlot.Ring2));
    }

    [Test]
    public void IncompatibleTargets_Rejected_NothingMoves()
    {
        GameState state = NewEquipmentGame();
        string hero = HeroId(state);
        ItemInstanceData sword = Equipped(state, hero, ItemSlot.Weapon);
        ItemInstanceData ring = ItemService.GrantOnce(state, "test.ring", TestRing, hero);
        ItemInstanceData bag = ItemService.OwnedBy(state, "marta").Single(i => i.ItemId == ItemCatalog.HealerBag);

        Assert.IsFalse(ItemService.TryEquip(state, sword.InstanceId, hero, ItemSlot.Helmet, out string message));
        StringAssert.Contains("«Шлем»", message);
        Assert.AreEqual(ItemSlot.Weapon, sword.Slot);

        Assert.IsFalse(ItemService.TryEquip(state, ring.InstanceId, "garrick", out message), "У бойца нет кольцевых ячеек.");
        StringAssert.Contains("нет ячейки", message);
        Assert.AreEqual(hero, ring.OwnerPersonId);
        Assert.AreEqual(ItemSlot.None, ring.Slot);

        Assert.AreEqual(ItemSlot.None, ItemService.PreferredSlot(state, hero, ItemCatalog.Find(ItemCatalog.HealerBag)));
        Assert.IsFalse(ItemService.TryEquip(state, bag.InstanceId, hero, out message), "Особому предмету у героя нет ячейки.");
        Assert.AreEqual("marta", bag.OwnerPersonId);
        Assert.AreEqual(ItemSlot.Special, bag.Slot);
    }

    [Test]
    public void FullPack_ReplacementWithoutRoom_KeepsBothItems()
    {
        GameState state = NewEquipmentGame();
        string hero = HeroId(state);
        ItemInstanceData axe = ItemService.GrantOnce(state, "test.axe", ItemCatalog.Axe, hero);
        Assert.IsTrue(ItemService.TryEquip(state, axe.InstanceId, hero, ItemSlot.Weapon2, out string message), message);
        for (int i = ItemService.HeroPackCount(state); i < ItemService.HeroPackSize; i++)
            ItemService.GrantOnce(state, "test.fill." + i, ItemCatalog.DriedFish, hero);
        Assert.AreEqual(ItemService.HeroPackSize, ItemService.HeroPackCount(state));

        // Меч и щит Гаррика надеты на нём: топору из второй руки некуда уйти.
        ItemInstanceData spear = Equipped(state, "garrick", ItemSlot.Weapon);
        Assert.IsFalse(ItemService.TryEquip(state, spear.InstanceId, hero, ItemSlot.Weapon2, out message));
        StringAssert.Contains("Сумка героя полна", message);
        Assert.AreEqual(ItemSlot.Weapon2, axe.Slot);
        Assert.AreEqual(hero, axe.OwnerPersonId);
        Assert.AreEqual("garrick", spear.OwnerPersonId);
        Assert.AreEqual(ItemSlot.Weapon, spear.Slot);

        Assert.IsFalse(ItemService.TryUnequip(state, axe.InstanceId, out message), "Снять в полную сумку нельзя.");
        Assert.AreEqual(ItemSlot.Weapon2, axe.Slot);

        // Вещь из сумки освобождает своё место — замена проходит и при полной сумке.
        ItemInstanceData fish = ItemService.OwnedBy(state, hero).First(i => i.ItemId == ItemCatalog.DriedFish);
        Assert.IsTrue(ItemService.Detach(state, fish));
        ItemInstanceData knife = ItemService.GrantOnce(state, "test.knife", ItemCatalog.Knife, hero);
        Assert.AreEqual(ItemService.HeroPackSize, ItemService.HeroPackCount(state));
        Assert.IsTrue(ItemService.TryEquip(state, knife.InstanceId, hero, ItemSlot.Weapon2, out message), message);
        Assert.AreEqual(ItemSlot.Weapon2, knife.Slot);
        Assert.AreEqual(ItemSlot.None, axe.Slot);
        Assert.AreEqual(ItemService.HeroPackSize, ItemService.HeroPackCount(state));
    }

    [Test]
    public void OldSave_HeroSpecialAndMisplacedItems_MigrateWithoutLoss()
    {
        GameState state = NewEquipmentGame();
        string hero = HeroId(state);
        // Старая партия: у героя надет особый предмет (прежний третий слот),
        // сумка полна, у бойца вещь в «чужой» ячейке.
        ItemInstanceData horn = ItemService.GrantOnce(state, "test.horn", ItemCatalog.AurochsHorn, hero);
        horn.Slot = ItemSlot.Special;
        ItemInstanceData helmet = ItemService.GrantOnce(state, "test.helmet", TestHelmet, "garrick");
        helmet.Slot = ItemSlot.Helmet;
        for (int i = ItemService.HeroPackCount(state); i < ItemService.HeroPackSize; i++)
            ItemService.GrantOnce(state, "test.fill." + i, ItemCatalog.DriedFish, hero);
        Dictionary<string, string> owners = state.Inventory.Items.ToDictionary(i => i.InstanceId, i => i.OwnerPersonId);
        Dictionary<string, int> uses = state.Inventory.Items.ToDictionary(i => i.InstanceId, i => i.UsesLeft);

        string json = JsonUtility.ToJson(CampaignSaveService.ExportCampaign(state));
        GameState restored = CampaignSaveService.RestoreCampaign(JsonUtility.FromJson<CampaignSaveData>(json));

        Assert.AreEqual(owners.Count, restored.Inventory.Items.Count, "Без потерь и дублей.");
        foreach (ItemInstanceData item in restored.Inventory.Items)
        {
            Assert.AreEqual(owners[item.InstanceId], item.OwnerPersonId, item.InstanceId);
            Assert.AreEqual(uses[item.InstanceId], item.UsesLeft, item.InstanceId);
        }
        Assert.AreEqual(ItemCatalog.Sword, ItemIdOf(Equipped(restored, hero, ItemSlot.Weapon)), "Weapon → «Оружие 1».");
        Assert.AreEqual(ItemCatalog.PaddedCoat, ItemIdOf(Equipped(restored, hero, ItemSlot.Protection)), "Защита → «Торс».");
        Assert.AreEqual(ItemSlot.None, ItemService.Find(restored, horn.InstanceId).Slot, "Особая вещь героя — в сумке.");
        Assert.AreEqual(ItemService.HeroPackSize + 1, ItemService.HeroPackCount(restored), "Миграция может временно превысить лимит.");
        Assert.AreEqual(ItemSlot.None, ItemService.Find(restored, helmet.InstanceId).Slot, "Шлема у бойца нет — вещь при нём.");
        Assert.AreEqual(ItemCatalog.SwordAndShield, ItemIdOf(Equipped(restored, "garrick", ItemSlot.Weapon)));

        // Повторная загрузка ничего не двигает; обычное добавление в сумку — по лимиту.
        string again = JsonUtility.ToJson(CampaignSaveService.ExportCampaign(restored));
        GameState second = CampaignSaveService.RestoreCampaign(JsonUtility.FromJson<CampaignSaveData>(again));
        CollectionAssert.AreEquivalent(
            restored.Inventory.Items.Select(i => i.InstanceId + ":" + i.OwnerPersonId + ":" + i.Slot).ToList(),
            second.Inventory.Items.Select(i => i.InstanceId + ":" + i.OwnerPersonId + ":" + i.Slot).ToList());
        ItemInstanceData garrickArmor = Equipped(second, "garrick", ItemSlot.Protection);
        Assert.IsFalse(ItemService.TryTakeToPack(second, garrickArmor.InstanceId, out string message));
        StringAssert.Contains("Сумка героя полна", message);
    }

    [Test]
    public void SaveLoad_KeepsNineSlotLayout()
    {
        GameState state = NewEquipmentGame();
        string hero = HeroId(state);
        ItemInstanceData axe = ItemService.GrantOnce(state, "test.axe", ItemCatalog.Axe, hero);
        ItemInstanceData ring = ItemService.GrantOnce(state, "test.ring", TestRing, hero);
        ItemInstanceData helmet = ItemService.GrantOnce(state, "test.helmet", TestHelmet, hero);
        Assert.IsTrue(ItemService.TryEquip(state, axe.InstanceId, hero, ItemSlot.Weapon2, out string message), message);
        Assert.IsTrue(ItemService.TryEquip(state, ring.InstanceId, hero, ItemSlot.Ring2, out message), message);
        Assert.IsTrue(ItemService.TryEquip(state, helmet.InstanceId, hero, out message), message);

        string json = JsonUtility.ToJson(CampaignSaveService.ExportCampaign(state));
        GameState restored = CampaignSaveService.RestoreCampaign(JsonUtility.FromJson<CampaignSaveData>(json));

        Assert.AreEqual(axe.InstanceId, Equipped(restored, hero, ItemSlot.Weapon2)?.InstanceId);
        Assert.AreEqual(ring.InstanceId, Equipped(restored, hero, ItemSlot.Ring2)?.InstanceId);
        Assert.IsNull(Equipped(restored, hero, ItemSlot.Ring1));
        Assert.AreEqual(helmet.InstanceId, Equipped(restored, hero, ItemSlot.Helmet)?.InstanceId);
        Assert.AreEqual(ItemCatalog.Sword, ItemIdOf(Equipped(restored, hero, ItemSlot.Weapon)));
        Assert.AreEqual(1, restored.Inventory.Items.Count(i => i.ItemId == ItemCatalog.Sword && i.OwnerPersonId == hero),
            "Стартовый комплект не выдан повторно.");
    }

    [Test]
    public void Return_KeepsSuppliesWithParty_NoReturnNotice()
    {
        GameState state = NewGame();
        Depart(state, new[] { "garrick" });
        state.ArmySupply = 17;
        state.ArmyGold = 5;

        state.CompleteExpeditionReturn();

        Assert.AreEqual(17, state.ArmySupply, "Припасы остаются у отряда.");
        Assert.AreEqual(5, state.ArmyGold);
        Assert.IsFalse(state.HasActiveExpedition);
    }
}
