using UnityEngine;

namespace KingdomSurvival.WorldMapVisual
{
    // Кэширующий загрузчик активной темы карты, по образцу
    // DialogueDatabaseRuntime. Пока ассет KingdomSurvivalWorldMapDatabase не
    // создан в Resources, LoadActiveTheme возвращает null — вызывающий код
    // обязан аккуратно работать без темы (см. PrototypeUIController.WorldMap.cs).
    public static class WorldMapVisualRuntime
    {
        private static WorldMapDatabaseAsset cachedDatabase;
        private static bool attemptedLoad;

        public static WorldMapDatabaseAsset LoadDatabase()
        {
            if (!attemptedLoad)
            {
                cachedDatabase = Resources.Load<WorldMapDatabaseAsset>(
                    WorldMapDatabaseAsset.ResourcesPath);
                attemptedLoad = true;
            }

            return cachedDatabase;
        }

        // Канон v1.58 §9.9: генератор карты свободной игры из базы карты.
        public static WorldMapGeneratorAsset LoadGenerator()
        {
            WorldMapDatabaseAsset database = LoadDatabase();
            return database != null ? database.Generator : null;
        }

        // 12Ф: авторская карта свободной игры (Редактор карты).
        public static AuthoredWorldMapAsset LoadAuthoredMap() =>
            Resources.Load<AuthoredWorldMapAsset>(AuthoredWorldMapAsset.ResourcesPath);

        // Карта новой партии: всегда авторская. Нет ассета — ровная открытая
        // равнина по умолчанию (не откат к генератору).
        public static GeneratedWorldMap BuildFreePlayMap(int seed)
        {
            AuthoredWorldMapAsset asset = LoadAuthoredMap();
            AuthoredWorldMapData data = asset != null ? asset.Data : AuthoredWorldMapData.CreateDefault();
            // 12Ф-6: генератор заселяет карту автора (группы, звери, существа).
            WorldMapGeneratorAsset generator = LoadGenerator();
            return AuthoredWorldMapStories.BuildPopulated(data, seed, generator != null ? generator.Settings : null);
        }

        // «▶ Играть на этой карте» (Редактор карты): флаг переживает
        // перезагрузку домена при входе в Play Mode и снимается при чтении.
        public const string EditorQuickStartKey = "KingdomSurvival.AuthoredMap.QuickStart";

        public static bool ConsumeEditorQuickStart()
        {
#if UNITY_EDITOR
            if (!UnityEditor.SessionState.GetBool(EditorQuickStartKey, false))
                return false;
            UnityEditor.SessionState.EraseBool(EditorQuickStartKey);
            return true;
#else
            return false;
#endif
        }

        public static WorldMapVisualTheme LoadActiveTheme()
        {
            WorldMapDatabaseAsset database = LoadDatabase();
            return database != null ? database.ActiveTheme : null;
        }

        public static WorldMapLocationDefinition FindLocation(string locationId)
        {
            WorldMapDatabaseAsset database = LoadDatabase();
            return database != null ? database.FindLocation(locationId) : null;
        }

        // 12И: настройки прямого управления героем (темп, местность, герой, камера).
        public static WorldMapMovementSettingsAsset LoadMovementSettings()
        {
            if (!attemptedMovementLoad)
            {
                cachedMovementSettings = Resources.Load<WorldMapMovementSettingsAsset>(
                    WorldMapMovementSettingsAsset.ResourcesPath);
                attemptedMovementLoad = true;
            }

            return cachedMovementSettings;
        }

        // Ядро получает правила из ассета; без ассета остаются значения ядра.
        public static void ApplyMovementRules()
        {
            WorldMapMovementSettingsAsset settings = LoadMovementSettings();
            if (settings != null)
                settings.ApplyToCore();
            // Бриф «Живое население»: радиусы, ритм и пресеты групп мира —
            // из секции «Население и угрозы» ассета генератора.
            WorldMapGeneratorAsset generator = LoadGenerator();
            if (generator != null && generator.Settings != null)
                WorldPopulationRules.Current = (generator.Settings.Population ?? WorldPopulationSettings.CreateDefault()).Clone();
        }

        // Для EditMode-тестов/Editor-превью, где кэш между сценариями мешает.
        public static void ClearCache()
        {
            cachedDatabase = null;
            attemptedLoad = false;
            cachedMovementSettings = null;
            attemptedMovementLoad = false;
        }

        private static WorldMapMovementSettingsAsset cachedMovementSettings;
        private static bool attemptedMovementLoad;
    }
}
