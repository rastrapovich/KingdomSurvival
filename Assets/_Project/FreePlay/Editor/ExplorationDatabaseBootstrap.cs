using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.FreePlay.Editor
{
    // Текстовое исследование: база схем и «Ситуаций исследования» заводится
    // один раз из значений модуля содержания (Старая шахта, пример
    // «Брошенный лагерь»). Дальше она правится в окне «Исследование места»;
    // засев только добавляет недостающие схемы и строки и никогда не
    // перезаписывает правленые.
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

            AddMissing(asset, FreePlayMineExploration.CreateScheme(), FreePlayMineExploration.CreateSituations(), added);
            AddMissing(asset, FreePlayCampExploration.CreateScheme(), FreePlayCampExploration.CreateSituations(), added);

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

        private static void AddMissing(ExplorationDatabaseAsset asset, ExplorationSchemeDefinition scheme,
            List<ExplorationSituationDefinition> situations, List<string> added)
        {
            bool newScheme = asset.FindScheme(scheme.Id) == null;
            if (newScheme)
            {
                asset.schemes.Add(scheme);
                added.Add(scheme.Id);
            }
            // Строки нового места заводятся целиком; у правленого места
            // удалённая автором строка не возвращается.
            if (!newScheme)
                return;
            foreach (ExplorationSituationDefinition situation in situations)
            {
                if (asset.situations.Exists(item => item != null && item.Id == situation.Id))
                    continue;
                asset.situations.Add(situation);
                added.Add(situation.Id);
            }
        }
    }
}
