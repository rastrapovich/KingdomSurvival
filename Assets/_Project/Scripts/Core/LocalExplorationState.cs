using System;
using System.Collections.Generic;

// ПР-12К (канон v1.53 §28.3): изменяемое состояние исследуемых мест в
// партии. Авторская конфигурация места — LocalLocationDefinition; здесь
// только то, что изменилось и должно пережить выход, повторный вход и
// сохранение. Находки, у которых уже есть флаг истории (железо шахты),
// хранятся флагом истории, а не здесь: двух источников истины нет.
// Координаты — точки рисунка места (пиксели, Y вниз), как на глобальной карте.

[Serializable]
public sealed class LocalActorStateData
{
    // PersonId участника похода или InstanceId противника места.
    public string ActorId = string.Empty;
    public float X;
    public float Y;
    // Ракурс фигуры (0..5, порядок направлений гекса).
    public int Facing;
    // Противник: текущее здоровье (0 — полный запас шаблона) и исход.
    public int HitPoints;
    public bool Defeated;
}

[Serializable]
public sealed class LocalLocationStateData
{
    public string LocalLocationId = string.Empty;
    public bool Visited;
    // Однократные действия, которые уже отработали (ID объекта места).
    public List<string> DoneInteractionIds = new List<string>();
    // Противники места по устойчивым InstanceId: здоровье, позиция, исход.
    public List<LocalActorStateData> Enemies = new List<LocalActorStateData>();
    // Столкновения, завершённые победой: повторно не начинаются.
    public List<string> ResolvedEncounterIds = new List<string>();
    // Применённые к месту итоги боёв (BattleId): повтор не меняет место.
    public List<string> AppliedBattleIds = new List<string>();
    // Текстовое исследование (бриф 30.11.2026): завершённые и раскрытые
    // этапы, выбранные ситуации и итоги действий. Пусто у прежних партий —
    // их итоги читаются из флагов и записей выше.
    public List<ExplorationRecordData> ExplorationRecords = new List<ExplorationRecordData>();
    // Точки и раскладка этой партии уже выбраны (выбор не перебрасывается).
    public bool ExplorationPoolGenerated;
    public int ExplorationVisits;
}

// Запись текстового исследования. ActionId пуст — запись этапа (завершён,
// раскрыт); иначе — запись действия: выбранная ситуация, итог, число раз.
[Serializable]
public sealed class ExplorationRecordData
{
    public string StageId = string.Empty;
    public string ActionId = string.Empty;
    public bool Completed;
    public bool Revealed;
    // Место пула (PoolSlot) занято точкой в этой партии.
    public bool PoolPicked;
    // Точка исследована («?» снят): описание и итог видны.
    public bool Explored;
    // Раскладка партии: положение в долях рисунка и точка, от которой идёт линия.
    public bool Placed;
    public float X;
    public float Y;
    public string ParentId = string.Empty;
    // Действие: ID ситуации фиксируется, как только итог может стать известен.
    public string SituationId = string.Empty;
    public string ResultText = string.Empty;
    // Строка проверки героя (что проверяли, кости, итог) для окна рассказчика.
    public string CheckText = string.Empty;
    public bool CheckFailed;
    public int CompletedOnVisit;
    // Игрок не стал пробовать («Пойти дальше»).
    public bool Skipped;
    // Сделан первый шаг «Осмотреть».
    public bool Inspected;
    public int Count;
    // 03.12.2026: противники схватки этой точки — заводятся при первом бое
    // по строке (вид, уровень, число), раны сохраняются после отхода.
    public List<ExplorationEnemyState> Enemies = new List<ExplorationEnemyState>();
    public bool EnemiesCreated;
    public int BattleAttempts;
}

[Serializable]
public sealed class LocalExplorationStateData
{
    public List<LocalLocationStateData> Locations = new List<LocalLocationStateData>();

    // Активный слой: отряд внутри исследуемого места. False — глобальная
    // карта (или прежний текстовый вход в место).
    public bool IsActive;
    public string ActiveLocalLocationId = string.Empty;
    // Каким входом вошли — туда же ведёт выход по умолчанию.
    public string EntranceId = string.Empty;
    // Позиции и ракурсы присутствующих участников похода внутри места.
    public List<LocalActorStateData> Party = new List<LocalActorStateData>();
    // Сообщение игроку после восстановления (место недоступно и т. п.).
    public string PendingNotice = string.Empty;

    // Текстовое исследование: открытый экран места (пусто — его нет).
    public string TextLocationId = string.Empty;
    // Место карты, у которого открыт вид (ключ состояния вида).
    public string TextPlaceId = string.Empty;
    public string TextSelectedStageId = string.Empty;
    // Подтверждённое, но ещё не завершённое действие (идёт сцена).
    public string TextPendingStageId = string.Empty;
    public string TextPendingActionId = string.Empty;
    // Схватка, начатая со схемы: бой идёт на поле места, итог — на схему.
    public string TextBattleStageId = string.Empty;
    public string TextBattleActionId = string.Empty;
}

// Противник схватки точки исследования: конкретный экземпляр со своими ранами.
[Serializable]
public sealed class ExplorationEnemyState
{
    public string InstanceId = string.Empty;
    public string UnitTypeId = string.Empty;
    public int Level = 1;
    // 0 — полное здоровье (ещё не ранен).
    public int HitPoints;
    public bool Defeated;
}
