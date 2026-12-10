using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>
/// A live view over one db::FULL_CONTRACT (players and staff share it). Wages are stored per week in the game's base
/// currency (GBP) and shown to the user in the currency of the contract's club's nation (wage × rate).
/// </summary>
public sealed class ContractView
{
    /// <summary>Largest value the 16-bit wage field can hold sensibly (the biggest wage in a real save is ~30,000).</summary>
    public const int MaxBaseWage = 60000;

    private readonly IMemory _memory;
    private readonly GameLayout _layout;

    public nint Address { get; }
    public string CurrencySymbol { get; } = "£";
    public string CurrencyName { get; } = "Pound";

    /// <summary>Base currency → display currency, e.g. 1.164 for the Euro.</summary>
    public double Rate { get; } = 1.0;

    /// <summary>Opens the contract at <paramref name="address"/> if it really is a FULL_CONTRACT (checked by RTTI), else null.</summary>
    public static ContractView? TryOpen(IMemory memory, GameLayout layout, nint address)
    {
        if (address == 0 || Rtti.GetClassName(memory, address) != layout.Contract.ClassName) return null;
        return new ContractView(memory, layout, address);
    }

    /// <summary>
    /// Opens the contract an owner points to at <paramref name="pointerField"/>. Writes are refused once the owner has
    /// been replaced or points to another contract.
    /// </summary>
    public static ContractView? TryOpen(IMemory memory, GameLayout layout, ObjectGuard owner, nint pointerField)
    {
        nint address = FmText.Pointer(memory, pointerField);
        var guard = new ObjectGuard(memory, () => owner.IsCurrent
            && FmText.Pointer(memory, pointerField) == address
            && Rtti.GetClassName(memory, address) == layout.Contract.ClassName);
        return TryOpen(guard, layout, address);
    }

    /// <summary>Opens without checking the class (for tests and callers that already know).</summary>
    public ContractView(IMemory memory, GameLayout layout, nint address)
    {
        _memory = memory;
        _layout = layout;
        Address = address;

        // contract -> TEAM -> CLUB -> NATION -> CURRENCY_RECORD
        nint team = FmText.Pointer(memory, address + layout.Contract["team"]);
        nint club = team == 0 ? 0 : FmText.Pointer(memory, team + layout.Team["club"]);
        nint nation = club == 0 ? 0 : FmText.Pointer(memory, club + layout.Club["nation"]);
        var currency = CurrencyInfo.Preferred ?? CurrencyInfo.FromNation(memory, layout, nation);
        Rate = currency.Rate;
        CurrencySymbol = currency.Symbol;
        CurrencyName = currency.Name;
    }

    /// <summary>Weekly wage in the game's base currency (what is actually stored).</summary>
    public int BaseWage
    {
        get => _memory.Read<ushort>(Address + _layout.Contract["wage"]);
        set => _memory.Write(Address + _layout.Contract["wage"], (ushort)Math.Clamp(value, 0, MaxBaseWage));
    }

    /// <summary>Weekly wage in the display currency (what FM shows).</summary>
    public int Wage
    {
        get => (int)Math.Round(BaseWage * Rate);
        set => BaseWage = (int)Math.Round(Math.Max(0, value) / Rate);
    }

    public DateOnly? Expiry => ReadDate(_layout.Contract["expiryDay"], _layout.Contract["expiryYear"]);

    public void SetExpiry(DateOnly date)
    {
        _memory.Write(Address + _layout.Contract["expiryDay"], (ushort)date.DayOfYear);
        _memory.Write(Address + _layout.Contract["expiryYear"], (ushort)date.Year);
    }

    /// <summary>The three raw values that Revert needs.</summary>
    public (ushort Wage, ushort Day, ushort Year) Snapshot() => (
        _memory.Read<ushort>(Address + _layout.Contract["wage"]),
        _memory.Read<ushort>(Address + _layout.Contract["expiryDay"]),
        _memory.Read<ushort>(Address + _layout.Contract["expiryYear"]));

    public void Restore((ushort Wage, ushort Day, ushort Year) saved)
    {
        _memory.Write(Address + _layout.Contract["wage"], saved.Wage);
        _memory.Write(Address + _layout.Contract["expiryDay"], saved.Day);
        _memory.Write(Address + _layout.Contract["expiryYear"], saved.Year);
    }

    /// <summary>Day-of-year is in the low 9 bits (upper bits are flags on some dates). Year 1900 = no date.</summary>
    private DateOnly? ReadDate(int dayOffset, int yearOffset)
    {
        int day = _memory.Read<ushort>(Address + dayOffset) & 0x1FF;
        int year = _memory.Read<ushort>(Address + yearOffset);
        if (year is <= 1900 or > 2200 || day is < 1 or > 366) return null;
        return new DateOnly(year, 1, 1).AddDays(day - 1);
    }
}
