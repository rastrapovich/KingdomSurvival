using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingdomSurvival.MapLabBridge;
using NUnit.Framework;
using UnityEngine;

namespace KingdomSurvival.BattleSandbox.Tests
{
    // 01.12.2026: подземные арены (пещера, нора, шахта, погреб) — форма поля,
    // темнота, рисунок толщи и стен. Кадры — Logs/MapLabArena/underground_*.png.
    public sealed class UndergroundArenaTests
    {
        private static HashSet<HexCoord> Open(HashSet<HexCoord> blocked) =>
            new HashSet<HexCoord>(SandboxArenaShape.Cells().Where(cell => !blocked.Contains(cell)));

        private static bool Connected(HashSet<HexCoord> open)
        {
            if (open.Count == 0) return false;
            HashSet<HexCoord> seen = new HashSet<HexCoord> { open.First() };
            Queue<HexCoord> frontier = new Queue<HexCoord>(seen);
            while (frontier.Count > 0)
                foreach (HexCoord next in frontier.Dequeue().Neighbors())
                    if (open.Contains(next) && seen.Add(next))
                        frontier.Enqueue(next);
            return seen.Count == open.Count;
        }

        [Test]
        public void Forms_CarveOneConnectedField_ThatFitsTheBattle_AndRepeatBySeed()
        {
            foreach (SandboxArenaForm form in SandboxArenaForms.Concrete)
                for (int seed = 1; seed <= 40; seed++)
                    foreach (int units in new[] { 2, 6, 10, 14 })
                    {
                        HashSet<HexCoord> blocked = SandboxArenaForms.Carve(form, seed, units);
                        HashSet<HexCoord> open = Open(blocked);
                        Assert.IsTrue(Connected(open), form + " seed " + seed + ": поле связно");
                        Assert.GreaterOrEqual(open.Count, units + SandboxArenaForms.SpareCells, form + " seed " + seed + ": бой помещается");
                        CollectionAssert.AreEquivalent(blocked, SandboxArenaForms.Carve(form, seed, units), "тот же seed — то же поле");
                    }
        }

        [Test]
        public void NarrowForms_AreSmallerThanTheHall()
        {
            double Average(SandboxArenaForm form) => Enumerable.Range(1, 40).Average(seed => Open(SandboxArenaForms.Carve(form, seed, 4)).Count);
            double hall = Average(SandboxArenaForm.Hall);
            Assert.Greater(hall, 40, "Зал — почти полное поле");
            Assert.Less(Average(SandboxArenaForm.Passage), hall * 0.75, "Узкий ход заметно меньше зала");
            Assert.Less(Average(SandboxArenaForm.Throat), hall * 0.8, "Горловина меньше зала");
            Assert.Less(Average(SandboxArenaForm.Niche), hall * 0.7, "Ниша меньше зала");
        }

        [Test]
        public void UndergroundBattles_AreValid_AndDark()
        {
            foreach (SandboxArenaTheme theme in SandboxArenaThemes.Underground)
                foreach (SandboxArenaForm form in SandboxArenaForms.Concrete)
                    for (int seed = 1; seed <= 15; seed++)
                    {
                        SandboxBattle battle = SandboxRoster.CreateBattle(SandboxRoster.PlayerRoster.Take(4).ToList(), SandboxRoster.EnemyRoster, seed,
                            theme: theme, form: form);
                        string label = theme + "/" + form + " seed " + seed;
                        Assert.IsTrue(battle.IsUndergroundDark, label + ": темнота");
                        Assert.AreEqual(form, battle.ArenaReport.Form, label);
                        CollectionAssert.IsEmpty(battle.ArenaReport.Issues, label + ": " + battle.ArenaReport.Summary());
                        foreach (SandboxUnitState unit in battle.Units)
                            Assert.IsTrue(battle.IsInside(unit.Position), label + ": " + unit.Id + " на клетке поля");
                        Assert.IsTrue(SandboxArenaShape.Cells().Any(battle.IsDisabledCell) || form == SandboxArenaForm.Hall, label + ": форма вырезана");
                    }
        }

        [Test]
        public void RoadThemes_StayOpen_AndLit()
        {
            SandboxBattle battle = SandboxRoster.CreateBattle(SandboxRoster.PlayerRoster.Take(4).ToList(), SandboxRoster.EnemyRoster, 7,
                theme: SandboxArenaTheme.DryGlade, form: SandboxArenaForm.Passage);
            Assert.IsFalse(battle.IsUndergroundDark);
            Assert.AreEqual(SandboxArenaForm.Open, battle.ArenaReport.Form, "Форма у наземной темы не действует");
            Assert.IsFalse(SandboxArenaShape.Cells().Any(battle.IsDisabledCell));
        }

        [Test]
        public void PlaceArenaIds_MatchTheGenerator()
        {
            foreach (string id in PlaceArena.UndergroundThemes)
            {
                Assert.IsTrue(SandboxArenaThemes.TryParse(id, out SandboxArenaTheme theme), id);
                Assert.IsTrue(SandboxArenaThemes.IsUnderground(theme), id);
            }
            Assert.IsTrue(SandboxArenaThemes.TryParse(PlaceArena.RuinedHillfort, out _));
            foreach ((string id, string _) in PlaceArena.FormChoices)
                if (!string.IsNullOrEmpty(id))
                    Assert.IsTrue(SandboxArenaForms.TryParse(id, out _), id);
        }

        // Кадр подземной арены: толща, стены и темнота собираются; снимки — для глаз.
        [Test]
        public void UndergroundArena_Renders_WithRockWallsAndDarkness()
        {
            if (!MapLabArena.Available)
                Assert.Ignore("Нет MapLabGameAssets с профилем — арена MapLab выключена.");
            (SandboxArenaTheme Theme, SandboxArenaForm Form, int Seed)[] shots =
            {
                (SandboxArenaTheme.Cave, SandboxArenaForm.Hall, 3),
                (SandboxArenaTheme.Cave, SandboxArenaForm.Passage, 5),
                (SandboxArenaTheme.Cave, SandboxArenaForm.Throat, 8),
                (SandboxArenaTheme.Cave, SandboxArenaForm.Niche, 4),
                (SandboxArenaTheme.Lair, SandboxArenaForm.Niche, 4),
                (SandboxArenaTheme.Mine, SandboxArenaForm.Hall, 6),
                (SandboxArenaTheme.RuinCellar, SandboxArenaForm.Throat, 2),
            };
            string directory = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "MapLabArena");
            Directory.CreateDirectory(directory);
            foreach ((SandboxArenaTheme theme, SandboxArenaForm form, int seed) in shots)
            {
                SandboxBattle battle = SandboxRoster.CreateBattle(SandboxRoster.PlayerRoster.Take(4).ToList(), SandboxRoster.EnemyRoster.Take(3), seed,
                    theme: theme, form: form);
                MapLabArenaSpec spec = MapLabArenaDriver.BuildSpec(null, battle);
                Assert.AreEqual(SandboxArenaThemes.Id(theme), spec.Underground);
                MapLabArena arena = MapLabArena.Build(spec);
                try
                {
                    Assert.That(arena.Ready, Is.True, arena.Error);
                    Assert.IsTrue(arena.IsUnderground);
                    Assert.Greater(arena.UndergroundWallQuads, 20, theme + "/" + form + ": стены построены");
                    Assert.Greater(arena.ArenaLightCount, 0, "есть свет");
                    RenderTexture rt = arena.Render(1600, 900);
                    Assert.That(rt, Is.Not.Null);
                    RenderTexture previous = RenderTexture.active;
                    RenderTexture.active = rt;
                    Texture2D image = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                    image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    RenderTexture.active = previous;
                    File.WriteAllBytes(Path.Combine(directory, "underground_" + SandboxArenaThemes.Id(theme) + "_" + SandboxArenaForms.Id(form) + ".png"), image.EncodeToPNG());
                    // Слой объектов (толща и стены поверх сетки) — тоже для глаз.
                    if (arena.OverlayTexture != null)
                    {
                        RenderTexture.active = arena.OverlayTexture;
                        image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                        RenderTexture.active = previous;
                        File.WriteAllBytes(Path.Combine(directory, "underground_" + SandboxArenaThemes.Id(theme) + "_" + SandboxArenaForms.Id(form) + "_objects.png"), image.EncodeToPNG());
                    }
                    Object.DestroyImmediate(image);
                }
                finally
                {
                    arena.Dispose();
                }
            }
        }
    }
}
