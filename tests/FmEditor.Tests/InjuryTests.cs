using FmEditor.Game;
using FmEditor.Memory;
using Xunit;

namespace FmEditor.Tests;

/// <summary>
/// A sprained knee as captured from FM27 0.9.2667.0: day 135 of 2026 with a flag bit set, day counts 27 and 16.
/// </summary>
public class InjuryTests
{
    private const long PlayerAt = 0x1000, ListAt = 0x2000, ArrayAt = 0x3000, RecordAt = 0x4000, TypeAt = 0x5000, TextAt = 0x6000;

    private static List<InjuryView> Read(out FakeMemory mem, out GameLayout layout)
    {
        layout = GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);
        mem = new FakeMemory();
        mem.Map((nint)PlayerAt, 0x3C8);
        mem.Map((nint)ListAt, 0x18);
        mem.Map((nint)ArrayAt, 8);
        mem.Map((nint)RecordAt, 0x38);
        mem.Map((nint)TypeAt, 0x78);

        mem.WritePointer((nint)(PlayerAt + layout.Player["injuries"]), (nint)ListAt);
        mem.WritePointer((nint)ListAt, (nint)ArrayAt);
        mem.WritePointer((nint)(ListAt + 8), (nint)(ArrayAt + 8));
        mem.WritePointer((nint)ArrayAt, (nint)RecordAt);

        mem.WritePointer((nint)(RecordAt + layout.InjuryRecord["type"]), (nint)TypeAt);
        mem.Write((nint)(RecordAt + layout.InjuryRecord["date"]), (ushort)0x8087);
        mem.Write((nint)(RecordAt + layout.InjuryRecord["date"] + 2), (ushort)2026);
        mem.Write((nint)(RecordAt + layout.InjuryRecord["days"]), (ushort)27);
        mem.Write((nint)(RecordAt + layout.InjuryRecord["secondDays"]), (ushort)16);

        mem.WritePointer((nint)(TypeAt + layout.Injury["name"]), (nint)TextAt);
        mem.WriteLengthPrefixed((nint)TextAt, "sprained knee ligaments");

        var owner = ObjectGuard.Remember(mem, (nint)PlayerAt);
        return InjuryView.ReadAll(mem, layout, owner, (nint)PlayerAt, type => type == (nint)TypeAt);
    }

    [Fact]
    public void Reads_the_name_date_and_length()
    {
        var injury = Assert.Single(Read(out _, out _));
        Assert.Equal("sprained knee ligaments", injury.Name);
        Assert.Equal(new DateOnly(2026, 5, 15), injury.Since);
        Assert.Equal(27, injury.Days);
    }

    [Fact]
    public void Healing_cuts_both_day_counts_and_never_lengthens_them()
    {
        var injury = Assert.Single(Read(out var mem, out var layout));
        injury.Heal();
        Assert.Equal(3, mem.Read<ushort>((nint)(RecordAt + layout.InjuryRecord["days"])));
        Assert.Equal(1, mem.Read<ushort>((nint)(RecordAt + layout.InjuryRecord["secondDays"])));

        mem.Write((nint)(RecordAt + layout.InjuryRecord["days"]), (ushort)2);
        mem.Write((nint)(RecordAt + layout.InjuryRecord["secondDays"]), (ushort)0);
        injury.Heal();
        Assert.Equal(2, injury.Days);
        Assert.Equal(0, mem.Read<ushort>((nint)(RecordAt + layout.InjuryRecord["secondDays"])));
    }

    [Fact]
    public void Healing_is_refused_once_the_injury_has_left_the_list()
    {
        var injury = Assert.Single(Read(out var mem, out var layout));
        mem.WritePointer((nint)(ListAt + 8), (nint)ArrayAt); // FM empties the list when the player recovers

        Assert.Throws<StaleObjectException>(injury.Heal);
        Assert.Equal(27, mem.Read<ushort>((nint)(RecordAt + layout.InjuryRecord["days"])));
    }
}
