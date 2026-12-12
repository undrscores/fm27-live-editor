using System.Text.RegularExpressions;

namespace FmEditor.Game;

/// <summary>"FreeKickTaking" → "Free Kick Taking"; short codes such as "AMC" stay as they are.</summary>
public static class NameFormat
{
    public static string Humanize(string name) => Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
}

/// <summary>How the attributes are grouped on screen (and in mass edits). Names must match layouts/*.json.</summary>
public static class PlayerFieldGroups
{
    public static readonly (string Title, string[] Names)[] AttributeTabs =
    [
        ("Technical", ["Corners", "Crossing", "Dribbling", "Finishing", "FirstTouch", "FreeKickTaking", "Heading",
                       "LongShots", "LongThrows", "Marking", "Passing", "PenaltyTaking", "Tackling", "Technique"]),
        ("Mental", ["Aggression", "Anticipation", "Bravery", "Composure", "Concentration", "Decisions", "Determination",
                    "Flair", "Leadership", "OffTheBall", "Positioning", "Teamwork", "Vision", "WorkRate"]),
        ("Physical", ["Acceleration", "Agility", "Balance", "JumpingReach", "NaturalFitness", "Pace", "Stamina",
                      "Strength", "LeftFoot", "RightFoot"]),
        ("Goalkeeping", ["AerialReach", "CommandOfArea", "Communication", "Eccentricity", "Handling", "Kicking",
                         "OneOnOnes", "Punching", "Reflexes", "RushingOut", "Throwing"]),
        ("Hidden", ["Consistency", "Dirtiness", "ImportantMatches", "InjuryProneness", "Versatility"]),
    ];
}

/// <summary>Staff tabs as FM shows them. "Adaptability" is stored in the personality block, "Authority" and
/// "WorkingWithYoungsters" in the tendency bytes; <see cref="Staff.GroupFor"/> finds the right block.</summary>
public static class StaffFieldGroups
{
    public static readonly (string Title, string[] Names)[] Tabs =
    [
        ("Coaching", ["Attacking", "Defending", "Fitness", "Goalkeeping", "Possession", "SetPieces", "Tactical", "Technical", "WorkingWithYoungsters"]),
        ("Mental", ["Adaptability", "Authority", "Motivating", "PeopleManagement"]),
        ("Knowledge", ["JudgingPlayerAbility", "JudgingPlayerPotential", "JudgingStaffAbility", "Negotiating", "TacticalKnowledge"]),
        ("Scouting", ["AnalysingData"]),
        ("Medical", ["Physiotherapy", "SportsScience"]),
    ];
}

/// <summary>The mass-editable fields for players, staff and clubs, plus snapshots for undo.</summary>
public static class MassFields
{
    // ---- Players ---------------------------------------------------------------------------------

    public static List<MassField<Player>> ForPlayers(GameLayout layout)
    {
        var tabs = PlayerFieldGroups.AttributeTabs;
        var fields = new List<MassField<Player>>();

        // Whole groups first: "+1 to every technical attribute" is the most common mass edit.
        foreach (var (title, names) in tabs)
        {
            var group = title == "Physical" ? names.Where(n => n is not ("LeftFoot" or "RightFoot")).ToArray() : names;
            fields.Add(new($"All {title.ToLowerInvariant()} attributes", p => group.Select(n => Attr(p, n))));
        }
        fields.Add(new("All outfield attributes (technical + mental + physical)", p =>
            tabs.Where(t => t.Title is "Technical" or "Mental" or "Physical")
                .SelectMany(t => t.Names).Where(n => n is not ("LeftFoot" or "RightFoot")).Select(n => Attr(p, n))));

        // Ability, reputation, height.
        fields.Add(new("Current Ability", p => [Num(p.CurrentAbility)]));
        fields.Add(new("Potential Ability", p => [Num(p.PotentialAbility)]));
        fields.Add(new("Current Reputation", p => [Num(p.CurrentReputation)]));
        fields.Add(new("Home Reputation", p => [Num(p.HomeReputation)]));
        fields.Add(new("World Reputation", p => [Num(p.WorldReputation)]));
        fields.Add(new("Height (cm)", p => [Num(p.Height)]));
        fields.Add(new("Fitness (0-10000)", p => [Num(p.Condition)]));
        fields.Add(new("Match Sharpness (0-10000)", p => [Num(p.MatchSharpness)]));
        fields.Add(new("Happiness (1-20)", p => [Num(p.Happiness)]));

        // Contract.
        fields.Add(new("Contract · weekly wage", p => WageSlots(p.Contract)));
        fields.Add(new("Contract · expiry year", p => ExpirySlots(p.Contract)));

        // Individual attributes.
        foreach (var (title, names) in tabs)
            foreach (var name in names)
            {
                string n = name;
                fields.Add(new($"{title} · {NameFormat.Humanize(n)}", p => [Attr(p, n)]));
            }

        // Personality traits (1-20).
        foreach (var trait in layout.Personality.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key))
        {
            string t = trait;
            fields.Add(new($"Personality · {t}", p => [new ValueSlot(() => p.Personality.Get(t), v => p.Personality.Set(t, (int)v))]));
        }

        // Position ratings.
        foreach (var position in layout.Positions.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key))
        {
            string pos = position;
            fields.Add(new($"Position · {pos}", p => [new ValueSlot(() => p.Positions.Get(pos), v => p.Positions.Set(pos, (int)v))]));
        }
        return fields;
    }

    /// <summary>Captures everything a mass edit can change on a player and returns the action that restores it.</summary>
    public static Action Snapshot(Player p)
    {
        var attributes = p.Attributes.ReadAll();
        var positions = p.Positions.ReadAll();
        var personality = p.Personality.ReadAll();
        var numbers = p.Numbers.Select(n => n.Get()).ToArray();
        var contract = p.Contract;
        var contractState = contract?.Snapshot();
        return () =>
        {
            p.Attributes.WriteAll(attributes);
            p.Positions.WriteAll(positions);
            p.Personality.WriteAll(personality);
            for (int i = 0; i < numbers.Length; i++) p.Numbers[i].SetRaw(numbers[i]);
            if (contract is not null && contractState is { } saved) contract.Restore(saved);
        };
    }

    // ---- Staff -----------------------------------------------------------------------------------

    public static List<MassField<Staff>> ForStaff(GameLayout layout)
    {
        var tabs = StaffFieldGroups.Tabs;
        var fields = new List<MassField<Staff>>
        {
            new("All staff attributes", s => tabs.SelectMany(t => t.Names).Select(n => StaffAttr(s, n))),
        };
        foreach (var (title, names) in tabs)
            fields.Add(new($"All {title.ToLowerInvariant()} attributes", s => names.Select(n => StaffAttr(s, n))));

        foreach (var trait in layout.Personality.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key))
        {
            string t = trait;
            fields.Add(new($"Personality · {t}", s => [new ValueSlot(() => s.Personality.Get(t), v => s.Personality.Set(t, (int)v))]));
        }

        foreach (var n in new[] { "Current Reputation", "Home Reputation", "World Reputation" }.Select((name, i) => (name, i)))
        {
            int i = n.i;
            fields.Add(new(n.name, s => [Num(s.Numbers[i])]));
        }
        fields.Add(new("Contract · weekly wage", s => WageSlots(s.Contract)));
        fields.Add(new("Contract · expiry year", s => ExpirySlots(s.Contract)));

        foreach (var (title, names) in tabs)
            foreach (var name in names)
            {
                string n = name;
                fields.Add(new($"{title} · {NameFormat.Humanize(n)}", s => [StaffAttr(s, n)]));
            }
        return fields;
    }

    public static Action Snapshot(Staff s)
    {
        var block = s.Attributes.ReadAll();
        var personality = s.Personality.ReadAll();
        var numbers = s.Numbers.Select(n => n.Get()).ToArray();
        var contract = s.Contract;
        var contractState = contract?.Snapshot();
        return () =>
        {
            s.Attributes.WriteAll(block);
            s.Personality.WriteAll(personality);
            for (int i = 0; i < numbers.Length; i++) s.Numbers[i].SetRaw(numbers[i]);
            if (contract is not null && contractState is { } saved) contract.Restore(saved);
        };
    }

    // ---- Clubs -----------------------------------------------------------------------------------

    public static List<MassField<ClubView>> ForClubs() =>
    [
        new("Overall balance", c => [new ValueSlot(() => c.Balance, v => c.Balance = v)]),
        new("Transfer budget", c => [new ValueSlot(() => c.TransferBudget, v => c.TransferBudget = v)]),
        new("Wage budget per week", c => [new ValueSlot(() => c.WageBudget, v => c.WageBudget = v)]),
        new("Reputation (0-10000)", c => [Num(c.Reputation)]),
        new("Training facilities (1-20)", c => c.Facilities.Take(1).Select(Num)),
        new("Youth facilities (1-20)", c => c.Facilities.Skip(1).Take(1).Select(Num)),
        new("Academy coaching (1-20)", c => c.Facilities.Skip(2).Take(1).Select(Num)),
    ];

    public static Action Snapshot(ClubView c)
    {
        int balance = c.BaseBalance, transfer = c.BaseTransferBudget, wage = c.BaseWageBudget;
        int reputation = c.Reputation.Get();
        var facilities = c.Facilities.Select(f => f.Get()).ToArray();
        return () =>
        {
            c.BaseBalance = balance;
            c.BaseTransferBudget = transfer;
            c.BaseWageBudget = wage;
            c.Reputation.SetRaw(reputation);
            for (int i = 0; i < facilities.Length; i++) c.Facilities[i].SetRaw(facilities[i]);
        };
    }

    // ---- Slot helpers ----------------------------------------------------------------------------

    private static ValueSlot Attr(Player p, string name) => new(() => p.Attributes.Get(name), v => p.Attributes.Set(name, (int)v));

    private static ValueSlot StaffAttr(Staff s, string name)
    {
        var group = s.GroupFor(name);
        return new(() => group.Get(name), v => group.Set(name, (int)v));
    }

    private static ValueSlot Num(NumberField f) => new(() => f.Get(), v => f.Set((int)Math.Clamp(v, int.MinValue, int.MaxValue)));

    private static IEnumerable<ValueSlot> WageSlots(ContractView? c) =>
        c is null ? [] : [new ValueSlot(() => c.Wage, v => c.Wage = (int)Math.Clamp(v, 0, int.MaxValue))];

    /// <summary>Changes the expiry year but keeps the month and day (clamped for leap years).</summary>
    private static IEnumerable<ValueSlot> ExpirySlots(ContractView? c)
    {
        if (c?.Expiry is not { } current) return [];
        return
        [
            new ValueSlot(
                () => c.Expiry?.Year ?? 0,
                year =>
                {
                    var e = c.Expiry ?? current;
                    int y = (int)Math.Clamp(year, 1950, 2100);
                    c.SetExpiry(new DateOnly(y, e.Month, Math.Min(e.Day, DateTime.DaysInMonth(y, e.Month))));
                }),
        ];
    }
}
