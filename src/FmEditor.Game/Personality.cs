namespace FmEditor.Game;

/// <summary>A named set of the eight personality values (1–20), applied in one click.</summary>
public sealed record PersonalityPreset(string Name, IReadOnlyDictionary<string, int> Values);

/// <summary>
/// Personality helpers shared by the player and staff editors. FM turns these eight numbers into a label such as
/// "Fairly Ambitious" with rules compiled into the game (not stored as data), so we edit the numbers and offer presets
/// built from what each trait means rather than from the label.
/// </summary>
public static class PersonalityPresets
{
    /// <summary>What each trait does, for tooltips. Order in memory: Adaptability, Ambition, Controversy, Loyalty,
    /// Pressure, Professionalism, Sportsmanship, Temperament (Adaptability and Ambition are confirmed in game).</summary>
    public static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>
    {
        ["Adaptability"] = "How easily they settle in a new country, language and club.",
        ["Ambition"] = "How much they want to win and move to bigger clubs. Low means content where they are.",
        ["Controversy"] = "How often they cause media or dressing-room trouble. Low is safer.",
        ["Loyalty"] = "How unwilling they are to leave. High stays put; low is easily tempted away.",
        ["Pressure"] = "How well they handle big matches and expectation.",
        ["Professionalism"] = "How seriously they take training and lifestyle. Helps development and consistency.",
        ["Sportsmanship"] = "Fair play. High means fewer fouls and cards; low means dirty.",
        ["Temperament"] = "Staying calm when provoked. High is calm; low is hot-headed.",
    };

    public static readonly IReadOnlyList<PersonalityPreset> All =
    [
        // Verified in game: these values made a player's personality read "Professional".
        Preset("Professional", adaptability: 15, ambition: 16, controversy: 1, loyalty: 14, pressure: 20, professionalism: 20, sportsmanship: 20, temperament: 20),
        Preset("Loyal servant", adaptability: 10, ambition: 6, controversy: 2, loyalty: 20, pressure: 12, professionalism: 16, sportsmanship: 16, temperament: 15),
        Preset("Driven winner", adaptability: 14, ambition: 20, controversy: 8, loyalty: 6, pressure: 18, professionalism: 18, sportsmanship: 12, temperament: 14),
        Preset("Balanced", adaptability: 10, ambition: 10, controversy: 10, loyalty: 10, pressure: 10, professionalism: 10, sportsmanship: 10, temperament: 10),
        Preset("Troublemaker", adaptability: 8, ambition: 12, controversy: 20, loyalty: 4, pressure: 8, professionalism: 3, sportsmanship: 3, temperament: 3),
    ];

    public static PersonalityPreset? Find(string? name) => All.FirstOrDefault(p => p.Name == name);

    /// <summary>Writes every value of the preset into a personality block (clamped to 1–20 by the field group).</summary>
    public static void Apply(FieldGroup personality, PersonalityPreset preset)
    {
        foreach (var (name, value) in preset.Values) personality.Set(name, value);
    }

    private static PersonalityPreset Preset(string name, int adaptability, int ambition, int controversy, int loyalty,
        int pressure, int professionalism, int sportsmanship, int temperament) =>
        new(name, new Dictionary<string, int>
        {
            ["Adaptability"] = adaptability, ["Ambition"] = ambition, ["Controversy"] = controversy, ["Loyalty"] = loyalty,
            ["Pressure"] = pressure, ["Professionalism"] = professionalism, ["Sportsmanship"] = sportsmanship, ["Temperament"] = temperament,
        });
}
