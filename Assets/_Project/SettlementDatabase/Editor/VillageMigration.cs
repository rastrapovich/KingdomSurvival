using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.BattlefieldDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.SettlementDatabase.Editor
{
    // 06.12.2026: перенос рисунков поселений в деревни «Исследования места».
    // Для каждого профиля с изображением экрана или точками зданий, у которого
    // ещё нет своей деревни, создаётся деревня: тот же фон и те же точки дел.
    // Повторный запуск ничего не дублирует. Запускается сам один раз (пока в
    // базе мест нет ни одной деревни) и из меню.
    public static class VillageMigration
    {
        [MenuItem("Kingdom Survival/Деревни: перенести рисунки поселений")]
        public static void RunFromMenu()
        {
            int created = Migrate();
            EditorUtility.DisplayDialog("Деревни", created > 0 ? "Создано деревень: " + created + "." : "Переносить нечего: у всех профилей с рисунком уже есть деревня.", "OK");
        }

        // -executeMethod KingdomSurvival.SettlementDatabase.Editor.VillageMigration.RunBatch
        public static void RunBatch() => Debug.Log("VillageMigration: создано деревень " + Migrate());

        [InitializeOnLoadMethod]
        private static void AutoOnce()
        {
            if (Application.isBatchMode)
                return;
            EditorApplication.delayCall += () =>
            {
                ExplorationDatabaseAsset exploration = AssetDatabase.LoadAssetAtPath<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.AssetPath);
                if (exploration != null && (exploration.villages == null || exploration.villages.Count == 0))
                    Migrate();
            };
        }

        public static int Migrate()
        {
            SettlementDatabaseAsset settlements = SettlementDatabaseRuntime.Load();
            ExplorationDatabaseAsset exploration = AssetDatabase.LoadAssetAtPath<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.AssetPath);
            if (settlements?.profiles == null || exploration == null)
                return 0;
            exploration.villages ??= new List<ExplorationVillageEntry>();
            int created = 0;
            foreach (SettlementProfileEntry entry in settlements.profiles)
            {
                SettlementProfileDefinition profile = entry?.Data;
                SettlementArt art = entry?.Art;
                if (profile == null || string.IsNullOrEmpty(profile.Id) || art == null)
                    continue;
                bool hasImage = art.Screen?.Image != null;
                bool hasPoints = art.Points != null && art.Points.Count > 0;
                if (!hasImage && !hasPoints)
                    continue;
                if (exploration.villages.Any(v => v != null && v.SettlementProfileIds != null && v.SettlementProfileIds.Contains(profile.Id)))
                    continue;
                Undo.RecordObject(exploration, "Перенос деревень");
                ExplorationVillageEntry village = new ExplorationVillageEntry
                {
                    Id = "village." + profile.Id,
                    DisplayName = string.IsNullOrEmpty(profile.Name) ? profile.Id : profile.Name,
                    SettlementProfileIds = new List<string> { profile.Id },
                    Background = hasImage ? art.Screen.Image.texture : null
                };
                if (hasPoints)
                {
                    foreach (SettlementPointArt point in art.Points)
                    {
                        if (point == null || string.IsNullOrEmpty(point.ActionId))
                            continue;
                        SettlementActionDefinition action = profile.Actions?.Find(a => a != null && a.Id == point.ActionId);
                        village.Points.Add(new ExplorationVillagePoint
                        {
                            Id = "pt." + point.ActionId,
                            Title = action != null && !string.IsNullOrEmpty(action.Label) ? action.Label : point.ActionId,
                            Position = point.Position,
                            ActionId = point.ActionId
                        });
                    }
                }
                exploration.villages.Add(village);
                created++;
            }
            if (created > 0)
            {
                EditorUtility.SetDirty(exploration);
                AssetDatabase.SaveAssets();
            }
            return created;
        }
    }
}
