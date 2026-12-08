using System.IO;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.MapLab.Editor
{
    // v1.78, пакет 08: фон бездны (земля внизу, тучи, искры, дымка). Копирует
    // PNG и manifest.json распакованного пакета в папку модуля, настраивает
    // импорт (настоящая прозрачность без цветной каймы, повтор слоёв, лист
    // земли без повтора) и собирает ассет MapLabVoidBackdrop.
    //   -executeMethod KingdomSurvival.MapLab.Editor.MapLabVoidBackdropImport.ImportBatch -mapLabVoidFolder <папка>
    public static class MapLabVoidBackdropImport
    {
        public const string LastFolderKey = "KingdomSurvival.MapLab.VoidBackdropPackage";

        private static readonly string[] Files =
        {
            "Void_Land_Far_A.png", "Void_Land_Far_B.png", "Void_Clouds_Mid_A.png",
            "Void_Sparks_Far_A.png", "Void_Sparks_Near_A.png", "Void_Haze_Near_A.png",
        };

        // Вызывается из окна «Генератор карты» → «Сервис».
        public static void ImportMenu()
        {
            string start = EditorPrefs.GetString(LastFolderKey, "");
            string folder = EditorUtility.OpenFolderPanel("Распакованная папка пакета фона бездны 08 (с manifest.json)", start, "");
            if (string.IsNullOrEmpty(folder))
                return;
            string report = Import(folder);
            EditorUtility.DisplayDialog("Фон бездны 08", report, "OK");
        }

        public static void ImportBatch()
        {
            string folder = MapLabStage03Batch.Argument("-mapLabVoidFolder", "");
            string report = Import(folder);
            Debug.Log("MapLab: " + report);
            EditorApplication.Exit(report.StartsWith("Подключено") ? 0 : 1);
        }

        public static string Import(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                return "Папка пакета не найдена: " + folder;
            EditorPrefs.SetString(LastFolderKey, folder);
            Directory.CreateDirectory(MapLabVoidBackdrop.Folder);
            int copied = 0;
            foreach (string name in Files)
            {
                string source = Path.Combine(folder, name);
                if (!File.Exists(source))
                    continue;
                File.Copy(source, Path.Combine(MapLabVoidBackdrop.Folder, name), true);
                copied++;
            }
            string manifest = Path.Combine(folder, "manifest.json");
            if (File.Exists(manifest))
                File.Copy(manifest, Path.Combine(MapLabVoidBackdrop.Folder, "manifest.json"), true);
            if (copied == 0)
                return "В папке нет файлов пакета 08 (Void_Land_Far_A.png и др.).";
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string name in Files)
            {
                string path = MapLabVoidBackdrop.Folder + "/" + name;
                if (File.Exists(path))
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }
            MapLabVoidBackdrop pack = EnsureAsset();
            return $"Подключено файлов: {copied} из {Files.Length} → {MapLabVoidBackdrop.AssetPath}" + (pack.HasAny ? "" : " (рисунки не найдены)");
        }

        public static MapLabVoidBackdrop EnsureAsset()
        {
            MapLabVoidBackdrop pack = AssetDatabase.LoadAssetAtPath<MapLabVoidBackdrop>(MapLabVoidBackdrop.AssetPath);
            if (pack == null)
            {
                pack = ScriptableObject.CreateInstance<MapLabVoidBackdrop>();
                AssetDatabase.CreateAsset(pack, MapLabVoidBackdrop.AssetPath);
            }
            pack.LandA = Load("Void_Land_Far_A.png");
            pack.LandB = Load("Void_Land_Far_B.png");
            pack.Clouds = Load("Void_Clouds_Mid_A.png");
            pack.SparksFar = Load("Void_Sparks_Far_A.png");
            pack.SparksNear = Load("Void_Sparks_Near_A.png");
            pack.Haze = Load("Void_Haze_Near_A.png");
            EditorUtility.SetDirty(pack);
            AssetDatabase.SaveAssets();
            return pack;
        }

        private static Texture2D Load(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(MapLabVoidBackdrop.Folder + "/" + name);
    }

    // Импорт рисунков пакета 08: прозрачность без цветной каймы (в прозрачных
    // пикселях пакета бывает случайный цвет), повтор у слоёв, лист земли — без.
    public sealed class MapLabVoidBackdropPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(MapLabVoidBackdrop.Folder + "/"))
                return;
            TextureImporter ti = (TextureImporter)assetImporter;
            string name = Path.GetFileName(assetPath);
            bool land = name.StartsWith("Void_Land");
            bool sparks = name.StartsWith("Void_Sparks");
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            // Искры мелкие: покрытие альфы в мипах сохраняется, иначе гаснут при отдалении.
            ti.mipMapsPreserveCoverage = sparks;
            ti.alphaTestReferenceValue = 0.3f;
            ti.wrapMode = land ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 2;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 8192;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
