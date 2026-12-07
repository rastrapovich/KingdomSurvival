using System;
using System.Collections.Generic;
using KingdomSurvival.AnimationDatabase;
using KingdomSurvival.ArtAssets;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.UnitDatabase;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace KingdomSurvival.LocationRendering
{
    // ПР-12К (канон v1.54 §28.3): один рендерер места — для окна «База
    // локаций», тестовой сцены света и игры. Рисует рисунок места (или
    // заглушку по разметке местности), предметы художественной сборки со
    // светом и тенями и фигуры. Бой на месте идёт поверх той же картинки:
    // камера совмещает кадр арены на рисунке с полем боя на экране.
    // Не владеет сохранением и часами кампании.
    public sealed partial class LocationWorldRenderer : IDisposable, ILocationCanvasSource
    {
        public enum ActorKind { Party, Retinue, Enemy }

        // Как показать одного участника в этом кадре.
        public struct ActorFrame
        {
            public string Id;
            public string UnitTypeId;
            public ActorKind Kind;
            // Опора фигуры — точка рисунка места (пиксели, Y вниз).
            public Vector2 Pixel;
            // Направление взгляда на рисунке (Y вниз); ноль — прежнее.
            public Vector2 Direction;
            public bool Walking;
            public bool Wounded;
            // 07.12.2026: фигура героя — набор его стойки (HeroWeaponStances; пусто — стойка с мечом).
            public bool IsHero;
            public string AnimationStance;
        }

        private sealed class Placed
        {
            public LocationVisualObject Data;
            public Transform Anchor;
            // Рисунок основы; у составного ассета — ещё части (Images[0] == Image).
            public SpriteRenderer Image;
            public readonly List<SpriteRenderer> Images = new List<SpriteRenderer>();
            public readonly List<LocationResolvedPart> Parts = new List<LocationResolvedPart>();
            // Своя тень светящего предмета во все стороны (слои силуэта).
            public readonly List<SpriteRenderer> RadialShadows = new List<SpriteRenderer>();
            public LocationResolvedVisual Resolved;
            public Light2D Light;
            // Гнётся от прохода (слой раскидки с реакцией): рисунок — материалом
            // с поправкой, прогиб — в шейдере.
            public bool Bends;
            // Темп анимации экземпляра (раскидка вразнобой); 1 — как у ассета.
            public float AnimationSpeed = 1;
            // Просвечивание: сила круга у каждого закрытого человека (0..1, плавно)
            // и то, что уже записано в рисунки; запасной путь без шейдера —
            // непрозрачность всего предмета и исходная альфа рисунков.
            public readonly Dictionary<Actor, float> Holes = new Dictionary<Actor, float>();
            // Когда человек в последний раз был закрыт предметом (секунды рендерера).
            public readonly Dictionary<Actor, float> HoleSeen = new Dictionary<Actor, float>();
            public readonly Vector4[] HoleData = new Vector4[SeeThroughHoles];
            public bool HolesWritten;
            // Сколько слоёв затемнения на рисунках получили круги (слой мог появиться позже).
            public int HoleOverlays;
            public float SeeThroughLevel = 1;
            public readonly List<float> BaseAlpha = new List<float>();
            // Чужая тень солнца на рисунках (LocationWorldRenderer.SunShade):
            // у каждого рисунка — сетка тёмности по его площади и его прежний
            // материал (в тени рисунок идёт материалом с поправкой).
            public readonly List<ShadeMap> ShadeMaps = new List<ShadeMap>();
            public bool ShadeReady, ShadeStale;
            public Vector3 ShadeFoot;
        }

        private sealed class Actor
        {
            public string Id;
            public string UnitTypeId;
            public string AnimationStance;
            public Transform Anchor;
            public SpriteRenderer Image;
            public CreatureAnimationPlayer Player;
            public UnitDefinitionData Unit;
            public HexFacing Facing = HexFacing.East;
            // Опора ног в этом кадре — пиксели рисунка места.
            public Vector2 Pixel;
            public ActorKind Kind;
            public bool Seen;
            // Рост самой фигуры (мир, наибольший из показанных кадров) — мерка круга просвечивания.
            public float BodyHeight;
            // Затемнение от чужих теней солнца (белый — на свету) и его плавная сила 0..1.
            public Color Shade = Color.white;
            public float ShadeLevel;
        }

        // Высота фигуры в размерах клетки боя — как у поля боя.
        public const float FieldHeightInHexSizes = 1.35f;

        public GameObject Root { get; }
        public Camera Camera { get; }
        public Light2D GlobalLight { get; private set; }
        public LocalLocationGeometry Geometry { get; }
        public LocalLocationDefinition Location { get; }
        public LocationVisualDefinition Definition { get; }
        // Небо места: общий свет мира или своё.
        public LocationSky Sky { get; }
        public BattlefieldDefinitionData Field { get; }
        public float Hour { get; private set; } = 13;
        public RenderTexture Target { get; private set; }

        // Видимая область: центр и высота в пикселях рисунка.
        public Vector2 ViewCenter { get; private set; }
        public float ViewHeight { get; private set; }

        private readonly List<Placed> placed = new List<Placed>();
        private readonly Dictionary<string, Actor> actors = new Dictionary<string, Actor>(StringComparer.Ordinal);
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private readonly List<Light2D> suppressed = new List<Light2D>();
        private readonly Material lit, unlit;
        // ПР-12Р: тот же свет, плюс цвет экземпляра (тон, насыщенность, яркость).
        public const string AdjustShaderPath = "LocationRendering/LocationSpriteAdjust";
        private readonly Material adjustLit;
        // Деталь земли без поправки цвета: общий материал «как земля».
        private readonly Material adjustGround;
        private readonly MaterialPropertyBlock adjustBlock = new MaterialPropertyBlock();
        private static readonly int HsvId = Shader.PropertyToID("_KsHsv");
        private static readonly int LevelsId = Shader.PropertyToID("_KsLevels");
        private static readonly int LevelsOutId = Shader.PropertyToID("_KsLevelsOut");
        private static readonly int LightShareId = Shader.PropertyToID("_KsLight");
        private readonly CreatureAnimationDatabaseAsset animations;
        private readonly UnitDatabaseAsset units;
        private readonly Transform actorLayer;
        private Sprite placeholderActor;

        // world — общий свет мира; не задан — из Базы локаций.
        public LocationWorldRenderer(LocalLocationDefinition location, LocationVisualDefinition visual,
            BattlefieldDefinitionData field, Transform parent = null, LocationWorldLighting world = null)
        {
            Location = location ?? throw new ArgumentNullException(nameof(location));
            Definition = visual ?? new LocationVisualDefinition { LocationId = location.Id };
            Sky = new LocationSky(Definition, world ?? LocalLocationDatabaseAsset.LoadWorldLighting());
            Field = field;
            Geometry = new LocalLocationGeometry(location, field, LocationVisualGeometry.BlockedAreas(Definition, location));
            Root = new GameObject("Локация · " + location.DisplayName);
            if (parent != null) Root.transform.SetParent(parent, false);
            lit = Own(new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default")));
            unlit = Own(new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")));
            Shader adjust = Resources.Load<Shader>(AdjustShaderPath);
            if (adjust != null)
            {
                adjustLit = Own(new Material(adjust) { name = "Рисунок места · цвет" });
                adjustGround = Own(new Material(adjust) { name = "Рисунок места · деталь земли" });
                adjustGround.SetVector(LightShareId, LightShare(null, true));
            }
            Camera = Child("Камера").AddComponent<Camera>();
            Camera.orthographic = true;
            Camera.transform.localPosition = new Vector3(0, 0, -10);
            Camera.clearFlags = CameraClearFlags.SolidColor;
            // Без HDR: в буфере кадра есть альфа — тени на земле не складываются (LocationShadowResolve).
            Camera.allowHDR = false;
            Camera.backgroundColor = new Color(.035f, .045f, .04f);
            Camera.GetUniversalAdditionalCameraData().SetRenderer(0);
            Camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            GlobalLight = Child("Общий свет").AddComponent<Light2D>();
            GlobalLight.lightType = Light2D.LightType.Global;
            InitializeLighting();
            InitializeFrame();

            BuildGround();
            foreach (LocationVisualObject item in Definition.Objects) AddObject(item);
            BuildScatter();
            actorLayer = Child("Фигуры").transform;
            animations = Resources.Load<CreatureAnimationDatabaseAsset>(CreatureAnimationDatabaseAsset.ResourcesPath);
            units = Resources.Load<UnitDatabaseAsset>(UnitDatabaseAsset.ResourcesPath);
            ShowWhole();
            SetTime(13, 0);
        }

        public Vector2 CanvasSize => LocationVisualGeometry.CanvasSize(Location);

        // Размер клетки боя на рисунке (пиксели) — от него рост фигур.
        public float HexSizePixels => Field != null ? Geometry.ArenaHexSize : 40f;

        private T Own<T>(T value) where T : UnityEngine.Object { owned.Add(value); return value; }

        private GameObject Child(string name)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(Root.transform, false);
            return child;
        }

        private SpriteRenderer Image(GameObject target, Sprite sprite, bool fullbright)
        {
            SpriteRenderer renderer = target.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sharedMaterial = fullbright ? unlit : lit;
            return renderer;
        }

        // Рисунок места на весь размер рисунка; нет рисунка — заглушка по
        // разметке местности (камень, пол, осыпь, вода), чтобы стены были видны.
        // ПР-12О: земля из участков — по SpriteRenderer на участок в общей
        // системе координат места (LocationGroundLayout): один материал, слой
        // и порядок; шаг — размер участка без overscan, без наложения.
        private void BuildGround()
        {
            GameObject root = Child("Земля");
            groundPieces.Clear();
            bool tiled = Definition.Ground != null && Definition.Ground.IsTiled;
            foreach (LocationGroundLayout.Piece piece in LocationGroundLayout.Resolve(Definition, Location))
            {
                Sprite sprite = piece.Sprite;
                bool missing = sprite == null;
                if (missing) sprite = tiled ? MissingTileSprite() : TerrainPlaceholder();
                GameObject target = tiled ? new GameObject("Участок " + LocationGroundTile.KeyOf(piece.Column, piece.Row)) : root;
                if (tiled) target.transform.SetParent(root.transform, false);
                SpriteRenderer ground = Image(target, sprite, false);
                ground.sortingOrder = -30000;
                GroundPiece entry = new GroundPiece { Renderer = ground, Column = piece.Column, Row = piece.Row, Rect = piece.CanvasRect, Sprite = sprite, Missing = missing && tiled };
                groundPieces.Add(entry);
                PlaceGround(entry, sprite);
            }
            heightProblems.Clear();
            Height = LocationHeightField.Load(Definition.Ground, Location, heightProblems);
        }

        private sealed class GroundPiece
        {
            public SpriteRenderer Renderer;
            public int Column, Row;
            public Rect Rect;
            public Sprite Sprite;
            public bool Missing;
        }

        private readonly List<GroundPiece> groundPieces = new List<GroundPiece>();
        private readonly List<string> heightProblems = new List<string>();
        private Sprite missingTile;

        // Участок занимает свой прямоугольник рисунка места ровно: масштаб и
        // сдвиг из границ спрайта — точка опоры спрайта учитывается один раз.
        private void PlaceGround(GroundPiece piece, Sprite sprite)
        {
            Vector2 a = LocationVisualGeometry.PixelToWorld(Location, piece.Rect.min);
            Vector2 b = LocationVisualGeometry.PixelToWorld(Location, piece.Rect.max);
            Vector2 world = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(a.y - b.y));
            Bounds local = sprite.bounds;
            Vector2 scale = new Vector2(world.x / Mathf.Max(1e-6f, local.size.x), world.y / Mathf.Max(1e-6f, local.size.y));
            piece.Renderer.transform.localScale = new Vector3(scale.x, scale.y, 1);
            piece.Renderer.transform.localPosition = (a + b) / 2 - Vector2.Scale(local.center, scale);
        }

        // Участок без Color (частичный предпросмотр неполного экспорта).
        private Sprite MissingTileSprite()
        {
            if (missingTile != null) return missingTile;
            missingTile = MakeSprite(16, 16, (x, y) => ((int)(x * 4) + (int)(y * 4)) % 2 == 0 ? new Color(.45f, .08f, .12f) : new Color(.25f, .05f, .08f));
            missingTile.texture.filterMode = FilterMode.Point;
            return missingTile;
        }

        // Участки земли, их прямоугольники и пропуски (окно базы, проверки).
        public int GroundPieceCount => groundPieces.Count;
        public SpriteRenderer GroundRenderer(int column, int row) => groundPieces.Find(item => item.Column == column && item.Row == row)?.Renderer;
        public bool IsGroundPieceMissing(int column, int row) => groundPieces.Find(item => item.Column == column && item.Row == row)?.Missing ?? true;

        // Предпросмотр редактора: показать вместо Color другой рисунок участка
        // (нормали, высота) без света; null — вернуть Color под светом.
        public void ShowGroundOverride(Func<int, int, Sprite> sprite)
        {
            foreach (GroundPiece piece in groundPieces)
            {
                Sprite shown = sprite?.Invoke(piece.Column, piece.Row);
                // Нет нормали или высоты у участка — его Color, и под светом
                // (иначе Color застывал без смены суток).
                bool replaced = shown != null;
                if (!replaced) shown = piece.Sprite;
                piece.Renderer.sprite = shown;
                piece.Renderer.sharedMaterial = replaced ? unlit : lit;
                PlaceGround(piece, shown);
            }
        }

        // ------------------------------------------------------------------
        // Высота земли (ПР-12О)
        // ------------------------------------------------------------------

        // Сервис высоты места; null — у места нет данных высоты.
        public LocationHeightField Height { get; private set; }
        public IReadOnlyList<string> HeightProblems => heightProblems;

        // Высота под точкой мира (позиция ног). Корень места может быть сдвинут:
        // перевод через InverseTransformPoint, а не «начало мира = ноль».
        public bool TrySampleHeight(Vector3 worldFootPosition, out HeightSample sample, bool nearest = false)
        {
            if (Height == null)
            {
                sample = HeightSample.Invalid("У места нет карты высот.");
                return false;
            }
            Vector3 local = Root.transform.InverseTransformPoint(worldFootPosition);
            return Height.TrySampleCanvas(LocationVisualGeometry.WorldToPixel(Location, local), out sample, nearest);
        }

        // Высота под точкой рисунка места (пиксели, Y вниз).
        public bool TrySampleHeightAtPixel(Vector2 pixel, out HeightSample sample, bool nearest = false)
        {
            if (Height == null)
            {
                sample = HeightSample.Invalid("У места нет карты высот.");
                return false;
            }
            return Height.TrySampleCanvas(pixel, out sample, nearest);
        }

        // Высота под ногами фигуры: опора — логический якорь (Anchor), а не
        // спрайт: кадр анимации и сдвиг рисунка точку земли не меняют.
        public bool TrySampleActorHeight(string actorId, out HeightSample sample)
        {
            if (actorId == null || !actors.TryGetValue(actorId, out Actor actor))
            {
                sample = HeightSample.Invalid("Фигуры нет в месте.");
                return false;
            }
            return TrySampleHeight(actor.Anchor.position, out sample);
        }

        private Sprite TerrainPlaceholder()
        {
            WorldMapTerrainLayer layer = Location.CreateTerrainLayer();
            Vector2 canvas = CanvasSize;
            int width = Mathf.Clamp(Mathf.RoundToInt(canvas.x / 8), 8, 512);
            int height = Mathf.Clamp(Mathf.RoundToInt(canvas.y / 8), 8, 512);
            bool empty = layer.IsEmpty;
            Texture2D texture = Own(new Texture2D(width, height, TextureFormat.RGBA32, false));
            texture.name = "Техническая заглушка места";
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            Color[] colors = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    double px = (x + .5) / width * canvas.x;
                    double py = (1 - (y + .5) / height) * canvas.y;
                    colors[y * width + x] = empty ? new Color(.40f, .43f, .34f) : TerrainColor(layer.GetAtPixel(px, py));
                }
            }
            texture.SetPixels(colors);
            texture.Apply();
            return Own(Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 100));
        }

        public static Color TerrainColor(WorldMapGameplayTerrainType terrain)
        {
            switch (terrain)
            {
                case WorldMapGameplayTerrainType.Cliffs: return new Color(.10f, .095f, .09f);
                case WorldMapGameplayTerrainType.Mountains: return new Color(.22f, .21f, .20f);
                case WorldMapGameplayTerrainType.Hills: return new Color(.36f, .31f, .24f);
                case WorldMapGameplayTerrainType.Road: return new Color(.40f, .35f, .27f);
                case WorldMapGameplayTerrainType.Trail: return new Color(.33f, .29f, .23f);
                case WorldMapGameplayTerrainType.Field: return new Color(.36f, .38f, .22f);
                case WorldMapGameplayTerrainType.Forest: return new Color(.17f, .24f, .14f);
                case WorldMapGameplayTerrainType.Swamp: return new Color(.20f, .24f, .18f);
                case WorldMapGameplayTerrainType.Water: return new Color(.12f, .20f, .27f);
                default: return new Color(.27f, .24f, .20f);
            }
        }

        // ПР-12Н: предмет — прямой рисунок или запись Базы ассетов (ракурс,
        // части, опора и основание ракурса); оба пути проходят через
        // LocationVisualResolver, поэтому окно базы, тест, игра и бой на месте
        // показывают одно и то же.
        private void AddObject(LocationVisualObject item)
        {
            if (item == null || item.Hidden) return;
            Transform anchor = Child(item.Name).transform;
            anchor.localPosition = LocationVisualGeometry.ToWorld(Location, item.Position);
            Placed entry = new Placed { Data = item, Anchor = anchor };
            placed.Add(entry);
            BuildObjectArt(entry, null);
            entry.Light = item.Light.Enabled ? CreateLight(anchor, item.Light) : null;
        }

        private void BuildObjectArt(Placed entry, string variantId)
        {
            LocationVisualObject item = entry.Data;
            Transform anchor = entry.Anchor;
            LocationResolvedVisual resolved = LocationVisualResolver.Resolve(item, variantId);
            entry.Resolved = resolved;
            if (item.LightOnly) return;
            for (int i = 0; i < resolved.Parts.Count; i++)
            {
                LocationResolvedPart part = resolved.Parts[i];
                GameObject imageObject = new GameObject(i == 0 ? "Рисунок" : "Часть · " + part.Name);
                imageObject.transform.SetParent(anchor, false);
                Sprite sprite = part.Sprite;
                bool fullbright = false;
                if (sprite == null)
                {
                    LocationPlaceholder kind = resolved.FromAsset ? LocationPlaceholder.Crate : item.Placeholder;
                    sprite = PlaceholderSprite(kind);
                    fullbright = kind == LocationPlaceholder.Fire;
                }
                SpriteRenderer image = Image(imageObject, sprite, fullbright);
                // Ассет без рисунка — заметная заглушка, а не «ящик».
                if (part.Placeholder && resolved.FromAsset) image.color = new Color(1, .45f, .75f);
                else if (!fullbright) ApplyColor(image, resolved.ColorAdjust, resolved, LitAsGround(part.Band), entry.Bends || resolved.SeeThrough);
                Fit(image, part.Height, part.Pivot, resolved.FlipX, Vector2.zero, resolved.Stretch, resolved.Rotation);
                if (entry.Bends)
                {
                    // Запас под прогиб: верхушка у края кадра не исчезает раньше времени.
                    Bounds bounds = image.localBounds;
                    bounds.Expand(new Vector3(bounds.size.y, bounds.size.y, 0) * (LocationScatterReaction.MaxBend + LocationScatterReaction.MaxPress) * 2);
                    image.localBounds = bounds;
                }
                image.sortingOrder = LocationVisualGeometry.SortOrder(part.Band, anchor.localPosition.y, part.OrderOffset);
                entry.Images.Add(image);
                entry.BaseAlpha.Add(image.color.a);
                entry.ShadeMaps.Add(new ShadeMap { Material = image.sharedMaterial });
                entry.Parts.Add(part);
                if (i == 0) entry.Image = image;
                // Тень от солнца — силуэт, от огня — контур (каждая своей галочкой).
                if (part.ProjectsShadow || part.ProjectsFireShadow)
                    // Предмет со своим светом свой огонь не перекрывает (источник внутри контура).
                    AddCaster(anchor, image, part.ShadowSprite, part.ShadowHeight, part.ShadowPivot, resolved.FlipX, resolved.ShadowLength, null,
                        contour: part.ProjectsFireShadow && !item.Light.Enabled, sun: part.ProjectsShadow, footprint: OcclusionFootprint(resolved), occlusion: !item.Light.Enabled);
            }
            if (item.Light.Enabled && item.Light.OwnRadialShadow) BuildRadialShadows(entry);
            if (resolved.OccludesLight)
            {
                // Форма у основания, независимая от рисунка и его прозрачных полей.
                // URP 17.6 не предоставляет runtime-setter контура. Используем
                // обычный авторский prefab с единичным основанием, масштабируем его.
                // Основание кистью — по прямоугольнику на каждую полосу клеток
                // маски (а не один по её габаритам): свет закрывает только
                // нарисованная опора.
                GameObject template = Resources.Load<GameObject>("LocationRendering/GroundShadowCaster");
                List<Rect> shape = OcclusionFootprint(resolved);
                if (template != null && shape != null)
                    foreach (Rect cell in shape)
                    {
                        GameObject shadow = UnityEngine.Object.Instantiate(template, anchor, false);
                        shadow.name = "Перекрытие света";
                        shadow.transform.localPosition = cell.center;
                        shadow.transform.localScale = new Vector3(cell.width, cell.height, 1);
                    }
            }
        }

        // Основание предмета для окклюзии (от опоры, единицы мира): кистью —
        // клетки, иначе прямоугольник; нет основания — null.
        private static List<Rect> OcclusionFootprint(LocationResolvedVisual resolved)
        {
            // Форма ассета: своё основание экземпляра (проходимость) окклюзию и
            // перекрытие света не меняет — иначе под камнем вставал прямоугольник.
            if (resolved.ShapeCells != null) return resolved.ShapeCells.Count > 0 ? resolved.ShapeCells : null;
            if (resolved.FootprintCells != null && resolved.FootprintCells.Count > 0) return resolved.FootprintCells;
            Vector2 size = resolved.FootprintSize;
            if (size.x < .01f || size.y < .01f) return null;
            return new List<Rect> { new Rect(resolved.FootprintOffset - size / 2, size) };
        }

        // Снять рисунки, тени и перекрытие света предмета (свет и опора остаются).
        private void ClearObjectArt(Placed entry)
        {
            casterVersion++;
            casters.RemoveAll(caster =>
            {
                if (caster.Anchor != entry.Anchor) return false;
                foreach (SpriteRenderer shadow in caster.Shadows)
                    if (shadow != null) Destroy(shadow.gameObject);
                return true;
            });
            for (int i = entry.Anchor.childCount - 1; i >= 0; i--)
            {
                Transform child = entry.Anchor.GetChild(i);
                if (entry.Light != null && child == entry.Light.transform) continue;
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            entry.Images.Clear();
            entry.BaseAlpha.Clear();
            entry.ShadeMaps.Clear();
            entry.ShadeReady = false;
            entry.SeeThroughLevel = 1;
            entry.Holes.Clear();
            entry.HoleSeen.Clear();
            entry.HolesWritten = false;
            entry.RadialShadows.Clear();
            entry.Parts.Clear();
            entry.Image = null;
        }

        public void SetTime(float hours, float seconds)
        {
            Hour = Mathf.Repeat(hours, 24);
            Seconds = seconds;
            UpdateEffectivePost();
            AnimateObjects();
            UpdateSeeThrough();
            AnimateScatter();
            StepVegetationByClock(seconds);
            ApplyLighting();
            UpdateSunShade();
            UpdateAtmosphere();
            UpdateStates();
            ApplyCharacterLooks();
        }

        // ПР-12П: кадры анимированных предметов — по тому же времени, что жизнь
        // огня. Нормаль приходит второй текстурой рисунка кадра; тень-силуэт
        // от солнца и контур для огня берут текущий кадр в UpdateShadows.
        private void AnimateObjects()
        {
            foreach (Placed item in placed)
            {
                if (item.Resolved == null) continue;
                for (int i = 0; i < item.Images.Count && i < item.Parts.Count; i++)
                {
                    LocationResolvedPart part = item.Parts[i];
                    SpriteRenderer image = item.Images[i];
                    if (part == null || !part.Animated || image == null) continue;
                    Sprite sprite = LocationVisualResolver.FrameAt(item.Resolved, part, Seconds * item.AnimationSpeed);
                    if (image.sprite != sprite) image.sprite = sprite;
                }
            }
        }

        // Рисунок, который сейчас показан у части предмета (кадр анимации).
        public Sprite ObjectSprite(string objectId, int part = 0)
        {
            Placed item = placed.Find(entry => entry.Data.Id == objectId);
            return item != null && part >= 0 && part < item.Images.Count ? item.Images[part]?.sprite : null;
        }

        public float Seconds { get; private set; }

        // Общий свет сцены, в которую встроено место (глобальная карта),
        // не должен складываться со светом места: на время показа гасится.
        public void SuppressOtherGlobalLights()
        {
            foreach (Light2D light in UnityEngine.Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None))
            {
                if (light == null || light == GlobalLight || !light.enabled || light.lightType != Light2D.LightType.Global ||
                    light.transform.IsChildOf(Root.transform))
                    continue;
                light.enabled = false;
                suppressed.Add(light);
            }
        }

        private void RestoreSuppressedLights()
        {
            foreach (Light2D light in suppressed)
            {
                if (light != null) light.enabled = true;
            }
            suppressed.Clear();
        }

        // ------------------------------------------------------------------
        // Камера: рисунок места ↔ кадр на экране
        // ------------------------------------------------------------------

        // Камера рисует в текстуру (экран исследования в UI Toolkit). Размер
        // меняется — текстура пересоздаётся.
        public RenderTexture EnsureTarget(int width, int height)
        {
            width = Mathf.Max(16, width);
            height = Mathf.Max(16, height);
            if (Target != null && Target.width == width && Target.height == height)
                return Target;
            if (Target != null)
            {
                Camera.targetTexture = null;
                Target.Release();
                Destroy(Target);
                owned.Remove(Target);
            }
            Target = Own(new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "Место · кадр" });
            Target.Create();
            Camera.targetTexture = Target;
            Camera.aspect = width / (float)height;
            ApplyView();
            return Target;
        }

        private float Aspect => Camera.aspect > 0.01f ? Camera.aspect : BattlefieldFrame.Aspect;

        // Весь рисунок по высоте.
        public void ShowWhole() => SetView(CanvasSize / 2, CanvasSize.y);

        public void SetView(Vector2 centerPixel, float heightPixels)
        {
            ViewHeight = Mathf.Max(32, heightPixels);
            ViewCenter = centerPixel;
            viewFromFollow = false;
            ApplyView();
        }

        // Рамка камеры места (весь рисунок, полезная область или своя).
        public Rect CameraBounds => LocationCameraFollow.ResolveBounds(Definition, Location);

        // Сразу на точку; край рамки не уходит внутрь кадра.
        public void LookAt(Vector2 pixel, float heightPixels)
        {
            ViewHeight = Mathf.Max(32, heightPixels);
            ViewCenter = LocationCameraFollow.ClampView(pixel, new Vector2(ViewHeight * Aspect, ViewHeight), CameraBounds);
            follow.Continue(ViewCenter);
            viewFromFollow = true;
            ApplyView();
        }

        // ПР-12О: следование за командиром по настройкам камеры места —
        // сглаживание с явным временем кадра, мёртвая зона, ограничение всего
        // кадра. snap — первое появление, загрузка, телепорт: без пролёта.
        // После временной камеры (кадр боя) следование продолжается от неё.
        public void Follow(Vector2 leaderPixel, float heightPixels, float deltaTime, bool snap = false)
        {
            ViewHeight = Mathf.Max(32, heightPixels);
            if (!viewFromFollow && follow.HasCenter) follow.Continue(ViewCenter);
            ViewCenter = follow.Step(leaderPixel, new Vector2(ViewHeight * Aspect, ViewHeight), CameraBounds, Definition.Camera, deltaTime, snap);
            viewFromFollow = true;
            ApplyView();
        }

        // Новая цель следования (смена командира): следующий шаг — сразу на ней.
        public void ResetFollow() => follow.Reset();

        private readonly LocationCameraFollow follow = new LocationCameraFollow();
        private bool viewFromFollow;

        // Бой: прямоугольник рисунка canvasRect (кадр арены) должен совпасть
        // с прямоугольником viewportRect (доли кадра камеры, Y вниз), где
        // поле боя рисует свою арену.
        public void AlignFrame(Rect canvasRect, Rect viewportRect)
        {
            if (viewportRect.height <= 0.0001f || viewportRect.width <= 0.0001f)
                return;
            viewFromFollow = false;
            ViewHeight = canvasRect.height / viewportRect.height;
            float viewWidth = ViewHeight * Aspect;
            ViewCenter = new Vector2(
                canvasRect.center.x + (.5f - viewportRect.center.x) * viewWidth,
                canvasRect.center.y + (.5f - viewportRect.center.y) * ViewHeight);
            ApplyView();
        }

        private void ApplyView()
        {
            Camera.orthographicSize = ViewHeight / LocationVisualGeometry.PixelsPerUnit / 2;
            Vector2 world = LocationVisualGeometry.PixelToWorld(Location, ViewCenter);
            Camera.transform.localPosition = new Vector3(world.x, world.y, -10);
        }

        // Доли кадра камеры (Y вниз) ↔ пиксели рисунка места.
        public Vector2 ViewportToPixel(Vector2 viewport) => ViewCenter + new Vector2(
            (viewport.x - .5f) * ViewHeight * Aspect, (viewport.y - .5f) * ViewHeight);

        public Vector2 PixelToViewport(Vector2 pixel) => new Vector2(
            (pixel.x - ViewCenter.x) / (ViewHeight * Aspect) + .5f, (pixel.y - ViewCenter.y) / ViewHeight + .5f);

        // ------------------------------------------------------------------
        // Слои показа (окно базы: гексы между землёй и предметами)
        // ------------------------------------------------------------------

        // С этого порядка — «верх»: предметы, люди, кроны и передний план.
        // Ниже — земля, её детали и тени на земле.
        public const int UpperSortingFrom = -22000;
        private Renderer[] cachedRenderers = Array.Empty<Renderer>();
        private int cachedRendererHierarchy = -1;

        // Показать только землю (upper = false), только верх (ground = false)
        // или всё. Включённость компонентов не трогается — только отрисовка.
        // Затемнение краёв места, хоть и рисуется поверх всего, идёт с землёй:
        // верх берёт цвет из полного кадра (где края уже темны), а форму — из
        // кадра одного верха; с ним там затемнение стало бы формой верха, и
        // земля под ним осталась бы светлой, а предмет — тёмным целиком.
        public void SetLayersVisible(bool ground, bool upper)
        {
            if (Root == null) return;
            int hierarchy = Root.transform.hierarchyCount;
            bool stale = hierarchy != cachedRendererHierarchy;
            // Удалённое и добавленное за один кадр число узлов не меняет — по пропавшим.
            for (int i = 0; !stale && i < cachedRenderers.Length; i++) stale = cachedRenderers[i] == null;
            if (stale)
            {
                cachedRendererHierarchy = hierarchy;
                cachedRenderers = Root.GetComponentsInChildren<Renderer>(true);
            }
            foreach (Renderer item in cachedRenderers)
                if (item != null) item.forceRenderingOff = item.sortingOrder >= UpperSortingFrom && item != edgeShade ? !upper : !ground;
        }

        // ------------------------------------------------------------------
        // Фигуры
        // ------------------------------------------------------------------

        public bool ActorsVisible
        {
            get => actorLayer.gameObject.activeSelf;
            set => actorLayer.gameObject.SetActive(value);
        }

        public void SetActors(IReadOnlyList<ActorFrame> frames, float seconds)
        {
            foreach (Actor actor in actors.Values) actor.Seen = false;
            float hexWorld = HexSizePixels / LocationVisualGeometry.PixelsPerUnit;
            foreach (ActorFrame frame in frames)
            {
                if (string.IsNullOrEmpty(frame.Id)) continue;
                if (!actors.TryGetValue(frame.Id, out Actor actor) || actor.UnitTypeId != (frame.UnitTypeId ?? string.Empty) ||
                    actor.AnimationStance != (frame.IsHero ? "hero:" + frame.AnimationStance : string.Empty))
                {
                    if (actor != null) Destroy(actor.Anchor.gameObject);
                    actor = CreateActor(frame);
                    actors[frame.Id] = actor;
                }
                actor.Seen = true;
                LayoutActor(actor, frame, hexWorld, seconds);
            }
            List<string> gone = goneActors;
            gone.Clear();
            foreach (KeyValuePair<string, Actor> entry in actors)
            {
                if (!entry.Value.Seen) gone.Add(entry.Key);
            }
            foreach (string id in gone)
            {
                Destroy(actors[id].Anchor.gameObject);
                actors.Remove(id);
            }
            UpdateShadows(peopleOnly: true);
            ApplyCharacterLooks();
        }

        // Без нового списка каждый кадр.
        private readonly List<string> goneActors = new List<string>();

        public bool HasActor(string id) => actors.ContainsKey(id);

        private Actor CreateActor(ActorFrame frame)
        {
            Transform anchor = new GameObject(frame.Id).transform;
            anchor.SetParent(actorLayer, false);
            GameObject imageObject = new GameObject("Фигура");
            imageObject.transform.SetParent(anchor, false);
            UnitDefinitionData unit = units != null && !string.IsNullOrEmpty(frame.UnitTypeId) ? units.FindById(frame.UnitTypeId) : null;
            Actor actor = new Actor
            {
                Id = frame.Id,
                UnitTypeId = frame.UnitTypeId ?? string.Empty,
                AnimationStance = frame.IsHero ? "hero:" + frame.AnimationStance : string.Empty,
                Anchor = anchor,
                Unit = unit,
                Facing = frame.Kind == ActorKind.Enemy ? HexFacing.West : HexFacing.East
            };
            // Рисунок и набор анимаций «Обычного»;
            // «статичная фигура» у существа — без набора.
            actor.Image = Image(imageObject, unit?.ActiveBattlefieldSprite != null ? unit.ActiveBattlefieldSprite : PlaceholderActor(), false);
            ApplyPersonStyle(actor.Image);
            CreatureAnimationSetData set = animations != null && unit != null ? animations.FindSet(unit.ActiveAnimationSetId) : null;
            // Стойка героя по оружию — поверх набора его типа.
            CreatureAnimationSetData stanceSet = animations != null && frame.IsHero ? animations.ResolveHeroStanceSet(frame.AnimationStance) : null;
            if (stanceSet != null)
                set = stanceSet;
            if (set != null && set.HasAnyFrames)
            {
                float phase = (frame.Id.GetHashCode() & 0x7fff) / 32767f * 2f;
                actor.Player = new CreatureAnimationPlayer(set, DirectionFor(actor.Facing, frame.Kind), phase);
            }
            AddCaster(anchor, actor.Image, null, 0, Vector2.zero, false, 1, null, true);
            return actor;
        }

        private void LayoutActor(Actor actor, ActorFrame frame, float hexWorld, float seconds)
        {
            actor.Pixel = frame.Pixel;
            actor.Kind = frame.Kind;
            actor.Anchor.localPosition = LocationVisualGeometry.PixelToWorld(Location, frame.Pixel);
            if (frame.Direction.sqrMagnitude > 1e-6f)
                actor.Facing = FacingFrom(frame.Direction);
            bool mirrored = frame.Kind == ActorKind.Enemy;

            float height = hexWorld * FieldHeightInHexSizes * (actor.Unit?.BattlefieldScale ?? 1);
            Vector2 pivot = new Vector2(.5f, .15f), offset = Vector2.zero;
            if (actor.Player != null)
            {
                actor.Player.SetDirection(DirectionFor(actor.Facing, frame.Kind));
                CreatureAnimationAction action = frame.Walking ? CreatureAnimationAction.Walk : CreatureAnimationAction.Idle;
                if (actor.Player.Action != action) actor.Player.Play(action, seconds);
                // Темп шага — под общую скорость ходьбы по гексам: ноги не скользят.
                if (frame.Walking) actor.Player.SetRate(actor.Player.Set.GetWalkRate(actor.Player.Direction, BattlefieldDatabaseAsset.SharedWalkHexesPerSecond), seconds);
                Sprite sprite = actor.Player.Evaluate(seconds) ?? actor.Player.Set.FindFirstFrame();
                if (sprite != null) actor.Image.sprite = sprite;
                height = hexWorld * FieldHeightInHexSizes * actor.Player.Set.FieldScale;
                pivot = actor.Player.Set.Pivot;
                offset = actor.Player.Clip?.Offset ?? Vector2.zero;
                // Набор «один ракурс + отражение»: отражённый клип — ещё одно отражение.
                if (actor.Player.IsMirrored) mirrored = !mirrored;
            }
            else if (actor.Unit?.ActiveBattlefieldSprite == null)
            {
                actor.Image.color = frame.Kind == ActorKind.Enemy ? new Color(.85f, .55f, .50f)
                    : frame.Kind == ActorKind.Retinue ? new Color(.70f, .76f, .85f) : Color.white;
            }
            Color tint = frame.Kind == ActorKind.Retinue ? new Color(.87f, .86f, .78f) : Color.white;
            if (frame.Wounded) tint *= new Color(.85f, .75f, .75f);
            if (actor.Player != null || actor.Unit?.ActiveBattlefieldSprite != null) actor.Image.color = tint;
            // В тени деревьев и предметов фигура темнеет, как земля под ней (UpdateSunShade).
            actor.Image.color *= actor.Shade;
            Fit(actor.Image, height, pivot, mirrored, offset);
            actor.Image.sortingOrder = LocationVisualGeometry.SortOrder(LocationVisualBand.World, actor.Anchor.localPosition.y);
        }

        private CreatureAnimationDirection DirectionFor(HexFacing facing, ActorKind kind)
        {
            // Противники на поле зеркальны — как в бою.
            if (kind == ActorKind.Enemy) facing = Mirror(facing);
            if (animations != null) return animations.GetDirection(facing);
            foreach (CreatureAnimationDirectionMapping entry in CreatureAnimationDatabaseAsset.DefaultDirectionMap())
            {
                if (entry.Facing == facing) return entry.Direction;
            }
            return CreatureAnimationDirection.Front;
        }

        // Направление на рисунке (Y вниз) → ракурс шестиугольника.
        public static HexFacing FacingFrom(Vector2 direction)
        {
            float angle = Mathf.Repeat(Mathf.Atan2(-direction.y, direction.x) * Mathf.Rad2Deg, 360);
            if (angle < 30 || angle >= 330) return HexFacing.East;
            if (angle < 90) return HexFacing.NorthEast;
            if (angle < 150) return HexFacing.NorthWest;
            if (angle < 210) return HexFacing.West;
            if (angle < 270) return HexFacing.SouthWest;
            return HexFacing.SouthEast;
        }

        private static HexFacing Mirror(HexFacing facing)
        {
            switch (facing)
            {
                case HexFacing.East: return HexFacing.West;
                case HexFacing.West: return HexFacing.East;
                case HexFacing.NorthEast: return HexFacing.NorthWest;
                case HexFacing.NorthWest: return HexFacing.NorthEast;
                case HexFacing.SouthEast: return HexFacing.SouthWest;
                default: return HexFacing.SouthEast;
            }
        }

        // stretch — множитель ширины, rotation — градусы против часовой вокруг
        // опоры (опора стоит на месте, рисунок поворачивается вокруг неё).
        private static void Fit(SpriteRenderer image, float height, Vector2 pivot, bool flip, Vector2 offset, float stretch = 1, float rotation = 0)
        {
            if (image.sprite == null) return;
            Vector2 size = image.sprite.bounds.size;
            float scale = height / Mathf.Max(.001f, size.y);
            stretch = stretch > .01f ? stretch : 1;
            float width = size.x * scale * stretch;
            image.transform.localScale = new Vector3(scale * stretch, scale, 1);
            // Sprite pivot не меняется в importer: индивидуальная опора хранится у размещения.
            Vector2 originalPivot = image.sprite.pivot / image.sprite.rect.size;
            Vector2 position = new Vector2(
                ((flip ? 1 - originalPivot.x : originalPivot.x) - (flip ? 1 - pivot.x : pivot.x) + (flip ? -offset.x : offset.x)) * width,
                (originalPivot.y - pivot.y + offset.y) * height);
            Quaternion turn = Quaternion.Euler(0, 0, rotation);
            image.transform.localPosition = turn * position;
            image.transform.localRotation = turn;
            image.flipX = flip;
        }

        // ПР-12Р: цвет экземпляра. Подкраска — цветом рендерера; тон,
        // насыщенность и яркость — материалом с поправкой и блоком свойств
        // (без поправки — общий материал, рисунки собираются в пачки).
        // Свет ассета (солнце / огонь по отдельности) — тем же материалом с
        // поправкой; оба включены — общий материал.
        // groundLit — деталь земли: свет с нормалями ложится на неё как на
        // землю под ней (своя нормаль не пишется), и солнце, и огонь —
        // галочки света ассета на неё не действуют.
        // bends — гнётся от прохода или просвечивает: всегда материал с поправкой (прогиб и круг в нём),
        // свет — тот же, что выбрал бы общий материал.
        private void ApplyColor(SpriteRenderer image, LocationColorAdjust adjust, LocationResolvedVisual resolved = null, bool groundLit = false, bool bends = false)
        {
            bool identity = adjust == null || adjust.IsIdentity;
            bool lighting = resolved != null && !resolved.DefaultLighting && !groundLit;
            if (!identity) image.color = adjust.Tint;
            bool hsv = !identity && (adjust.HasHsv || adjust.HasLevels);
            if (adjustLit == null) return;
            if (!hsv && !lighting && !bends)
            {
                if (groundLit && adjustGround != null) image.sharedMaterial = adjustGround;
                else if (!groundLit && SharedStyleMaterial(resolved) is Material styled) image.sharedMaterial = styled;
                return;
            }
            image.sharedMaterial = adjustLit;
            image.GetPropertyBlock(adjustBlock);
            adjustBlock.SetVector(HsvId, hsv ? adjust.ShaderHsv : new Vector4(0, 1, 1, 0));
            adjustBlock.SetVector(LevelsId, hsv ? adjust.ShaderLevels : Vector4.zero);
            adjustBlock.SetVector(LevelsOutId, hsv ? adjust.ShaderLevelsOut : Vector4.zero);
            adjustBlock.SetVector(LightShareId, LightShare(resolved, groundLit));
            // Ветер и роль рисунка (эффекты рисунков «Обработки кадра»).
            adjustBlock.SetVector(StyleId, StyleFor(resolved, groundLit));
            image.SetPropertyBlock(adjustBlock);
        }

        // Деталь земли освещается ровно как земля под ней: солнцем и огнём,
        // что бы ни стояло в галочках «Освещается солнцем / огнём» ассета.
        public static Vector4 LightShare(LocationResolvedVisual resolved, bool groundLit = false) =>
            groundLit ? new Vector4(1, 1, 1, 0)
                : new Vector4(resolved == null || resolved.LitBySun ? 1 : 0, resolved == null || resolved.LitByFire ? 1 : 0, 0, 0);

        // Слой рисунка, который освещается как земля: сама земля и её детали.
        public static bool LitAsGround(LocationVisualBand band) => band == LocationVisualBand.Ground || band == LocationVisualBand.GroundDetail;

        // ------------------------------------------------------------------
        // Предметы сборки (редактор)
        // ------------------------------------------------------------------

        public SpriteRenderer FindObject(string id) => placed.Find(item => item.Data.Id == id)?.Image;

        // Перемещение объекта без пересборки сцены (перетаскивание в редакторе);
        // свет и тень едут вместе с опорой. Проходимость пересчитывает пересборка.
        public void MoveObject(string id, Vector2 normalizedPosition)
        {
            Placed item = placed.Find(entry => entry.Data.Id == id);
            if (item == null) return;
            item.Anchor.localPosition = LocationVisualGeometry.ToWorld(Location, normalizedPosition);
            for (int i = 0; i < item.Images.Count; i++)
                item.Images[i].sortingOrder = LocationVisualGeometry.SortOrder(item.Parts[i].Band, item.Anchor.localPosition.y, item.Parts[i].OrderOffset);
            if (item.Light != null) RefreshLightsOutsidePlay();
        }

        // Смена состояния одного объекта, без пересборки фона и без изменения авторских данных.
        public bool SetObjectVariant(string objectId, string variantId)
        {
            Placed item = placed.Find(entry => entry.Data.Id == objectId);
            LocationVisualVariant variant = item?.Data.Variants?.Find(entry => entry.Id == variantId);
            if (variant?.Sprite == null || item.Image == null) return false;
            LocationResolvedPart main = LocationVisualResolver.Resolve(item.Data, variantId).Main;
            // Состояние заменяет рисунок основы целиком — её кадры больше не идут.
            if (main != null && item.Parts.Count > 0) item.Parts[0] = main;
            item.Image.sprite = variant.Sprite;
            Fit(item.Image, main?.Height ?? item.Data.Height, main?.Pivot ?? item.Data.Pivot, item.Data.FlipX, Vector2.zero,
                item.Resolved?.Stretch ?? 1, item.Resolved?.Rotation ?? 0);
            return true;
        }

        // ПР-12Н: смена ракурса экземпляра ассета без пересборки сцены и без
        // изменения авторских данных. Опора остаётся на месте; рисунки, нормали
        // (вторая текстура рисунка), части, тени и основание — нового ракурса.
        public bool SetObjectView(string objectId, ArtAssetView view)
        {
            Placed item = placed.Find(entry => entry.Data.Id == objectId);
            if (item == null || !item.Data.UsesAsset) return false;
            ArtAssetView previous = item.Data.View;
            ClearObjectArt(item);
            item.Data.View = view;
            try { BuildObjectArt(item, null); }
            finally { item.Data.View = previous; }
            item.Resolved.RequestedView = view;
            UpdateShadows();
            return true;
        }

        // Ракурс, который сейчас показан у предмета (с учётом запасного).
        public LocationResolvedVisual ResolvedObject(string objectId) => placed.Find(entry => entry.Data.Id == objectId)?.Resolved;

        // Все рисунки предмета (основа и части) — для выбора мышью и проверок.
        public IReadOnlyList<SpriteRenderer> ObjectImages(string objectId) =>
            placed.Find(entry => entry.Data.Id == objectId)?.Images ?? (IReadOnlyList<SpriteRenderer>)Array.Empty<SpriteRenderer>();

        public bool TryObjectBounds(string objectId, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (SpriteRenderer image in ObjectImages(objectId))
            {
                if (image == null) continue;
                if (!any) { bounds = image.bounds; any = true; }
                else bounds.Encapsulate(image.bounds);
            }
            return any;
        }

        public int ObjectSortingOrder(string objectId)
        {
            int order = int.MinValue;
            foreach (SpriteRenderer image in ObjectImages(objectId))
                if (image != null) order = Mathf.Max(order, image.sortingOrder);
            return order;
        }

        public void Dispose()
        {
            // Свой общий свет гаснет раньше, чем включается свет сцены: двух
            // общих источников на одном слое не бывает даже на кадр.
            if (GlobalLight != null) GlobalLight.enabled = false;
            RestoreSuppressedLights();
            if (Camera != null) Camera.targetTexture = null;
            // CPU-данные высоты принадлежат месту и уходят вместе с ним.
            Height = null;
            groundPieces.Clear();
            // Временный прогиб травы — только в памяти рендерера.
            plants.Clear();
            activePlants.Clear();
            plantCells.Clear();
            bentCarpets.Clear();
            bendSources.Clear();
            radiusRings.Clear();
            DisposeFrame();
            Destroy(Root);
            foreach (UnityEngine.Object item in owned)
            {
                if (item is RenderTexture texture) texture.Release();
                Destroy(item);
            }
            owned.Clear();
            Target = null;
        }

        private static void Destroy(UnityEngine.Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(item);
            else UnityEngine.Object.DestroyImmediate(item);
        }

        private Sprite MakeSprite(int width, int height, Func<float, float, Color> pixel)
        {
            Texture2D texture = Own(new Texture2D(width, height, TextureFormat.RGBA32, false));
            texture.name = "Техническая заглушка";
            Color[] colors = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    colors[y * width + x] = pixel(x / (float)(width - 1), y / (float)(height - 1));
            texture.SetPixels(colors); texture.Apply();
            return Own(Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 100));
        }

        private Sprite PlaceholderActor()
        {
            if (placeholderActor != null) return placeholderActor;
            placeholderActor = MakeSprite(64, 100, (x, y) =>
            {
                if (Vector2.Distance(new Vector2(x, y), new Vector2(.5f, .80f)) < .14f) return new Color(.72f, .59f, .43f);
                if (y > .23f && y < .70f && Mathf.Abs(x - .5f) < .20f) return new Color(.43f, .45f, .35f);
                if (y > .04f && y < .28f && (Mathf.Abs(x - .37f) < .08f || Mathf.Abs(x - .63f) < .08f)) return new Color(.25f, .26f, .23f);
                return Color.clear;
            });
            return placeholderActor;
        }

        private Sprite PlaceholderSprite(LocationPlaceholder kind) => MakeSprite(128, 96, (x, y) =>
        {
            switch (kind)
            {
                case LocationPlaceholder.Tent:
                    if (y > .10f && y < .9f && Mathf.Abs(x - .5f) < (.9f - y) * .6f)
                        return x < .5f ? new Color(.70f, .63f, .46f) : new Color(.51f, .47f, .35f);
                    break;
                case LocationPlaceholder.Fire:
                    if (y < .23f && y > .1f && Mathf.Abs(x - .5f) < .42f) return new Color(.27f, .20f, .14f);
                    if (y > .2f && Mathf.Abs(x - .5f) < (.95f - y) * .28f) return new Color(1, .45f + y * .45f, .09f);
                    break;
                case LocationPlaceholder.Crate:
                    if (x > .14f && x < .86f && y > .14f && y < .86f)
                        return x < .25f || x > .75f || y < .25f || y > .75f ? new Color(.34f, .28f, .19f) : new Color(.53f, .43f, .29f);
                    break;
                case LocationPlaceholder.Rock:
                case LocationPlaceholder.Bush:
                    if (Mathf.Pow((x - .5f) * 2.1f, 2) + Mathf.Pow((y - .5f) * 2.7f, 2) < 1)
                        return kind == LocationPlaceholder.Rock ? new Color(.48f, .48f, .43f) : new Color(.28f, .36f, .24f);
                    break;
                default: return Color.white;
            }
            return Color.clear;
        });
    }
}
