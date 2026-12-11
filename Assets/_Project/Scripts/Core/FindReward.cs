using System.Collections.Generic;

// Фактически применённые части одного результата. Живёт только до показа в UI.
public sealed class FindReward
{
    public sealed class Item
    {
        public string Id { get; }
        public int UsesLeft { get; }
        public bool Unique { get; }
        public int Count { get; internal set; }

        internal Item(string id, int usesLeft, bool unique, int count = 1)
        {
            Id = id;
            UsesLeft = usesLeft;
            Unique = unique;
            Count = count;
        }
    }

    private readonly List<Item> items = new List<Item>();
    private readonly List<ExperienceGain> experience = new List<ExperienceGain>();
    private readonly List<RewardEntryData> entries = new List<RewardEntryData>();
    private string firstGrantKey;

    public IReadOnlyList<Item> Items => items;
    public IReadOnlyList<ExperienceGain> Experience => experience;
    public int Gold { get; private set; }
    public bool HasFind => items.Count > 0 || Gold > 0;

    public void AddItem(string grantKey, ItemInstanceData instance)
    {
        if (instance != null)
        {
            firstGrantKey ??= grantKey;
            AddItem(new Item(instance.ItemId, instance.UsesLeft, ItemCatalog.Find(instance.ItemId)?.Unique == true));
        }
    }

    private void AddItem(Item item)
    {
        Item same = item.Unique ? null : items.Find(other =>
            !other.Unique && other.Id == item.Id && other.UsesLeft == item.UsesLeft);
        if (same != null)
            same.Count += item.Count;
        else
            items.Add(new Item(item.Id, item.UsesLeft, item.Unique, item.Count));
    }

    public void AddGold(string grantKey, int gained)
    {
        if (gained <= 0)
            return;
        firstGrantKey ??= grantKey;
        Gold += gained;
    }

    public void AddExperience(IEnumerable<ExperienceGain> gains) => experience.AddRange(gains);

    public void IncludeToast(RewardEntryData entry)
    {
        if (entry != null)
            entries.Add(entry);
    }

    public void Merge(FindReward other)
    {
        foreach (Item item in other.Items)
            AddItem(item);
        AddGold(other.firstGrantKey, other.Gold);
        firstGrantKey ??= other.firstGrantKey;
        AddExperience(other.Experience);
        entries.AddRange(other.entries);
    }

    public void SuppressToasts() => RewardFeed.SuppressPending(entries);

    public void RecordInChronicle(GameState state)
    {
        if (!HasFind)
            return;
        List<string> lines = new List<string>();
        foreach (Item item in items)
            lines.Add((ItemCatalog.Find(item.Id)?.Name ?? item.Id) + " ×" + item.Count);
        if (Gold > 0)
            lines.Add("Серебро +" + Gold);
        if (experience.Count > 0)
        {
            Dictionary<string, int> totals = new Dictionary<string, int>();
            foreach (ExperienceGain gain in experience)
                totals[gain.PersonId] = (totals.TryGetValue(gain.PersonId, out int sum) ? sum : 0) + gain.Amount;
            foreach (string person in totals.Keys)
                lines.Add(CharacterProgressionService.DisplayName(state, person) + " · опыт +" + totals[person]);
        }
        Chronicle.Record(state, "find." + firstGrantKey, "Находка", string.Join("\n", lines),
            state.ActiveExpedition?.LocationId);
    }
}
