using FmEditor.Game;
using FmEditor.Memory;
using Xunit;

namespace FmEditor.Tests;

/// <summary>
/// Milou Lont's real contract bytes (FM27 0.9.2562.0): FM showed "€150 p/w, 30/6/2028".
/// The game stores £129 and converts with the Euro rate 1.164 held in the nation's currency record.
/// </summary>
public class ContractTests
{
    private const long ContractAt = 0x1000, TeamAt = 0x2000, ClubAt = 0x3000, NationAt = 0x4000, CurrencyAt = 0x5000, SymbolAt = 0x6000, NameAt = 0x6100;

    private static ContractView Build(out FakeMemory mem, out GameLayout layout)
    {
        layout = GameLayout.Load(GameLayout.FindLayoutFile("0.9.2562.0")!);
        mem = new FakeMemory();

        var contract = mem.Map((nint)ContractAt, 0x100);
        BitConverter.GetBytes((ushort)129).CopyTo(contract, layout.Contract["wage"]);               // wage, £ per week
        Convert.FromHexString("B600EC07").CopyTo(contract, layout.Contract["expiryDay"]);           // day 182 of 2028
        Convert.FromHexString("BB1AEA07").CopyTo(contract, layout.Contract["startDate"]);           // day 187 (+flags) of 2026

        mem.Map((nint)TeamAt, 0x100);
        mem.Map((nint)ClubAt, 0x300);
        mem.Map((nint)NationAt, 0x200);
        mem.Map((nint)CurrencyAt, 0x100);
        mem.WritePointer((nint)(ContractAt + layout.Contract["team"]), (nint)TeamAt);
        mem.WritePointer((nint)(TeamAt + layout.Team["club"]), (nint)ClubAt);
        mem.WritePointer((nint)(ClubAt + layout.Club["nation"]), (nint)NationAt);
        mem.WritePointer((nint)(NationAt + layout.Nation["currency"]), (nint)CurrencyAt);

        // Currency record: pointers to { int32 len; utf8 } strings and the rate as a float.
        mem.WritePointer((nint)(CurrencyAt + layout.Currency["symbol"]), (nint)SymbolAt);
        mem.WritePointer((nint)(CurrencyAt + layout.Currency["name"]), (nint)NameAt);
        mem.WriteLengthPrefixed((nint)SymbolAt, "€");
        mem.WriteLengthPrefixed((nint)NameAt, "Euro");
        mem.Write((nint)(CurrencyAt + layout.Currency["rate"]), 1.164f);

        return new ContractView(mem, layout, (nint)ContractAt);
    }

    [Fact]
    public void Shows_what_fm_showed()
    {
        var c = Build(out _, out _);
        Assert.Equal("€", c.CurrencySymbol);
        Assert.Equal(129, c.BaseWage);
        Assert.Equal(150, c.Wage);
        Assert.Equal(new DateOnly(2028, 6, 30), c.Expiry);
    }

    [Fact]
    public void Setting_the_wage_converts_back_to_the_base_currency()
    {
        var c = Build(out _, out _);
        c.Wage = 3000;                       // €3,000 -> £2,577
        Assert.Equal(2577, c.BaseWage);
        Assert.Equal(3000, c.Wage);

        c.Wage = 10_000_000;                 // clamped to what a 16-bit field can sensibly hold
        Assert.Equal(ContractView.MaxBaseWage, c.BaseWage);
    }

    [Fact]
    public void Setting_the_expiry_writes_day_of_year_and_year()
    {
        var c = Build(out var mem, out var layout);
        c.SetExpiry(new DateOnly(2030, 7, 1));
        Assert.Equal(new DateOnly(2030, 7, 1), c.Expiry);
        Assert.Equal((ushort)182, mem.Read<ushort>((nint)(ContractAt + layout.Contract["expiryDay"])));
        Assert.Equal((ushort)2030, mem.Read<ushort>((nint)(ContractAt + layout.Contract["expiryYear"])));
    }

    [Fact]
    public void Snapshot_and_restore_put_back_the_original_values()
    {
        var c = Build(out _, out _);
        var original = c.Snapshot();
        c.Wage = 999;
        c.SetExpiry(new DateOnly(2035, 1, 1));
        c.Restore(original);
        Assert.Equal(150, c.Wage);
        Assert.Equal(new DateOnly(2028, 6, 30), c.Expiry);
    }

    [Fact]
    public void Unknown_currency_falls_back_to_the_base_currency()
    {
        var c = Build(out var mem, out var layout);
        mem.WritePointer((nint)(NationAt + layout.Nation["currency"]), 0);
        var plain = new ContractView(mem, layout, (nint)ContractAt);
        Assert.Equal("£", plain.CurrencySymbol);
        Assert.Equal(129, plain.Wage);
    }
}
