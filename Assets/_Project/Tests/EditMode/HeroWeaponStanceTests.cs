using NUnit.Framework;

// 07.12.2026: стойки Командира — вид оружия вещи («Авто» и заданный),
// стойка по «Оружию 1» и щиту, стойка героя в запросе боя.
public sealed class HeroWeaponStanceTests
{
    [SetUp]
    public void SetUp()
    {
        ItemCatalog.ResetToDefaults();
    }

    [TearDown]
    public void TearDown()
    {
        ItemCatalog.ResetToDefaults();
    }

    private static ItemDefinition Weapon(string name, bool twoHanded = false, WeaponStyle style = WeaponStyle.Auto)
    {
        return new ItemDefinition { Id = "test." + name, Name = name, Kind = ItemKind.Weapon, TwoHanded = twoHanded, WeaponStyle = style };
    }

    [Test]
    public void AutoStyle_FromNameAndTwoHanded()
    {
        Assert.AreEqual(WeaponStyle.Sword, HeroWeaponStances.EffectiveStyle(ItemCatalog.Find(ItemCatalog.Sword)));
        Assert.AreEqual(WeaponStyle.Sword, HeroWeaponStances.EffectiveStyle(ItemCatalog.Find(ItemCatalog.SwordAndShield)));
        Assert.AreEqual(WeaponStyle.Axe, HeroWeaponStances.EffectiveStyle(ItemCatalog.Find(ItemCatalog.Axe)));
        Assert.AreEqual(WeaponStyle.Bow, HeroWeaponStances.EffectiveStyle(ItemCatalog.Find(ItemCatalog.Bow)));
        Assert.AreEqual(WeaponStyle.Greatsword, HeroWeaponStances.EffectiveStyle(ItemCatalog.Find(ItemCatalog.Greatsword)));
        Assert.AreEqual(WeaponStyle.None, HeroWeaponStances.EffectiveStyle(ItemCatalog.Find(ItemCatalog.Spear)));
        Assert.AreEqual(WeaponStyle.None, HeroWeaponStances.EffectiveStyle(ItemCatalog.Find(ItemCatalog.Knife)));

        Assert.AreEqual(WeaponStyle.Greatsword, HeroWeaponStances.EffectiveStyle(Weapon("Меч с длинной рукоятью", twoHanded: true)));
        Assert.AreEqual(WeaponStyle.Sword, HeroWeaponStances.EffectiveStyle(Weapon("Пограничная сабля")));
        Assert.AreEqual(WeaponStyle.None, HeroWeaponStances.EffectiveStyle(Weapon("Тяжёлая секира", twoHanded: true)));
        Assert.AreEqual(WeaponStyle.Bow, HeroWeaponStances.EffectiveStyle(Weapon("Лучок из разбойничьей заимки", twoHanded: true)));
        Assert.AreEqual(WeaponStyle.None, HeroWeaponStances.EffectiveStyle(Weapon("Городской арбалет", twoHanded: true)));
    }

    [Test]
    public void ExplicitStyle_WinsOverName()
    {
        Assert.AreEqual(WeaponStyle.Axe, HeroWeaponStances.EffectiveStyle(Weapon("Меч", style: WeaponStyle.Axe)));
        Assert.AreEqual(WeaponStyle.None, HeroWeaponStances.EffectiveStyle(Weapon("Меч", style: WeaponStyle.None)));
        Assert.AreEqual(WeaponStyle.None, HeroWeaponStances.EffectiveStyle(new ItemDefinition { Name = "Меч", Kind = ItemKind.Protection }),
            "Не оружие стойки не даёт.");
    }

    [Test]
    public void Stance_FromWeaponAndShield()
    {
        ItemDefinition sword = Weapon("Меч");
        ItemDefinition axe = Weapon("Топор");
        Assert.AreEqual(HeroWeaponStances.Sword, HeroWeaponStances.FromWeapon(sword, false));
        Assert.AreEqual(HeroWeaponStances.SwordShield, HeroWeaponStances.FromWeapon(sword, true));
        Assert.AreEqual(HeroWeaponStances.Axe, HeroWeaponStances.FromWeapon(axe, false));
        Assert.AreEqual(HeroWeaponStances.AxeShield, HeroWeaponStances.FromWeapon(axe, true));
        Assert.AreEqual(HeroWeaponStances.Greatsword, HeroWeaponStances.FromWeapon(Weapon("Двуручный меч", true), true));
        Assert.AreEqual(HeroWeaponStances.Bow, HeroWeaponStances.FromWeapon(Weapon("Лук", true), false));
        Assert.AreEqual(string.Empty, HeroWeaponStances.FromWeapon(null, true), "Без оружия — фигура типа.");
        Assert.AreEqual(string.Empty, HeroWeaponStances.FromWeapon(Weapon("Копьё", true), false));
    }

    [Test]
    public void HeroStance_FollowsEquippedWeapon_AndReachesBattleRequest()
    {
        GameState state = new CampaignSetup { WorldSeed = 20261207 }.CreateCampaign();
        TestPeople.AdmitAll(state);
        string hero = state.GetSelectedCommander().Id;

        Equip(state, hero, ItemCatalog.SwordAndShield);
        Assert.AreEqual(HeroWeaponStances.SwordShield, HeroWeaponStances.Resolve(state, hero));

        Equip(state, hero, ItemCatalog.Greatsword);
        Assert.AreEqual(HeroWeaponStances.Greatsword, HeroWeaponStances.Resolve(state, hero));

        Equip(state, hero, ItemCatalog.Axe);
        string expected = CombatStatsAssembler.HasShieldInHand(state, hero) ? HeroWeaponStances.AxeShield : HeroWeaponStances.Axe;
        Assert.AreEqual(expected, HeroWeaponStances.Resolve(state, hero));

        state.ArmySupply = 50;
        LocationData target = System.Linq.Enumerable.First(state.Locations, location => !location.IsWaypoint);
        Assert.IsTrue(state.TryStartExpedition(target.Id, new System.Collections.Generic.List<string>(), out string startMessage), startMessage);
        state.ActiveExpedition.RouteIndex = 1;
        CampaignBattleRequest request = CampaignBattleBridge.CreateRequest(state, "test.stance");
        CampaignBattleParticipant participant = request.Participants.Find(candidate => candidate.IsHero);
        Assert.IsNotNull(participant);
        Assert.AreEqual(expected, participant.AnimationStance);
    }

    private static void Equip(GameState state, string personId, string itemId)
    {
        ItemInstanceData item = ItemService.CreateInstance(state, itemId, personId);
        Assert.IsTrue(ItemService.TryEquip(state, item.InstanceId, personId, ItemSlot.Weapon, out string message), message);
    }
}
