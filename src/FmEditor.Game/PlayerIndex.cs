using System.Collections.Concurrent;
using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>A read-once summary of a player for lists, search and filters. Edit through <see cref="Player"/>.</summary>
public sealed record PlayerSummary(
    Player Player,
    int PersonId,
    string Name,
    string Club,
    string Nation,
    DateOnly? DateOfBirth,
    int CurrentAbility,
    int PotentialAbility,
    byte[] Positions,
    byte[] Attributes)
{
    /// <summary>Positions rated 15+ ("accomplished" or better), best first, e.g. "ST, AMC".</summary>
    public string BestPositions { get; init; } = "";

    /// <summary>Weekly wage in the game's base currency (GBP); 0 if there is none.</summary>
    public int WageBase { get; init; }

    public DateOnly? ContractExpiry { get; init; }

    /// <summary>When the contract was signed; used to estimate the in-game date.</summary>
    public DateOnly? ContractSigned { get; init; }

    public int? AgeOn(DateOnly date)
    {
        if (DateOfBirth is not { } dob) return null;
        int age = date.Year - dob.Year;
        if (date < dob.AddYears(age)) age--;
        return age;
    }
}

/// <summary>
/// Builds <see cref="PlayerSummary"/> rows fast: one memory read per player object, and shared strings
/// (clubs, nations, first/last names) are read once and cached by address.
/// </summary>
public static class PlayerIndex
{
    /// <param name="contractVtable">The FULL_CONTRACT vtable (from the session); contracts of other kinds are skipped.</param>
    public static List<PlayerSummary> Build(IMemory memory, GameLayout layout, IReadOnlyList<Player> players, nint contractVtable = 0)
    {
        int contractBytes = Math.Max(layout.Contract["expiryYear"] + 2, layout.Contract["signedDate"] + 4);
        var p = layout.Player;
        int size = p.Size;
        int pd = p["playingData"];
        int positionsAt = pd + layout.PlayingData["positions"];
        int attributesAt = pd + layout.PlayingData["attributes"];
        int attributeCount = layout.Attributes.Fields.Values.Max() + 1;
        var positionNames = layout.Positions.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToArray();

        var strings = new ConcurrentDictionary<nint, string>();
        string Cached(nint address, int hops) =>
            address == 0 ? "" : strings.GetOrAdd(address, a => FmText.ReadVia(memory, a, hops));

        var result = new PlayerSummary?[players.Count];
        Parallel.For(0, players.Count, () => new byte[size], (i, _, buf) =>
        {
            var player = players[i];
            if (!memory.TryReadBytes(player.Address, buf)) return buf;

            nint Ptr(int offset) => (nint)BitConverter.ToInt64(buf, offset);

            // Names: field -> name entry (shared) -> text. Cache on the entry address.
            string first = Cached(Ptr(p["firstName"]), 1);
            string last = Cached(Ptr(p["lastName"]), 1);

            nint team = Ptr(p["team"]);
            nint club = team == 0 ? 0 : FmText.Pointer(memory, team + layout.Team["club"]);
            string clubName = club == 0 ? "" : Cached(club + layout.Club["name"], 1);

            nint nation = Ptr(p["nation"]);
            string nationName = nation == 0 ? "" : Cached(nation + layout.Nation["name"], 1);

            ushort day = BitConverter.ToUInt16(buf, p["dateOfBirth"]);
            ushort year = BitConverter.ToUInt16(buf, p["dateOfBirth"] + 2);
            DateOnly? dob = year is > 1900 and < 2200 && day is >= 1 and <= 366
                ? new DateOnly(year, 1, 1).AddDays(day - 1) : null;

            // Contract: wage (u16, base currency) and expiry (day-of-year u16 + year u16).
            int wage = 0;
            DateOnly? expiry = null, signed = null;
            nint contractPtr = Ptr(p["contract"]);
            if (contractPtr != 0)
            {
                Span<byte> cb = stackalloc byte[contractBytes];
                if (memory.TryReadBytes(contractPtr, cb) && (contractVtable == 0 || BitConverter.ToInt64(cb) == contractVtable))
                {
                    wage = BitConverter.ToUInt16(cb[layout.Contract["wage"]..]);
                    int eDay = BitConverter.ToUInt16(cb[layout.Contract["expiryDay"]..]) & 0x1FF;
                    int eYear = BitConverter.ToUInt16(cb[layout.Contract["expiryYear"]..]);
                    if (eYear is > 1900 and < 2200 && eDay is >= 1 and <= 366) expiry = new DateOnly(eYear, 1, 1).AddDays(eDay - 1);
                    int sDay = BitConverter.ToUInt16(cb[layout.Contract["signedDate"]..]) & 0x1FF;
                    int sYear = BitConverter.ToUInt16(cb[(layout.Contract["signedDate"] + 2)..]);
                    if (sYear is > 1900 and < 2200 && sDay is >= 1 and <= 366) signed = new DateOnly(sYear, 1, 1).AddDays(sDay - 1);
                }
            }

            var positions = buf.AsSpan(positionsAt, positionNames.Length).ToArray();
            var best = positions
                .Select((v, idx) => (v, idx))
                .Where(x => x.v >= 15)
                .OrderByDescending(x => x.v)
                .Select(x => positionNames[x.idx]);

            result[i] = new PlayerSummary(
                player,
                BitConverter.ToInt32(buf, p["personId"]),
                $"{first} {last}".Trim(),
                clubName,
                nationName,
                dob,
                BitConverter.ToInt16(buf, p["currentAbility"]),
                BitConverter.ToInt16(buf, p["potentialAbility"]),
                positions,
                buf.AsSpan(attributesAt, attributeCount).ToArray())
            {
                BestPositions = string.Join(", ", best),
                WageBase = wage,
                ContractExpiry = expiry,
                ContractSigned = signed,
            };
            return buf;
        }, _ => { });

        return result.Where(r => r is not null && r.Name.Length > 0).ToList()!;
    }
}
