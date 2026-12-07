using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace KingdomSurvival.AnimationDatabase.Tests
{
    // 07.12.2026: стойки Командира в Базе анимаций — таблица, пустые наборы,
    // запасной набор, действие «Заклинание».
    public sealed class HeroStanceAnimationTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object item in created)
            {
                if (item != null)
                    Object.DestroyImmediate(item);
            }
            created.Clear();
        }

        private CreatureAnimationDatabaseAsset NewDatabase()
        {
            CreatureAnimationDatabaseAsset database = ScriptableObject.CreateInstance<CreatureAnimationDatabaseAsset>();
            created.Add(database);
            database.MigrateIfNeeded();
            return database;
        }

        private void AddFrames(CreatureAnimationSetData set, CreatureAnimationAction action)
        {
            Texture2D texture = new Texture2D(8, 8);
            created.Add(texture);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), new Vector2(0.5f, 0f));
            created.Add(sprite);
            foreach (CreatureAnimationDirection direction in CreatureAnimationLabels.Directions)
                set.GetOrAddClip(action).GetOrAddDirection(direction).SetFrames(new[] { sprite }, new[] { 1 });
        }

        [Test]
        public void CastAction_AppendedLast_WithTitleAndFallback()
        {
            Assert.AreEqual(10, (int)CreatureAnimationAction.Cast, "Новое действие — в конец перечня.");
            Assert.AreEqual(CreatureAnimationLabels.ActionCount, CreatureAnimationLabels.Actions.Length);
            Assert.AreEqual("Заклинание", CreatureAnimationLabels.ActionTitle(CreatureAnimationAction.Cast));
            CollectionAssert.AreEqual(
                new[] { CreatureAnimationAction.Cast, CreatureAnimationAction.Attack, CreatureAnimationAction.Shoot },
                CreatureAnimationResolver.GetFallbackChain(CreatureAnimationAction.Cast).ToArray());
            Assert.AreEqual(CreatureAnimationPlayback.Once, CreatureAnimationLabels.DefaultPlayback(CreatureAnimationAction.Cast));
        }

        [Test]
        public void LongExportNames_SuggestAction_ByKeyword()
        {
            var expected = new Dictionary<string, CreatureAnimationAction>
            {
                { "Standing Idle (1)", CreatureAnimationAction.Idle },
                { "Standing Melee Run Jump Attack", CreatureAnimationAction.Attack },
                { "Sword And Shield Casting", CreatureAnimationAction.Cast },
                { "Sword And Shield Death", CreatureAnimationAction.Death },
                { "Sword And Shield Impact", CreatureAnimationAction.Hit }
            };
            foreach (KeyValuePair<string, CreatureAnimationAction> pair in expected)
            {
                Assert.AreEqual(Editor.CreatureAnimationActionMatch.Suggested,
                    Editor.CreatureAnimationImportParser.MatchAction(pair.Key, out CreatureAnimationAction action, out _), pair.Key);
                Assert.AreEqual(pair.Value, action, pair.Key);
            }
            Assert.AreEqual(Editor.CreatureAnimationActionMatch.Exact,
                Editor.CreatureAnimationImportParser.MatchAction("Ходьба", out CreatureAnimationAction walk, out _));
            Assert.AreEqual(CreatureAnimationAction.Walk, walk);
        }

        [Test]
        public void EnsureHeroStances_CreatesSixEmptySets_Idempotent()
        {
            CreatureAnimationDatabaseAsset database = NewDatabase();
            Assert.IsTrue(database.EnsureHeroStances());
            Assert.AreEqual(6, database.HeroStances.Count);
            foreach (CreatureAnimationHeroStance stance in database.HeroStances)
            {
                CreatureAnimationSetData set = database.FindSet(stance.SetId);
                Assert.IsNotNull(set, stance.StanceId);
                Assert.AreEqual(CreatureAnimationSetStatus.Empty, set.Status);
            }
            Assert.IsFalse(database.EnsureHeroStances(), "Повтор ничего не меняет.");
            Assert.AreEqual(6, database.Sets.Count);
        }

        [Test]
        public void ResolveHeroStanceSet_UsesStanceSet_ThenFallback_ThenNothing()
        {
            CreatureAnimationDatabaseAsset database = NewDatabase();
            database.EnsureHeroStances();
            CreatureAnimationSetData militia = database.AddSet("militia", "Ополченец");
            CreatureAnimationSetData archer = database.AddSet("archer", "Лучник");
            AddFrames(militia, CreatureAnimationAction.Idle);
            AddFrames(archer, CreatureAnimationAction.Idle);

            Assert.AreSame(militia, database.ResolveHeroStanceSet("axe_shield"), "Пустая стойка — ополченец.");
            Assert.AreSame(archer, database.ResolveHeroStanceSet("bow"), "Пустой лук — лучник.");

            CreatureAnimationSetData axeShield = database.FindSet("hero_axe_shield");
            AddFrames(axeShield, CreatureAnimationAction.Idle);
            Assert.AreSame(axeShield, database.ResolveHeroStanceSet("axe_shield"));

            Assert.IsNull(database.ResolveHeroStanceSet(string.Empty), "Без стойки — фигура типа.");
            Assert.IsNull(database.ResolveHeroStanceSet("spear"));
        }

        [Test]
        public void SwordStance_IsHeroFallback_ForStanceAndMissingAction()
        {
            CreatureAnimationDatabaseAsset database = NewDatabase();
            database.EnsureHeroStances();
            CreatureAnimationSetData archer = database.AddSet("archer", "Лучник");
            AddFrames(archer, CreatureAnimationAction.Idle);
            CreatureAnimationSetData sword = database.FindSet("hero_sword");
            AddFrames(sword, CreatureAnimationAction.Idle);
            AddFrames(sword, CreatureAnimationAction.Cast);
            CreatureAnimationSetData axeShield = database.FindSet("hero_axe_shield");
            AddFrames(axeShield, CreatureAnimationAction.Idle);

            Assert.AreSame(sword, database.ResolveHeroStanceSet(string.Empty), "Без оружия — стойка с мечом.");
            Assert.AreSame(sword, database.ResolveHeroStanceSet("bow"), "Пустая стойка — меч, а не лучник.");
            Assert.AreSame(axeShield, database.ResolveHeroStanceSet("axe_shield"));

            CreatureAnimationClip cast = CreatureAnimationResolver.Resolve(axeShield, CreatureAnimationAction.Cast, CreatureAnimationDirection.Front);
            Assert.IsNotNull(cast, "Недостающее действие — из стойки с мечом.");
            Assert.AreEqual(CreatureAnimationAction.Cast, cast.Action);
            Assert.IsNull(sword.FallbackSet, "У меча запасного нет.");
        }

        [Test]
        public void ResolveHeroStanceSet_WorksWithoutTable()
        {
            CreatureAnimationDatabaseAsset database = NewDatabase();
            CreatureAnimationSetData militia = database.AddSet("militia", "Ополченец");
            AddFrames(militia, CreatureAnimationAction.Idle);
            Assert.AreSame(militia, database.ResolveHeroStanceSet("sword"), "Без таблицы — стойки по умолчанию.");
        }
    }
}
