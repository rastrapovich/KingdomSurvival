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

        [MenuItem("Kingdom Survival/Сборка/Исправить сжатие текстур (безопасное)")]
        private static void FixFromMenu()
        {
            if (!EditorUtility.DisplayDialog("Сжатие текстур",
                    "Рисунки MapLab с мипами получат импорт до степени двойки; одиночные спрайты без мипов — холст, " +
                    "дополненный до кратного 4 повтором крайних пикселей справа и сверху (опора пересчитывается, PNG перезаписываются). Продолжить?",
                    "Исправить", "Отмена"))
                return;
            Debug.Log(FixSafe());
        }

        // Unity.exe -batchmode -projectPath <путь> -buildTarget Win64
        //   -executeMethod KingdomSurvival.BattleSandbox.Editor.TextureCompressionAudit.FixSafeBatch
        public static void FixSafeBatch()
        {
            Debug.Log(FixSafe());
            EditorApplication.Exit(0);
        }

        // Исправляет то, что можно исправить без изменения вида:
        // - текстура (не спрайт) с мипами, Clamp, не читаемая — импорт до
        //   степени двойки (ToLarger); её UV нормированы, а размер и опору
        //   MapLab берёт из PNG. Облака тумана — нет: их пропорции берутся из
        //   размера текстуры;
        // - одиночный спрайт без мипов — холст дополняется до кратного 4
        //   (не больше 3 px) повтором крайних пикселей справа и сверху; опора
        //   пересчитывается так, что рисунок остаётся на месте. Тайлы земли
        //   локаций (Art/Locations) — нет: их стыки по пикселям.
        // Остальное — в отчёте.
        public static string FixSafe()
        {
            int scaled = 0, padded = 0;
            List<string> skipped = new List<string>();
            foreach (Entry entry in FindUncompressed())
            {
                TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(entry.Path);
                if (importer.textureType == TextureImporterType.Default && importer.mipmapEnabled &&
                    importer.wrapMode == TextureWrapMode.Clamp && !importer.isReadable &&
                    importer.npotScale == TextureImporterNPOTScale.None && !entry.Path.Contains("/MapFogClouds/"))
                {
                    importer.npotScale = TextureImporterNPOTScale.ToLarger;
                    importer.SaveAndReimport();
                    scaled++;
                }
                else if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single &&
                         !importer.mipmapEnabled && importer.spriteBorder == Vector4.zero && !entry.Path.Contains("/Art/Locations/") &&
                         PadToMultipleOfFour(entry.Path, importer))
                {
                    padded++;
                }
                else
                {
                    skipped.Add(entry.Path);
                }
            }
            List<Entry> left = FindUncompressed();
            return $"Сжатие текстур: импорт до степени двойки — {scaled}, холст до кратного 4 — {padded}, пропущено {skipped.Count}. " +
                   $"Несжатыми остаются {left.Count}, ~{left.Sum(e => e.Bytes) / (1024 * 1024)} МБ.\n" + Describe(left);
        }

        private static bool PadToMultipleOfFour(string path, TextureImporter importer)
        {
            string file = System.IO.Path.GetFullPath(path);
            Texture2D source = new Texture2D(2, 2);
            Texture2D target = null;
            try
            {
                if (!source.LoadImage(System.IO.File.ReadAllBytes(file), false))
                    return false;
                int w = source.width, h = source.height;
                int nw = (w + 3) / 4 * 4, nh = (h + 3) / 4 * 4;
                if (nw == w && nh == h)
                    return false;
                Color32[] from = source.GetPixels32();
                Color32[] to = new Color32[nw * nh];
                for (int y = 0; y < nh; y++)
                {
                    int sy = Mathf.Min(y, h - 1);
                    for (int x = 0; x < nw; x++)
                        to[y * nw + x] = from[sy * w + Mathf.Min(x, w - 1)];
                }
                bool alpha = source.format != TextureFormat.RGB24;
                target = new Texture2D(nw, nh, alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
                target.SetPixels32(to);
                target.Apply(false);

                // Опора в пикселях прежняя: рисунок лежит от левого нижнего угла.
                TextureImporterSettings settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                Vector2 pivot = PivotOf((SpriteAlignment)settings.spriteAlignment, settings.spritePivot);
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = new Vector2(pivot.x * w / nw, pivot.y * h / nh);
                importer.SetTextureSettings(settings);

                System.IO.File.WriteAllBytes(file, target.EncodeToPNG());
                importer.SaveAndReimport();
                return true;
            }
            finally
            {
                Object.DestroyImmediate(source);
                if (target != null)
                    Object.DestroyImmediate(target);
            }
        }

        private static Vector2 PivotOf(SpriteAlignment alignment, Vector2 custom)
        {
            switch (alignment)
            {
                case SpriteAlignment.TopLeft: return new Vector2(0f, 1f);
                case SpriteAlignment.TopCenter: return new Vector2(0.5f, 1f);
                case SpriteAlignment.TopRight: return new Vector2(1f, 1f);
                case SpriteAlignment.LeftCenter: return new Vector2(0f, 0.5f);
                case SpriteAlignment.RightCenter: return new Vector2(1f, 0.5f);
                case SpriteAlignment.BottomLeft: return new Vector2(0f, 0f);
                case SpriteAlignment.BottomCenter: return new Vector2(0.5f, 0f);
                case SpriteAlignment.BottomRight: return new Vector2(1f, 0f);
                case SpriteAlignment.Custom: return custom;
                default: return new Vector2(0.5f, 0.5f);
            }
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
