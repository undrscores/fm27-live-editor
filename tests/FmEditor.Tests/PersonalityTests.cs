using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class PersonalityTests
{
    private static GameLayout Layout => GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);

    [Fact]
    public void Every_preset_sets_all_eight_traits_within_1_to_20()
    {
        var traits = Layout.Personality.Fields.Keys.ToHashSet();
        Assert.Equal(8, traits.Count);
        foreach (var preset in PersonalityPresets.All)
        {
            Assert.Equal(traits, preset.Values.Keys.ToHashSet());
            Assert.All(preset.Values.Values, v => Assert.InRange(v, 1, 20));
        }
    }

    [Fact]
    public void Every_trait_has_an_explanation()
    {
        foreach (var trait in Layout.Personality.Fields.Keys)
            Assert.True(PersonalityPresets.Descriptions.ContainsKey(trait), $"no description for {trait}");
    }

    [Fact]
    public void Applying_a_preset_writes_the_values_and_leaves_attributes_alone()
    {
        var (_, player) = PlayerTests.Build();
        var attributesBefore = player.Attributes.ReadAll();

        PersonalityPresets.Apply(player.Personality, PersonalityPresets.Find("Model professional")!);

        Assert.Equal(20, player.Personality.Get("Professionalism"));
        Assert.Equal(1, player.Personality.Get("Controversy"));
        Assert.Equal(attributesBefore, player.Attributes.ReadAll());
    }

    [Fact]
    public void Players_can_be_mass_edited_by_personality_trait_and_undone()
    {
        var layout = Layout;
        var (_, player) = PlayerTests.Build();
        var editor = new MassEditor<Player>("players", MassFields.ForPlayers(layout), () => [player], MassFields.Snapshot, p => p.FullName);
        int index = editor.FieldNames.ToList().IndexOf("Personality · Ambition");
        Assert.True(index >= 0);

        int before = player.Personality.Get("Ambition");
        editor.Apply(index, MassOp.Set, 20);
        Assert.Equal(20, player.Personality.Get("Ambition"));
        editor.Undo();
        Assert.Equal(before, player.Personality.Get("Ambition"));
    }

    [Fact]
    public void Staff_have_personality_fields_in_mass_edit_too()
    {
        var names = MassFields.ForStaff(Layout).Select(f => f.Name).ToList();
        Assert.Contains("Personality · Loyalty", names);
    }
}
