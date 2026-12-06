using KingdomSurvival.BattleSandbox;
using KingdomSurvival.MapLabBridge;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.LocationRendering.Editor
{
    // 06.12.2026: стартовые профили пяти тем, которые выпадают с карты мира
    // (RoadArenaTheme): сухая поляна, опушка, болото, брод, каменистый склон.
    // Каждый — копия общих настроек «Генератора арен» с поправками облика и
    // тактики, чтобы темы различались не только раскладкой клеток. Это рабочие
    // значения для дальнейшей правки автором в окне; уже заведённые профили не
    // перезаписываются.
    public static class ArenaThemeStarterProfiles
    {
        [MenuItem("Kingdom Survival/Генератор арен: стартовые профили тем карты")]
        public static void ApplyFromMenu()
        {
            ArenaGeneratorAsset asset = AssetDatabase.LoadAssetAtPath<ArenaGeneratorAsset>(ArenaGeneratorAsset.AssetPath);
            if (asset == null)
            {
                Debug.LogError("Генератор арен: ассет не найден — " + ArenaGeneratorAsset.AssetPath);
                return;
            }
            Undo.RecordObject(asset, "Генератор арен: стартовые профили тем");
            int added = Apply(asset);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            ArenaGeneratorAsset.Touch();
            Debug.Log("Генератор арен: заведено профилей тем — " + added + ".");
        }

        // Для пакетного запуска (-executeMethod).
        public static void ApplyBatch() => ApplyFromMenu();

        public static int Apply(ArenaGeneratorAsset asset)
        {
            asset.Repair();
            int added = 0;
            added += Add(asset, SandboxArenaTheme.DryGlade, DryGlade);
            added += Add(asset, SandboxArenaTheme.ForestEdge, ForestEdge);
            added += Add(asset, SandboxArenaTheme.BogGlade, BogGlade);
            added += Add(asset, SandboxArenaTheme.Ford, Ford);
            added += Add(asset, SandboxArenaTheme.RockySlope, RockySlope);
            return added;
        }

        private static int Add(ArenaGeneratorAsset asset, SandboxArenaTheme theme,
            System.Action<SandboxArenaGenerationSettings, MapLabArenaLook> tune)
        {
            string id = SandboxArenaThemes.Id(theme);
            if (asset.ProfileIndex(id) >= 0)
                return 0;
            ArenaThemeProfile profile = new ArenaThemeProfile
            {
                ThemeId = id,
                Tactics = asset.Tactics.Clone(),
                Look = asset.Look.Clone()
            };
            tune(profile.Tactics, profile.Look);
            asset.ThemeProfiles.Add(profile);
            return 1;
        }

        // Сухая поляна: открыто, низкая трава, деревья редкими купами.
        private static void DryGlade(SandboxArenaGenerationSettings t, MapLabArenaLook l)
        {
            t.ForestAmount = 0.5f;
            t.VegetationAmount = 0.8f;
            l.EdgeTrees = false;
            l.TreeGroupsMin *= 0.5f;
            l.TreeGroupsMax *= 0.5f;
            l.GrassPatchesMin *= 1.3f;
            l.GrassPatchesMax *= 1.3f;
            l.TallGrassShare = 0.08f;
            l.StumpChance = 0.35f;
            l.ReedDensity = 0f;
        }

        // Опушка: деревья по краям и густыми купами, пни, бурьян.
        private static void ForestEdge(SandboxArenaGenerationSettings t, MapLabArenaLook l)
        {
            t.ForestAmount = 1.6f;
            t.ForestGroves = Mathf.Max(t.ForestGroves, 3);
            t.VegetationAmount = 1.3f;
            l.EdgeTrees = true;
            l.TreeGroupsMin *= 1.5f;
            l.TreeGroupsMax *= 1.5f;
            l.TreesPerGroupMin += 1;
            l.TreesPerGroupMax += 2;
            l.StumpChance = 0.8f;
            l.WeedChance = 0.8f;
            l.GrassPatchesMin *= 0.8f;
            l.GrassPatchesMax *= 0.8f;
            l.TallGrassShare = 0.25f;
            l.ReedDensity = 0f;
        }

        // Болото: редкие молодые деревья, высокая трава и тростник, мало камня.
        private static void BogGlade(SandboxArenaGenerationSettings t, MapLabArenaLook l)
        {
            t.GroundAmount = 1.4f;
            t.ForestAmount = 0.5f;
            l.EdgeTrees = true;
            l.TreeGroupsMin *= 0.5f;
            l.TreeGroupsMax *= 0.5f;
            l.TreesPerGroupMin = Mathf.Min(l.TreesPerGroupMin, 2);
            l.TreesPerGroupMax = Mathf.Min(l.TreesPerGroupMax, 4);
            l.TreeYoungAtEdge = 0.8f;
            l.GrassPatchesMin *= 1.5f;
            l.GrassPatchesMax *= 1.5f;
            l.TallGrassShare = 0.45f;
            l.GrassCarpet = Mathf.Max(l.GrassCarpet, 0.5f);
            l.ReedDensity = 1f;
            l.StumpChance = 0.8f;
            l.SmallRocksMin *= 0.3f;
            l.SmallRocksMax *= 0.3f;
        }

        // Брод: река с переходами, тростник у воды, галька.
        private static void Ford(SandboxArenaGenerationSettings t, MapLabArenaLook l)
        {
            t.FordCount = Mathf.Max(t.FordCount, 2);
            l.TreeGroupsMin *= 0.7f;
            l.TreeGroupsMax *= 0.7f;
            l.GrassPatchesMin *= 1.2f;
            l.GrassPatchesMax *= 1.2f;
            l.ReedDensity = 0.6f;
            l.SmallRocksMin *= 1.5f;
            l.SmallRocksMax *= 1.5f;
        }

        // Каменистый склон: камни и валуны, мало деревьев и травы, выше холмы.
        private static void RockySlope(SandboxArenaGenerationSettings t, MapLabArenaLook l)
        {
            t.HillAmount = 1.6f;
            t.ObstacleAmount = 1.4f;
            t.ForestAmount = 0.3f;
            l.EdgeTrees = false;
            l.TreeGroupsMin *= 0.4f;
            l.TreeGroupsMax *= 0.4f;
            l.TreesPerGroupMax = Mathf.Min(l.TreesPerGroupMax, 4);
            l.SmallRocksMin *= 2.5f;
            l.SmallRocksMax *= 2.5f;
            l.RubbleStonesMin += 2;
            l.RubbleStonesMax += 2;
            l.BlockBoulderShare = 0.85f;
            l.GrassPatchesMin *= 0.6f;
            l.GrassPatchesMax *= 0.6f;
            l.TallGrassShare = 0.05f;
            l.WeedChance = 0.4f;
            l.HillLiftHexes = Mathf.Max(l.HillLiftHexes, 0.7f);
            l.ReedDensity = 0f;
        }
    }
}
