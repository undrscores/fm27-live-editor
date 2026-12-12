using FmEditor.Memory;
using FmEditor.Game;
using Xunit;

namespace FmEditor.Tests;

/// <summary>Milou Lont's real staff bytes (FM27 0.9.2562.0, before any test edits) and what FM displayed for them.</summary>
public class StaffTests
{
    private const long StaffAt = 0x2000_0000;

    // 26 "tendency" bytes + 26 attribute bytes, exactly as read from the game.
    private static readonly byte[] Block = [
        9, 10, 15, 8, 15, 12, 16, 10, 6, 3, 11, 5, 18, 70, 7, 18, 6, 5, 18, 16, 5, 10, 17, 3, 10, 6,
        95, 10, 56, 72, 57, 62, 20, 32, 54, 34, 34, 81, 34, 36, 60, 60, 95, 40, 5, 95, 90, 10, 55, 61, 54, 35,
    ];
    private static readonly byte[] PersonalityBytes = [12, 2, 16, 15, 12, 19, 16, 6];

    private static Staff Build()
    {
        var layout = GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);
        var mem = new FakeMemory();
        var obj = mem.Map((nint)StaffAt, layout.Staff.Size);
        Block.CopyTo(obj, layout.Staff["nonPlayingData"] + layout.NonPlayingData["attributes"]);
        PersonalityBytes.CopyTo(obj, layout.Staff["personality"]);
        return new Staff(mem, layout, (nint)StaffAt);
    }

    // What FM showed for her: Goalkeeping Unsuited, Tactical Knowledge Reasonable, Working With Youngsters Outstanding...
    [Theory]
    [InlineData("Goalkeeping", 10)]
    [InlineData("TacticalKnowledge", 32)]
    [InlineData("Possession", 81)]
    [InlineData("Attacking", 54)]
    [InlineData("Fitness", 34)]
    [InlineData("Physiotherapy", 20)]
    [InlineData("AnalysingData", 5)]
    [InlineData("SportsScience", 10)]
    [InlineData("SetPieces", 35)]
    public void Reads_named_attributes_at_the_decoded_positions(string name, int raw)
    {
        Assert.Equal(raw, Build().Attributes.GetRaw(name));
    }

    [Fact]
    public void Authority_and_working_with_youngsters_live_in_the_tendency_bytes()
    {
        // Found by live edit: writing 7 / 6 into these bytes changed FM's words to Competent / Reasonable.
        var staff = Build();
        Assert.Equal(18, staff.Tendencies.GetRaw("Authority"));
        Assert.Equal(18, staff.Tendencies.GetRaw("WorkingWithYoungsters"));
        Assert.DoesNotContain("Authority", staff.Attributes.Names);
        Assert.DoesNotContain("WorkingWithYoungsters", staff.Attributes.Names);
    }

    [Fact]
    public void Personality_matches_what_fm_showed()
    {
        var staff = Build();
        Assert.Equal(2, staff.Personality.Get("Ambition"));      // "Unambitious"
        Assert.Equal(12, staff.Personality.Get("Adaptability")); // "Good"
    }

    [Fact]
    public void Snapshot_spans_tendencies_and_attributes_and_restores_exactly()
    {
        var staff = Build();
        var original = staff.Attributes.ReadAll();
        Assert.Equal(Block, original);

        staff.Attributes.Set("Goalkeeping", 20);
        staff.Tendencies.Set("Tendency 01", 1);
        staff.Attributes.WriteAll(original);

        Assert.Equal(Block, staff.Attributes.ReadAll());
    }

    [Fact]
    public void Reputation_is_three_u16_values_and_snapshots_restore_them()
    {
        var layout = GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);
        var mem = new FakeMemory();
        mem.Map((nint)StaffAt, layout.Staff.Size);
        mem.Write((nint)(StaffAt + layout.Staff["currentReputation"]), (short)8400);   // Carlo Ancelotti
        mem.Write((nint)(StaffAt + layout.Staff["homeReputation"]), (short)8450);
        mem.Write((nint)(StaffAt + layout.Staff["worldReputation"]), (short)7975);
        var staff = new Staff(mem, layout, (nint)StaffAt);
        Assert.Equal([8400, 8450, 7975], staff.Numbers.Select(n => n.Get()));

        var restore = MassFields.Snapshot(staff);
        staff.Numbers[2].Set(10000);
        Assert.Equal(10000, staff.Numbers[2].Get());
        restore();
        Assert.Equal(7975, staff.Numbers[2].Get());
    }
}
