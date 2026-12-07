using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace KingdomSurvival.BattleSandbox.Editor
{
    // Проверка сжатия текстур перед сборкой. Unity молча оставляет рисунок
    // несжатым (RGBA32 — 4 байта на пиксель вместо 1), хотя в настройках
    // включено сжатие, если блочное сжатие невозможно:
    // - с мип-уровнями стороны должны быть степенями двойки (атлас 3612 px
    //   так и шёл несжатым; атласы с мипами теперь дополняются до степени
    //   двойки — CreatureAnimationAtlasBuilder.ToPowerOfTwo);
    // - без мип-уровней стороны (после уменьшения до «Max Size») должны
    //   быть кратны 4.
    // Переимпорт не помогает — нужен другой размер холста или отказ от мипов.
    // Инструмент только показывает такие текстуры и причину.
    public static class TextureCompressionAudit
    {
        public sealed class Entry
        {
            public string Path;
            public int Width;
            public int Height;
            public bool Mipmaps;
            public long Bytes;

            public string Reason => Mipmaps
                ? "мип-уровни при сторонах не степени двойки"
                : "стороны не кратны 4";
        }

        [MenuItem("Kingdom Survival/Сборка/Проверить сжатие текстур")]
        private static void AuditFromMenu()
        {
            List<Entry> entries = FindUncompressed();
            Debug.Log(Describe(entries));
            EditorUtility.DisplayDialog("Сжатие текстур", entries.Count == 0
                ? "Все текстуры, у которых включено сжатие, действительно сжаты."
                : $"Несжатыми остаются {entries.Count} текстур(ы), ~{entries.Sum(e => e.Bytes) / (1024 * 1024)} МБ. Список и причины — в Console.", "OK");
        }

        // Unity.exe -batchmode -projectPath <путь> -buildTarget Win64
        //   -executeMethod KingdomSurvival.BattleSandbox.Editor.TextureCompressionAudit.ReportBatch
        public static void ReportBatch()
        {
            Debug.Log(Describe(FindUncompressed()));
            EditorApplication.Exit(0);
        }

        public static List<Entry> FindUncompressed()
        {
            List<Entry> entries = new List<Entry>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer) || !ExpectsCompression(importer))
                    continue;
                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null || GraphicsFormatUtility.IsCompressedFormat(texture.graphicsFormat))
                    continue;
                bool mipmaps = texture.mipmapCount > 1;
                entries.Add(new Entry
                {
                    Path = path,
                    Width = texture.width,
                    Height = texture.height,
                    Mipmaps = mipmaps,
                    Bytes = (long)(texture.width * (long)texture.height * 4 * (mipmaps ? 4.0 / 3.0 : 1.0))
                });
            }
            return entries.OrderByDescending(e => e.Bytes).ToList();
        }

        private static string Describe(List<Entry> entries)
        {
            StringBuilder text = new StringBuilder(
                $"Сжатие текстур: несжатыми остаются {entries.Count}, ~{entries.Sum(e => e.Bytes) / (1024 * 1024)} МБ.");
            foreach (Entry entry in entries)
                text.Append('\n').Append($"{entry.Bytes / (1024 * 1024),5} МБ  {entry.Width}×{entry.Height}  {entry.Reason}  {entry.Path}");
            return text.ToString();
        }

        private static bool ExpectsCompression(TextureImporter importer)
        {
            TextureImporterPlatformSettings platform = importer.GetPlatformTextureSettings("Standalone");
            if (!platform.overridden)
                return importer.textureCompression != TextureImporterCompression.Uncompressed;
            if (platform.format == TextureImporterFormat.Automatic)
                return platform.textureCompression != TextureImporterCompression.Uncompressed;
            string name = platform.format.ToString();
            return name.StartsWith("DXT") || name.StartsWith("BC");
        }
    }
}
