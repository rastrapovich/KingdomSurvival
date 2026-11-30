using System.Collections.Generic;
using UnityEngine;

namespace KingdomSurvival.BattlefieldDatabase
{
    // Картинка точки (строки пула): показывается в карточке окна и в окне
    // рассказчика после «Исследовать». Хранится здесь, а не в ядре: ядро без Unity.
    [System.Serializable]
    public sealed class ExplorationPictureEntry
    {
        public string SituationId = string.Empty;
        public Texture2D Picture;
    }

    // Текстовое исследование места: виды мест (рисунок, места карты, пулы,
    // число точек), общие пулы и их строки, рассказчик (имя и портрет окна).
    // Правится в окне «Исследование места» (и кнопкой в Базе локаций). Записи
    // заменяют значения по умолчанию модуля содержания с тем же ID; композицию
    // рисунка правит UI Конструктор (экран «Исследование места»), окно
    // справа — экран «Диалог».
    [CreateAssetMenu(fileName = "KingdomSurvivalExploration", menuName = "Kingdom Survival/Исследование места")]
    public sealed class ExplorationDatabaseAsset : ScriptableObject
    {
        public const string ResourcesPath = "BattlefieldDatabase/KingdomSurvivalExploration";
        public const string AssetPath = "Assets/_Project/BattlefieldDatabase/Resources/BattlefieldDatabase/KingdomSurvivalExploration.asset";

        public List<ExplorationSchemeDefinition> schemes = new List<ExplorationSchemeDefinition>();
        public List<ExplorationPoolDefinition> pools = new List<ExplorationPoolDefinition>();
        public List<ExplorationSituationDefinition> situations = new List<ExplorationSituationDefinition>();
        // Окно рассказчика при исследовании.
        public string narratorName = "Рассказчик";
        public Sprite narratorPortrait;
        public List<ExplorationPictureEntry> pictures = new List<ExplorationPictureEntry>();

        public Texture2D PictureOf(string situationId) =>
            pictures?.Find(entry => entry != null && entry.SituationId == situationId)?.Picture;

        public void SetPicture(string situationId, Texture2D picture)
        {
            pictures.RemoveAll(entry => entry == null || entry.SituationId == situationId);
            if (picture != null)
                pictures.Add(new ExplorationPictureEntry { SituationId = situationId, Picture = picture });
        }

        public ExplorationSchemeDefinition FindScheme(string id) => schemes?.Find(item => item != null && item.Id == id);

        public static ExplorationDatabaseAsset Load() => Resources.Load<ExplorationDatabaseAsset>(ResourcesPath);

        // Подставить правленые записи в каталог ядра (при запуске игры).
        public static void ApplyToCatalog()
        {
            ExplorationDatabaseAsset asset = Load();
            ExplorationCatalog.SetOverrides(asset != null ? asset.schemes : null, asset != null ? asset.situations : null);
            ExplorationPools.SetOverrides(asset != null ? asset.pools : null);
        }

        // Рисунок места: Resources по пути вида; нет — null (сплошной фон).
        public static Texture2D LoadBackground(ExplorationSchemeDefinition scheme)
        {
            return scheme != null && !string.IsNullOrWhiteSpace(scheme.BackgroundResource)
                ? Resources.Load<Texture2D>(scheme.BackgroundResource)
                : null;
        }
    }
}
