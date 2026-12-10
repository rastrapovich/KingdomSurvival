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
        // Кадр в окне рассказчика: точка картинки в центре рамки (доли, Y вниз)
        // и приближение (1 — картинка заполняет рамку целиком).
        public Vector2 Focus = new Vector2(0.5f, 0.5f);
        public float Zoom = 1f;
        // Кадр той же картинки как фона места (колонка рисунка до окна диалога).
        public Vector2 BackgroundFocus = new Vector2(0.5f, 0.5f);
        public float BackgroundZoom = 1f;

        // Где лежит картинка внутри рамки (в координатах рамки): заполняет её
        // без пустых краёв, нужная точка — как можно ближе к центру.
        public static Rect Crop(Vector2 frame, Vector2 image, Vector2 focus, float zoom)
        {
            if (frame.x <= 0f || frame.y <= 0f || image.x <= 0f || image.y <= 0f)
                return new Rect(Vector2.zero, frame);
            float scale = Mathf.Max(frame.x / image.x, frame.y / image.y) * Mathf.Max(1f, zoom);
            Vector2 size = image * scale;
            float x = Mathf.Clamp(frame.x / 2f - focus.x * size.x, frame.x - size.x, 0f);
            float y = Mathf.Clamp(frame.y / 2f - focus.y * size.y, frame.y - size.y, 0f);
            return new Rect(x, y, size.x, size.y);
        }
    }

    // Картинки пула: фон места (рисунок слева); у входа та же картинка — в
    // окне рассказчика по своему кадру. Игра выбирает случайно, но устойчиво
    // для партии и места.
    [System.Serializable]
    public sealed class ExplorationPoolPictures
    {
        // ID набора картинок (не пула встреч: у пещер и нор пул встреч может
        // быть общим, а картинки — разные).
        public string PoolId = string.Empty;
        public string Name = string.Empty;
        public List<ExplorationPictureEntry> Pictures = new List<ExplorationPictureEntry>();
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
        // 06.12.2026: вид места «Деревня» (ExplorationVillages).
        public List<ExplorationVillageEntry> villages = new List<ExplorationVillageEntry>();
        // Окно рассказчика при исследовании.
        public const string DefaultNarratorName = "Рассказчик";
        public string narratorName = DefaultNarratorName;
        public Sprite narratorPortrait;

        public string NarratorDisplayName => string.IsNullOrWhiteSpace(narratorName) ? DefaultNarratorName : narratorName;
        public List<ExplorationPictureEntry> pictures = new List<ExplorationPictureEntry>();
        public List<ExplorationPoolPictures> poolPictures = new List<ExplorationPoolPictures>();

        public ExplorationPoolPictures PoolPictures(string poolId, bool create = false)
        {
            ExplorationPoolPictures found = poolPictures?.Find(item => item != null && item.PoolId == poolId);
            if (found == null && create)
            {
                found = new ExplorationPoolPictures { PoolId = poolId };
                poolPictures.Add(found);
            }
            return found;
        }

        // Наборы картинок по умолчанию (ID шахт, пещер, стоянок и руин совпадают
        // с пулами встреч — уже загруженные картинки остаются в своих наборах).
        public static readonly (string Id, string Name)[] DefaultPictureSets =
        {
            (ExplorationPools.Mine, "Шахты"), (ExplorationPools.Cave, "Пещеры"), ("pics.burrow", "Норы"),
            (ExplorationPools.Camp, "Стоянки"), ("pics.bivouac", "Лагеря"),
            (ExplorationPools.Ruins, "Руины"), ("pics.yard", "Брошенные дворы")
        };

        public List<(string Id, string Name)> PictureSets()
        {
            List<(string Id, string Name)> result = new List<(string, string)>();
            foreach ((string id, string name) in DefaultPictureSets)
            {
                ExplorationPoolPictures stored = PoolPictures(id);
                result.Add((id, stored != null && !string.IsNullOrWhiteSpace(stored.Name) ? stored.Name : name));
            }
            foreach (ExplorationPoolPictures stored in poolPictures ?? new List<ExplorationPoolPictures>())
            {
                if (stored != null && !string.IsNullOrEmpty(stored.PoolId) && !result.Exists(item => item.Id == stored.PoolId))
                    result.Add((stored.PoolId, string.IsNullOrWhiteSpace(stored.Name) ? stored.PoolId : stored.Name));
            }
            return result;
        }

        private static int Pick(string key, int count) => (int)(SettlementService.StableHash(key) % (uint)count);

        // Фон места партии: случайная картинка пулов вида (вместе с её кадром
        // для окна рассказчика у входа); нет — рисунок вида.
        public ExplorationPictureEntry BackgroundEntryFor(ExplorationSchemeDefinition scheme, string key)
        {
            List<ExplorationPictureEntry> all = new List<ExplorationPictureEntry>();
            List<string> sets = scheme != null && scheme.PicturePoolIds != null && scheme.PicturePoolIds.Count > 0
                ? scheme.PicturePoolIds
                : scheme?.SharedPoolIds ?? new List<string>();
            foreach (string poolId in sets)
            {
                ExplorationPoolPictures pictures = PoolPictures(poolId);
                if (pictures != null)
                    all.AddRange(pictures.Pictures.FindAll(entry => entry != null && entry.Picture != null));
            }
            return all.Count > 0 ? all[Pick(key + ":background", all.Count)] : null;
        }

        public Texture2D BackgroundFor(ExplorationSchemeDefinition scheme, string key) =>
            BackgroundEntryFor(scheme, key)?.Picture ?? LoadBackground(scheme);

        // Картинка окна рассказчика у точки — только её собственная (картинки
        // пула идут на фон места и на вход, в точки не подмешиваются).
        public ExplorationPictureEntry NarratorPictureFor(string situationId) => PictureEntry(situationId);

        public Texture2D PictureOf(string situationId) =>
            pictures?.Find(entry => entry != null && entry.SituationId == situationId)?.Picture;

        public ExplorationPictureEntry PictureEntry(string situationId) =>
            pictures?.Find(entry => entry != null && entry.SituationId == situationId && entry.Picture != null);

        public void SetPicture(string situationId, Texture2D picture)
        {
            ExplorationPictureEntry existing = PictureEntry(situationId);
            pictures.RemoveAll(entry => entry == null || entry.SituationId == situationId);
            if (picture != null)
                pictures.Add(new ExplorationPictureEntry
                {
                    SituationId = situationId,
                    Picture = picture,
                    // Новая картинка — кадр с центра; та же — кадр сохраняется.
                    Focus = existing != null && existing.Picture == picture ? existing.Focus : new Vector2(0.5f, 0.5f),
                    Zoom = existing != null && existing.Picture == picture ? existing.Zoom : 1f
                });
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
