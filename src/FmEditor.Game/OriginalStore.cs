namespace FmEditor.Game;

/// <summary>One edited item and what is different about it, e.g. "Finishing 12 → 15".</summary>
public sealed record ItemChange(nint Address, string Name, IReadOnlyList<string> Lines)
{
    public string Summary => string.Join(",  ", Lines);
}

/// <summary>
/// Remembers how each opened item looked before it was first edited, for "Revert changes" and the change list.
/// Belongs to one attach: clear it when detaching, because the same address can hold a different item in another save.
/// </summary>
public sealed class OriginalStore
{
    private sealed record Original(string Name, Action Restore, List<FieldValue> Values, Func<List<FieldValue>> Read, Func<bool> IsCurrent);

    private readonly Dictionary<nint, Original> _items = new();

    public void Remember(Player p) => Remember(p.Address, () => p.FullName, () => MassFields.Snapshot(p), () => FieldValues.For(p), () => p.IsCurrent);

    public void Remember(Staff s) => Remember(s.Address, () => s.FullName, () => MassFields.Snapshot(s), () => FieldValues.For(s), () => s.IsCurrent);

    public void Remember(ClubView c) => Remember(c.Address, () => c.Name, () => MassFields.Snapshot(c), () => FieldValues.For(c), () => c.IsCurrent);

    /// <summary>Takes the snapshot only the first time an item is seen.</summary>
    private void Remember(nint address, Func<string> name, Func<Action> snapshot, Func<List<FieldValue>> read, Func<bool> isCurrent)
    {
        lock (_items)
            if (!_items.ContainsKey(address)) _items[address] = new Original(name(), snapshot(), read(), read, isCurrent);
    }

    /// <summary>Puts the item back. Does nothing if it was never remembered.</summary>
    public void Revert(nint address)
    {
        Original? item;
        lock (_items) _items.TryGetValue(address, out item);
        item?.Restore();
    }

    /// <summary>
    /// Items that no longer look the way they did when first opened, including changes the game itself made since.
    /// Items that have gone (another save loaded) are left out.
    /// </summary>
    public IReadOnlyList<ItemChange> Changes()
    {
        KeyValuePair<nint, Original>[] items;
        lock (_items) items = _items.ToArray();

        var changes = new List<ItemChange>();
        foreach (var (address, item) in items)
        {
            if (!item.IsCurrent()) continue;
            var now = item.Read().ToDictionary(v => (v.Group, v.Name));
            var lines = item.Values
                .Where(before => now.TryGetValue((before.Group, before.Name), out var after) && after.Text != before.Text)
                .Select(before => $"{NameFormat.Humanize(before.Name)} {before.Text} → {now[(before.Group, before.Name)].Text}")
                .ToList();
            if (lines.Count > 0) changes.Add(new ItemChange(address, item.Name, lines));
        }
        return changes.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public void Clear()
    {
        lock (_items) _items.Clear();
    }
}
