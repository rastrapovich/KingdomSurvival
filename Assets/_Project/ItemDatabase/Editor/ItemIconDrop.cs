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
            Directory.CreateDirectory(ItemCatalogImport.IconFolder);
            string baseName = string.IsNullOrEmpty(itemId) ? Path.GetFileNameWithoutExtension(full) : itemId;
            string asset = AssetDatabase.GenerateUniqueAssetPath(
                ItemCatalogImport.IconFolder + "/" + baseName + Path.GetExtension(full).ToLowerInvariant());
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
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite != null)
                return sprite;
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                Configure(importer);
                importer.SaveAndReimport();
                sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            }
            if (sprite == null)
                error = "Unity не смогла сделать из картинки спрайт: " + assetPath;
            return sprite;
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
