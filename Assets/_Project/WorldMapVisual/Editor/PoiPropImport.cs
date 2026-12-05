using System.IO;
using KingdomSurvival.MapLab;
using KingdomSurvival.MapLab.Editor;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // PNG из Sprites/Props → запись набора MapLab POI по образцу: настройки
    // импорта образца, высота в мире, опора по сплошной части рисунка.
    // Общий путь для пропсов деревень (Редактор карты → «Деревни») и пропсов
    // мест исследования (MAP_PLACE_PROPS_ART_BRIEF_RU.md, ID «Place_*»).
    public static class PoiPropImport
    {
        public const string SetPath = "Assets/_Project/Art/MapLabPoi/MapLabArtSet_Poi.asset";
        public const string Folder = "Assets/_Project/Art/MapLabPoi/Sprites/Props";
        public const string PlacePrefix = "Place_";
        public const float PlaceWorldHeight = 7.5f;

        // Файл копируется в Folder под именем id (если он ещё не там).
        public static MapLabArtEntry Add(MapLabArtSet set, string pngPath, string id, string sampleId, float worldHeight, string provenance, out string error)
        {
            error = null;
            MapLabArtEntry sample = set != null ? set.Find(sampleId) : null;
            if (set == null || sample == null)
            {
                error = "Нет набора MapLab POI или образца " + sampleId + ".";
                return null;
            }
            if (!File.Exists(pngPath))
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
            string assetPath = Folder + "/" + id + ".png";
            Directory.CreateDirectory(Path.GetFullPath(Folder));
            if (!string.Equals(Path.GetFullPath(pngPath), Path.GetFullPath(assetPath), System.StringComparison.OrdinalIgnoreCase))
                File.Copy(pngPath, Path.GetFullPath(assetPath), true);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            if (sample.Texture != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sample.Texture)) is TextureImporter from &&
                AssetImporter.GetAtPath(assetPath) is TextureImporter to)
            {
                TextureImporterSettings settings = new TextureImporterSettings();
                from.ReadTextureSettings(settings);
                to.SetTextureSettings(settings);
                to.maxTextureSize = Mathf.Max(from.maxTextureSize, 2048);
                to.SaveAndReimport();
            }
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (texture == null)
            {
                error = "Unity не импортировала " + assetPath;
                return null;
            }
            Undo.RecordObject(set, "Набор MapLab POI: рисунок");
            MapLabArtEntry entry = set.Find(id);
            bool fresh = entry == null;
            if (fresh)
                entry = JsonUtility.FromJson<MapLabArtEntry>(JsonUtility.ToJson(sample));
            entry.Id = id;
            entry.Texture = texture;
            entry.ReusedFrom = string.Empty;
            entry.SourcePath = "Sprites/Props/" + id + ".png";
            entry.Sha256 = MapLabArtImport.Sha256(bytes);
            entry.Width = width;
            entry.Height = height;
            entry.ViewTag = string.Empty;
            entry.VariantGroup = string.Empty;
            entry.Provenance = provenance;
            entry.WorldHeight = worldHeight;
            MapLabArtAnalysis.Result analysis = MapLabArtAnalysis.Analyze(bytes, 160);
            entry.SolidRect = analysis.Solid;
            entry.MeanColor = analysis.Mean;
            entry.Pivot = new Vector2(entry.SolidRect.center.x, Mathf.Max(0f, entry.SolidRect.yMin + entry.SolidRect.height * 0.08f));
            entry.PivotEdited = false;
            if (fresh)
                set.Entries.Add(entry);
            set.ImportVersion++;
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssetIfDirty(set);
            return entry;
        }

        // Все Place_*.png из Sprites/Props, которых ещё нет в наборе.
        [MenuItem("Kingdom Survival/Карта/Пропсы мест: подключить", priority = 321)]
        public static void ImportPlaceProps()
        {
            MapLabArtSet set = AssetDatabase.LoadAssetAtPath<MapLabArtSet>(SetPath);
            int added = 0;
            string errors = string.Empty;
            foreach (string file in Directory.GetFiles(Path.GetFullPath(Folder), PlacePrefix + "*.png"))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (set != null && set.Find(id)?.Texture != null)
                    continue;
                // Образец — пропс деревни того же формата (2048×1536 с пятном земли).
                string sample = set != null && set.Find("Village_Road_A")?.Texture != null ? "Village_Road_A" : "Mine_Entrance_A";
                if (Add(set, file, id, sample, PlaceWorldHeight, "author-place-prop", out string error) != null)
                    added++;
                else
                    errors += "\n" + error;
            }
            Debug.Log("Пропсы мест: подключено " + added + errors);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("Пропсы мест", "Подключено: " + added + errors, "OK");
        }
    }
}
