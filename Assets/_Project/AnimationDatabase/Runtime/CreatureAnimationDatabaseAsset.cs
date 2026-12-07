using System;
using System.Collections.Generic;
using UnityEngine;

namespace KingdomSurvival.AnimationDatabase
{
    // Одна ячейка «действие × ракурс»: кадры в порядке показа.
    [Serializable]
    public sealed class CreatureAnimationFrames
    {
        [SerializeField] private CreatureAnimationDirection direction;
        [SerializeField] private List<Sprite> frames = new List<Sprite>();
        // Номера исходных кадров Blender (0001, 0004, …). Пусто, если кадры
        // пришли не из файлов с номерами. Нужны только режиму «исходный темп».
        [SerializeField] private List<int> sourceFrameNumbers = new List<int>();
        // Частная поправка ракурса, доли холста (раздел «Дополнительно»).
        [SerializeField] private Vector2 offset;

        public CreatureAnimationDirection Direction => direction;
        public IReadOnlyList<Sprite> Frames => frames;
        public IReadOnlyList<int> SourceFrameNumbers => sourceFrameNumbers;
        public Vector2 Offset => offset;

        public int FrameCount => frames != null ? frames.Count : 0;

        public CreatureAnimationFrames()
        {
        }

        public CreatureAnimationFrames(CreatureAnimationDirection direction)
        {
            this.direction = direction;
        }

        public bool HasFrames
        {
            get
            {
                if (frames == null)
                    return false;
                for (int i = 0; i < frames.Count; i++)
                {
                    if (frames[i] != null)
                        return true;
                }
                return false;
            }
        }

        // Номера пригодны для исходного темпа: по одному на кадр, строго по возрастанию.
        public bool HasUsableSourceNumbers
        {
            get
            {
                if (sourceFrameNumbers == null || frames == null ||
                    sourceFrameNumbers.Count != frames.Count || frames.Count == 0)
                {
                    return false;
                }
                for (int i = 1; i < sourceFrameNumbers.Count; i++)
                {
                    if (sourceFrameNumbers[i] <= sourceFrameNumbers[i - 1])
                        return false;
                }
                return true;
            }
        }

        public void SetFrames(IEnumerable<Sprite> newFrames, IEnumerable<int> newSourceNumbers)
        {
            frames = new List<Sprite>(newFrames ?? Array.Empty<Sprite>());
            sourceFrameNumbers = new List<int>(newSourceNumbers ?? Array.Empty<int>());
            if (sourceFrameNumbers.Count != frames.Count)
                sourceFrameNumbers.Clear();
        }

        public void AppendFrames(IEnumerable<Sprite> extraFrames, IEnumerable<int> extraSourceNumbers)
        {
            List<Sprite> added = new List<Sprite>(extraFrames ?? Array.Empty<Sprite>());
            List<int> addedNumbers = new List<int>(extraSourceNumbers ?? Array.Empty<int>());
            bool keepNumbers = HasUsableSourceNumbers || frames.Count == 0;
            frames.AddRange(added);
            if (keepNumbers && addedNumbers.Count == added.Count)
                sourceFrameNumbers.AddRange(addedNumbers);
            if (sourceFrameNumbers.Count != frames.Count)
                sourceFrameNumbers.Clear();
        }

        public void SetOffset(Vector2 value)
        {
            offset = value;
        }
    }

    // Действие набора: скорость, воспроизведение, маркер и кадры по ракурсам.
    [Serializable]
    public sealed class CreatureAnimationClipData
    {
        public const float DefaultFramesPerSecond = 12f;
        public const float MinFramesPerSecond = 1f;
        public const float MaxFramesPerSecond = 60f;

        [SerializeField] private CreatureAnimationAction action;
        // Ключ клипа особой атаки: одна способность — один клип.
        [SerializeField] private string clipKey = string.Empty;
        [SerializeField] private float framesPerSecond = DefaultFramesPerSecond;
        [SerializeField] private CreatureAnimationPlayback playback;
        // Момент удара / выпуска снаряда — доля длительности клипа.
        [SerializeField, Range(0f, 1f)] private float impactTime = 0.5f;
        // «Исходный темп»: длительность кадра по разнице номеров Blender.
        [SerializeField] private bool useSourceTiming;
        // Последние кадры экспорта повторяют начало цикла (добавленный
        // последний кадр, плавная остановка в Blender): не показывать 0–3
        // последних кадров, чтобы цикл не «залипал» на стыке.
        [SerializeField, Range(0, MaxSkippedLastFrames)] private int skipLastFrames;
        // Прежняя галочка (один кадр) — читается, если число не задано.
        [SerializeField, HideInInspector] private bool skipLastFrame;
        [SerializeField] private float sourceFramesPerSecond = 24f;
        [SerializeField] private List<CreatureAnimationFrames> directions = new List<CreatureAnimationFrames>();

        public CreatureAnimationAction Action => action;
        public string ClipKey => clipKey ?? string.Empty;
        public float FramesPerSecond => Mathf.Clamp(framesPerSecond, MinFramesPerSecond, MaxFramesPerSecond);
        public float RawFramesPerSecond => framesPerSecond;
        public CreatureAnimationPlayback Playback => playback;
        public float ImpactTime => Mathf.Clamp01(impactTime);
        public float RawImpactTime => impactTime;
        public bool UseSourceTiming => useSourceTiming;
        public const int MaxSkippedLastFrames = 3;
        public int SkipLastFrames => Mathf.Clamp(skipLastFrames > 0 ? skipLastFrames : (skipLastFrame ? 1 : 0), 0, MaxSkippedLastFrames);
        public float SourceFramesPerSecond => Mathf.Clamp(sourceFramesPerSecond, MinFramesPerSecond, 240f);
        public float RawSourceFramesPerSecond => sourceFramesPerSecond;
        public IReadOnlyList<CreatureAnimationFrames> Directions => directions;

        public CreatureAnimationClipData()
        {
        }

        public CreatureAnimationClipData(CreatureAnimationAction action, string clipKey = null)
        {
            this.action = action;
            this.clipKey = clipKey ?? string.Empty;
            playback = CreatureAnimationLabels.DefaultPlayback(action);
        }

        public bool Matches(CreatureAnimationAction otherAction, string otherKey)
        {
            return action == otherAction &&
                   string.Equals(ClipKey, otherKey ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        public CreatureAnimationFrames FindDirection(CreatureAnimationDirection direction)
        {
            if (directions == null)
                return null;
            for (int i = 0; i < directions.Count; i++)
            {
                if (directions[i] != null && directions[i].Direction == direction)
                    return directions[i];
            }
            return null;
        }

        public CreatureAnimationFrames GetOrAddDirection(CreatureAnimationDirection direction)
        {
            CreatureAnimationFrames cell = FindDirection(direction);
            if (cell != null)
                return cell;
            if (directions == null)
                directions = new List<CreatureAnimationFrames>();
            cell = new CreatureAnimationFrames(direction);
            directions.Add(cell);
            directions.Sort((a, b) => ((int)a.Direction).CompareTo((int)b.Direction));
            return cell;
        }

        public bool RemoveDirection(CreatureAnimationDirection direction)
        {
            return directions != null && directions.RemoveAll(cell => cell == null || cell.Direction == direction) > 0;
        }

        public bool HasAnyFrames
        {
            get
            {
                if (directions == null)
                    return false;
                for (int i = 0; i < directions.Count; i++)
                {
                    if (directions[i] != null && directions[i].HasFrames)
                        return true;
                }
                return false;
            }
        }

        public int DirectionsWithFrames
        {
            get
            {
                int count = 0;
                for (int i = 0; i < CreatureAnimationLabels.DirectionCount; i++)
                {
                    CreatureAnimationFrames cell = FindDirection((CreatureAnimationDirection)i);
                    if (cell != null && cell.HasFrames)
                        count++;
                }
                return count;
            }
        }

        public void SetFramesPerSecond(float value) { framesPerSecond = value; }
        public void SetPlayback(CreatureAnimationPlayback value) { playback = value; }
        public void SetImpactTime(float value) { impactTime = value; }
        public void SetUseSourceTiming(bool value) { useSourceTiming = value; }
        public void SetSourceFramesPerSecond(float value) { sourceFramesPerSecond = value; }
        public void SetSkipLastFrames(int value)
        {
            skipLastFrames = Mathf.Clamp(value, 0, MaxSkippedLastFrames);
            skipLastFrame = false;
        }

        // Настройки воспроизведения из образца; кадры не копируются.
        public void CopySettingsFrom(CreatureAnimationClipData other)
        {
            if (other == null)
                return;
            framesPerSecond = other.framesPerSecond;
            playback = other.playback;
            impactTime = other.impactTime;
            useSourceTiming = other.useSourceTiming;
            sourceFramesPerSecond = other.sourceFramesPerSecond;
            SetSkipLastFrames(other.SkipLastFrames);
        }
    }

    // Набор анимаций типа существа. Связь с существом — по стабильному Id.
    [Serializable]
    public sealed class CreatureAnimationSetData
    {
        // Точка опоры по умолчанию совпадает с прежним правилом поля:
        // центр гекса на 15% выше нижнего края миниатюры.
        public static readonly Vector2 DefaultPivot = new Vector2(0.5f, 0.15f);

        [SerializeField] private string id = string.Empty;
        [SerializeField] private string displayName = string.Empty;
        // Точка кадра, которая стоит в центре гекса: доли холста, Y от низа.
        [SerializeField] private Vector2 pivot = DefaultPivot;
        // Масштаб на поле: 1 — высота холста равна прежней рамке миниатюры.
        [SerializeField, Min(0.1f)] private float fieldScale = 1f;
        // Общий холст кадров набора в пикселях; задаётся первым импортом.
        [SerializeField] private Vector2Int canvasSize;
        // Шаг ходьбы: сколько гексов проходит один цикл «Ходьбы». Скорость на
        // поле = шаг / длительность цикла, поэтому ноги не скользят.
        [SerializeField, Min(0.1f)] private float walkHexesPerCycle = 1f;
        // «Один ракурс + отражение»: недостающий ракурс берётся у зеркальной
        // пары, картинка показывается отражённой (волк нарисован лицом вправо —
        // влево он смотрит отражённым). Действию хватает одного ракурса.
        [SerializeField] private bool mirrorMissingDirections;
        // Снаряд набора (стрела лучника). Без картинки — снаряда нет.
        [SerializeField] private CreatureAnimationProjectileData projectile = new CreatureAnimationProjectileData();
        [SerializeField] private List<CreatureAnimationClipData> clips = new List<CreatureAnimationClipData>();

        public string Id => id ?? string.Empty;
        // 07.12.2026: только в игре — набор, из которого берётся недостающее
        // действие (стойки героя → стойка с мечом). Не сохраняется.
        [NonSerialized] private CreatureAnimationSetData fallbackSet;
        public CreatureAnimationSetData FallbackSet => fallbackSet;
        public void SetFallbackSet(CreatureAnimationSetData value) { fallbackSet = ReferenceEquals(value, this) ? null : value; }
        public CreatureAnimationProjectileData Projectile => projectile ?? (projectile = new CreatureAnimationProjectileData());
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? Id : displayName;
        public string RawDisplayName => displayName ?? string.Empty;
        public Vector2 Pivot => pivot;
        public float FieldScale => Mathf.Max(0.1f, fieldScale);
        public Vector2Int CanvasSize => canvasSize;
        public bool MirrorMissingDirections => mirrorMissingDirections;
        public IReadOnlyList<CreatureAnimationClipData> Clips => clips;

        public CreatureAnimationSetData()
        {
        }

        public CreatureAnimationSetData(string id, string displayName)
        {
            this.id = id ?? string.Empty;
            this.displayName = displayName ?? string.Empty;
        }

        public CreatureAnimationClipData FindClip(CreatureAnimationAction action, string clipKey = null)
        {
            if (clips == null)
                return null;
            for (int i = 0; i < clips.Count; i++)
            {
                if (clips[i] != null && clips[i].Matches(action, clipKey))
                    return clips[i];
            }
            return null;
        }

        public CreatureAnimationClipData GetOrAddClip(CreatureAnimationAction action, string clipKey = null)
        {
            CreatureAnimationClipData clip = FindClip(action, clipKey);
            if (clip != null)
                return clip;
            if (clips == null)
                clips = new List<CreatureAnimationClipData>();
            clip = new CreatureAnimationClipData(action, clipKey);
            clips.Add(clip);
            clips.Sort((a, b) =>
            {
                int byAction = ((int)a.Action).CompareTo((int)b.Action);
                return byAction != 0 ? byAction : string.Compare(a.ClipKey, b.ClipKey, StringComparison.OrdinalIgnoreCase);
            });
            return clip;
        }

        // Стреляет ли проигранное действие снарядом: без отдельного «Выстрела»
        // выстрел — это «Атака» (лучник); при наличии «Выстрела» — только он.
        public bool FiresProjectile(CreatureAnimationAction playedAction)
        {
            return Projectile.HasSprite &&
                   (playedAction == CreatureAnimationAction.Shoot ||
                    (playedAction == CreatureAnimationAction.Attack && FindClip(CreatureAnimationAction.Shoot) == null));
        }

        public bool RemoveClip(CreatureAnimationAction action, string clipKey = null)
        {
            return clips != null && clips.RemoveAll(clip => clip == null || clip.Matches(action, clipKey)) > 0;
        }

        public CreatureAnimationFrames FindFrames(CreatureAnimationAction action, CreatureAnimationDirection direction, string clipKey = null)
        {
            CreatureAnimationClipData clip = FindClip(action, clipKey);
            return clip != null ? clip.FindDirection(direction) : null;
        }

        public bool HasAnyFrames
        {
            get
            {
                if (clips == null)
                    return false;
                for (int i = 0; i < clips.Count; i++)
                {
                    if (clips[i] != null && clips[i].HasAnyFrames)
                        return true;
                }
                return false;
            }
        }

        // Полное действие: все шесть ракурсов, а в режиме «один ракурс +
        // отражение» — хотя бы один (остальные дают отражение и подбор).
        public bool HasCompleteAction(CreatureAnimationAction action)
        {
            CreatureAnimationClipData clip = FindClip(action);
            if (clip == null)
                return false;
            return mirrorMissingDirections
                ? clip.DirectionsWithFrames > 0
                : clip.DirectionsWithFrames == CreatureAnimationLabels.DirectionCount;
        }

        // «Готово»: ожидание, ходьба, смерть и атака или выстрел во всех шести
        // ракурсах (в режиме отражения — хотя бы в одном).
        public CreatureAnimationSetStatus Status
        {
            get
            {
                if (!HasAnyFrames)
                    return CreatureAnimationSetStatus.Empty;
                bool ready = HasCompleteAction(CreatureAnimationAction.Idle) &&
                             HasCompleteAction(CreatureAnimationAction.Walk) &&
                             HasCompleteAction(CreatureAnimationAction.Death) &&
                             (HasCompleteAction(CreatureAnimationAction.Attack) ||
                              HasCompleteAction(CreatureAnimationAction.Shoot));
                return ready ? CreatureAnimationSetStatus.Ready : CreatureAnimationSetStatus.Partial;
            }
        }

        // Первый имеющийся кадр: ожидание спереди, иначе любой.
        public Sprite FindFirstFrame()
        {
            CreatureAnimationClipData idle = FindClip(CreatureAnimationAction.Idle);
            Sprite sprite = FirstFrameOf(idle);
            if (sprite != null)
                return sprite;
            if (clips == null)
                return null;
            for (int i = 0; i < clips.Count; i++)
            {
                sprite = FirstFrameOf(clips[i]);
                if (sprite != null)
                    return sprite;
            }
            return null;
        }

        private static Sprite FirstFrameOf(CreatureAnimationClipData clip)
        {
            if (clip == null)
                return null;
            foreach (CreatureAnimationDirection direction in CreatureAnimationLabels.Directions)
            {
                CreatureAnimationFrames cell = clip.FindDirection(direction);
                if (cell == null)
                    continue;
                for (int i = 0; i < cell.FrameCount; i++)
                {
                    if (cell.Frames[i] != null)
                        return cell.Frames[i];
                }
            }
            return null;
        }

        public void SetId(string value) { id = value ?? string.Empty; }
        public void SetDisplayName(string value) { displayName = value ?? string.Empty; }
        public void SetPivot(Vector2 value) { pivot = value; }
        public void SetFieldScale(float value) { fieldScale = Mathf.Max(0.1f, value); }
        public void SetCanvasSize(Vector2Int value) { canvasSize = value; }
        public void SetMirrorMissingDirections(bool value) { mirrorMissingDirections = value; }

        public const float DefaultWalkHexesPerSecond = 3f;
        public const float MinWalkHexesPerSecond = 0.5f;
        public const float MaxWalkHexesPerSecond = 8f;

        public float WalkHexesPerCycle => walkHexesPerCycle > 0f ? Mathf.Max(0.1f, walkHexesPerCycle) : 1f;
        public void SetWalkHexesPerCycle(float value) { walkHexesPerCycle = Mathf.Clamp(value, 0.1f, 10f); }

        // Скорость перемещения на поле (без общей скорости боя), гексов в секунду.
        public float GetWalkHexesPerSecond(CreatureAnimationDirection direction)
        {
            CreatureAnimationClip walk = CreatureAnimationResolver.Resolve(this, CreatureAnimationAction.Walk, direction);
            if (walk == null || walk.Action != CreatureAnimationAction.Walk || walk.Duration <= 0.01f)
                return DefaultWalkHexesPerSecond;
            return Mathf.Clamp(WalkHexesPerCycle / walk.Duration, MinWalkHexesPerSecond, MaxWalkHexesPerSecond);
        }

        // Темп клипа ходьбы при скорости hexesPerSecond: шаг набора («Шаг
        // ходьбы», гексов за цикл) ложится на путь — ноги не скользят.
        public float GetWalkRate(CreatureAnimationDirection direction, float hexesPerSecond)
        {
            CreatureAnimationClip walk = CreatureAnimationResolver.Resolve(this, CreatureAnimationAction.Walk, direction);
            if (walk == null || walk.Action != CreatureAnimationAction.Walk || walk.Duration <= 0.01f || hexesPerSecond <= 0f)
                return 1f;
            return Mathf.Clamp(hexesPerSecond * walk.Duration / WalkHexesPerCycle, 0.25f, 4f);
        }

        // Опора и масштаб на поле из образца.
        public void CopyLookFrom(CreatureAnimationSetData other)
        {
            if (other == null)
                return;
            pivot = other.pivot;
            fieldScale = other.fieldScale;
            walkHexesPerCycle = other.walkHexesPerCycle;
        }
    }

    // Какой ракурс рендера смотрит в какую сторону гекса на экране.
    [Serializable]
    public sealed class CreatureAnimationDirectionMapping
    {
        [SerializeField] private CreatureAnimationDirection direction;
        [SerializeField] private HexFacing facing;

        public CreatureAnimationDirection Direction => direction;
        public HexFacing Facing => facing;

        public CreatureAnimationDirectionMapping()
        {
        }

        public CreatureAnimationDirectionMapping(CreatureAnimationDirection direction, HexFacing facing)
        {
            this.direction = direction;
            this.facing = facing;
        }

        public void SetFacing(HexFacing value) { facing = value; }
    }

    [CreateAssetMenu(
        fileName = "KingdomSurvivalAnimations",
        menuName = "Kingdom Survival/База анимаций")]
    // 07.12.2026: стойка Командира (ID стойки ядра HeroWeaponStances) →
    // набор анимаций; пока у набора нет кадров — запасной набор.
    [Serializable]
    public sealed class CreatureAnimationHeroStance
    {
        [SerializeField] private string stanceId = string.Empty;
        [SerializeField] private string title = string.Empty;
        [SerializeField] private string setId = string.Empty;
        [SerializeField] private string fallbackSetId = string.Empty;

        public string StanceId => stanceId ?? string.Empty;
        public string Title => string.IsNullOrWhiteSpace(title) ? StanceId : title;
        public string SetId => setId ?? string.Empty;
        public string FallbackSetId => fallbackSetId ?? string.Empty;

        public CreatureAnimationHeroStance()
        {
        }

        public CreatureAnimationHeroStance(string stanceId, string title, string setId, string fallbackSetId)
        {
            this.stanceId = stanceId ?? string.Empty;
            this.title = title ?? string.Empty;
            this.setId = setId ?? string.Empty;
            this.fallbackSetId = fallbackSetId ?? string.Empty;
        }

        public void SetSetId(string value) { setId = value ?? string.Empty; }
        public void SetFallbackSetId(string value) { fallbackSetId = value ?? string.Empty; }
    }

    public sealed class CreatureAnimationDatabaseAsset : ScriptableObject
    {
        // Стойки Командира по умолчанию: шесть наборов «Командиры».
        public const string MilitiaSetId = "militia";
        public const string ArcherSetId = "archer";

        public static CreatureAnimationHeroStance[] DefaultHeroStances()
        {
            return new[]
            {
                new CreatureAnimationHeroStance("sword", "Меч", "hero_sword", MilitiaSetId),
                new CreatureAnimationHeroStance("sword_shield", "Меч и щит", "hero_sword_shield", MilitiaSetId),
                new CreatureAnimationHeroStance("axe", "Топор", "hero_axe", MilitiaSetId),
                new CreatureAnimationHeroStance("axe_shield", "Топор и щит", "hero_axe_shield", MilitiaSetId),
                new CreatureAnimationHeroStance("greatsword", "Двуручный меч", "hero_greatsword", MilitiaSetId),
                new CreatureAnimationHeroStance("bow", "Лук", "hero_bow", ArcherSetId)
            };
        }

        [SerializeField] private List<CreatureAnimationHeroStance> heroStances = new List<CreatureAnimationHeroStance>();

        public IReadOnlyList<CreatureAnimationHeroStance> HeroStances => heroStances;

        public CreatureAnimationHeroStance FindHeroStance(string stanceId)
        {
            if (string.IsNullOrEmpty(stanceId) || heroStances == null)
                return null;
            foreach (CreatureAnimationHeroStance stance in heroStances)
            {
                if (stance != null && string.Equals(stance.StanceId, stanceId, StringComparison.Ordinal))
                    return stance;
            }
            return null;
        }

        // Набор стойки с кадрами, иначе запасной с кадрами; null — у стойки
        // нечего показать, вызывающий оставляет фигуру типа. Стойка, которой
        // нет в таблице ассета, берётся из таблицы по умолчанию.
        // 07.12.2026 (решение пользователя): у героя запас всегда — стойка с
        // мечом. Без оружия — она же; у стойки без кадров — она же; у стойки
        // без какого-то действия — это действие из неё. Прежний запасной
        // набор таблицы (ополченец / лучник) — только если и у меча нет кадров.
        public const string HeroSwordStanceId = "sword";

        public CreatureAnimationSetData ResolveHeroStanceSet(string stanceId)
        {
            CreatureAnimationHeroStance swordStance = FindHeroStance(HeroSwordStanceId) ?? DefaultHeroStance(HeroSwordStanceId);
            CreatureAnimationSetData sword = swordStance != null ? FindSet(swordStance.SetId) : null;
            if (sword != null && !sword.HasAnyFrames)
                sword = null;
            if (string.IsNullOrEmpty(stanceId))
                return sword;
            CreatureAnimationHeroStance stance = FindHeroStance(stanceId) ?? DefaultHeroStance(stanceId);
            CreatureAnimationSetData own = stance != null ? FindSet(stance.SetId) : null;
            if (own != null && own.HasAnyFrames)
            {
                own.SetFallbackSet(sword);
                return own;
            }
            if (sword != null)
                return sword;
            return ResolveHeroStanceSetRaw(stanceId);
        }

        private static CreatureAnimationHeroStance DefaultHeroStance(string stanceId)
        {
            foreach (CreatureAnimationHeroStance candidate in DefaultHeroStances())
            {
                if (candidate.StanceId == stanceId)
                    return candidate;
            }
            return null;
        }

        // Набор стойки с кадрами, иначе запасной набор таблицы.
        private CreatureAnimationSetData ResolveHeroStanceSetRaw(string stanceId)
        {
            if (string.IsNullOrEmpty(stanceId))
                return null;
            CreatureAnimationHeroStance stance = FindHeroStance(stanceId);
            if (stance == null)
            {
                foreach (CreatureAnimationHeroStance candidate in DefaultHeroStances())
                {
                    if (candidate.StanceId == stanceId)
                        stance = candidate;
                }
            }
            if (stance == null)
                return null;
            CreatureAnimationSetData set = FindSet(stance.SetId);
            if (set != null && set.HasAnyFrames)
                return set;
            CreatureAnimationSetData fallback = FindSet(stance.FallbackSetId);
            return fallback != null && fallback.HasAnyFrames ? fallback : null;
        }

        // Таблица стоек и пустые наборы «Командиры» (опора и масштаб —
        // образца). Не трогает имеющиеся записи. Вызывает редактор.
        public bool EnsureHeroStances()
        {
            bool changed = false;
            if (heroStances == null)
            {
                heroStances = new List<CreatureAnimationHeroStance>();
                changed = true;
            }
            foreach (CreatureAnimationHeroStance stance in DefaultHeroStances())
            {
                CreatureAnimationHeroStance entry = FindHeroStance(stance.StanceId);
                if (entry == null)
                {
                    heroStances.Add(stance);
                    entry = stance;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(entry.SetId) && FindSet(entry.SetId) == null)
                {
                    CreatureAnimationSetData set = AddSet(entry.SetId, "Герой — " + entry.Title);
                    ApplyTemplateLook(set);
                    changed = true;
                }
            }
            return changed;
        }

        public const string ResourcesPath = "AnimationDatabase/KingdomSurvivalAnimations";
        public const string AssetPath = "Assets/_Project/AnimationDatabase/Resources/AnimationDatabase/KingdomSurvivalAnimations.asset";
        public const int CurrentSchemaVersion = 1;

        [SerializeField, HideInInspector] private int schemaVersion;
        [SerializeField] private List<CreatureAnimationDirectionMapping> directionMap = new List<CreatureAnimationDirectionMapping>();
        [SerializeField] private List<CreatureAnimationSetData> sets = new List<CreatureAnimationSetData>();
        // Образец: новые наборы берут у него опору и масштаб, новые действия —
        // скорость, воспроизведение, маркер и «не учитывать последний кадр».
        [SerializeField] private string templateSetId = string.Empty;

        public string TemplateSetId => templateSetId ?? string.Empty;
        public CreatureAnimationSetData TemplateSet => FindSet(templateSetId);
        public void SetTemplateSetId(string value) { templateSetId = value ?? string.Empty; }

        // Новый набор как образец: та же опора и тот же масштаб.
        public void ApplyTemplateLook(CreatureAnimationSetData set)
        {
            CreatureAnimationSetData template = TemplateSet;
            if (set != null && template != null && !ReferenceEquals(template, set))
                set.CopyLookFrom(template);
        }

        // Новое действие набора — с настройками того же действия образца.
        // Если у образца его нет, цикл берёт «не учитывать последний кадр»
        // у любого циклического действия образца.
        public void ApplyTemplateClipSettings(CreatureAnimationClipData clip)
        {
            CreatureAnimationSetData template = TemplateSet;
            if (clip == null || template == null)
                return;
            CreatureAnimationClipData same = template.FindClip(clip.Action, clip.ClipKey) ?? template.FindClip(clip.Action);
            if (same != null && !ReferenceEquals(same, clip))
            {
                clip.CopySettingsFrom(same);
                return;
            }
            if (clip.Playback != CreatureAnimationPlayback.Loop)
                return;
            foreach (CreatureAnimationClipData other in template.Clips)
            {
                if (other != null && other.Playback == CreatureAnimationPlayback.Loop)
                {
                    clip.SetSkipLastFrames(other.SkipLastFrames);
                    return;
                }
            }
        }

        public int SchemaVersion => schemaVersion;
        public IReadOnlyList<CreatureAnimationSetData> Sets => sets;
        public IReadOnlyList<CreatureAnimationDirectionMapping> DirectionMap => directionMap;

        // Камера KS Sprite Renderer повёрнута на 30°: шесть ракурсов совпадают
        // с шестью соседями гекса. Какая папка какому соседу соответствует,
        // выставлена художником на первом настоящем существе (Ополченец,
        // 01.10.2026): Front — вправо, дальше по кругу против часовой стрелки.
        public static CreatureAnimationDirectionMapping[] DefaultDirectionMap()
        {
            return new[]
            {
                new CreatureAnimationDirectionMapping(CreatureAnimationDirection.Front, HexFacing.East),
                new CreatureAnimationDirectionMapping(CreatureAnimationDirection.FrontRight, HexFacing.NorthEast),
                new CreatureAnimationDirectionMapping(CreatureAnimationDirection.BackRight, HexFacing.NorthWest),
                new CreatureAnimationDirectionMapping(CreatureAnimationDirection.Back, HexFacing.West),
                new CreatureAnimationDirectionMapping(CreatureAnimationDirection.BackLeft, HexFacing.SouthWest),
                new CreatureAnimationDirectionMapping(CreatureAnimationDirection.FrontLeft, HexFacing.SouthEast)
            };
        }

        // Идемпотентно. Схема 1: таблица ракурсов по умолчанию.
        public bool MigrateIfNeeded()
        {
            bool changed = false;
            if (sets == null)
            {
                sets = new List<CreatureAnimationSetData>();
                changed = true;
            }
            if (!IsDirectionMapValid())
            {
                ResetDirectionMap();
                changed = true;
            }
            if (schemaVersion < CurrentSchemaVersion)
            {
                schemaVersion = CurrentSchemaVersion;
                changed = true;
            }
            return changed;
        }

        public void ResetDirectionMap()
        {
            directionMap = new List<CreatureAnimationDirectionMapping>(DefaultDirectionMap());
        }

        // Каждый ракурс ровно один раз, каждое направление ровно один раз.
        public bool IsDirectionMapValid()
        {
            if (directionMap == null || directionMap.Count != CreatureAnimationLabels.DirectionCount)
                return false;
            bool[] seenDirections = new bool[CreatureAnimationLabels.DirectionCount];
            bool[] seenFacings = new bool[CreatureAnimationLabels.DirectionCount];
            foreach (CreatureAnimationDirectionMapping entry in directionMap)
            {
                if (entry == null)
                    return false;
                int direction = (int)entry.Direction;
                int facing = (int)entry.Facing;
                if (direction < 0 || direction >= seenDirections.Length || facing < 0 || facing >= seenFacings.Length ||
                    seenDirections[direction] || seenFacings[facing])
                {
                    return false;
                }
                seenDirections[direction] = true;
                seenFacings[facing] = true;
            }
            return true;
        }

        public HexFacing GetFacing(CreatureAnimationDirection direction)
        {
            if (directionMap != null)
            {
                foreach (CreatureAnimationDirectionMapping entry in directionMap)
                {
                    if (entry != null && entry.Direction == direction)
                        return entry.Facing;
                }
            }
            foreach (CreatureAnimationDirectionMapping entry in DefaultDirectionMap())
            {
                if (entry.Direction == direction)
                    return entry.Facing;
            }
            return HexFacing.SouthEast;
        }

        public CreatureAnimationDirection GetDirection(HexFacing facing)
        {
            if (IsDirectionMapValid())
            {
                foreach (CreatureAnimationDirectionMapping entry in directionMap)
                {
                    if (entry.Facing == facing)
                        return entry.Direction;
                }
            }
            foreach (CreatureAnimationDirectionMapping entry in DefaultDirectionMap())
            {
                if (entry.Facing == facing)
                    return entry.Direction;
            }
            return CreatureAnimationDirection.Front;
        }

        // Меняет направление ракурса; прежний владелец направления получает
        // освободившееся, чтобы таблица оставалась взаимно однозначной.
        public void AssignFacing(CreatureAnimationDirection direction, HexFacing facing)
        {
            if (!IsDirectionMapValid())
                ResetDirectionMap();
            CreatureAnimationDirectionMapping target = null;
            CreatureAnimationDirectionMapping owner = null;
            foreach (CreatureAnimationDirectionMapping entry in directionMap)
            {
                if (entry.Direction == direction)
                    target = entry;
                if (entry.Facing == facing)
                    owner = entry;
            }
            if (target == null || owner == null || target == owner)
                return;
            HexFacing previous = target.Facing;
            target.SetFacing(facing);
            owner.SetFacing(previous);
        }

        public CreatureAnimationSetData FindSet(string setId)
        {
            if (string.IsNullOrWhiteSpace(setId) || sets == null)
                return null;
            for (int i = 0; i < sets.Count; i++)
            {
                if (sets[i] != null && string.Equals(sets[i].Id, setId, StringComparison.Ordinal))
                    return sets[i];
            }
            return null;
        }

        public CreatureAnimationSetData AddSet(string setId, string displayName)
        {
            if (string.IsNullOrWhiteSpace(setId))
                throw new ArgumentException("ID набора анимаций не может быть пустым.", nameof(setId));
            if (FindSet(setId) != null)
                throw new InvalidOperationException("Набор анимаций " + setId + " уже есть.");
            if (sets == null)
                sets = new List<CreatureAnimationSetData>();
            CreatureAnimationSetData set = new CreatureAnimationSetData(setId, displayName);
            sets.Add(set);
            return set;
        }

        public bool RemoveSet(string setId)
        {
            return sets != null && sets.RemoveAll(set => set == null || string.Equals(set.Id, setId, StringComparison.Ordinal)) > 0;
        }

        public string MakeUniqueSetId(string seed)
        {
            string baseId = string.IsNullOrWhiteSpace(seed) ? "set" : seed.Trim();
            string candidate = baseId;
            int suffix = 2;
            while (FindSet(candidate) != null)
                candidate = baseId + "_" + suffix++;
            return candidate;
        }
    }
}
