using KingdomSurvival.BattlefieldDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.FreePlay.Editor
{
    // ПР-12К: база мест заводится один раз (пустой), дальше правится в окне
    // «База локаций» (03.12.2026: пилот «Старая шахта» удалён).
    // Существующая база не перезаписывается — кроме однократного
    // перевода из прежнего формата клеток поля в точки рисунка (канон v1.54).
    [InitializeOnLoad]
    public static class LocalLocationDatabaseBootstrap
    {
        static LocalLocationDatabaseBootstrap()
        {
            EditorApplication.delayCall += EnsureAsset;
        }

        public static void EnsureAsset()
        {
            LocalLocationDatabaseAsset existing = AssetDatabase.LoadAssetAtPath<LocalLocationDatabaseAsset>(LocalLocationDatabaseAsset.AssetPath);
            if (existing != null)
            {
                MigrateToPoints(existing);
                EnsureWorldLighting(existing);
                return;
            }
            LocalLocationDatabaseAsset asset = ScriptableObject.CreateInstance<LocalLocationDatabaseAsset>();
            asset.pointFormatVersion = LocalLocationDatabaseAsset.CurrentPointFormatVersion;
            asset.worldLightingInitialized = true;
            AssetDatabase.CreateAsset(asset, LocalLocationDatabaseAsset.AssetPath);
            AssetDatabase.SaveAssets();
        }

        // ПР-12М: общий свет мира заводится один раз — из неба первого места
        // на улице (технический лагерь), чтобы прежние правки не пропали.
        public static bool EnsureWorldLighting(LocalLocationDatabaseAsset asset)
        {
            if (asset == null || asset.worldLightingInitialized)
                return false;
            LocationVisualDefinition outdoor = asset.visuals.Find(item => item != null && item.Lighting == LocationLightingMode.Outdoor);
            asset.worldLighting = outdoor != null ? LocationSky.FromOwn(outdoor) : new LocationWorldLighting();
            asset.worldLightingInitialized = true;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            return true;
        }

        // Клетки прежнего формата не переводятся в точки один к одному:
        // пилот шахты берётся заново из кода, у прочих мест вход — в центр
        // рисунка (разметки нет — всё проходимо). Художественная сборка цела.
        public static bool MigrateToPoints(LocalLocationDatabaseAsset asset)
        {
            if (asset == null || asset.pointFormatVersion >= LocalLocationDatabaseAsset.CurrentPointFormatVersion)
                return false;
            for (int i = 0; i < asset.locations.Count; i++)
            {
                LocalLocationDefinition location = asset.locations[i];
                if (location == null)
                    continue;
                if (location.Movement == null)
                    location.Movement = LocalLocationDefinition.DefaultMovement();
                foreach (LocalEntranceDefinition entrance in location.Entrances)
                {
                    if (entrance != null && (entrance.Point == null || (entrance.Point.X == 0 && entrance.Point.Y == 0)))
                        entrance.Point = new LocalPointData(location.CanvasWidth / 2f, location.CanvasHeight / 2f);
                }
            }
            asset.pointFormatVersion = LocalLocationDatabaseAsset.CurrentPointFormatVersion;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            Debug.Log("База локаций переведена в точки рисунка места (канон v1.54).");
            return true;
        }
    }
}
