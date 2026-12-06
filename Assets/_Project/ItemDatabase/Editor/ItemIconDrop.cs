using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KingdomSurvival.ItemDatabase.Editor
{
    // Рисунок вещи перетаскиванием: спрайт или текстура из окна Project либо
    // файл с диска (PNG, JPG, TGA, PSD). Файл
    // снаружи проекта копируется в Icons/Catalog под ID вещи; любая
    // текстура перенастраивается в спрайт иконки (как при импорте каталога).
    public static class ItemIconDrop
    {
        public const string IconFolder = "Assets/_Project/ItemDatabase/Icons/Catalog";
        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".tga", ".psd" };

        public static bool IsImageFile(string path) =>
            !string.IsNullOrEmpty(path) && ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

        public static bool HasCandidate() =>
            (DragAndDrop.objectReferences ?? Array.Empty<Object>()).Any(item => item is Sprite || item is Texture2D) ||
            (DragAndDrop.paths ?? Array.Empty<string>()).Any(IsImageFile);

        // Обработать перетаскивание над rect. true — рисунок принят (assign уже вызван).
        public static bool Handle(Rect rect, string itemId, Action<Sprite> assign, Action<string> report)
        {
            Event e = Event.current;
            if (!rect.Contains(e.mousePosition) || (e.type != EventType.DragUpdated && e.type != EventType.DragPerform))
                return false;
            if (!HasCandidate())
                return false;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            bool accepted = false;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                Sprite sprite = FromDrag(itemId, out string error);
                if (sprite != null)
                {
                    assign(sprite);
                    accepted = true;
                }
                else
                {
                    report?.Invoke(error);
                }
            }
            e.Use();
            return accepted;
        }

        public static Sprite FromDrag(string itemId, out string error)
        {
            error = null;
            Object dropped = (DragAndDrop.objectReferences ?? Array.Empty<Object>()).FirstOrDefault(item => item is Sprite || item is Texture2D);
            if (dropped is Sprite sprite)
                return sprite;
            if (dropped is Texture2D texture)
                return FromAsset(AssetDatabase.GetAssetPath(texture), out error);
            string path = (DragAndDrop.paths ?? Array.Empty<string>()).FirstOrDefault(IsImageFile);
            if (path != null)
                return FromFile(path, itemId, out error);
            error = "Перетащите картинку: спрайт, текстуру или файл PNG / JPG / TGA / PSD.";
            return null;
        }

        // Файл внутри проекта — берётся как есть, снаружи — копируется в Icons/Catalog.
        public static Sprite FromFile(string path, string itemId, out string error)
        {
            error = null;
            string full = Path.GetFullPath(path).Replace('\\', '/');
            string project = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
            if (full.StartsWith(project + "/", StringComparison.OrdinalIgnoreCase))
                return FromAsset("Assets" + full.Substring(project.Length), out error);
            if (!File.Exists(full))
            {
                error = "Файл не найден: " + full;
                return null;
            }
            Directory.CreateDirectory(ItemIconDrop.IconFolder);
            string baseName = string.IsNullOrEmpty(itemId) ? Path.GetFileNameWithoutExtension(full) : itemId;
            string asset = AssetDatabase.GenerateUniqueAssetPath(
                ItemIconDrop.IconFolder + "/" + baseName + Path.GetExtension(full).ToLowerInvariant());
            File.Copy(full, asset);
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
            return FromAsset(asset, out error);
        }

        // Текстура проекта → спрайт иконки (настройки как у каталога).
        public static Sprite FromAsset(string assetPath, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(assetPath))
            {
                error = "У картинки нет файла в проекте.";
                return null;
            }
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            // Иконка — один целый спрайт. Unity по умолчанию может импортировать
            // новую картинку как «Multiple» и нарезать её на куски; тогда первым
            // спрайтом оказывается обрезок фона. Свои иконки (Icons/Catalog) и
            // картинки без спрайта переводим в Single; чужие листы спрайтов не трогаем.
            if (importer != null && NeedsIconImport(assetPath, importer))
            {
                Configure(importer);
                importer.SaveAndReimport();
            }
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite == null)
                error = "Unity не смогла сделать из картинки спрайт: " + assetPath;
            return sprite;
        }

        private static bool NeedsIconImport(string assetPath, TextureImporter importer)
        {
            bool isSingleSprite = importer.textureType == TextureImporterType.Sprite &&
                                  importer.spriteImportMode == SpriteImportMode.Single;
            if (isSingleSprite)
                return false;
            bool ownIcon = assetPath.StartsWith(ItemIconDrop.IconFolder + "/", StringComparison.Ordinal);
            return ownIcon || AssetDatabase.LoadAssetAtPath<Sprite>(assetPath) == null;
        }

        // Починка уже добавленных иконок: картинка в Icons/Catalog, нарезанная
        // на куски, переводится в один спрайт, и вещь ссылается на него.
        // Возвращает число исправленных вещей.
        public static int RepairCatalogIcons(ItemDatabaseAsset database)
        {
            if (database?.items == null)
                return 0;
            int repaired = 0;
            foreach (ItemDatabaseEntry entry in database.items)
            {
                if (entry?.Icon == null)
                    continue;
                string path = AssetDatabase.GetAssetPath(entry.Icon);
                if (!path.StartsWith(ItemIconDrop.IconFolder + "/", StringComparison.Ordinal))
                    continue;
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer) || !NeedsIconImport(path, importer))
                    continue;
                Sprite whole = FromAsset(path, out _);
                if (whole == null)
                    continue;
                Undo.RecordObject(database, "Починить иконку вещи");
                entry.Icon = whole;
                repaired++;
            }
            if (repaired > 0)
            {
                EditorUtility.SetDirty(database);
                AssetDatabase.SaveAssetIfDirty(database);
            }
            return repaired;
        }

        // Для запуска из командной строки: -executeMethod ...ItemIconDrop.RepairCatalogIconsBatch
        public static void RepairCatalogIconsBatch()
        {
            int repaired = RepairCatalogIcons(ItemDatabaseBootstrap.LoadOrCreate());
            Debug.Log("ItemIconDrop: исправлено иконок — " + repaired);
        }

        public static void Configure(TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.sRGBTexture = true;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
        }
    }
}
