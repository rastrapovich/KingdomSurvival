using System.Collections.Generic;
using KingdomSurvival.SettlementDatabase;
using UnityEngine;
using UnityEngine.UIElements;

// 12Х (канон v1.76 §28.3): главная страница экрана поселения — иллюстрация
// деревни с круглыми точками зданий, теми же, что у исследования места
// (шаблон ExplorationStageNode, картинки ExplorationUI/Nodes). Точка — действие
// профиля Базы поселений (корчма, лавка, доска, знахарка, староста, ночлег);
// клик открывает его дело. Деревню не исследуют: у точек нет этапов,
// завершения и прогресса. Место точки — SettlementArt.Points, без записи —
// раскладка по умолчанию. Без изображения — прежние кнопки слева.
public partial class PrototypeUIController
{
    private const float SettlementPointDiameter = 46f;

    private VisualElement settlementPointLayer;
    private readonly List<(Button Button, Vector2 Image)> settlementPoints = new List<(Button, Vector2)>();
    private VisualTreeAsset settlementPointTemplate;
    private Rect settlementImageUv = new Rect(0f, 0f, 1f, 1f);
    private Rect settlementImageDraw = new Rect(0f, 0f, 1f, 1f);
    private bool settlementImageShown;

    // Изображение главной страницы (с вариантом) и запись профиля; null — нет.
    private Sprite SettlementMainSprite(out SettlementProfileEntry entry)
    {
        entry = null;
        if (gameState == null || string.IsNullOrEmpty(settlementLocationId))
            return null;
        SettlementDatabaseAsset database = SettlementDatabaseRuntime.Load();
        SettlementInstanceData instance = SettlementService.FindInstance(gameState, settlementLocationId);
        entry = database != null && instance != null ? database.FindEntry(instance.ProfileId) : null;
        // Деревня «Исследования места» — её фон.
        Sprite village = VillageBackgroundSprite(CurrentSettlementVillage());
        if (village != null)
            return village;
        if (entry?.Art == null)
            return null;
        Sprite sprite = database.ScreenImage(instance.ProfileId, SettlementService.ActiveVariant(gameState, entry.Data)?.Id);
        return sprite != null && sprite.texture != null ? sprite : null;
    }

    // Точки вместо кнопок: главная страница и есть изображение.
    private bool SettlementPointsMode(SettlementProfileDefinition profile) =>
        settlementMode == SettlementMode.Main && profile != null && !IsSettlementTradeOpen && !IsSettlementBoardOpen &&
        SettlementMainSprite(out _) != null;

    // Видимые действия профиля с доступностью и пояснением — общий отбор для
    // точек и кнопок.
    private List<(SettlementActionDefinition Action, bool Enabled, string Hint)> SettlementVisibleActions(SettlementProfileDefinition profile)
    {
        List<(SettlementActionDefinition, bool, string)> result = new List<(SettlementActionDefinition, bool, string)>();
        if (profile?.Actions == null)
            return result;
        NarrativeEvaluationContext context = SettlementService.Context(gameState);
        foreach (SettlementActionDefinition action in profile.Actions)
        {
            if (action == null || !(action.ShowConditions?.Evaluate(context) ?? true))
                continue;
            if (!SettlementActionWired(profile, action))
                continue;
            bool enabled = action.EnableConditions?.Evaluate(context) ?? true;
            string reason = enabled ? string.Empty : (string.IsNullOrWhiteSpace(action.DisabledReason) ? "Сейчас недоступно." : action.DisabledReason);
            if (enabled && action.Type == SettlementActionType.Rest && !TavernService.CanLodge(gameState, settlementLocationId, out string lodgeReason))
            {
                enabled = false;
                reason = lodgeReason;
            }
            if (enabled && action.Type == SettlementActionType.Healer && !WoundRecovery.CanVisitHealer(gameState, action.Price, out string healerReason))
            {
                enabled = false;
                reason = healerReason;
            }
            string hint = enabled ? action.Hint : reason;
            if (action.Type == SettlementActionType.Healer && action.Price > 0)
                hint = (string.IsNullOrEmpty(hint) ? string.Empty : hint + " ") + "Цена: " + action.Price + " серебра за раненого.";
            if (action.Type == SettlementActionType.NoticeBoard && enabled)
            {
                int unread = NoticeBoardService.UnreadCount(gameState, settlementLocationId);
                if (unread > 0)
                    hint = (string.IsNullOrEmpty(hint) ? string.Empty : hint + " ") + "Новых: " + unread + ".";
            }
            result.Add((action, enabled, hint));
        }
        return result;
    }

    private void EnsureSettlementPointLayer()
    {
        if (settlementPointLayer != null || settlementArt == null)
            return;
        settlementPointLayer = new VisualElement { name = "settlement-points", pickingMode = PickingMode.Ignore };
        settlementPointLayer.style.position = Position.Absolute;
        settlementPointLayer.style.left = 0;
        settlementPointLayer.style.top = 0;
        settlementPointLayer.style.right = 0;
        settlementPointLayer.style.bottom = 0;
        settlementArt.Add(settlementPointLayer);
    }

    private void ClearSettlementPoints()
    {
        foreach ((Button button, Vector2 _) in settlementPoints)
            button.RemoveFromHierarchy();
        settlementPoints.Clear();
    }

    // Главная страница: точки на изображении; слева — только люди и пояснение.
    private void RebuildSettlementPoints(SettlementProfileDefinition profile)
    {
        ClearSettlementPoints();
        if (!SettlementPointsMode(profile))
            return;
        EnsureSettlementPointLayer();
        if (settlementPointLayer == null)
            return;
        SettlementMainSprite(out SettlementProfileEntry entry);
        var village = CurrentSettlementVillage();
        settlementPointTemplate ??= Resources.Load<VisualTreeAsset>("Templates/ExplorationStageNode");
        List<(SettlementActionDefinition Action, bool Enabled, string Hint)> actions = SettlementVisibleActions(profile);
        Texture2D available = ExplorationArtTexture("Nodes/node_unexplored");
        Texture2D locked = ExplorationArtTexture("Nodes/node_locked");
        float artSize = SettlementPointDiameter * NodeArtScale;
        for (int i = 0; i < actions.Count; i++)
        {
            (SettlementActionDefinition action, bool enabled, string hint) = actions[i];
            Button button = InstantiateFlatTemplate<Button>(settlementPointTemplate, "exploration-node");
            if (button == null)
                break;
            button.name = "settlement-point-" + action.Id;
            button.style.position = Position.Absolute;
            button.style.width = SettlementPointDiameter;
            button.style.height = SettlementPointDiameter;
            button.style.marginLeft = -SettlementPointDiameter / 2f;
            button.style.marginTop = -SettlementPointDiameter / 2f;
            bool art = available != null;
            button.EnableInClassList("exploration-node--art", art);
            button.EnableInClassList("exploration-node--available", enabled);
            button.EnableInClassList("exploration-node--locked", !enabled);
            VisualElement body = button.Q("exploration-node-body");
            Texture2D texture = enabled ? available : (locked ?? available);
            if (body != null)
            {
                body.style.backgroundImage = texture != null ? new StyleBackground(texture) : new StyleBackground((Texture2D)null);
                body.style.display = texture != null ? DisplayStyle.Flex : DisplayStyle.None;
                body.style.width = artSize;
                body.style.height = artSize;
                body.style.left = (SettlementPointDiameter - artSize) / 2f;
                body.style.top = (SettlementPointDiameter - artSize) / 2f;
            }
            Label icon = button.Q<Label>("exploration-node-icon");
            if (icon != null)
            {
                icon.text = enabled ? "•" : "–";
                icon.style.display = art ? DisplayStyle.None : DisplayStyle.Flex;
            }
            // Подпись здания видна всегда: деревню читают по ним, а не наводя мышь.
            Label name = button.Q<Label>("exploration-node-name");
            if (name != null)
            {
                name.text = action.Label;
                name.style.display = DisplayStyle.Flex;
                name.style.fontSize = 14;
            }
            button.tooltip = string.IsNullOrWhiteSpace(hint) ? action.Label : hint;
            SettlementActionDefinition captured = action;
            string blocked = hint;
            button.clicked += () =>
            {
                if (!IsSettlementScreenOpen)
                    return;
                if (enabled)
                    RunSettlementAction(captured);
                else
                    ShowSettlementMessage(captured.Label + ": " + blocked);
            };
            Vector2 at = TryVillagePoint(village, action.Id, out Vector2 villagePoint, out _)
                ? villagePoint
                : entry?.Art != null && entry.Art.TryGetPoint(action.Id, out Vector2 authored)
                ? authored
                : SettlementImageMath.DefaultPoint(i, actions.Count);
            settlementPointLayer.Add(button);
            settlementPoints.Add((button, at));
        }
        AddVillageResidentPoints(village, available, artSize);
        PlaceSettlementPoints();
    }

    // Точки — по последнему кадрированию изображения (ApplySettlementImage).
    private void PlaceSettlementPoints()
    {
        bool page = settlementMode != SettlementMode.Main || IsSettlementTradeOpen || IsSettlementBoardOpen;
        foreach ((Button button, Vector2 image) in settlementPoints)
        {
            bool inFrame = SettlementImageMath.ImageToFrame(image, settlementImageUv, settlementImageDraw, out Vector2 frame);
            if (!settlementImageShown || page || !inFrame)
            {
                button.style.display = DisplayStyle.None;
                continue;
            }
            button.style.display = DisplayStyle.Flex;
            button.style.left = Length.Percent(frame.x * 100f);
            button.style.top = Length.Percent(frame.y * 100f);
        }
    }
}
