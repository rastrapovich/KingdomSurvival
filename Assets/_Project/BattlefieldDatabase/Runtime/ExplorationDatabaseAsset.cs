using System.Collections.Generic;
using UnityEngine;

namespace KingdomSurvival.BattlefieldDatabase
{
    // Текстовое исследование места (бриф 30.11.2026): схемы мест (этапы,
    // связи, координаты на рисунке, действия) и таблица «Ситуации
    // исследования». Правится в окне «Исследование места» (действие «Схема и
    // ситуации исследования…» в Базе локаций). Записи заменяют значения по
    // умолчанию модуля содержания с тем же ID; компоновку экрана правит
    // UI Конструктор (экран «Исследование места»).
    [CreateAssetMenu(fileName = "KingdomSurvivalExploration", menuName = "Kingdom Survival/Исследование места")]
    public sealed class ExplorationDatabaseAsset : ScriptableObject
    {
        public const string ResourcesPath = "BattlefieldDatabase/KingdomSurvivalExploration";
        public const string AssetPath = "Assets/_Project/BattlefieldDatabase/Resources/BattlefieldDatabase/KingdomSurvivalExploration.asset";

        public List<ExplorationSchemeDefinition> schemes = new List<ExplorationSchemeDefinition>();
        public List<ExplorationSituationDefinition> situations = new List<ExplorationSituationDefinition>();

        public ExplorationSchemeDefinition FindScheme(string id) => schemes?.Find(item => item != null && item.Id == id);

        // Подставить правленые записи в каталог ядра (при запуске игры).
        public static void ApplyToCatalog()
        {
            ExplorationDatabaseAsset asset = Resources.Load<ExplorationDatabaseAsset>(ResourcesPath);
            ExplorationCatalog.SetOverrides(asset != null ? asset.schemes : null, asset != null ? asset.situations : null);
        }

        // Рисунок места: Resources по пути схемы; нет — null (технический фон).
        public static Texture2D LoadBackground(ExplorationSchemeDefinition scheme)
        {
            return scheme != null && !string.IsNullOrWhiteSpace(scheme.BackgroundResource)
                ? Resources.Load<Texture2D>(scheme.BackgroundResource)
                : null;
        }
    }
}
