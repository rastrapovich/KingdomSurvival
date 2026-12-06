using System.Collections.Generic;
using KingdomSurvival.BattlefieldDatabase;
using KingdomSurvival.SettlementDatabase;
using UnityEngine;
using UnityEngine.UIElements;

// 06.12.2026: деревня из «Исследования места» (вид «Деревня»): её фон, точки
// и жители заменяют рисунок и точки Базы поселений. Дела точек — действия
// профиля (торговля, корчма, доска); жители — разговор, торговля или
// приветствие. Без записи деревни — прежний рисунок профиля.
public partial class PrototypeUIController
{
    private readonly Dictionary<Texture2D, Sprite> villageSprites = new Dictionary<Texture2D, Sprite>();

    private ExplorationVillageEntry CurrentSettlementVillage()
    {
        if (gameState == null || string.IsNullOrEmpty(settlementLocationId))
            return null;
        SettlementInstanceData instance = SettlementService.FindInstance(gameState, settlementLocationId);
        SettlementProfileDefinition profile = SettlementService.Profile(gameState, settlementLocationId);
        bool template = profile != null && profile.Kind == SettlementKind.Village;
        return ExplorationVillages.For(ExplorationDatabaseAsset.Load(), settlementLocationId, instance?.ProfileId, template);
    }

    // Фон деревни спрайтом (кадрирование экрана поселения работает со спрайтом).
    private Sprite VillageBackgroundSprite(ExplorationVillageEntry village)
    {
        Texture2D texture = village?.Background;
        if (texture == null)
            return null;
        if (!villageSprites.TryGetValue(texture, out Sprite sprite) || sprite == null)
        {
            sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = texture.name;
            villageSprites[texture] = sprite;
        }
        return sprite;
    }

    // Место точки дела: точка деревни с этим действием.
    private static bool TryVillagePoint(ExplorationVillageEntry village, string actionId, out Vector2 position, out string title)
    {
        position = default;
        title = null;
        ExplorationVillagePoint point = village?.Points?.Find(p => p != null && !string.IsNullOrEmpty(p.ActionId) && p.ActionId == actionId);
        if (point == null)
            return false;
        position = point.Position;
        title = point.Title;
        return true;
    }

    // Жители с точкой — свои точки на рисунке.
    private void AddVillageResidentPoints(ExplorationVillageEntry village, Texture2D available, float artSize)
    {
        if (village?.Residents == null || settlementPointLayer == null)
            return;
        foreach (ExplorationVillageResident resident in village.Residents)
        {
            ExplorationVillagePoint point = resident != null ? village.FindPoint(resident.PointId) : null;
            if (point == null)
                continue;
            Button button = InstantiateFlatTemplate<Button>(settlementPointTemplate, "exploration-node");
            if (button == null)
                return;
            button.name = "settlement-resident-" + resident.Id;
            button.style.position = Position.Absolute;
            button.style.width = SettlementPointDiameter;
            button.style.height = SettlementPointDiameter;
            button.style.marginLeft = -SettlementPointDiameter / 2f;
            button.style.marginTop = -SettlementPointDiameter / 2f;
            button.EnableInClassList("exploration-node--art", available != null);
            button.EnableInClassList("exploration-node--available", true);
            VisualElement body = button.Q("exploration-node-body");
            if (body != null)
            {
                Texture2D texture = resident.Portrait != null ? resident.Portrait : available;
                body.style.backgroundImage = texture != null ? new StyleBackground(texture) : new StyleBackground((Texture2D)null);
                body.style.display = texture != null ? DisplayStyle.Flex : DisplayStyle.None;
                body.style.width = artSize;
                body.style.height = artSize;
                body.style.left = (SettlementPointDiameter - artSize) / 2f;
                body.style.top = (SettlementPointDiameter - artSize) / 2f;
            }
            Label icon = button.Q<Label>("exploration-node-icon");
            if (icon != null)
                icon.style.display = available != null ? DisplayStyle.None : DisplayStyle.Flex;
            Label name = button.Q<Label>("exploration-node-name");
            if (name != null)
            {
                name.text = resident.Name;
                name.style.display = DisplayStyle.Flex;
                name.style.fontSize = 14;
            }
            button.tooltip = string.IsNullOrEmpty(resident.Role) ? resident.Name : resident.Name + " — " + resident.Role;
            ExplorationVillageResident captured = resident;
            button.clicked += () =>
            {
                if (IsSettlementScreenOpen)
                    TalkToVillageResident(captured);
            };
            settlementPointLayer.Add(button);
            settlementPoints.Add((button, point.Position));
        }
    }

    // Житель: разговор Базы диалогов → торговец профиля → приветствие.
    private void TalkToVillageResident(ExplorationVillageResident resident)
    {
        if (resident == null)
            return;
        if (!string.IsNullOrEmpty(resident.DialogueId) && SettlementDialogueExists(resident.DialogueId))
        {
            StartSettlementDialogue(resident.DialogueId);
            return;
        }
        SettlementProfileDefinition profile = SettlementService.Profile(gameState, settlementLocationId);
        if (!string.IsNullOrEmpty(resident.MerchantId) && profile?.FindMerchant(resident.MerchantId) != null)
        {
            OpenMerchantTalk(new SettlementPersonDefinition
            {
                Id = resident.Id,
                DisplayName = resident.Name,
                Role = resident.Role,
                MerchantId = resident.MerchantId
            });
            ShowVillageResidentPortrait(resident);
            return;
        }
        string greeting = string.IsNullOrWhiteSpace(resident.Greeting) ? "Кивает и возвращается к своим делам." : resident.Greeting;
        ShowSettlementTalk(resident.Name, resident.Role,
            new List<(string, bool)> { (greeting, false) },
            new List<(string, string, bool, System.Action)> { ("settlement-resident-back", "Назад", true, CloseSettlementTalk) });
        ShowVillageResidentPortrait(resident);
    }

    private void ShowVillageResidentPortrait(ExplorationVillageResident resident)
    {
        if (narrativePortrait == null || resident?.Portrait == null || !IsSettlementTalkOpen)
            return;
        narrativePortrait.style.backgroundImage = new StyleBackground(resident.Portrait);
        narrativePortrait.style.display = DisplayStyle.Flex;
    }
}
