using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KingdomSurvival.SettlementDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.ItemDatabase.Editor
{
    // Импорт «Каталога предметов» (28.11.2026, KingdomSurvival_Item_Catalog_RU.html):
    // данные — Catalog/ItemCatalog_2026-11-28.json, иконки — Icons/Catalog.
    // Повторный запуск безопасен: записи, уже лежащие в Базе предметов, не
    // перезаписываются (правки автора сохраняются), иконка ставится только в
    // пустое поле, строка ассортимента добавляется, только если её нет.
    public static class ItemCatalogImport
    {
        public const string DataPath = "Assets/_Project/ItemDatabase/Editor/Catalog/ItemCatalog_2026-11-28.json";
        public const string IconFolder = "Assets/_Project/ItemDatabase/Icons/Catalog";

        [Serializable]
        private sealed class ExistingEntry
        {
            public string Id = string.Empty;
            public string Icon = string.Empty;
            public bool TwoHanded;
        }

        [Serializable]
        private sealed class AddedEntry
        {
            public string Id = string.Empty;
            public string Name = string.Empty;
            public string Description = string.Empty;
            public string Kind = string.Empty;
            public bool TwoHanded;
            public string[] UnitTypes = new string[0];
            public StatModifier Modifier;
            public int Price;
            public bool CanBuy;
            public bool CanSell;
            public bool Unique;
            public string Icon = string.Empty;
            public string[] Tags = new string[0];
            public string AuthorNotes = string.Empty;
            public string Merchant = string.Empty;
        }

        [Serializable]
        private sealed class CatalogData
        {
            public List<ExistingEntry> existing = new List<ExistingEntry>();
            public List<AddedEntry> added = new List<AddedEntry>();
        }

        [MenuItem("Kingdom Survival/Импорт/Каталог предметов (28.11.2026)")]
        public static void ImportFromMenu()
        {
            string report = Import();
            EditorUtility.DisplayDialog("Каталог предметов", report, "OK");
        }

        // Для -executeMethod.
        public static void ImportBatch()
        {
            Debug.Log("[ItemCatalogImport] " + Import());
        }

        public static string Import()
        {
            CatalogData data = JsonUtility.FromJson<CatalogData>(File.ReadAllText(DataPath, Encoding.UTF8));
            PrepareIcons();

            ItemDatabaseAsset database = ItemDatabaseBootstrap.LoadOrCreate();
            Undo.RecordObject(database, "Импорт каталога предметов");
            int added = 0, iconsSet = 0, twoHanded = 0, skipped = 0;

            foreach (ExistingEntry entry in data.existing)
            {
                ItemDatabaseEntry target = database.Find(entry.Id);
                if (target == null)
                {
                    skipped++;
                    continue;
                }
                if (target.Icon == null && TrySetIcon(target, entry.Icon))
                    iconsSet++;
                if (entry.TwoHanded && target.Data.Kind == ItemKind.Weapon && !target.Data.TwoHanded)
                {
                    target.Data.TwoHanded = true;
                    twoHanded++;
                }
            }

            foreach (AddedEntry entry in data.added)
            {
                ItemDatabaseEntry target = database.Find(entry.Id);
                if (target != null)
                {
                    if (target.Icon == null && TrySetIcon(target, entry.Icon))
                        iconsSet++;
                    continue;
                }
                target = new ItemDatabaseEntry
                {
                    Data = new ItemDefinition
                    {
                        Id = entry.Id,
                        Name = entry.Name,
                        Description = entry.Description,
                        Kind = (ItemKind)Enum.Parse(typeof(ItemKind), entry.Kind),
                        TwoHanded = entry.TwoHanded,
                        UnitTypes = entry.UnitTypes ?? new string[0],
                        Modifier = entry.Modifier,
                        Price = entry.Price,
                        CanBuy = entry.CanBuy,
                        CanSell = entry.CanSell,
                        Unique = entry.Unique,
                        Tags = entry.Tags ?? new string[0]
                    },
                    AuthorNotes = entry.AuthorNotes
                };
                TrySetIcon(target, entry.Icon);
                database.items.Add(target);
                added++;
            }
            EditorUtility.SetDirty(database);

            int stock = AddMerchantStock(data.added);
            AssetDatabase.SaveAssets();
            ItemDatabaseRuntime.Apply(database);

            return "Новых вещей: " + added + ", иконок поставлено: " + iconsSet + ", отмечено двуручных: " + twoHanded +
                   ", строк ассортимента: " + stock + (skipped > 0 ? ", не найдено в базе: " + skipped : string.Empty) + ".";
        }

        // Иконки: спрайт UI, sRGB, альфа как прозрачность, без мип-карт.
        private static void PrepareIcons()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { IconFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                    continue;
                bool ready = importer.textureType == TextureImporterType.Sprite &&
                             importer.spriteImportMode == SpriteImportMode.Single &&
                             importer.alphaIsTransparency && !importer.mipmapEnabled && importer.sRGBTexture;
                if (ready)
                    continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.sRGBTexture = true;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 256;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
        }

        private static bool TrySetIcon(ItemDatabaseEntry entry, string file)
        {
            if (string.IsNullOrEmpty(file))
                return false;
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(IconFolder + "/" + file);
            if (sprite == null)
                return false;
            entry.Icon = sprite;
            return true;
        }

        // Покупные вещи — в ассортимент торговца по месту из каталога.
        private static int AddMerchantStock(List<AddedEntry> entries)
        {
            SettlementDatabaseAsset settlements = AssetDatabase.LoadAssetAtPath<SettlementDatabaseAsset>(SettlementDatabaseAsset.AssetPath);
            if (settlements == null)
                return 0;
            Undo.RecordObject(settlements, "Импорт каталога предметов: ассортимент");
            Dictionary<string, MerchantDefinition> merchants = new Dictionary<string, MerchantDefinition>(StringComparer.Ordinal);
            foreach (SettlementProfileEntry profile in settlements.profiles)
            {
                if (profile?.Data?.Merchants == null)
                    continue;
                foreach (MerchantDefinition merchant in profile.Data.Merchants)
                {
                    if (merchant != null && !string.IsNullOrEmpty(merchant.Id) && !merchants.ContainsKey(merchant.Id))
                        merchants[merchant.Id] = merchant;
                }
            }

            int addedLines = 0;
            foreach (AddedEntry entry in entries)
            {
                if (string.IsNullOrEmpty(entry.Merchant) || !merchants.TryGetValue(entry.Merchant, out MerchantDefinition merchant))
                    continue;
                if (merchant.Stock.Exists(line => line != null && line.ItemId == entry.Id))
                    continue;
                merchant.Stock.Add(new MerchantStockDefinition { ItemId = entry.Id, TargetCount = 1 });
                addedLines++;
            }
            if (addedLines > 0)
                EditorUtility.SetDirty(settlements);
            return addedLines;
        }
    }
}
