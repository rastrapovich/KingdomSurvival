using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.UnitDatabase.Editor
{
    // 07.12.2026: запись «Герой» в Базе существ — рядом с остальными
    // персонажами, со своим портретом, кадрированием и рисунком. ID совпадает
    // ID «hero_character» (CampaignBattleBridge.HeroLookUnitId): экран героя и бой
    // берут оттуда облик и портрет. Боевые числа героя по-прежнему из его типа.
    // Создаётся один раз копией ополченца; дальше правится в окне базы.
    [InitializeOnLoad]
    public static class HeroUnitBootstrap
    {
        public const string HeroUnitId = CampaignBattleBridge.HeroLookUnitId;
        public const string HeroLabel = "Герой";
        public const string SourceUnitId = "militia";
        public const string HeroAnimationSetId = "hero_sword";
        public const string HeroPortraitPath = "Assets/_Project/Art/units/Portraits/Hero_Portrait.png";

        static HeroUnitBootstrap()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    EnsureHeroUnit();
            };
        }

        [MenuItem("Kingdom Survival/Служебное/Создать запись «Герой» в Базе существ")]
        public static void EnsureHeroUnitMenu()
        {
            Debug.Log(EnsureHeroUnit() ? "Запись «Герой» добавлена в Базу существ." : "Запись «Герой» уже есть.");
        }

        // Для batchmode: -executeMethod KingdomSurvival.UnitDatabase.Editor.HeroUnitBootstrap.EnsureHeroUnitBatch
        public static void EnsureHeroUnitBatch()
        {
            EnsureHeroUnitMenu();
        }

        // True — запись создана сейчас.
        public static bool EnsureHeroUnit()
        {
            UnitDatabaseAsset database = AssetDatabase.LoadAssetAtPath<UnitDatabaseAsset>(UnitCatalogSeed.UnitDatabasePath);
            if (database == null || database.FindById(HeroUnitId) != null)
                return false;
            int sourceIndex = -1;
            for (int i = 0; i < database.Units.Count; i++)
            {
                if (database.Units[i] != null && database.Units[i].Id == SourceUnitId)
                    sourceIndex = i;
            }

            SerializedObject serialized = new SerializedObject(database);
            SerializedProperty units = serialized.FindProperty("units");
            SerializedProperty hero;
            if (sourceIndex >= 0)
            {
                units.InsertArrayElementAtIndex(sourceIndex);
                units.MoveArrayElement(sourceIndex + 1, 0);
                hero = units.GetArrayElementAtIndex(0);
            }
            else
            {
                units.InsertArrayElementAtIndex(0);
                hero = units.GetArrayElementAtIndex(0);
            }

            hero.FindPropertyRelative("id").stringValue = HeroUnitId;
            hero.FindPropertyRelative("displayLabel").stringValue = HeroLabel;
            hero.FindPropertyRelative("category").enumValueIndex = (int)UnitCategory.Commander;
            hero.FindPropertyRelative("animationSetId").stringValue = HeroAnimationSetId;
            hero.FindPropertyRelative("staticFigureOnly").boolValue = false;
            hero.FindPropertyRelative("excludedFromNewEncounters").boolValue = true;
            hero.FindPropertyRelative("exclusionNote").stringValue = "Герой партии: облик и портрет, не противник.";
            Sprite portrait = ImportHeroPortrait();
            if (portrait != null)
            {
                hero.FindPropertyRelative("portrait").objectReferenceValue = portrait;
                hero.FindPropertyRelative("portraitScale").floatValue = 1f;
                hero.FindPropertyRelative("portraitOffsetNormalized").vector2Value = Vector2.zero;
                hero.FindPropertyRelative("portraitFlipX").boolValue = false;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssetIfDirty(database);
            return true;
        }

        // Портрет героя — спрайт, как у остальных портретов Базы существ.
        private static Sprite ImportHeroPortrait()
        {
            if (!File.Exists(UnitArtImporter.ToAbsolute(HeroPortraitPath)))
                return null;
            AssetDatabase.ImportAsset(HeroPortraitPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(HeroPortraitPath) as TextureImporter;
            if (importer == null)
                return null;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAllAssetsAtPath(HeroPortraitPath).OfType<Sprite>().FirstOrDefault();
        }
    }
}
