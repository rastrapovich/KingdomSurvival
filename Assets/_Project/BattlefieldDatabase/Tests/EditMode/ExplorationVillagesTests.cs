using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using NUnit.Framework;
using UnityEngine;

// 06.12.2026: деревни «Исследования места» — выбор записи для поселения
// и перенос рисунков профилей.
public sealed class ExplorationVillagesTests
{
    private static ExplorationDatabaseAsset Database(params ExplorationVillageEntry[] villages)
    {
        ExplorationDatabaseAsset database = ScriptableObject.CreateInstance<ExplorationDatabaseAsset>();
        database.villages = new List<ExplorationVillageEntry>(villages);
        return database;
    }

    [Test]
    public void LocationBeatsProfileAndProfileBeatsTemplate()
    {
        ExplorationVillageEntry template = new ExplorationVillageEntry { Id = "t", Template = true };
        ExplorationVillageEntry byProfile = new ExplorationVillageEntry { Id = "p", SettlementProfileIds = { "profile.a" } };
        ExplorationVillageEntry byLocation = new ExplorationVillageEntry { Id = "l", WorldLocationIds = { "loc.1" } };
        ExplorationDatabaseAsset database = Database(template, byProfile, byLocation);

        Assert.AreSame(byLocation, ExplorationVillages.For(database, "loc.1", "profile.a", true));
        Assert.AreSame(byProfile, ExplorationVillages.For(database, "loc.2", "profile.a", true));
        Assert.AreSame(template, ExplorationVillages.For(database, "loc.2", "profile.b", true), "Безымянная деревня — шаблон.");
        Assert.IsNull(ExplorationVillages.For(database, "loc.2", "profile.b", false), "Не деревня — шаблон не берётся.");
        Object.DestroyImmediate(database);
    }

    [Test]
    public void TemplateIsNotTakenAsProfileVillage()
    {
        ExplorationVillageEntry template = new ExplorationVillageEntry { Id = "t", Template = true, SettlementProfileIds = { "profile.a" } };
        ExplorationDatabaseAsset database = Database(template);
        Assert.AreSame(template, ExplorationVillages.For(database, null, "profile.a", true));
        Assert.IsNull(ExplorationVillages.For(database, null, "profile.a", false));
        Object.DestroyImmediate(database);
    }

    [Test]
    public void ShippedDatabaseHasMigratedVillagesForProfilesWithArt()
    {
        ExplorationDatabaseAsset database = ExplorationDatabaseAsset.Load();
        Assert.IsNotNull(database);
        Assert.IsNotNull(database.villages);
        Assert.Greater(database.villages.Count, 0, "Рисунки поселений перенесены в деревни.");
        foreach (ExplorationVillageEntry village in database.villages)
        {
            Assert.IsFalse(string.IsNullOrEmpty(village.Id), "У деревни есть ID.");
            foreach (ExplorationVillagePoint point in village.Points)
                Assert.IsTrue(point.Position.x >= 0f && point.Position.x <= 1f && point.Position.y >= 0f && point.Position.y <= 1f,
                    village.Id + ": точка " + point.Id + " в пределах рисунка.");
        }
    }
}
