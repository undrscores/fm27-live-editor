using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>
/// A display currency: the game stores money in a base currency (GBP) and shows it converted at <see cref="Rate"/>.
/// Read from nation +0x100 → db::CURRENCY_RECORD.
/// </summary>
public sealed record CurrencyInfo(string Symbol, string Name, double Rate)
{
    /// <summary>The base currency (what is stored), used when a nation has no readable currency.</summary>
    public static CurrencyInfo Base { get; } = new("£", "Pound", 1.0);

    /// <summary>The currency the user chose to see all money in; null shows each club's own.</summary>
    public static CurrencyInfo? Preferred { get; set; }

    public static CurrencyInfo FromNation(IMemory memory, GameLayout layout, nint nation)
    {
        nint currency = nation == 0 ? 0 : FmText.Pointer(memory, nation + layout.Nation["currency"]);
        return currency == 0 ? Base : FromRecord(memory, layout, currency);
    }

    public static CurrencyInfo FromRecord(IMemory memory, GameLayout layout, nint currency)
    {
        Span<byte> rateBytes = stackalloc byte[4];
        if (!memory.TryReadBytes(currency + layout.Currency["rate"], rateBytes)) return Base;
        float rate = BitConverter.ToSingle(rateBytes);
        string symbol = FmText.ReadVia(memory, currency + layout.Currency["symbol"], 1);
        if (!(rate is > 0.001f and < 100000f) || symbol.Length == 0) return Base;

        return new CurrencyInfo(symbol, FmText.ReadVia(memory, currency + layout.Currency["name"], 1), rate);
    }
}
