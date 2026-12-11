using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public partial class PrototypeUIController
{
    private const string FindRewardAnnouncement = "Вы нашли кое-что интересное.";
    private const string FindRewardCurrency = "Золото";
    private const string FindRewardSkin = "Skin/Reward/";

    private GameState findRewardOwner;
    private Action continueAfterFindReward;
    private ExplorationOutcome textFindOutcome;
    private bool IsFindRewardOpen => continueAfterFindReward != null && findRewardOwner == gameState;

    private static string FindOutcomeText(ExplorationOutcome outcome, string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;
        return string.Join("\n", text.Split('\n').Where(line =>
            line.Trim() != outcome.GeneratedFindText && !outcome.RewardReports.Contains(line.Trim())));
    }

    private void ResetFindRewardAfterPartyChange()
    {
        bool staleReward = continueAfterFindReward != null && findRewardOwner != gameState;
        bool staleDialogue = narrativeDialogueOwner != null && narrativeDialogueOwner != gameState;
        if (!staleReward && !staleDialogue)
            return;
        textDeferredOutcome = null;
        textDeferredRewardShown = false;
        CloseNarrativeDialogue();
    }

    private void HoldFindReward(Action continuation)
    {
        findRewardOwner = gameState;
        continueAfterFindReward = continuation;
        PauseForBlockingModal();
        RefreshTimeControlAvailability();
    }

    private void ClearFindReward()
    {
        continueAfterFindReward = null;
        findRewardOwner = null;
        textFindOutcome = null;
    }

    private void RenderFindRewardContinue()
    {
        narrativeChoicesContainer.Clear();
        Button button = InstantiateFlatTemplate<Button>(LoadNarrativeChoiceButtonTemplate(), "narrative-dialogue-choice")
            ?? new Button();
        button.name = "find-reward-continue";
        button.text = "Продолжить";
        if (ApplyFindRewardTexture(button, "reward_button_oxblood"))
        {
            button.style.unitySliceLeft = button.style.unitySliceRight = 16;
            button.style.unitySliceTop = button.style.unitySliceBottom = 9;
        }
        button.clicked += () =>
        {
            if (!IsFindRewardOpen || button.parent != narrativeChoicesContainer)
                return;
            Action continuation = continueAfterFindReward;
            HideNarrativeCheckTooltip();
            ClearFindReward();
            continuation();
            TryShowNextQueuedModal();
            RefreshTimeControlAvailability();
            ResumeAfterBlockingModalIfReady();
        };
        narrativeChoicesContainer.Add(button);
        button.schedule.Execute(() => { if (IsFindRewardOpen) button.Focus(); });
    }

    private VisualElement BuildFindReward(FindReward reward)
    {
        VisualElement panel = FindRewardElement("find-reward");
        panel.name = "find-reward";
        panel.RegisterCallback<GeometryChangedEvent>(evt =>
        {
            if (evt.oldRect.size != evt.newRect.size)
                panel.schedule.Execute(() => narrativeTextScroll?.ScrollTo(panel));
        });
        panel.Add(FindRewardLabel(FindRewardAnnouncement, "find-reward-announcement"));

        VisualElement heading = FindRewardElement("find-reward-heading");
        heading.Add(FindRewardImage("find-reward-heading-rule", "reward_heading_rule"));
        heading.Add(FindRewardLabel("Награда", "find-reward-title"));
        panel.Add(heading);

        if (reward.Items.Count > 0)
        {
            VisualElement grid = FindRewardElement("find-reward-grid");
            foreach (FindReward.Item item in reward.Items)
                grid.Add(BuildFindRewardItem(item));
            panel.Add(grid);
        }

        if (reward.Gold > 0 || reward.Experience.Count > 0)
        {
            panel.Add(FindRewardImage("find-reward-rule", "reward_separator_horizontal"));
            VisualElement totals = FindRewardElement("find-reward-totals");
            if (reward.Gold > 0)
                totals.Add(BuildFindRewardTotal("reward_gold", FindRewardCurrency + " +" + reward.Gold));
            if (reward.Gold > 0 && reward.Experience.Count > 0)
                totals.Add(FindRewardImage("find-reward-divider", "reward_separator_vertical"));
            if (reward.Experience.Count > 0)
                totals.Add(BuildFindRewardExperience(reward.Experience));
            panel.Add(totals);
            panel.Add(FindRewardImage("find-reward-rule", "reward_separator_horizontal"));
        }
        return panel;
    }

    private VisualElement BuildFindRewardItem(FindReward.Item item)
    {
        ItemDefinition definition = ItemCatalog.Find(item.Id);
        VisualElement cell = FindRewardElement("find-reward-cell");
        VisualElement slot = FindRewardImage("find-reward-slot", "reward_slot");
        slot.style.unitySliceLeft = slot.style.unitySliceRight = 5;
        slot.style.unitySliceTop = slot.style.unitySliceBottom = 5;
        slot.RegisterCallback<GeometryChangedEvent>(evt =>
        {
            if (!Mathf.Approximately(evt.newRect.width, evt.newRect.height))
                slot.style.height = evt.newRect.width;
        });
        VisualElement icon = FindRewardElement("find-reward-item-icon");
        SetHeroItemIcon(icon, definition);
        slot.Add(icon);
        slot.Add(FindRewardLabel("×" + item.Count, "find-reward-count"));
        cell.Add(slot);
        string title = definition?.Name ?? item.Id;
        cell.Add(FindRewardLabel(title, "find-reward-item-name"));
        if (definition != null)
        {
            string description = definition.Description;
            if (definition.Uses > 0)
                description += "\nПрименений: " + item.UsesLeft;
            BindFindRewardTooltip(cell, title, description);
        }
        return cell;
    }

    private VisualElement BuildFindRewardExperience(IReadOnlyList<ExperienceGain> gains)
    {
        var people = gains.GroupBy(gain => gain.PersonId)
            .Select(person => new { Id = person.Key, Name = person.First().DisplayName, Amount = person.Sum(gain => gain.Amount) })
            .ToList();
        var hero = people.Find(person => person.Id == gameState.GetSelectedCommander()?.Id);
        bool sameAmount = people.All(person => person.Amount == people[0].Amount);
        string text = sameAmount && (people.Count > 1 || hero != null) ? "Опыт +" + people[0].Amount
            : hero != null ? "Опыт +" + hero.Amount + " · " + hero.Name
            : "Опыт · " + string.Join(", ", people.Select(person => person.Name + " +" + person.Amount));
        VisualElement total = BuildFindRewardTotal("reward_xp", text);
        BindFindRewardTooltip(total, "Опыт",
            (sameAmount && people.Count > 1 ? "+" + people[0].Amount + " каждому\n" : "") +
            string.Join("\n", people.Select(person => person.Name + " +" + person.Amount)));
        return total;
    }

    private VisualElement BuildFindRewardTotal(string texture, string text)
    {
        VisualElement total = FindRewardElement("find-reward-total");
        total.Add(FindRewardImage("find-reward-total-icon", texture));
        total.Add(FindRewardLabel(text, "find-reward-total-text"));
        return total;
    }

    private static Label FindRewardLabel(string text, string className)
    {
        Label label = new Label(text);
        label.AddToClassList("narrative-dialogue-history-text");
        label.AddToClassList(className);
        return label;
    }

    private static VisualElement FindRewardElement(string className)
    {
        VisualElement element = new VisualElement();
        element.AddToClassList(className);
        return element;
    }

    private void BindFindRewardTooltip(VisualElement anchor, string title, string text)
    {
        anchor.RegisterCallback<PointerEnterEvent>(_ => NarrativeCheckTooltipHost.ShowText(anchor, title, text));
        anchor.RegisterCallback<PointerLeaveEvent>(_ => HideNarrativeCheckTooltip());
    }

    private VisualElement FindRewardImage(string className, string texture)
    {
        VisualElement image = FindRewardElement(className);
        ApplyFindRewardTexture(image, texture);
        return image;
    }

    private bool ApplyFindRewardTexture(VisualElement element, string texture)
    {
        Texture2D art = ExplorationArtTexture(FindRewardSkin + texture);
        if (art == null)
            return false;
        element.style.backgroundImage = new StyleBackground(art);
        return true;
    }
}
