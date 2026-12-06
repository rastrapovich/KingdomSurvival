using System.Collections.Generic;
using KingdomSurvival.SettlementDatabase;
using UnityEngine;
using UnityEngine.UIElements;

// 06.12.2026: поселение — тем же экраном и окном, что исследуемое место
// (шахта, пещера). Левая колонка экрана скрыта; описание, дела, люди и выход
// показываются в общем окне диалога (оформление исследования), справа.
// Изображение деревни и точки зданий сдвинуты левее окна. Выход — только
// вариантом «Уйти» в окне. Торговля и доска — прежние страницы во весь экран
// (окно на это время скрыто); разговоры — прежним окном поверх.
public partial class PrototypeUIController
{
    private const string SettlementDialogueClass = "settlement-screen--dialogue";
    private const string SettlementPanelContentName = "settlement-dialogue-content";
    private bool settlementPanelShown;
    private bool settlementPanelGeometryBound;

    // Окно поселения можно показать: экран открыт, поверх ничего нет.
    private bool CanShowSettlementPanel =>
        IsSettlementScreenOpen && narrativeDialogueOverlay != null && narrativeHistoryContainer != null &&
        narrativeChoicesContainer != null && !IsNarrativeDialogueActive && !IsSettlementTalkOpen &&
        !IsSettlementTradeOpen && !IsSettlementBoardOpen && !IsSettlementConfirmOpen;

    // Окно диалога сейчас поверх деревни (её окно или разговор, на время
    // которого экран поселения приостановлен) — без затемнения.
    private bool IsNarrativeOverVillage =>
        IsSettlementScreenOpen || !string.IsNullOrEmpty(settlementSuspendedLocationId);

    // Вызывается в конце RenderSettlement и при смене страниц.
    private void RefreshSettlementPanel()
    {
        if (!CanShowSettlementPanel)
        {
            HideSettlementPanel();
            return;
        }
        RenderSettlementPanel();
    }

    private void RenderSettlementPanel()
    {
        settlementScreen?.AddToClassList(SettlementDialogueClass);
        EnterExplorationOverlayMode();
        narrativeDialogueOverlay.RemoveFromClassList(DialogueOverPlaceClass);

        LocationData location = gameState.FindLocation(settlementLocationId);
        SettlementProfileDefinition profile = SettlementService.Profile(gameState, settlementLocationId);
        string place = settlementTitle != null ? settlementTitle.text : (location != null ? location.Name : "Поселение");

        // Рассказчик — само место: имя и рисунок в рамке портрета, как у входа в шахту.
        if (narrativeSpeakerLabel != null)
        {
            narrativeSpeakerLabel.text = location != null ? location.Name : place;
            narrativeSpeakerLabel.pickingMode = PickingMode.Ignore;
        }
        if (narrativeRoleLabel != null)
        {
            narrativeRoleLabel.text = profile != null ? KindLabel(profile.Kind) : string.Empty;
            narrativeRoleLabel.pickingMode = PickingMode.Ignore;
        }
        if (narrativePortrait != null)
        {
            Sprite picture = SettlementMainSprite(out _);
            narrativePortrait.style.display = DisplayStyle.Flex;
            narrativePortrait.style.backgroundImage = picture != null ? new StyleBackground(picture) : new StyleBackground((Texture2D)null);
        }

        narrativeHistoryContainer.Clear();
        VisualElement content = new VisualElement { name = SettlementPanelContentName };
        content.AddToClassList("text-exploration-panel-content");
        VisualElement header = new VisualElement();
        header.AddToClassList("text-exploration-header");
        header.Add(PanelLabel("settlement-dialogue-place", place.ToUpperInvariant(), "text-exploration-place"));
        header.Add(PanelLabel("settlement-dialogue-time", settlementSubtitle != null ? settlementSubtitle.text : string.Empty, "text-exploration-time"));
        content.Add(header);
        AddPanelText(content, "settlement-dialogue-description", settlementDescription?.text, null);

        // Вопрос «Да/Нет» (платные сведения корчмы и т. п.) — тем же окном.
        narrativeChoicesContainer.Clear();
        if (settlementInlineConfirmAction != null)
        {
            AddPanelText(content, "settlement-dialogue-confirm", settlementInlineConfirmText, null);
            AddTextChoice("settlement-inline-confirm-yes", "Да", null, () =>
            {
                System.Action yes = settlementInlineConfirmAction;
                settlementInlineConfirmText = null;
                settlementInlineConfirmAction = null;
                if (!IsSettlementScreenOpen)
                    return;
                yes?.Invoke();
                if (CanShowSettlementPanel)
                    RefreshSettlementPanel();
            });
            AddTextChoice("settlement-inline-confirm-no", "Нет", null, () =>
            {
                settlementInlineConfirmText = null;
                settlementInlineConfirmAction = null;
                if (IsSettlementScreenOpen)
                    RefreshSettlementPanel();
            }, "text-exploration-choice--exit");
            FinishSettlementPanel(content);
            return;
        }

        // Дела страницы — из той же колонки (её кнопки собраны RenderSettlement).
        List<VisualElement> items = new List<VisualElement>(settlementActions.Children());
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] is Button button)
            {
                string hint = i + 1 < items.Count && items[i + 1] is Label next && next.ClassListContains("settlement-action-hint") ? next.text : null;
                System.Action act = button.userData as System.Action;
                Button choice = AddTextChoice("settlement-choice-" + i, button.text, null, () =>
                {
                    if (IsSettlementScreenOpen)
                        act?.Invoke();
                });
                if (choice == null)
                    continue;
                choice.SetEnabled(button.enabledSelf);
                choice.tooltip = hint ?? string.Empty;
                if (!button.enabledSelf && !string.IsNullOrWhiteSpace(hint))
                    AddPanelText(content, "settlement-dialogue-blocked-" + i, button.text + ": " + hint, "text-exploration-risk");
                if (hint != null)
                    i++;
            }
            else if (items[i] is Label label && label.ClassListContains("settlement-action-hint"))
                AddPanelText(content, "settlement-dialogue-hint-" + i, label.text, null);
        }

        // Люди рядом (площадь или корчма) — разговор вариантом окна.
        foreach (SettlementPersonDefinition person in SettlementPanelPeople(profile))
        {
            SettlementPersonDefinition captured = person;
            string role = string.IsNullOrEmpty(person.Role) ? string.Empty : " — " + person.Role.ToLowerInvariant();
            AddTextChoice("settlement-person-" + person.Id, "Поговорить: " + person.DisplayName + role, null, () =>
            {
                if (IsSettlementScreenOpen)
                    TalkToSettlementPerson(captured);
            });
        }

        // Жители деревни «Исследования места».
        var village = settlementMode == SettlementMode.Main ? CurrentSettlementVillage() : null;
        if (village?.Residents != null)
            foreach (var resident in village.Residents)
            {
                if (resident == null || string.IsNullOrEmpty(resident.Name))
                    continue;
                var captured = resident;
                string role = string.IsNullOrEmpty(resident.Role) ? string.Empty : " — " + resident.Role.ToLowerInvariant();
                AddTextChoice("settlement-resident-choice-" + resident.Id, "Поговорить: " + resident.Name + role, null, () =>
                {
                    if (IsSettlementScreenOpen)
                        TalkToVillageResident(captured);
                });
            }

        AddPanelText(content, "settlement-dialogue-message", settlementMessage?.text, "event-dialogue-consequence");

        // Выход — только отсюда.
        Button leave = AddTextChoice("settlement-choice-leave", "Уйти", null, OnSettlementExitClicked, "text-exploration-choice--exit");
        if (leave != null)
        {
            bool resting = CampRest.IsResting(gameState);
            leave.SetEnabled(!resting);
            leave.tooltip = resting ? "Отряд спит — уйти до утра нельзя." : SettlementCampService.HasCamp(gameState) ? "К лагерю у поселения." : "Отряд выйдет на карту.";
        }

        FinishSettlementPanel(content);
    }

    private void FinishSettlementPanel(VisualElement content)
    {
        VisualElement entry = new VisualElement();
        entry.AddToClassList("narrative-dialogue-history-entry");
        entry.Add(content);
        narrativeHistoryContainer.Add(entry);
        ApplyNarrativeLayoutPresentation();
        narrativeDialogueOverlay.style.display = DisplayStyle.Flex;
        narrativeDialogueOverlay.BringToFront();
        if (narrativeTextScroll != null)
            narrativeTextScroll.scrollOffset = Vector2.zero;
        settlementPanelShown = true;
        BindSettlementPanelGeometry();
        settlementScreen?.schedule.Execute(FitSettlementArtToPanel);
    }

    private List<SettlementPersonDefinition> SettlementPanelPeople(SettlementProfileDefinition profile)
    {
        List<SettlementPersonDefinition> people = new List<SettlementPersonDefinition>();
        IEnumerable<SettlementPersonDefinition> source =
            settlementMode == SettlementMode.Tavern ? TavernPeople(TavernService.Tavern(gameState, settlementLocationId))
            : settlementMode == SettlementMode.Main && profile != null ? profile.People
            : null;
        if (source == null)
            return people;
        foreach (SettlementPersonDefinition person in SettlementService.VisiblePeople(gameState, new List<SettlementPersonDefinition>(source), settlementLocationId))
        {
            bool talk = !string.IsNullOrEmpty(person.DialogueId) && SettlementDialogueExists(person.DialogueId);
            bool trades = !string.IsNullOrEmpty(person.MerchantId) && profile?.FindMerchant(person.MerchantId) != null;
            if ((talk || trades) && !people.Exists(p => p.Id == person.Id))
                people.Add(person);
        }
        return people;
    }

    // Тот же выбор, что клик по карточке человека.
    private void TalkToSettlementPerson(SettlementPersonDefinition person)
    {
        bool trades = !string.IsNullOrEmpty(person.MerchantId) &&
                      SettlementService.Profile(gameState, settlementLocationId)?.FindMerchant(person.MerchantId) != null;
        if (trades)
            OpenMerchantTalk(person);
        else if (!string.IsNullOrEmpty(person.DialogueId))
            StartSettlementDialogue(person.DialogueId);
    }

    // Окно уходит (страница торговли/доски, разговор, выход): экран снова целиком.
    private void HideSettlementPanel()
    {
        // Незаданный вопрос окна не переживает его закрытия.
        settlementInlineConfirmText = null;
        settlementInlineConfirmAction = null;
        settlementScreen?.RemoveFromClassList(SettlementDialogueClass);
        if (settlementArt != null)
            settlementArt.style.right = StyleKeyword.Null;
        VisualElement footer = settlementScreen?.Q<VisualElement>("settlement-footer");
        if (footer != null)
            footer.style.right = StyleKeyword.Null;
        if (settlementGallery != null)
            settlementGallery.style.right = StyleKeyword.Null;
        if (!settlementPanelShown)
            return;
        settlementPanelShown = false;
        if (narrativeDialogueOverlay == null)
            return;
        if (!IsNarrativeDialogueActive && !IsSettlementTalkOpen)
        {
            narrativeHistoryContainer?.Clear();
            narrativeChoicesContainer?.Clear();
            narrativeDialogueOverlay.style.display = DisplayStyle.None;
        }
        LeaveExplorationOverlayMode();
        if (narrativePortrait != null)
            narrativePortrait.style.display = DisplayStyle.Flex;
    }

    // Перед разговором: окно освобождается под сцену, не закрываясь.
    private void ReleaseSettlementPanelForTalk()
    {
        if (!settlementPanelShown)
            return;
        settlementPanelShown = false;
        LeaveExplorationOverlayMode();
    }

    private void BindSettlementPanelGeometry()
    {
        if (settlementPanelGeometryBound || narrativeDialogueOverlay == null)
            return;
        VisualElement panel = narrativeDialogueOverlay.Q<VisualElement>("narrative-dialogue-panel");
        if (panel == null)
            return;
        settlementPanelGeometryBound = true;
        panel.RegisterCallback<GeometryChangedEvent>(_ =>
        {
            if (settlementPanelShown)
                FitSettlementArtToPanel();
        });
    }

    // Рисунок и точки — левее окна (как в исследовании места).
    private void FitSettlementArtToPanel()
    {
        if (!settlementPanelShown || settlementArt == null || settlementScreen == null)
            return;
        VisualElement panel = narrativeDialogueOverlay?.Q<VisualElement>("narrative-dialogue-panel");
        if (panel == null)
            return;
        float screenWidth = settlementScreen.layout.width;
        float left = panel.worldBound.xMin - settlementScreen.worldBound.xMin;
        if (screenWidth < 1f || float.IsNaN(left) || left <= 0f || left >= screenWidth)
            return;
        float right = screenWidth - left;
        // Нижняя полоса (отряд, журнал) — под рисунком, не под окном.
        VisualElement footer = settlementScreen.Q<VisualElement>("settlement-footer");
        if (footer != null && Mathf.Abs(footer.resolvedStyle.right - right) >= 0.5f)
            footer.style.right = right;
        if (settlementGallery != null)
            settlementGallery.style.right = right + 24f;
        if (Mathf.Abs(settlementArt.resolvedStyle.right - right) < 0.5f)
            return;
        settlementArt.style.right = right;
    }
}
