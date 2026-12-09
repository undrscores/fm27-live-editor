namespace FmEditor.Game;

/// <summary>The values that produce a personality label: the six personality traits plus the two visible attributes the rules use.</summary>
public sealed record PersonalityDesign(PersonalityType Type, IReadOnlyDictionary<string, int> Values, bool Exact = true)
{
    /// <summary>False when no values make this label the rules' first match (e.g. Born Leader: anyone with Determination 20 also matches Driven or Determined); the values still satisfy its ranges.</summary>
    // (Exact is a constructor parameter above.)

    /// <summary>Traits stored in the personality block (Ambition, Loyalty, Pressure, Professionalism, Sportsmanship, Temperament).</summary>
    public IEnumerable<KeyValuePair<string, int>> Traits =>
        Values.Where(kv => kv.Key is not ("Determination" or "Leadership"));

    public int Determination => Values["Determination"];
    public int Leadership => Values["Leadership"];
}

/// <summary>Reads a player's personality label from their numbers, and works out numbers that give a chosen label.</summary>
public static class PersonalityDesigner
{
    /// <summary>The label the rules predict for a player's current values (first match), or null.</summary>
    public static PersonalityType? Estimate(Player player) =>
        PersonalityTypes.Predict(ValuesOf(player));

    /// <summary>Every label the player's values satisfy, in the guide's order.</summary>
    public static IReadOnlyList<PersonalityType> EstimateAll(Player player) =>
        PersonalityTypes.Matching(ValuesOf(player));

    private static Func<string, int> ValuesOf(Player player) => name => name switch
    {
        "Determination" or "Leadership" => player.Attributes.Get(name),
        _ => player.Personality.Get(name),
    };

    /// <summary>
    /// Finds values for which <see cref="PersonalityTypes.Predict"/> returns <paramref name="type"/>. Values inside the
    /// label's range are tried from the middle outwards (so nothing sits at an extreme unless the label demands it), and
    /// values the label doesn't mention are tried neutral first, which keeps an unrelated, earlier label from taking over.
    /// </summary>
    public static PersonalityDesign? Design(PersonalityType type)
    {
        var names = PersonalityTypes.InputNames;
        var candidates = names.Select(n => CandidatesFor(type, n)).ToArray();
        var chosen = new int[names.Count];

        // First choice: values where this label is also the first match. Second choice: values that merely satisfy it.
        bool Search(int i, bool exact)
        {
            if (i == names.Count)
            {
                Func<string, int> get = n => chosen[IndexOf(names, n)];
                return exact ? PersonalityTypes.Predict(get)?.Name == type.Name : type.Matches(get);
            }
            foreach (int value in candidates[i])
            {
                chosen[i] = value;
                if (Search(i + 1, exact)) return true;
            }
            return false;
        }

        bool isExact = Search(0, exact: true);
        if (!isExact && !Search(0, exact: false)) return null;
        return new PersonalityDesign(type, names.Select((n, i) => (n, chosen[i])).ToDictionary(x => x.n, x => x.Item2), isExact);
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++) if (names[i] == name) return i;
        return -1;
    }

    private static IEnumerable<int> CandidatesFor(PersonalityType type, string name)
    {
        if (type.Ranges.TryGetValue(name, out var range))
        {
            int mid = (range.Min + range.Max + 1) / 2;
            return new[] { mid, range.Min, range.Max, Math.Min(range.Max, mid + 2), Math.Max(range.Min, mid - 2) }.Distinct();
        }
        return new[] { 10, 6, 14, 3, 17 };
    }
}
