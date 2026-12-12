using System.Collections.Concurrent;
using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>
/// A live view over one db::CLUB's money. The balance is stored as a signed 32-bit number in the base currency (GBP)
/// in the club's db::CLUB_FINANCE header (+0x0C) and shown in the currency of the club's nation.
/// </summary>
public sealed class ClubView
{
    private readonly IMemory _memory;
    private readonly ObjectGuard _guard;
    private readonly GameLayout _layout;
    private readonly nint _finance;

    public nint Address { get; }

    /// <summary>False once this address holds something else (another save was loaded).</summary>
    public bool IsCurrent => _guard.IsCurrent;
    public string Name { get; }
    public string NationName { get; }
    public CurrencyInfo Currency { get; }

    /// <summary>The club's reputation, 0-10000 (u16 in the club object).</summary>
    public NumberField Reputation { get; }

    /// <summary>Training, Youth and Academy Coaching facilities (1-20); empty when the club has no details block.</summary>
    public IReadOnlyList<NumberField> Facilities { get; }

    /// <summary>Opens the club at <paramref name="address"/> if it has a finance object, else null.</summary>
    public static ClubView? TryOpen(IMemory memory, GameLayout layout, nint address)
    {
        if (address == 0) return null;
        nint finance = FmText.Pointer(memory, address + layout.Club["finance"]);
        if (finance == 0 || Rtti.GetClassName(memory, finance) != layout.ClubFinance.ClassName) return null;
        return new ClubView(memory, layout, address, finance);
    }

    public ClubView(IMemory memory, GameLayout layout, nint address, nint finance)
    {
        nint details = FmText.Pointer(memory, address + layout.Club["details"]);
        _memory = _guard = ObjectGuard.Remember(memory, address, address + layout.Club["name"], address + layout.Club["finance"], finance, address + layout.Club["details"]);
        _layout = layout;
        _finance = finance;
        Address = address;
        Name = FmText.ReadVia(memory, address + layout.Club["name"], 1);
        nint nation = FmText.Pointer(memory, address + layout.Club["nation"]);
        NationName = nation == 0 ? "" : FmText.ReadVia(memory, nation + layout.Nation["name"], 1);
        Currency = CurrencyInfo.Preferred ?? CurrencyInfo.FromNation(memory, layout, nation);
        Reputation = new NumberField(_memory, "Reputation", address + layout.Club["reputation"], 0, 10000);
        Facilities = details == 0 ? [] :
        [
            new NumberField(_memory, "Training facilities", details + layout.ClubDetails["training"], 1, 20, oneByte: true),
            new NumberField(_memory, "Youth facilities", details + layout.ClubDetails["youth"], 1, 20, oneByte: true),
            new NumberField(_memory, "Academy coaching", details + layout.ClubDetails["academyCoaching"], 1, 20, oneByte: true),
        ];
    }

    /// <summary>The balance in the base currency (what is stored). Negative means debt.</summary>
    public int BaseBalance
    {
        get => _memory.Read<int>(_finance + _layout.ClubFinance["balance"]);
        set => _memory.Write(_finance + _layout.ClubFinance["balance"], value);
    }

    /// <summary>The balance in the club's currency (what FM shows).</summary>
    public long Balance
    {
        get => (long)Math.Round(BaseBalance * Currency.Rate);
        set => BaseBalance = ToBase(value, int.MinValue + 1);
    }

    /// <summary>The transfer budget in the base currency.</summary>
    public int BaseTransferBudget
    {
        get => _memory.Read<int>(_finance + _layout.ClubFinance["transferBudget"]);
        set => _memory.Write(_finance + _layout.ClubFinance["transferBudget"], value);
    }

    public long TransferBudget
    {
        get => (long)Math.Round(BaseTransferBudget * Currency.Rate);
        set => BaseTransferBudget = ToBase(value, 0);
    }

    /// <summary>The wage budget per week in the base currency.</summary>
    public int BaseWageBudget
    {
        get => _memory.Read<int>(_finance + _layout.ClubFinance["wageBudget"]);
        set => _memory.Write(_finance + _layout.ClubFinance["wageBudget"], value);
    }

    /// <summary>The whole weekly wage budget. FM's Finances overview shows only what is left after wages.</summary>
    public long WageBudget
    {
        get => (long)Math.Round(BaseWageBudget * Currency.Rate);
        set => BaseWageBudget = ToBase(value, 0);
    }

    /// <summary>What the club currently pays in wages per week.</summary>
    public long WageSpend => (long)Math.Round(_memory.Read<int>(_finance + _layout.ClubFinance["wageSpend"]) * Currency.Rate);

    private int ToBase(long shown, int minimum) => (int)Math.Clamp(Math.Round(shown / Currency.Rate), minimum, int.MaxValue);

    public override string ToString() => Name;
}

public sealed record ClubSummary(nint Address, string Name, string Nation, int BaseBalance, CurrencyInfo Currency)
{
    public CurrencyInfo Shown => CurrencyInfo.Preferred ?? Currency;
    public long Balance => (long)Math.Round(BaseBalance * Shown.Rate);
}

/// <summary>Builds the club list quickly: one read per club, shared strings and currencies cached by address.</summary>
public static class ClubIndex
{
    public static List<ClubSummary> Build(IMemory memory, GameLayout layout, IReadOnlyList<nint> clubs, nint financeVtable = 0)
    {
        var strings = new ConcurrentDictionary<nint, string>();
        var currencies = new ConcurrentDictionary<nint, CurrencyInfo>();
        string Cached(nint address, int hops) => address == 0 ? "" : strings.GetOrAdd(address, a => FmText.ReadVia(memory, a, hops));

        int size = Math.Max(layout.Club["finance"], Math.Max(layout.Club["nation"], layout.Club["name"])) + 8;
        var result = new ClubSummary?[clubs.Count];
        Parallel.For(0, clubs.Count, () => new byte[size], (i, _, buf) =>
        {
            if (!memory.TryReadBytes(clubs[i], buf)) return buf;
            nint Ptr(int offset) => (nint)BitConverter.ToInt64(buf, offset);

            nint finance = Ptr(layout.Club["finance"]);
            if (finance == 0) return buf;
            Span<byte> head = stackalloc byte[8 + layout.ClubFinance["balance"] + 4];
            if (!memory.TryReadBytes(finance, head)) return buf;
            if (financeVtable != 0 && BitConverter.ToInt64(head) != financeVtable) return buf;

            string name = FmText.ReadVia(memory, clubs[i] + layout.Club["name"], 1);
            if (name.Length == 0) return buf;

            nint nation = Ptr(layout.Club["nation"]);
            string nationName = nation == 0 ? "" : Cached(nation + layout.Nation["name"], 1);
            var currency = nation == 0 ? CurrencyInfo.Base : currencies.GetOrAdd(nation, n => CurrencyInfo.FromNation(memory, layout, n));
            result[i] = new ClubSummary(clubs[i], name, nationName, BitConverter.ToInt32(head[layout.ClubFinance["balance"]..]), currency);
            return buf;
        }, _ => { });

        return result.Where(r => r is not null).ToList()!;
    }
}
