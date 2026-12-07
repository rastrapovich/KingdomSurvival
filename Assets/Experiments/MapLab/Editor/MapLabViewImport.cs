using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.MapLab.Editor
{
    // Ракурсы рисунка: группа записей одного здания (места, детали) в четырёх
    // ракурсах — FrontLeft, FrontRight, BackLeft, BackRight. Группа — VariantGroup
    // или ID без окончания ракурса («Tavern_A_FrontRight» → «Tavern_A»). Новый
    // ракурс подгружается одной PNG: копия рисунка-образца (категория, вид,
    // размер в мире, опора, настройки импорта) с новой картинкой. PNG лежит
    // рядом с образцом в папке набора, в git — только .meta (растровые игровые
    // ассеты в git не кладутся).
    public static class MapLabViewImport
    {
        public static readonly string[] Tags = { "FrontLeft", "FrontRight", "BackLeft", "BackRight" };

        public static string TagOf(MapLabArtEntry e)
        {
            if (e == null)
                return string.Empty;
            if (!string.IsNullOrEmpty(e.ViewTag) && System.Array.IndexOf(Tags, e.ViewTag) >= 0)
                return e.ViewTag;
            return TagOfId(e.Id);
        }

        public static string TagOfId(string id)
        {
            if (string.IsNullOrEmpty(id))
                return string.Empty;
            foreach (string tag in Tags)
                if (id.EndsWith("_" + tag) || id.EndsWith(tag))
                    return tag;
            return string.Empty;
        }

        public static string GroupOf(MapLabArtEntry e)
        {
            if (e == null)
                return string.Empty;
            if (!string.IsNullOrEmpty(e.VariantGroup))
                return e.VariantGroup;
            string tag = TagOfId(e.Id);
            if (tag.Length == 0)
                return e.Id;
            string group = e.Id.Substring(0, e.Id.Length - tag.Length);
            return group.TrimEnd('_');
        }

        // Записи группы в наборе: ракурс → запись (без ракурса — под ключом "").
        public static Dictionary<string, MapLabArtEntry> Views(MapLabArtSet set, MapLabArtEntry sample)
        {
            Dictionary<string, MapLabArtEntry> views = new Dictionary<string, MapLabArtEntry>();
            if (set == null || sample == null)
                return views;
            string group = GroupOf(sample);
            foreach (MapLabArtEntry e in set.Entries)
            {
                if (e == null || !e.HasTexture || e.Category != sample.Category || GroupOf(e) != group)
                    continue;
                string tag = TagOf(e);
                if (!views.ContainsKey(tag))
                    views[tag] = e;
            }
            return views;
        }

        public static string NewId(MapLabArtEntry sample, string tag) => GroupOf(sample) + "_" + tag;

        // Подгрузить ракурс tag из PNG: новая запись набора по образцу sample.
        public static MapLabArtEntry AddView(MapLabArtSet set, MapLabArtEntry sample, string tag, string pngPath, out string error)
        {
            error = null;
            if (set == null || sample == null || System.Array.IndexOf(Tags, tag) < 0)
            {
                error = "Нет набора, образца или ракурса.";
                return null;
            }
            if (string.IsNullOrEmpty(pngPath) || !File.Exists(pngPath))
            {
                error = "Файл не найден: " + pngPath;
                return null;
            }
            byte[] bytes = File.ReadAllBytes(pngPath);
            if (!MapLabArtImport.TryReadPngSize(bytes, out int width, out int height))
            {
                error = "Это не PNG: " + Path.GetFileName(pngPath);
                return null;
            }
            string id = NewId(sample, tag);
            string folder = SampleFolder(set, sample) + "/Views";
            Directory.CreateDirectory(Path.GetFullPath(folder));
            string assetPath = folder + "/" + id + ".png";
            File.Copy(pngPath, Path.GetFullPath(assetPath), true);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            CopyImporter(sample.Texture, assetPath);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (texture == null)
            {
                error = "Unity не импортировала " + assetPath;
                return null;
            }

            Undo.RecordObject(set, "MapLab: ракурс рисунка");
            MapLabArtEntry entry = set.Find(id);
            bool fresh = entry == null;
            if (fresh)
                entry = JsonUtility.FromJson<MapLabArtEntry>(JsonUtility.ToJson(sample));
            entry.Id = id;
            entry.Texture = texture;
            entry.ReusedFrom = string.Empty;
            entry.SourcePath = Path.GetFileName(pngPath);
            entry.Sha256 = MapLabArtImport.Sha256(bytes);
            entry.Width = width;
            entry.Height = height;
            entry.ViewTag = tag;
            entry.VariantGroup = GroupOf(sample);
            entry.Direction = tag.StartsWith("Front") ? "front" : "back";
            entry.Provenance = "author-view";
            MapLabArtAnalysis.Result analysis = MapLabArtAnalysis.Analyze(bytes, 160);
            entry.SolidRect = analysis.Solid;
            entry.MeanColor = analysis.Mean;
            entry.PivotEdited = false;
            // Постройка: основание, конёк и вход — по углам основания нового
            // рисунка; не нашлись — опора по середине силуэта, конёк по ракурсу.
            entry.BaseRegistered = false;
            if (entry.Category == MapLabArtCategory.Building)
            {
                MapLabArtAnalysis.BaseCorners b = MapLabArtAnalysis.FindBase(bytes, 160);
                if (b.Found)
                {
                    MapLabArtImport.RegisterBuilding(entry, b);
                    entry.BaseRegistered = true;
                }
                else
                {
                    entry.Pivot = new Vector2(entry.SolidRect.center.x, entry.SolidRect.yMin + entry.SolidRect.height * 0.12f);
                    entry.DrawnYaw = tag.EndsWith("Left") ? 12f : -12f;
                }
            }
            else
                entry.Pivot = new Vector2(entry.SolidRect.center.x, Mathf.Max(0f, entry.SolidRect.yMin + entry.SolidRect.height * 0.05f));
            if (fresh)
                set.Entries.Add(entry);
            set.ImportVersion++;
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssetIfDirty(set);
            return entry;
        }

        private static string SampleFolder(MapLabArtSet set, MapLabArtEntry sample)
        {
            string path = sample.Texture != null ? AssetDatabase.GetAssetPath(sample.Texture) : null;
            if (!string.IsNullOrEmpty(path) && path.StartsWith("Assets/"))
                return Path.GetDirectoryName(path).Replace('\\', '/');
            return Path.GetDirectoryName(AssetDatabase.GetAssetPath(set)).Replace('\\', '/');
        }

        // Настройки импорта — как у картинки образца.
        private static void CopyImporter(Texture2D sample, string assetPath)
        {
            TextureImporter target = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            TextureImporter source = sample != null ? AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sample)) as TextureImporter : null;
            if (target == null)
                return;
            if (source != null)
            {
                TextureImporterSettings settings = new TextureImporterSettings();
                source.ReadTextureSettings(settings);
                target.SetTextureSettings(settings);
                target.maxTextureSize = source.maxTextureSize;
                target.textureCompression = source.textureCompression;
                target.isReadable = source.isReadable;
            }
            else
            {
                target.textureType = TextureImporterType.Default;
                target.alphaSource = TextureImporterAlphaSource.FromInput;
                target.alphaIsTransparency = true;
                target.mipmapEnabled = true;
                target.mipMapsPreserveCoverage = true;
                target.wrapMode = TextureWrapMode.Clamp;
                // Степень двойки (вверх): иначе с мипами Unity не сожмёт рисунок.
                target.npotScale = TextureImporterNPOTScale.ToLarger;
                target.maxTextureSize = 2048;
            }
            target.SaveAndReimport();
        }
    }
}
