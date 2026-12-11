using System;
using System.Collections.Generic;

// Бриф исправлений 29.10.2026 (п. 6, 9): что фактически получено — опыт,
// золото, припасы, вещи — записывается здесь в момент выдачи (после
// успешного применения, а не по обещанию). Из этих же записей UI показывает
// зелёные уведомления «Опыт +…», «Золото +…», а завершённое поручение пишет
// в Хронику свою награду. Повторный показ сцены награду не повторяет: эффекты
// идемпотентны по своим ID, а сюда попадает только реально применённое.
[Serializable]
public sealed class RewardEntryData
{
    public string SceneId = string.Empty;
    public string Text = string.Empty;
    public int Day;
    public double Hour;
}

[Serializable]
public sealed class RewardLogData
{
    // Последние выдачи (журнал ограничен по длине).
    public List<RewardEntryData> Entries = new List<RewardEntryData>();
    // В какой сцене поставлен флаг выполнения поручения: её награда — его.
    public List<string> ErrandCompletionScenes = new List<string>();
}

public static class RewardFeed
{
    public const int MaxEntries = 200;

    // Ещё не показанные уведомления (не сохраняются: показ — дело UI).
    private static readonly List<RewardEntryData> Pending = new List<RewardEntryData>();
    private static readonly HashSet<RewardEntryData> SuppressedToasts = new HashSet<RewardEntryData>();

    public static RewardLogData Get(GameState state)
    {
        if (state.Rewards == null)
            state.Rewards = new RewardLogData();
        state.Rewards.Entries ??= new List<RewardEntryData>();
        state.Rewards.ErrandCompletionScenes ??= new List<string>();
        return state.Rewards;
    }

    public static RewardEntryData Add(GameState state, string text, string sceneId = null)
    {
        if (state == null || string.IsNullOrWhiteSpace(text))
            return null;
        RewardLogData log = Get(state);
        RewardEntryData entry = new RewardEntryData
        {
            SceneId = sceneId ?? string.Empty,
            Text = text,
            Day = state.Day,
            Hour = ContinuousSimulationSystem.GetClock(state).HourOfDay
        };
        log.Entries.Add(entry);
        if (log.Entries.Count > MaxEntries)
            log.Entries.RemoveRange(0, log.Entries.Count - MaxEntries);
        Pending.Add(entry);
        return entry;
    }

    // Забрать накопленные уведомления для показа.
    public static List<string> TakePending(out List<string> reports)
    {
        reports = Pending.ConvertAll(entry => entry.Text);
        List<string> result = Pending.FindAll(entry => !SuppressedToasts.Contains(entry)).ConvertAll(entry => entry.Text);
        ClearPending();
        return result;
    }

    public static void ClearPending()
    {
        Pending.Clear();
        SuppressedToasts.Clear();
    }

    internal static void SuppressPending(List<RewardEntryData> entries)
    {
        foreach (RewardEntryData entry in entries)
            if (Pending.Contains(entry))
                SuppressedToasts.Add(entry);
    }

    // Вызывается эффектом диалога после успешного применения.
    public static void OnEffectApplied(NarrativeEvaluationContext context, NarrativeEffect effect, int actualAmount,
        FindReward reward = null)
    {
        GameState state = context?.GameState;
        if (state == null || effect == null)
            return;
        switch (effect.Type)
        {
            case NarrativeEffectType.GrantExperience:
                if (actualAmount > 0)
                {
                    RewardEntryData entry = Add(state, "Опыт +" + actualAmount, context.SceneId);
                    reward?.IncludeToast(entry);
                }
                break;
            case NarrativeEffectType.ChangeArmyGold:
                if (actualAmount > 0)
                {
                    RewardEntryData entry = Add(state, "Серебро +" + actualAmount, context.SceneId);
                    reward?.IncludeToast(entry);
                }
                break;
            case NarrativeEffectType.ChangeSupplies:
                if (actualAmount > 0)
                    Add(state, "Припасы +" + actualAmount, context.SceneId);
                break;
            case NarrativeEffectType.GrantItem:
                ItemDefinition item = ItemCatalog.Find(effect.StringParam);
                if (item != null && !item.IsStory)
                    Add(state, item.Name + " ×1", context.SceneId);
                break;
            case NarrativeEffectType.SetFlag:
                MarkErrandCompletionScene(state, effect.StringParam, context.SceneId);
                break;
        }
    }

    private static void MarkErrandCompletionScene(GameState state, string flag, string sceneId)
    {
        if (string.IsNullOrEmpty(sceneId) || string.IsNullOrEmpty(flag))
            return;
        foreach (ErrandDefinition errand in SettlementCatalog.Current.Errands)
        {
            if (errand.CompletedFlag != flag)
                continue;
            string key = errand.Id + "|" + sceneId;
            List<string> scenes = Get(state).ErrandCompletionScenes;
            scenes.RemoveAll(s => s.StartsWith(errand.Id + "|", StringComparison.Ordinal));
            scenes.Add(key);
        }
    }

    // Что получено в сцене, где поручение выполнено, — строка для Хроники.
    public static string DescribeErrandReward(GameState state, string errandId)
    {
        if (state?.Rewards == null)
            return string.Empty;
        string prefix = errandId + "|";
        string entry = state.Rewards.ErrandCompletionScenes.Find(s => s.StartsWith(prefix, StringComparison.Ordinal));
        if (entry == null)
            return string.Empty;
        string sceneId = entry.Substring(prefix.Length);
        List<string> parts = new List<string>();
        foreach (RewardEntryData reward in state.Rewards.Entries)
        {
            if (reward.SceneId == sceneId)
                parts.Add(reward.Text);
        }
        return parts.Count > 0 ? "Получено: " + string.Join(", ", parts) + "." : string.Empty;
    }
}
