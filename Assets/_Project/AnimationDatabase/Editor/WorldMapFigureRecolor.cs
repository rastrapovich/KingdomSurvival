using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.AnimationDatabase.Editor
{
    // Перекрас фигуры глобальной карты (29.11.2026, окно «Группы на карте»):
    // из набора героя делается набор другой группы мира — меняются только
    // цвета ткани. Плащ с капюшоном (терракота героя) получает основной цвет,
    // жёлтая поддёвка — второй. Кожа, кожаная обувь и перчатки, тушевой
    // контур и альфа-канал не трогаются: каждое значение альфы, холст,
    // разметка кадров, их имена, порядок и тайминг — исходные (MAP_STYLE_GUIDE
    // §1.1). Перекрас — рабочий облик, не утверждённый дизайн групп.
    [Serializable]
    public sealed class WorldMapRecolorRecipe
    {
        public string SetId = string.Empty;
        public string DisplayName = string.Empty;
        // Ключи групп, которым по умолчанию достаётся набор.
        public string[] GroupKeys = Array.Empty<string>();
        public Color Cloak = Color.gray;
        public Color Under = Color.white;
        // Сколько исходной игры оттенка сохраняется внутри ткани (0 — ровный
        // цвет, 1 — исходный разброс оттенка).
        [Range(0f, 1f)] public float HueVariation = 0.5f;

        public WorldMapRecolorRecipe Clone() => (WorldMapRecolorRecipe)MemberwiseClone();
    }

    public static class WorldMapFigureRecolor
    {
        public const string AnimationsFolder = "Assets/_Project/Art/Animations/WorldMap";

        // Опорные цвета ткани героя (по гистограмме кадров 29.11.2026):
        // плащ — оттенок 2…14°, s≈0,5, v 0,55…0,85; поддёвка — 28…40°, v≥0,8;
        // кожа обуви и перчаток — 16…20° при v≤0,65; лицо — ~24° при v≈0,6.
        private const float CloakHue = 8f / 360f;
        private const float CloakSat = 0.5f;
        private const float CloakVal = 0.72f;
        private const float UnderHue = 34f / 360f;
        private const float UnderSat = 0.5f;
        private const float UnderVal = 0.88f;

        // Рабочие облики групп мира в палитре сторон (WorldMapFactionCatalog):
        // приглушённые цвета крашеной шерсти и льна эпохи.
        public static WorldMapRecolorRecipe[] DefaultRecipes()
        {
            WorldMapRecolorRecipe R(string id, string name, string cloak, string under, float variation, params string[] keys)
            {
                ColorUtility.TryParseHtmlString(cloak, out Color c);
                ColorUtility.TryParseHtmlString(under, out Color u);
                return new WorldMapRecolorRecipe { SetId = id, DisplayName = name, Cloak = c, Under = u, HueVariation = variation, GroupKeys = keys };
            }
            return new[]
            {
                // Серые ватаги: пепельный плащ, грязная поддёвка цвета кости.
                R("figure_band", "Ватага", "#77736A", "#9C8E70", 0.3f, "grey-band", "Bandit"),
                // Заставные: сине-серое сукно двора, латунно-охристая поддёвка.
                R("figure_patrol", "Дозор", "#5F7888", "#B49B62", 0.4f, "watch-patrol", "Patrol"),
                // Вольный круг (обоз): оливковая шерсть, небелёный лён.
                R("figure_caravan", "Обоз", "#7B8562", "#D6C7A2", 0.4f, "trade-caravan", "Caravan"),
                // Странствующий мастер: болотно-зелёная крашенина, тёплый лён.
                R("figure_master", "Странствующий мастер", "#4F6B62", "#C9B48A", 0.4f, "wandering-master", "Wandering_Master"),
            };
        }

        // Вес ткани по оттенку: 1 внутри [center-inner, center+inner], 0 за
        // outer (градусы, по кругу).
        private static float HueWeight(float hue, float center, float inner, float outer)
        {
            float d = Mathf.Abs(Mathf.DeltaAngle(hue * 360f, center * 360f));
            if (d <= inner)
                return 1f;
            if (d >= outer)
                return 0f;
            return 1f - Mathf.SmoothStep(0f, 1f, (d - inner) / (outer - inner));
        }

        private static float Smooth(float edge0, float edge1, float x) =>
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((x - edge0) / (edge1 - edge0)));

        // Цвет одного пикселя; альфа не меняется.
        public static Color32 RecolorPixel(Color32 source, WorldMapRecolorRecipe recipe)
        {
            if (source.a == 0)
                return source;
            Color rgb = source;
            Color.RGBToHSV(rgb, out float h, out float s, out float v);

            // Плащ: красный диапазон; на краю к коже (13…20°) — только светлое
            // (освещённый капюшон), тёмная кожа обуви и перчаток остаётся.
            float hueDeg = Mathf.Repeat(h * 360f + 180f, 360f) - 180f;
            // Глубокая тень ткани у контура (чисто красная, 0…11°) — до v 0,15:
            // иначе вдоль тушевой линии остаётся красная кайма.
            float darkFloor = hueDeg <= 11f ? 0.12f : 0.28f;
            float cloak = HueWeight(h, CloakHue, 6f, 12f) * Smooth(0.18f, 0.32f, s) * Smooth(darkFloor, darkFloor + 0.1f, v);
            if (hueDeg > 12.5f)
                cloak *= Smooth(0.66f, 0.74f, v);
            // Тёплые светлые крапины фактуры ткани (до ~24°): кожа лица,
            // обуви и перчаток темнее (v ≤ 0,65) и не задевается.
            float speckle = HueWeight(h, CloakHue, 12f, 17f) * Smooth(0.18f, 0.28f, s) * Smooth(0.7f, 0.78f, v);
            cloak = Mathf.Max(cloak, speckle);
            // Освещённая верхушка капюшона уходит к 16…22° — светлее кожи
            // обуви и лица (v≤0,65), поэтому берётся только при v>0,72.
            float litHood = HueWeight(h, 17f / 360f, 6f, 10f) * Smooth(0.18f, 0.32f, s) * Smooth(0.7f, 0.76f, v);
            cloak = Mathf.Max(cloak, litHood);

            float under = HueWeight(h, UnderHue, 6f, 10f) * Smooth(0.25f, 0.38f, s) * Smooth(0.66f, 0.76f, v);

            if (cloak <= 0.001f && under <= 0.001f)
                return source;
            Color result = rgb;
            if (cloak > 0.001f)
                result = Color.Lerp(result, Remap(h, s, v, CloakHue, CloakSat, CloakVal, recipe.Cloak, recipe.HueVariation), cloak);
            if (under > 0.001f)
                result = Color.Lerp(result, Remap(h, s, v, UnderHue, UnderSat, UnderVal, recipe.Under, recipe.HueVariation), under);

            Color32 output = result;
            output.a = source.a;
            return output;
        }

        // Перенос тона: целевой цвет с исходной светотенью (отношение яркости
        // и насыщенности к опорному цвету ткани).
        private static Color Remap(float h, float s, float v, float refHue, float refSat, float refVal, Color target, float variation)
        {
            Color.RGBToHSV(target, out float th, out float ts, out float tv);
            float shift = Mathf.DeltaAngle(refHue * 360f, h * 360f) / 360f * Mathf.Clamp01(variation);
            float nh = Mathf.Repeat(th + shift, 1f);
            float ns = Mathf.Clamp01(s * ts / refSat);
            float nv = Mathf.Clamp01(v * tv / refVal);
            return Color.HSVToRGB(nh, ns, nv);
        }

        public static void RecolorPixels(Color32[] pixels, WorldMapRecolorRecipe recipe)
        {
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = RecolorPixel(pixels[i], recipe);
        }

        // Новый набор карты: копия source с перекрашенными атласами в папке
        // WorldMap/<SetId>. Существующий набор с тем же ID заменяется
        // (атласы перезаписываются, GUID сохраняются). Возвращает набор.
        public static WorldMapAnimationSetData CreateRecoloredSet(
            WorldMapAnimationDatabaseAsset database,
            WorldMapAnimationSetData source,
            WorldMapRecolorRecipe recipe,
            bool bindGroups)
        {
            if (database == null || source == null || recipe == null || string.IsNullOrWhiteSpace(recipe.SetId))
                throw new ArgumentException("Нет базы, исходного набора или рецепта перекраса.");
            if (string.Equals(source.Id, recipe.SetId, StringComparison.Ordinal))
                throw new ArgumentException("Перекрас не может заменить исходный набор.");

            string folder = AnimationsFolder + "/" + recipe.SetId;
            EnsureFolder(folder);

            // Атласы исходного набора → перекрашенные копии.
            Dictionary<string, string> atlasMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Sprite sprite in EnumerateFrames(source.Animation))
            {
                string path = AssetDatabase.GetAssetPath(sprite);
                if (string.IsNullOrEmpty(path) || atlasMap.ContainsKey(path))
                    continue;
                atlasMap[path] = WriteRecoloredAtlas(path, folder, recipe);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Dictionary<string, Dictionary<string, Sprite>> spritesByAtlas = new Dictionary<string, Dictionary<string, Sprite>>();
            foreach (KeyValuePair<string, string> pair in atlasMap)
            {
                AssetDatabase.ImportAsset(pair.Value, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                Dictionary<string, Sprite> byName = new Dictionary<string, Sprite>(StringComparer.Ordinal);
                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(pair.Value))
                {
                    if (asset is Sprite s)
                        byName[s.name] = s;
                }
                spritesByAtlas[pair.Key] = byName;
            }

            WorldMapAnimationSetData copy = new WorldMapAnimationSetData();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(source), copy);
            copy.Animation.SetId(recipe.SetId);
            copy.Animation.SetDisplayName(recipe.DisplayName);
            int missing = 0;
            foreach (CreatureAnimationClipData clip in copy.Animation.Clips)
            {
                if (clip == null)
                    continue;
                foreach (CreatureAnimationFrames frames in clip.Directions)
                {
                    if (frames == null)
                        continue;
                    List<Sprite> remapped = new List<Sprite>(frames.FrameCount);
                    foreach (Sprite frame in frames.Frames)
                    {
                        Sprite mapped = null;
                        string path = frame != null ? AssetDatabase.GetAssetPath(frame) : null;
                        if (path != null && spritesByAtlas.TryGetValue(path, out Dictionary<string, Sprite> byName))
                            byName.TryGetValue(frame.name, out mapped);
                        if (frame != null && mapped == null)
                            missing++;
                        remapped.Add(mapped);
                    }
                    frames.SetFrames(remapped, frames.SourceFrameNumbers);
                }
            }
            if (missing > 0)
                throw new InvalidOperationException("Перекрас «" + recipe.DisplayName + "»: не найдено кадров — " + missing + ".");

            Undo.RecordObject(database, "Перекрас фигуры карты");
            database.RemoveSet(recipe.SetId);
            database.AddSet(copy);
            if (bindGroups && recipe.GroupKeys != null)
            {
                foreach (string key in recipe.GroupKeys)
                    database.SetGroupFigure(key, recipe.SetId);
            }
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssetIfDirty(database);
            return copy;
        }

        public static IEnumerable<Sprite> EnumerateFrames(CreatureAnimationSetData set)
        {
            if (set == null)
                yield break;
            foreach (CreatureAnimationClipData clip in set.Clips)
            {
                if (clip == null)
                    continue;
                foreach (CreatureAnimationFrames frames in clip.Directions)
                {
                    if (frames == null)
                        continue;
                    foreach (Sprite frame in frames.Frames)
                    {
                        if (frame != null)
                            yield return frame;
                    }
                }
            }
        }

        private static readonly Regex GuidLine = new Regex(@"^guid: [0-9a-f]{32}", RegexOptions.Multiline);

        // Перекрашенная копия атласа и .meta с теми же спрайтами (внутренние
        // ID кадров и разметка сохраняются, GUID — свой у каждой копии).
        private static string WriteRecoloredAtlas(string sourcePath, string folder, WorldMapRecolorRecipe recipe)
        {
            string fileName = Path.GetFileName(sourcePath);
            string targetPath = folder + "/" + fileName;
            byte[] bytes = File.ReadAllBytes(sourcePath);
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            try
            {
                if (!texture.LoadImage(bytes, false))
                    throw new InvalidOperationException("Не удалось прочитать " + sourcePath);
                Color32[] pixels = texture.GetPixels32();
                RecolorPixels(pixels, recipe);
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                File.WriteAllBytes(targetPath, texture.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }

            string sourceMeta = sourcePath + ".meta";
            string targetMeta = targetPath + ".meta";
            if (File.Exists(sourceMeta))
            {
                string meta = File.ReadAllText(sourceMeta);
                string guid = File.Exists(targetMeta) ? ReadGuid(File.ReadAllText(targetMeta)) : null;
                if (string.IsNullOrEmpty(guid))
                    guid = GUID.Generate().ToString();
                File.WriteAllText(targetMeta, GuidLine.Replace(meta, "guid: " + guid, 1));
            }
            return targetPath;
        }

        private static string ReadGuid(string meta)
        {
            Match match = GuidLine.Match(meta);
            return match.Success ? match.Value.Substring(6) : null;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        // Пакетный запуск: все перекрасы по умолчанию из набора героя.
        // Unity.exe -batchmode -executeMethod
        //   KingdomSurvival.AnimationDatabase.Editor.WorldMapFigureRecolor.CreateDefaultBatch
        public static void CreateDefaultBatch()
        {
            int created = CreateDefaults();
            Debug.Log("[WorldMapFigureRecolor] перекрашено наборов: " + created);
        }

        public static int CreateDefaults()
        {
            WorldMapAnimationDatabaseAsset database = AssetDatabase.LoadAssetAtPath<WorldMapAnimationDatabaseAsset>(WorldMapAnimationDatabaseAsset.AssetPath);
            WorldMapAnimationSetData hero = database != null ? database.FindSet(database.HeroSetId) : null;
            if (hero == null || !hero.HasWalk)
                throw new InvalidOperationException("Нет набора героя с ходьбой в разделе «Глобальная карта».");
            int count = 0;
            foreach (WorldMapRecolorRecipe recipe in DefaultRecipes())
            {
                CreateRecoloredSet(database, hero, recipe, true);
                count++;
            }
            AssetDatabase.SaveAssets();
            return count;
        }
    }
}
