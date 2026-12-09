using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class PersonalityTypesTests
{
    private static Func<string, int> Values(int ambition, int determination, int loyalty, int pressure, int professionalism, int sportsmanship, int temperament, int leadership = 10)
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

    [Fact]
    public void Angelica_Rosa_is_fairly_ambitious_as_FM_showed()
    {
        // Real values: Ambition 15, Determination 12, Loyalty 2, Pressure 10, Professionalism 11, Sportsmanship 9, Temperament 14.
        var type = PersonalityTypes.Predict(Values(15, 12, 2, 10, 11, 9, 14));
        Assert.Equal("Fairly Ambitious", type?.Name);
    }

    [Fact]
    public void Milou_Lont_is_unambitious_as_FM_showed()
    {
        // Real values: Ambition 2, Loyalty 15, Professionalism 19, Determination around 13.
        var all = PersonalityTypes.Matching(Values(2, 13, 15, 12, 12, 16, 6));
        Assert.Contains(all, t => t.Name == "Unambitious");
    }

    [Fact]
    public void Model_Citizen_needs_high_determination()
    {
        var good = Values(12, 14, 15, 14, 15, 15, 15);
        Assert.Equal("Model Citizen", PersonalityTypes.Predict(good)?.Name);

        // The same traits with Determination 12 (like Angelica's) can never be a Model Citizen.
        var lowDetermination = Values(12, 12, 15, 14, 15, 15, 15);
        Assert.DoesNotContain(PersonalityTypes.Matching(lowDetermination), t => t.Name == "Model Citizen");
    }

    [Fact]
    public void Balanced_is_the_fallback_for_a_middling_player()
    {
        Assert.Equal("Balanced", PersonalityTypes.Predict(Values(10, 10, 10, 10, 10, 10, 10))?.Name);
    }
}
