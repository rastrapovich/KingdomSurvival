using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingdomSurvival.ArtAssets;
using KingdomSurvival.ArtAssets.Editor;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.MapLabBridge.Editor
{
    // Пакет «KingdomSurvival_Location_Battle_Arenas_47PNG» (01.12.2026, бриф
    // LOCATION_BATTLE_ARENAS_ART_BRIEF_RU): папка с classic/.
    //   • объекты клеток и пятна пола → записи Базы ассетов «Только арена» со
    //     слотом arena-object:<набор>.<вид> (как BattleTerrainArtImport);
    //   • толща, стены, срезы, вставки → копии в Art/ArenaUnderground и
    //     подземный набор ArenaUndergroundKit (Resources/ArenaUnderground).
    // Повторный запуск обновляет те же записи и набор.
    //   -executeMethod KingdomSurvival.MapLabBridge.Editor.ArenaUndergroundArtImport.ImportBatch -undergroundArtFolder <папка>
    public static class ArenaUndergroundArtImport
    {
        public const string TextureFolder = "Assets/_Project/Art/ArenaUnderground";
        public const string KitPath = "Assets/_Project/MapLabBridge/Resources/ArenaUnderground/ArenaUndergroundKit.asset";
        private const float PivotY = 0.119140625f;

        // Объекты клеток: файл → слот, категория.
        private static readonly (string File, string Kind, ArtAssetCategory Category)[] Objects =
        {
            ("Cave_Column_A", "cave.trunk", ArtAssetCategory.Rocks),
            ("Cave_Column_B", "cave.trunk", ArtAssetCategory.Rocks),
            ("Cave_Stalagmites_A", "cave.stone_wall", ArtAssetCategory.Rocks),
            ("Cave_Stalagmites_B", "cave.stone_wall", ArtAssetCategory.Rocks),
            ("Cave_Collapse_A", "cave.deadfall", ArtAssetCategory.Rocks),
            ("Cave_Collapse_B", "cave.deadfall", ArtAssetCategory.Rocks),
            ("Cave_FloorScree_A", "cave.rubble", ArtAssetCategory.Rocks),
            ("Cave_FloorScree_B", "cave.rubble", ArtAssetCategory.Rocks),
            ("Cave_Pit_A", "cave.pit", ArtAssetCategory.Rocks),
            ("Gen_TorchCrevice_A", "gen.torch", ArtAssetCategory.Items),
            ("Mine_Prop_A", "mine.trunk", ArtAssetCategory.Items),
            ("Mine_Prop_B", "mine.trunk", ArtAssetCategory.Items),
            ("Mine_OreHeap_A", "mine.stone_wall", ArtAssetCategory.Rocks),
            ("Mine_OreHeap_B", "mine.stone_wall", ArtAssetCategory.Rocks),
            ("Mine_CollapsedTimber_A", "mine.deadfall", ArtAssetCategory.Items),
            ("Mine_Windlass_A", "mine.pit", ArtAssetCategory.Items),
            ("Mine_Props_A", "mine.prop", ArtAssetCategory.Items),
            ("Mine_Props_B", "mine.prop", ArtAssetCategory.Items),
            ("Lair_Nest_A", "lair.floor", ArtAssetCategory.Items),
            ("Lair_Bones_A", "lair.floor", ArtAssetCategory.Items),
            ("Lair_Bones_B", "lair.floor", ArtAssetCategory.Items),
            ("Lair_Hole_A", "lair.hole", ArtAssetCategory.Rocks),
            ("Ruin_BurntLogs_A", "ruin.stone_wall", ArtAssetCategory.Items),
            ("Ruin_BurntLogs_B", "ruin.stone_wall", ArtAssetCategory.Items),
            ("Ruin_Stove_A", "ruin.trunk", ArtAssetCategory.Items),
            ("Ruin_CollapsedRoof_A", "ruin.deadfall", ArtAssetCategory.Items),
            ("Ruin_Ash_A", "ruin.rubble", ArtAssetCategory.Items),
            ("Ruin_Ash_B", "ruin.rubble", ArtAssetCategory.Items),
        };

        // Наборы облика: толща, стены, срезы, вставки, набор объектов, цвета пола.
        private sealed class SetSpec
        {
            public string Id, ObjectSet;
            public string[] RockTop, WallFace, Rim, Inserts;
            public Color Light, Mid, Dark, Dry, Ambient;
        }

        private static Color Hex(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        private static readonly SetSpec[] Sets =
        {
            new SetSpec
            {
                Id = "cave", ObjectSet = "cave",
                RockTop = new[] { "Cave_RockTop_A", "Cave_RockTop_B" },
                WallFace = new[] { "Cave_WallFace_A", "Cave_WallFace_B", "Cave_WallFace_C" },
                Rim = new[] { "Cave_Rim_A", "Cave_Rim_B" },
                Inserts = new[] { "Gen_Passage_A", "Gen_Passage_B" },
                Light = Hex(0xA89C82), Mid = Hex(0x968A72), Dark = Hex(0x7C705C), Dry = Hex(0xB0A386),
                Ambient = new Color(0.58f, 0.56f, 0.54f, 1f)
            },
            new SetSpec
            {
                Id = "lair", ObjectSet = "cave",
                RockTop = new[] { "Lair_EarthTop_A", "Lair_EarthTop_B" },
                WallFace = new[] { "Lair_WallFace_A", "Lair_WallFace_B" },
                Rim = new[] { "Lair_RootCurtain_A" },
                Inserts = new[] { "Gen_Passage_B" },
                Light = Hex(0x9C8466), Mid = Hex(0x8A7357), Dark = Hex(0x6F5C45), Dry = Hex(0xA68E6C),
                Ambient = new Color(0.56f, 0.53f, 0.50f, 1f)
            },
            new SetSpec
            {
                Id = "mine", ObjectSet = "mine",
                RockTop = new[] { "Cave_RockTop_B", "Cave_RockTop_A" },
                WallFace = new[] { "Mine_WallFace_A", "Mine_WallFace_B" },
                Rim = new[] { "Cave_Rim_B" },
                Inserts = new[] { "Mine_TimberFrame_A", "Gen_Passage_A" },
                Light = Hex(0x9E9482), Mid = Hex(0x8C8370), Dark = Hex(0x726A5A), Dry = Hex(0xA89D88),
                Ambient = new Color(0.57f, 0.55f, 0.54f, 1f)
            },
            new SetSpec
            {
                Id = "ruin_cellar", ObjectSet = "ruin",
                RockTop = new[] { "Lair_EarthTop_B", "Lair_EarthTop_A" },
                WallFace = new[] { "Ruin_CellarWall_A", "Ruin_CellarWall_B" },
                Rim = new[] { "Lair_RootCurtain_A" },
                Inserts = new string[0],
                Light = Hex(0x96806A), Mid = Hex(0x836E58), Dark = Hex(0x6A5846), Dry = Hex(0xA08A70),
                Ambient = new Color(0.60f, 0.57f, 0.54f, 1f)
            },
        };

        public static void ImportBatch()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int index = System.Array.IndexOf(args, "-undergroundArtFolder");
            string folder = index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
            Debug.Log("UNDERGROUND_ART: " + Import(folder));
        }

        [MenuItem("Kingdom Survival/Арена/Импорт подземных рисунков…")]
        private static void ImportMenu()
        {
            string folder = EditorUtility.OpenFolderPanel("Папка пакета подземных арен (с classic/)", "", "");
            if (!string.IsNullOrEmpty(folder))
                EditorUtility.DisplayDialog("Подземные арены", Import(folder), "OK");
        }

        public static string Import(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(Path.Combine(folder, "classic")))
                return "Нет папки classic в «" + folder + "».";
            List<string> report = new List<string>();
            report.Add(ImportObjects(folder));
            report.Add(ImportKit(folder));
            return string.Join("\n", report);
        }

        private static string ImportObjects(string folder)
        {
            ArtAssetDatabaseAsset catalog = ArtAssetImporter.LoadOrCreateCatalog();
            int done = 0;
            List<string> problems = new List<string>();
            foreach ((string file, string kind, ArtAssetCategory category) in Objects)
            {
                string classic = Path.Combine(folder, "classic", file + ".png");
                if (!File.Exists(classic))
                {
                    problems.Add(file + ": нет файла");
                    continue;
                }
                ArtAssetDefinition existing = catalog.assets.FirstOrDefault(a => a != null && a.Name == file);
                ArtAssetImportPlan plan = ArtAssetImportParser.ParsePaths(new[] { classic }, file, ArtAssetView.Front);
                ArtAssetImportResult result = ArtAssetImporter.Import(catalog, plan, _ => existing, false);
                string id = result.Created.Concat(result.Updated).FirstOrDefault();
                ArtAssetDefinition asset = id != null ? catalog.Find(id) : null;
                if (asset == null)
                {
                    problems.Add(file + ": не импортирован (" + string.Join("; ", result.Errors) + ")");
                    continue;
                }
                asset.Category = category;
                asset.Purpose = ArtAssetPurpose.ArenaOnly;
                asset.PixelsPerUnit = ArtAssetDefinition.DefaultPixelsPerUnit;
                // Пятна пола — опора в центре; стоящие объекты — у нижнего края.
                bool floor = kind.EndsWith(".rubble") || kind.EndsWith(".floor") || kind == "cave.pit";
                asset.Settings(asset.PrimaryView).Pivot = new Vector2(0.5f, floor ? 0.5f : PivotY);
                asset.Tags ??= new List<string>();
                asset.Tags.RemoveAll(tag => tag != null && tag.StartsWith(MapLabArtAssets.ArenaObjectTagPrefix));
                asset.Tags.Add(MapLabArtAssets.ArenaObjectTagPrefix + kind);
                done++;
            }
            catalog.MarkChanged();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return "Объекты клеток: " + done + " из " + Objects.Length + (problems.Count > 0 ? " (" + string.Join("; ", problems) + ")" : string.Empty);
        }

        private static string ImportKit(string folder)
        {
            Directory.CreateDirectory(TextureFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(KitPath));
            HashSet<string> files = new HashSet<string>(Sets.SelectMany(set => set.RockTop.Concat(set.WallFace).Concat(set.Rim).Concat(set.Inserts)));
            List<string> missing = new List<string>();
            foreach (string file in files)
            {
                string source = Path.Combine(folder, "classic", file + ".png");
                if (!File.Exists(source))
                {
                    missing.Add(file);
                    continue;
                }
                File.Copy(source, Path.Combine(TextureFolder, file + ".png"), true);
            }
            AssetDatabase.Refresh();
            foreach (string file in files)
                ConfigureTexture(TextureFolder + "/" + file + ".png");

            ArenaUndergroundKit kit = AssetDatabase.LoadAssetAtPath<ArenaUndergroundKit>(KitPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<ArenaUndergroundKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }
            kit.Sets.Clear();
            foreach (SetSpec spec in Sets)
            {
                kit.Sets.Add(new ArenaUndergroundSet
                {
                    Id = spec.Id,
                    ObjectSet = spec.ObjectSet,
                    RockTop = Load(spec.RockTop),
                    WallFace = Load(spec.WallFace),
                    Rim = Load(spec.Rim),
                    Inserts = Load(spec.Inserts),
                    FloorLight = spec.Light,
                    FloorMid = spec.Mid,
                    FloorDark = spec.Dark,
                    FloorDry = spec.Dry,
                    Ambient = spec.Ambient
                });
            }
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            return "Подземный набор: " + kit.Sets.Count + " тем, " + (files.Count - missing.Count) + " текстур" +
                   (missing.Count > 0 ? " (нет: " + string.Join(", ", missing) + ")" : string.Empty);
        }

        private static List<Texture2D> Load(IEnumerable<string> files) =>
            files.Select(file => AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + "/" + file + ".png")).Where(t => t != null).ToList();

        // Толща, стены и срезы повторяются: Repeat, без сжатия в мыло, с mip.
        private static void ConfigureTexture(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                return;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }
}
