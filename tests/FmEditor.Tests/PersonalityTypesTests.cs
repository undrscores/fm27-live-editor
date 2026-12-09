using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class PersonalityTypesTests
{
    private static Func<string, int> Values(int ambition, int determination, int loyalty, int pressure, int professionalism, int sportsmanship, int temperament, int leadership = 8)
    {
        var map = new Dictionary<string, int>
        {
            ["Ambition"] = ambition, ["Determination"] = determination, ["Loyalty"] = loyalty, ["Pressure"] = pressure,
            ["Professionalism"] = professionalism, ["Sportsmanship"] = sportsmanship, ["Temperament"] = temperament, ["Leadership"] = leadership,
        };
        return n => map[n];
    }

    [Fact]
    public void The_rules_parse_and_cover_all_the_guides_labels()
    {
        Assert.True(PersonalityTypes.All.Count >= 38);
        Assert.Equal(PersonalityTypes.All.Count, PersonalityTypes.All.Select(t => t.Name).Distinct().Count());
        Assert.Equal(15, PersonalityTypes.Find("Model Citizen")!.Ranges["Loyalty"].Min);
        Assert.Equal((20, 20), PersonalityTypes.Find("Model Professional")!.Ranges["Professionalism"]);   // "= 20" means exactly 20
    }

    // ---- Real labels from FM27 (PEC Zwolle squad, Dynamics screen) -----------------------------------

    [Fact]
    public void Angelica_Rosa_is_fairly_ambitious_as_FM_showed()
    {
        // Stored: Ambition 15, Loyalty 2, Pressure 2, Professionalism 10, Sportsmanship 11, Temperament 9; Determination 12.
        Assert.Equal("Fairly Ambitious", PersonalityTypes.Predict(Values(15, 12, 2, 2, 10, 11, 9))?.Name);
    }

    [Fact]
    public void Milou_Lont_is_unambitious_as_FM_showed()
    {
        // Stored: Ambition 2, Loyalty 16, Pressure 15, Professionalism 12, Sportsmanship 19, Temperament 16.
        var all = PersonalityTypes.Matching(Values(2, 13, 16, 15, 12, 19, 16));
        Assert.Contains(all, t => t.Name == "Unambitious");
    }

    // The single-trait experiments: Adaptability/Ambition 10, Determination 12, Leadership 8, one trait pushed to 20.
    [Theory]
    [InlineData("Loyalty", "Fairly Loyal")]
    [InlineData("Pressure", "Jovial")]
    [InlineData("Professionalism", "Model Professional")]
    [InlineData("Sportsmanship", "Fairly Sporting")]
    public void One_trait_at_20_gives_the_label_FM_showed(string trait, string expected)
    {
        int Get(string name) => name == trait ? 20 : name == "Determination" ? 12 : name == "Leadership" ? 8 : 10;
        Assert.Equal(expected, PersonalityTypes.Predict(Get)?.Name);
    }

    [Fact]
    public void Low_temperament_with_good_everything_else_is_a_perfectionist_and_mid_temperament_is_resolute()
    {
        Assert.Equal("Perfectionist", PersonalityTypes.Predict(Values(15, 15, 15, 15, 15, 15, 5))?.Name);   // Inske Weiman
        Assert.Equal("Resolute", PersonalityTypes.Predict(Values(15, 15, 15, 15, 15, 15, 10))?.Name);      // Zoë Zuidberg
    }

    [Fact]
    public void Model_Citizen_needs_high_determination()
    {
        Assert.Equal("Model Citizen", PersonalityTypes.Predict(Values(12, 14, 15, 14, 15, 15, 15))?.Name);

        // The same traits with Determination 12 (like Angelica's) can never be a Model Citizen.
        Assert.DoesNotContain(PersonalityTypes.Matching(Values(12, 12, 15, 14, 15, 15, 15)), t => t.Name == "Model Citizen");
    }

    [Fact]
    public void Balanced_is_the_fallback_for_a_middling_player()
    {
        Assert.Equal("Balanced", PersonalityTypes.Predict(Values(10, 10, 10, 10, 10, 10, 10))?.Name);
    }
}
