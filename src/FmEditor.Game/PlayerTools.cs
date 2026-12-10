namespace FmEditor.Game;

/// <summary>"Pace at least 15": one line of the attribute filter, saved as "Pace:15".</summary>
public sealed record AttributeFilter(string Attribute, int Minimum)
{
    public override string ToString() => $"{Attribute}:{Minimum}";

    public static AttributeFilter? Parse(string text) =>
        text.Split(':') is [var name, var min] && int.TryParse(min, out int value) ? new(name, value) : null;

    /// <summary>True when the raw attribute block meets every filter. Unknown names are ignored.</summary>
    public static bool Passes(IReadOnlyList<AttributeFilter> filters, byte[] attributes, FieldGroupLayout layout)
    {
        foreach (var filter in filters)
        {
            if (!layout.Fields.TryGetValue(filter.Attribute, out int offset) || offset >= attributes.Length) continue;
            int shown = layout.Scale <= 1 ? attributes[offset] : Math.Clamp((attributes[offset] + layout.Scale / 2) / layout.Scale, 1, 20);
            if (shown < filter.Minimum) return false;
        }
        return true;
    }
}

[Flags]
public enum CopyParts { Attributes = 1, Positions = 2, Personality = 4, All = Attributes | Positions | Personality }

/// <summary>One player's attributes, positions and personality, ready to paste onto others.</summary>
public sealed record PlayerClipboard(string Name, byte[] Attributes, byte[] Positions, byte[] Personality)
{
    public static PlayerClipboard Copy(Player p) =>
        new(p.FullName, p.Attributes.ReadAll(), p.Positions.ReadAll(), p.Personality.ReadAll());

    public void Paste(Player target, CopyParts parts)
    {
        if (parts.HasFlag(CopyParts.Attributes)) target.Attributes.WriteAll(Attributes);
        if (parts.HasFlag(CopyParts.Positions)) target.Positions.WriteAll(Positions);
        if (parts.HasFlag(CopyParts.Personality)) target.Personality.WriteAll(Personality);
    }
}

public sealed record SquadPlayer(string Name, int? Age, int CurrentAbility, int WageBase, DateOnly? Expires, byte[] Positions);

/// <summary>A club's squad at a glance.</summary>
public sealed record SquadReport(
    int Players, long WeeklyWageBase, double AverageAge, double AverageAbility,
    IReadOnlyList<SquadPlayer> Expiring, IReadOnlyList<(string Position, SquadPlayer? Best, int Cover)> Positions)
{
    /// <summary>A rating this high or better means the player can be picked there.</summary>
    public const int Natural = 15;

    public static SquadReport Build(IReadOnlyList<SquadPlayer> squad, DateOnly today, IReadOnlyList<string> positionNames)
    {
        var ages = squad.Where(p => p.Age is not null).Select(p => p.Age!.Value).ToList();
        var positions = positionNames.Select((name, i) =>
        {
            var able = squad.Where(p => i < p.Positions.Length && p.Positions[i] >= Natural)
                .OrderByDescending(p => p.CurrentAbility).ToList();
            return (name, able.FirstOrDefault(), able.Count);
        }).ToList();

        return new SquadReport(
            squad.Count,
            squad.Sum(p => (long)p.WageBase),
            ages.Count > 0 ? ages.Average() : 0,
            squad.Count > 0 ? squad.Average(p => p.CurrentAbility) : 0,
            squad.Where(p => p.Expires is { } e && e <= today.AddYears(1)).OrderBy(p => p.Expires).ThenByDescending(p => p.CurrentAbility).ToList(),
            positions);
    }
}
