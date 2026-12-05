using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KingdomSurvival.SettlementDatabase.Editor
{
    // Изображение поселения перетаскиванием (правило 30.11.2026): спрайт или
    // текстура из окна Project либо файл с диска (PNG, JPG, TGA, PSD). Файл
    // снаружи проекта копируется в SettlementDatabase/Art под ID профиля;
    // картинка импортируется одним спрайтом без уменьшения (фон экрана).
    public static class SettlementImageDrop
    {
        public const string ArtFolder = "Assets/_Project/SettlementDatabase/Art";
        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".tga", ".psd" };

        private static bool IsImageFile(string path) =>
            !string.IsNullOrEmpty(path) && ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

        private static bool HasCandidate() =>
            (DragAndDrop.objectReferences ?? Array.Empty<Object>()).Any(item => item is Sprite || item is Texture2D) ||
            (DragAndDrop.paths ?? Array.Empty<string>()).Any(IsImageFile);

        public static bool Handle(Rect rect, string profileId, Action<Sprite> assign, Action<string> report)
        {
            Event e = Event.current;
            if (!rect.Contains(e.mousePosition) || (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) || !HasCandidate())
                return false;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            bool accepted = false;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                Sprite sprite = FromDrag(profileId, out string error);
                if (sprite != null)
                {
                    assign(sprite);
                    accepted = true;
                }
                else
                    report?.Invoke(error);
            }
            e.Use();
            return accepted;
        }

        private static Sprite FromDrag(string profileId, out string error)
        {
            error = null;
            Object dropped = (DragAndDrop.objectReferences ?? Array.Empty<Object>()).FirstOrDefault(item => item is Sprite || item is Texture2D);
            if (dropped is Sprite sprite)
                return sprite;
            if (dropped is Texture2D texture)
                return FromAsset(AssetDatabase.GetAssetPath(texture), out error);
            string path = (DragAndDrop.paths ?? Array.Empty<string>()).FirstOrDefault(IsImageFile);
            if (path == null)
            {
                error = "Перетащите картинку: спрайт, текстуру или файл PNG / JPG / TGA / PSD.";
                return null;
            }
            string full = Path.GetFullPath(path).Replace(Path.DirectorySeparatorChar, '/');
            string project = Path.GetFullPath(Application.dataPath).Replace(Path.DirectorySeparatorChar, '/');
            if (full.StartsWith(project + "/", StringComparison.OrdinalIgnoreCase))
                return FromAsset("Assets" + full.Substring(project.Length), out error);
            if (!File.Exists(full))
            {
                error = "Файл не найден: " + full;
                return null;
            }
            Directory.CreateDirectory(Path.GetFullPath(ArtFolder));
            string baseName = string.IsNullOrEmpty(profileId) ? Path.GetFileNameWithoutExtension(full) : profileId;
            string asset = AssetDatabase.GenerateUniqueAssetPath(ArtFolder + "/" + baseName + Path.GetExtension(full).ToLowerInvariant());
            File.Copy(full, asset);
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
            return FromAsset(asset, out error);
        }

        private static Sprite FromAsset(string assetPath, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(assetPath))
            {
                error = "У картинки нет файла в проекте.";
                return null;
            }
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single ||
                 AssetDatabase.LoadAssetAtPath<Sprite>(assetPath) == null))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 4096;
                importer.SaveAndReimport();
            }
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite == null)
                error = "Unity не смогла сделать из картинки спрайт: " + assetPath;
            return sprite;
        }
    }
}
