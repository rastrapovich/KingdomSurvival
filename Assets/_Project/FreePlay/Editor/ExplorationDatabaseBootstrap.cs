using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.FreePlay.Editor
{
    // Текстовое исследование: база видов мест, пулов и строк заводится из
    // значений модуля содержания (Старая шахта, Брошенный лагерь, пулы шахт,
    // пещер и стоянок). Дальше она правится в окне «Исследование места»;
    // засев только добавляет недостающее и никогда не перезаписывает правленое.
    [InitializeOnLoad]
    public static class ExplorationDatabaseBootstrap
    {
        static ExplorationDatabaseBootstrap()
        {
            EditorApplication.delayCall += () => EnsureAsset();
        }

        // Для -executeMethod.
        public static void EnsureAssetBatch() => EnsureAsset();

        public static List<string> EnsureAsset()
        {
            List<string> added = new List<string>();
            ExplorationDatabaseAsset asset = AssetDatabase.LoadAssetAtPath<ExplorationDatabaseAsset>(ExplorationDatabaseAsset.AssetPath);
            bool created = asset == null;
            if (created)
                asset = ScriptableObject.CreateInstance<ExplorationDatabaseAsset>();

            AddScheme(asset, FreePlayMineExploration.CreateScheme(), added);
            AddScheme(asset, FreePlayCampExploration.CreateScheme(), added);
            foreach (ExplorationSchemeDefinition kind in FreePlayPlaceKinds.CreateKinds())
                AddScheme(asset, kind, added);
            foreach ((string id, string name) in ExplorationPools.Known)
            {
                if (!asset.pools.Exists(pool => pool != null && pool.Id == id))
                {
                    asset.pools.Add(new ExplorationPoolDefinition { Id = id, Name = name });
                    added.Add(id);
                }
            }
            List<ExplorationSituationDefinition> rows = new List<ExplorationSituationDefinition>();
            rows.AddRange(FreePlayMineExploration.CreateSituations());
            rows.AddRange(FreePlayExplorationPools.Mine());
            rows.AddRange(FreePlayExplorationPools.Cave());
            rows.AddRange(FreePlayCampExploration.CreateSituations());
            rows.AddRange(FreePlayExplorationPools.Camp());
            AddPoolRows(asset, rows, added);

            if (created)
                AssetDatabase.CreateAsset(asset, ExplorationDatabaseAsset.AssetPath);
            if (created || added.Count > 0)
            {
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
                Debug.Log("Исследование места: в базу добавлено — " + string.Join(", ", added) + ".");
            }
            return added;
        }

        private static void AddScheme(ExplorationDatabaseAsset asset, ExplorationSchemeDefinition scheme, List<string> added)
        {
            if (asset.FindScheme(scheme.Id) != null)
                return;
            asset.schemes.Add(scheme);
            added.Add(scheme.Id);
        }

        // Пул заводится целиком, пока в базе нет ни одной его строки: удалённая
        // автором строка правленого пула не возвращается.
        private static void AddPoolRows(ExplorationDatabaseAsset asset, List<ExplorationSituationDefinition> rows, List<string> added)
        {
            HashSet<string> editedPools = new HashSet<string>();
            foreach (ExplorationSituationDefinition existing in asset.situations)
            {
                if (existing != null)
                    editedPools.Add(existing.LocationId);
            }
            foreach (ExplorationSituationDefinition row in rows)
            {
                if (editedPools.Contains(row.LocationId) || asset.situations.Exists(item => item != null && item.Id == row.Id))
                    continue;
                asset.situations.Add(row);
                added.Add(row.Id);
            }
        }
    }
}
