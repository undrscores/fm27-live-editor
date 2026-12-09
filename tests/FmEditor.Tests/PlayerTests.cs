using FmEditor.Game;
using FmEditor.Memory;
using Xunit;

namespace FmEditor.Tests;

/// <summary>
/// Rebuilds Angelica Rosa's real bytes (captured from FM27 0.9.2562.0) in fake memory and checks the decoders
/// against the values the game showed.
/// </summary>
public class PlayerTests
{
    private const long PlayerAt = 0x1000_0000;
    private const long FirstNameEntry = 0x2000_0000, LastNameEntry = 0x2000_1000;
    private const long FirstNameText = 0x3000_0000, LastNameText = 0x3000_1000;

    // Positions (15) followed by attributes (54), exactly as read from the game.
    private static readonly byte[] PositionsAndAttributes = Convert.FromHexString(
        "010101010101010101011301140101" + // positions GK..WBR (AMC = 0x13 = 19, ST = 0x14 = 20)
        "0C333C361A02351E1D0E" +           // attributes  0- 9: Crossing .. Tackling
        "28050A0F0F05053328" + "05" +      // attributes 10-19: Vision .. OneOnOnes
        "1C0A26353464" + "3A253122" +      // attributes 20-29: Positioning .. WorkRate (RightFoot = 0x64)
        "0205050A4B2E1120452E" +           // attributes 30-39: LongThrows .. JumpingReach (Acceleration = 0x4B)
        "2E28382E233C4019281E" +           // attributes 40-49: Leadership .. Versatility
        "3E3C2025");                       // attributes 50-53: NaturalFitness .. Concentration

    private static GameLayout Layout => GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);

    internal static (FakeMemory Memory, Player Player) Build()
    {
        var layout = Layout;
        var mem = new FakeMemory();
        var obj = mem.Map((nint)PlayerAt, 0x3C8);

        PositionsAndAttributes.CopyTo(obj, layout.Player["playingData"] + layout.PlayingData["positions"]);
        BitConverter.GetBytes(123430).CopyTo(obj, layout.Player["personId"]);
        Convert.FromHexString("4E01DA07").CopyTo(obj, layout.Player["dateOfBirth"]);              // 30/11/2010
        Convert.FromHexString("0B0F02020A0B090E").CopyTo(obj, layout.Player["personality"]);

        mem.Map((nint)FirstNameEntry, 8);
        mem.Map((nint)LastNameEntry, 8);
        mem.WritePointer((nint)(PlayerAt + layout.Player["firstName"]), (nint)FirstNameEntry);
        mem.WritePointer((nint)(PlayerAt + layout.Player["lastName"]), (nint)LastNameEntry);
        mem.WritePointer((nint)FirstNameEntry, (nint)FirstNameText);
        mem.WritePointer((nint)LastNameEntry, (nint)LastNameText);
        mem.WriteLengthPrefixed((nint)FirstNameText, "Angelica");
        mem.WriteLengthPrefixed((nint)LastNameText, "Rosa");

        return (mem, new Player(mem, layout, (nint)PlayerAt));
    }

    [Fact]
    public void Reads_identity()
    {
        var (_, p) = Build();
        Assert.Equal("Angelica Rosa", p.FullName);
        Assert.Equal(123430, p.PersonId);
        Assert.Equal(new DateOnly(2010, 11, 30), p.DateOfBirth);
        Assert.Equal(15, p.AgeOn(new DateOnly(2026, 8, 30)));
    }

    [Theory]
    [InlineData("Acceleration", 75)]   // confirmed by live edit
    [InlineData("Finishing", 60)]      // confirmed by live edit
    [InlineData("RightFoot", 100)]
    [InlineData("Concentration", 37)]
    public void Reads_raw_attributes(string name, int raw)
    {
        var (_, p) = Build();
        Assert.Equal(raw, p.Attributes.GetRaw(name));
    }

    [Fact]
    public void Reads_positions_on_1_to_20_scale()
    {
        var (_, p) = Build();
        Assert.Equal(19, p.Positions.Get("AMC"));
        Assert.Equal(20, p.Positions.Get("ST"));
        Assert.Equal(1, p.Positions.Get("GK"));
    }

    [Fact]
    public void Setting_an_attribute_writes_scaled_value_and_clamps()
    {
        var (_, p) = Build();
        p.Attributes.Set("Finishing", 18);
        Assert.Equal(90, p.Attributes.GetRaw("Finishing"));

        p.Attributes.Set("Finishing", 99);
        Assert.Equal(100, p.Attributes.GetRaw("Finishing"));

        p.Positions.Set("GK", 20);
        Assert.Equal(20, p.Positions.GetRaw("GK"));
    }

    [Fact]
    public void Snapshot_and_restore_puts_back_the_exact_original_bytes()
    {
        var (_, p) = Build();
        var original = p.Attributes.ReadAll();

        p.Attributes.Set("Finishing", 20);
        p.Attributes.Set("Pace", 1);
        p.Attributes.WriteAll(original);

        Assert.Equal(54, original.Length);
        Assert.Equal(original, p.Attributes.ReadAll());
        Assert.Equal(60, p.Attributes.GetRaw("Finishing"));
    }

    [Fact]
    public void Missing_name_pointer_gives_empty_name_instead_of_crashing()
    {
        var (mem, p) = Build();
        mem.WritePointer((nint)(PlayerAt + Layout.Player["firstName"]), 0);
        Assert.Equal("Rosa", p.FullName);
    }

    [Fact]
    public void Rtti_demangles_class_names()
    {
        Assert.Equal("db::ACTUAL_PLAYER", Rtti.Demangle(".?AVACTUAL_PLAYER@db@@"));
    }
}
