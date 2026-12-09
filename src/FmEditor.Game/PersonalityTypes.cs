namespace FmEditor.Game;

/// <summary>
/// One of FM's personality labels and the attribute ranges (1–20, inclusive) a player must fall in to have it.
/// Note that Determination and Leadership are visible mental attributes; the other keys are hidden personality traits.
/// </summary>
public sealed record PersonalityType(string Name, string Group, bool NewgenOnly, IReadOnlyDictionary<string, (int Min, int Max)> Ranges)
{
    public bool Matches(Func<string, int> value) => Ranges.All(r => value(r.Key) >= r.Value.Min && value(r.Key) <= r.Value.Max);
}

/// <summary>
/// The personality label rules as published by FMScout's "Guide to Player Personalities" (written for FM22; the game
/// compiles the real rules into its engine, so treat this as a close description, not the source). The guide does not say
/// which label is shown when several match; <see cref="Predict"/> takes the first match in the guide's order
/// (positive, then negative, then neutral), which the editor's tools check against real labels from the game.
/// </summary>
public static class PersonalityTypes
{
    private static PersonalityType T(string name, string group, string ranges, bool newgen = false)
    {
        // ranges look like "Ambition 12-20; Determination 14-20; Professionalism 20"
        var dict = new Dictionary<string, (int, int)>();
        foreach (var part in ranges.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pieces = part.Split(' ');
            var bounds = pieces[1].Split('-');
            int min = int.Parse(bounds[0]);
            dict[pieces[0]] = (min, bounds.Length > 1 ? int.Parse(bounds[1]) : min);
        }
        return new PersonalityType(name, group, newgen, dict);
    }

    public static readonly IReadOnlyList<PersonalityType> All =
    [
        // Positive
        T("Model Citizen", "Positive", "Ambition 12-20; Determination 14-20; Loyalty 15-20; Pressure 14-20; Professionalism 15-20; Sportsmanship 15-20; Temperament 15-20"),
        T("Perfectionist", "Positive", "Ambition 14-20; Determination 14-20; Professionalism 14-20; Temperament 1-9"),
        T("Resolute", "Positive", "Ambition 5-20; Determination 15-17; Pressure 1-16; Professionalism 15-20; Sportsmanship 12-20"),
        T("Model Professional", "Positive", "Professionalism 20; Temperament 10-20"),
        T("Professional", "Positive", "Professionalism 18-20; Temperament 10-20"),
        T("Fairly Professional", "Positive", "Determination 1-14; Professionalism 15-20"),
        T("Spirited", "Positive", "Determination 1-17; Pressure 15-20; Professionalism 11-17; Sportsmanship 1-14; Temperament 10-20"),
        T("Driven", "Positive", "Ambition 12-20; Determination 17-20"),
        T("Determined", "Positive", "Ambition 1-11; Determination 17-20"),
        T("Fairly Determined", "Positive", "Determination 15-17; Pressure 1-16; Professionalism 1-14; Sportsmanship 5-20"),
        T("Iron Willed", "Positive", "Determination 15-17; Pressure 20; Sportsmanship 5-20"),
        T("Resilient", "Positive", "Ambition 8-20; Determination 15-17; Pressure 17-20; Sportsmanship 5-20"),
        T("Charismatic Leader", "Positive", "Leadership 18-20; Sportsmanship 18-20; Temperament 18-20"),
        T("Born Leader", "Positive", "Determination 20; Leadership 20"),
        T("Leader", "Positive", "Leadership 19-20"),
        T("Very Ambitious", "Positive", "Ambition 20; Determination 1-17; Loyalty 1-10"),
        T("Ambitious", "Positive", "Ambition 16-20; Determination 1-17; Loyalty 1-10"),
        T("Fairly Ambitious", "Positive", "Ambition 15-20; Determination 1-14; Professionalism 1-14"),
        T("Fickle", "Positive", "Ambition 15-20; Determination 1-14; Loyalty 1-14; Professionalism 1-14", newgen: true),
        T("Mercenary", "Positive", "Ambition 16-20; Determination 1-17; Loyalty 1-3", newgen: true),

        // Negative
        T("Slack", "Negative", "Determination 1-9; Professionalism 1; Temperament 5-20", newgen: true),
        T("Casual", "Negative", "Determination 1-9; Professionalism 1-4; Temperament 5-20", newgen: true),
        T("Temperamental", "Negative", "Professionalism 1-10; Temperament 1-4", newgen: true),
        T("Easily Discouraged", "Negative", "Ambition 1-10; Determination 1; Professionalism 5-20; Sportsmanship 1-17", newgen: true),
        T("Low Determination", "Negative", "Ambition 1-10; Determination 1-5; Professionalism 5-20; Sportsmanship 1-17", newgen: true),
        T("Spineless", "Negative", "Determination 1-10; Pressure 1; Professionalism 5-20; Sportsmanship 1-17", newgen: true),
        T("Low Self-Belief", "Negative", "Determination 1-10; Pressure 1-3; Professionalism 5-20; Sportsmanship 1-17", newgen: true),
        T("Unambitious", "Negative", "Ambition 1-5; Determination 1-17; Loyalty 11-20"),

        // Neutral
        T("Jovial", "Neutral", "Determination 1-17; Pressure 15-20; Professionalism 1-10; Sportsmanship 1-14; Temperament 10-20"),
        T("Light-Hearted", "Neutral", "Determination 1-17; Pressure 15-20; Professionalism 1-17; Sportsmanship 15-20; Temperament 10-20"),
        T("Devoted", "Neutral", "Ambition 5-8; Determination 18-20; Loyalty 20"),
        T("Loyal", "Neutral", "Ambition 1-7; Determination 6-17; Loyalty 17-19"),
        T("Fairly Loyal", "Neutral", "Ambition 6-14; Determination 1-14; Loyalty 15-20; Professionalism 1-14"),
        T("Honest", "Neutral", "Determination 1-10; Professionalism 5-20; Sportsmanship 20"),
        T("Sporting", "Neutral", "Determination 1-10; Professionalism 8-20; Sportsmanship 18-20"),
        T("Fairly Sporting", "Neutral", "Ambition 1-14; Determination 1-14; Loyalty 1-14; Professionalism 1-14; Sportsmanship 15-20"),
        T("Unsporting", "Neutral", "Determination 10-17; Sportsmanship 1", newgen: true),
        T("Realist", "Neutral", "Determination 10-17; Sportsmanship 1-4", newgen: true),
        T("Balanced", "Neutral", "Ambition 1-14; Determination 1-14; Loyalty 1-14; Professionalism 1-14; Sportsmanship 1-14"),
    ];

    /// <summary>The attributes the rules look at, in the order the editor shows them.</summary>
    public static readonly IReadOnlyList<string> InputNames =
        ["Ambition", "Determination", "Leadership", "Loyalty", "Pressure", "Professionalism", "Sportsmanship", "Temperament"];

    /// <summary>Every label whose ranges the values satisfy, in the guide's order.</summary>
    public static IReadOnlyList<PersonalityType> Matching(Func<string, int> value) => All.Where(t => t.Matches(value)).ToList();

    /// <summary>The label FM most likely shows: the first match in the guide's order. Null if nothing matches.</summary>
    public static PersonalityType? Predict(Func<string, int> value) => All.FirstOrDefault(t => t.Matches(value));

    public static PersonalityType? Find(string name) =>
        All.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
}
