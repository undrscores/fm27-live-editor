using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

public class MassEditTests
{
    // ---- The arithmetic -------------------------------------------------------------------------

    [Theory]
    [InlineData(MassOp.Set, 12, 5, 5)]
    [InlineData(MassOp.Add, 12, 5, 17)]
    [InlineData(MassOp.Subtract, 12, 5, 7)]
    [InlineData(MassOp.Multiply, 200, 110, 220)]   // percent: 110 = +10%
    [InlineData(MassOp.Multiply, 150, 50, 75)]
    [InlineData(MassOp.AtLeast, 12, 15, 15)]
    [InlineData(MassOp.AtLeast, 17, 15, 17)]
    [InlineData(MassOp.AtMost, 17, 15, 15)]
    [InlineData(MassOp.AtMost, 12, 15, 12)]
    public void Compute_gives_the_expected_value(MassOp op, long current, long value, long expected)
    {
        Assert.Equal(expected, MassMath.Compute(op, current, value));
    }

    // ---- The editor, on a trivial fake target -----------------------------------------------------

    private sealed class Box { public long Value; public long Max = 20; public string Name = "box"; }

    private static MassEditor<Box> EditorFor(List<Box> boxes) => new(
        "boxes",
        [new MassField<Box>("Value", b => [new ValueSlot(() => b.Value, v => b.Value = Math.Min(v, b.Max))])],
        () => boxes,
        b => { long saved = b.Value; return () => b.Value = saved; },
        b => b.Name);

    [Fact]
    public void Apply_changes_every_target_and_undo_restores_them_exactly()
    {
        var boxes = new List<Box> { new() { Value = 5 }, new() { Value = 12 }, new() { Value = 20 } };
        var editor = EditorFor(boxes);

        var result = editor.Apply(0, MassOp.Add, 3);

        Assert.Equal([8L, 15L, 20L], boxes.Select(b => b.Value));    // the third is clamped back to 20: unchanged
        Assert.Equal(3, result.Targets);
        Assert.Equal(2, result.Changed);                              // only two really moved
        Assert.True(editor.CanUndo);

        editor.Undo();

        Assert.Equal([5L, 12L, 20L], boxes.Select(b => b.Value));
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void A_failing_target_is_counted_and_does_not_stop_the_others()
    {
        var boxes = new List<Box> { new() { Value = 1 }, new() { Value = 2 }, new() { Value = 3 } };
        var editor = new MassEditor<Box>("boxes",
            [new MassField<Box>("Value", b => [new ValueSlot(() => b.Value, v =>
            {
                if (b.Value == 2) throw new InvalidOperationException("boom");
                b.Value = v;
            })])],
            () => boxes, b => { long s = b.Value; return () => b.Value = s; }, b => b.Name);

        var result = editor.Apply(0, MassOp.Add, 10);

        Assert.Equal(1, result.Failed);
        Assert.Equal("boom", result.FirstError);
        Assert.Equal([11L, 2L, 13L], boxes.Select(b => b.Value));
    }

    [Fact]
    public void Preview_describes_the_change_with_a_real_example()
    {
        var boxes = new List<Box> { new() { Value = 12, Name = "Angelica" }, new() { Value = 3 } };
        var text = EditorFor(boxes).Preview(0, MassOp.Add, 2);
        Assert.Contains("Add 2 to Value for 2 boxes", text);
        Assert.Contains("Angelica: 12 → 14", text);
    }

    [Fact]
    public void Preview_of_an_empty_list_says_so()
    {
        Assert.Contains("no boxes", EditorFor([]).Preview(0, MassOp.Set, 1));
    }

    [Fact]
    public void The_before_edit_hook_runs_once_per_target()
    {
        var boxes = new List<Box> { new() { Value = 1 }, new() { Value = 2 } };
        int calls = 0;
        var editor = new MassEditor<Box>("boxes",
            [new MassField<Box>("Value", b => [new ValueSlot(() => b.Value, v => b.Value = v)])],
            () => boxes, b => () => { }, b => b.Name, beforeEdit: _ => calls++);
        editor.Apply(0, MassOp.Add, 1);
        Assert.Equal(2, calls);
    }

    // ---- Real player data ------------------------------------------------------------------------

    private static (MassEditor<Player> Editor, Player Player, GameLayout Layout) PlayerEditor()
    {
        var layout = GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);
        var (_, player) = PlayerTests.Build();
        var editor = new MassEditor<Player>("players", MassFields.ForPlayers(layout), () => [player], MassFields.Snapshot, p => p.FullName);
        return (editor, player, layout);
    }

    private static int Index(IMassEditor editor, string name) => editor.FieldNames.ToList().IndexOf(name);

    [Fact]
    public void Players_offer_group_attribute_ability_position_and_contract_fields()
    {
        var (editor, _, _) = PlayerEditor();
        foreach (var expected in new[] { "All technical attributes", "All hidden attributes", "Current Ability", "Potential Ability",
                     "Technical · Finishing", "Hidden · Injury Proneness", "Position · ST", "Contract · weekly wage (club currency)" })
            Assert.True(Index(editor, expected) >= 0, $"missing field: {expected}");
    }

    [Fact]
    public void Adding_to_one_attribute_changes_only_that_attribute_and_undo_puts_back_every_byte()
    {
        var (editor, player, _) = PlayerEditor();
        var before = player.Attributes.ReadAll();

        editor.Apply(Index(editor, "Technical · Finishing"), MassOp.Add, 3);   // Angelica's Finishing was 12

        Assert.Equal(15, player.Attributes.Get("Finishing"));
        var after = player.Attributes.ReadAll();
        Assert.Single(Enumerable.Range(0, before.Length), i => before[i] != after[i]);

        editor.Undo();
        Assert.Equal(before, player.Attributes.ReadAll());
    }

    [Fact]
    public void A_group_edit_touches_every_attribute_in_the_group_but_not_the_others()
    {
        var (editor, player, _) = PlayerEditor();
        int mentalBefore = player.Attributes.Get("Vision");

        editor.Apply(Index(editor, "All technical attributes"), MassOp.Set, 20);

        foreach (var name in PlayerFieldGroups.AttributeTabs.First(t => t.Title == "Technical").Names)
            Assert.Equal(20, player.Attributes.Get(name));
        Assert.Equal(mentalBefore, player.Attributes.Get("Vision"));   // other groups are left alone
    }

    [Fact]
    public void Setting_potential_ability_is_clamped_to_the_valid_range()
    {
        var (editor, player, _) = PlayerEditor();
        int before = player.PotentialAbility.Get();            // the fixture stores no PA, so 0

        editor.Apply(Index(editor, "Potential Ability"), MassOp.Set, 9999);
        Assert.Equal(200, player.PotentialAbility.Get());      // clamped to the real maximum

        editor.Undo();
        Assert.Equal(before, player.PotentialAbility.Get());   // restored exactly, even an out-of-range raw value
    }

    [Fact]
    public void Position_edits_use_the_1_to_20_position_scale()
    {
        var (editor, player, _) = PlayerEditor();
        editor.Apply(Index(editor, "Position · GK"), MassOp.Set, 20);
        Assert.Equal(20, player.Positions.Get("GK"));
        editor.Undo();
        Assert.Equal(1, player.Positions.Get("GK"));
    }

    [Fact]
    public void A_player_without_a_contract_is_skipped_by_contract_fields()
    {
        var (editor, _, _) = PlayerEditor();
        var result = editor.Apply(Index(editor, "Contract · weekly wage (club currency)"), MassOp.Add, 100);
        Assert.Equal(1, result.Targets);
        Assert.Equal(0, result.Changed);
        Assert.Equal(0, result.Failed);
    }
}
