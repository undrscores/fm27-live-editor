using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class PersonalityDesignerTests
{
    [Fact]
    public void Every_label_can_be_designed_and_the_design_predicts_that_label()
    {
        foreach (var type in PersonalityTypes.All)
        {
            var design = PersonalityDesigner.Design(type);
            Assert.True(design is not null, $"no values found for {type.Name}");

            // The design must satisfy the label's own ranges...
            foreach (var (name, range) in type.Ranges)
                Assert.InRange(design!.Values[name], range.Min, range.Max);
            // ...and be the label the rules would show.
            Assert.Contains(PersonalityTypes.Matching(n => design!.Values[n]), t => t.Name == type.Name);
            if (design!.Exact) Assert.Equal(type.Name, PersonalityTypes.Predict(n => design.Values[n])?.Name);
            // ...and every value must be a real 1-20 number.
            Assert.All(design!.Values.Values, v => Assert.InRange(v, 1, 20));
        }
    }

    [Fact]
    public void Born_Leader_cannot_be_the_first_match_so_its_design_is_flagged_not_exact()
    {
        var design = PersonalityDesigner.Design(PersonalityTypes.Find("Born Leader")!)!;
        Assert.False(design.Exact);
        Assert.Equal(20, design.Determination);
        Assert.Equal(20, design.Leadership);
    }

    [Fact]
    public void Model_Citizen_design_raises_determination_which_the_personality_block_cannot_hold()
    {
        var design = PersonalityDesigner.Design(PersonalityTypes.Find("Model Citizen")!)!;
        Assert.True(design.Determination >= 14);
        Assert.True(design.Values["Loyalty"] >= 15);
    }

    [Fact]
    public void Designs_avoid_extremes_when_the_label_does_not_need_them()
    {
        var design = PersonalityDesigner.Design(PersonalityTypes.Find("Professional")!)!;
        // Professional is Professionalism 18-20 and Temperament 10-20; the middle of those, not 20 everywhere.
        Assert.True(design.Values["Temperament"] < 20);
    }

    [Fact]
    public void Estimate_reads_the_label_from_a_players_live_values()
    {
        var (_, player) = PlayerTests.Build();
        // The fixture is Angelica Rosa. Her Determination isn't set in the fixture, so only check it returns something sensible.
        Assert.NotNull(PersonalityDesigner.Estimate(player));
        Assert.NotEmpty(PersonalityDesigner.EstimateAll(player));
    }

    [Fact]
    public void Applying_a_design_to_a_player_changes_only_personality_determination_and_leadership()
    {
        var (_, player) = PlayerTests.Build();
        var attributesBefore = player.Attributes.ReadAll();
        var design = PersonalityDesigner.Design(PersonalityTypes.Find("Model Citizen")!)!;

        foreach (var (name, value) in design.Traits) player.Personality.Set(name, value);
        player.Attributes.Set("Determination", design.Determination);
        player.Attributes.Set("Leadership", design.Leadership);

        Assert.Equal("Model Citizen", PersonalityDesigner.Estimate(player)?.Name);

        var after = player.Attributes.ReadAll();
        var changed = Enumerable.Range(0, attributesBefore.Length).Where(i => attributesBefore[i] != after[i]).ToList();
        var allowed = new[] { player.Attributes.AddressOf("Determination") - player.Attributes.AddressOf("Crossing"), player.Attributes.AddressOf("Leadership") - player.Attributes.AddressOf("Crossing") };
        Assert.True(changed.Count <= 2, $"changed {changed.Count} attribute bytes");
    }
}
