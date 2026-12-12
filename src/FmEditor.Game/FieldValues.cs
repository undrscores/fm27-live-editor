namespace FmEditor.Game;

/// <summary>One value as the user sees it. <see cref="Number"/> is set when two values can be compared.</summary>
public readonly record struct FieldValue(string Group, string Name, string Text, double? Number);

/// <summary>Everything editable about a player, staff member or club, for change history and comparing.</summary>
public static class FieldValues
{
    /// <summary>Traits where a lower number is the better one.</summary>
    public static readonly IReadOnlySet<string> LowerIsBetter =
        new HashSet<string> { "Dirtiness", "InjuryProneness", "Eccentricity", "Controversy" };

    public static List<FieldValue> For(Player p)
    {
        var values = new List<FieldValue>();
        foreach (var n in p.Numbers) values.Add(Number("Ability", n.Name, n.Get()));

        var attributes = p.Attributes.ReadAll();
        foreach (var (title, names) in PlayerFieldGroups.AttributeTabs)
            foreach (var name in names)
                values.Add(Number(title, name, p.Attributes.ToDisplay(attributes[p.Attributes.Layout.Fields[name]])));

        Add(values, "Positions", p.Positions);
        Add(values, "Personality", p.Personality);
        Add(values, p.Contract);
        return values;
    }

    public static List<FieldValue> For(Staff s)
    {
        var values = new List<FieldValue>();
        foreach (var n in s.Numbers) values.Add(Number("Reputation", n.Name, n.Get()));
        var blocks = new Dictionary<FieldGroup, byte[]>();
        foreach (var (title, names) in StaffFieldGroups.Tabs)
            foreach (var name in names)
            {
                var group = s.GroupFor(name);
                if (group == s.Personality) continue;   // listed with the personality below
                if (!blocks.TryGetValue(group, out var bytes)) blocks[group] = bytes = group.ReadAll();
                values.Add(Number(title, name, group.ToDisplay(bytes[group.Layout.Fields[name]])));
            }

        Add(values, "Personality", s.Personality);
        Add(values, s.Contract);
        return values;
    }

    public static List<FieldValue> For(ClubView c) =>
    [
        new("Finances", "Overall balance", $"{c.Currency.Symbol}{c.Balance:N0}", c.Balance),
        new("Finances", "Transfer budget", $"{c.Currency.Symbol}{c.TransferBudget:N0}", c.TransferBudget),
        new("Finances", "Wage budget per week", $"{c.Currency.Symbol}{c.WageBudget:N0}", c.WageBudget),
        Number("Club", "Reputation", c.Reputation.Get()),
        ..c.Facilities.Select(f => Number("Facilities", f.Name, f.Get())),
    ];

    private static void Add(List<FieldValue> values, string title, FieldGroup group)
    {
        var bytes = group.ReadAll();
        foreach (var (name, offset) in group.Layout.Fields.OrderBy(kv => kv.Value))
            values.Add(Number(title, name, group.ToDisplay(bytes[offset])));
    }

    private static void Add(List<FieldValue> values, ContractView? c)
    {
        if (c is null) return;
        values.Add(new("Contract", "Weekly wage", $"{c.CurrencySymbol}{c.Wage:N0}", c.Wage));
        values.Add(new("Contract", "Expires", c.Expiry?.ToString("dd/MM/yyyy") ?? "never", c.Expiry?.DayNumber));
    }

    private static FieldValue Number(string group, string name, int value) => new(group, name, value.ToString(), value);
}
