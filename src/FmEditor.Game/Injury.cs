using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>
/// One of a player's current injuries. The player points to a list of record pointers; FM drops a record from the list
/// once the player has recovered. Each record points to an injury type (db::INJURY) that holds the name.
/// </summary>
public sealed class InjuryView
{
    /// <summary>More than this means the list is not what we think it is.</summary>
    private const int MaxInjuries = 16;

    /// <summary>The values that healed a sprained knee in game (it had 27 and 16).</summary>
    private const ushort HealedDays = 3, HealedSecondDays = 1;

    private readonly IMemory _memory;
    private readonly GameLayout _layout;
    private readonly nint _record;

    public string Name { get; }
    public DateOnly? Since { get; }

    /// <summary>The longer of the record's two day counts, which matched FM's estimate ("2 to 4 weeks" was 27).</summary>
    public int Days => _memory.Read<ushort>(_record + _layout.InjuryRecord["days"]);

    private int SecondDays => _memory.Read<ushort>(_record + _layout.InjuryRecord["secondDays"]);

    private InjuryView(IMemory memory, GameLayout layout, nint record, nint type)
    {
        _memory = memory;
        _layout = layout;
        _record = record;
        Name = FmText.ReadVia(memory, type + layout.Injury["name"], 1);

        // u16 day-of-year (upper bits are flags) + u16 year.
        int day = memory.Read<ushort>(record + layout.InjuryRecord["date"]) & 0x1FF;
        int year = memory.Read<ushort>(record + layout.InjuryRecord["date"] + 2);
        if (year is > 1900 and <= 2200 && day is >= 1 and <= 366) Since = new DateOnly(year, 1, 1).AddDays(day - 1);
    }

    /// <summary>Cuts the injury to a few days; FM then clears it as days pass. Never makes one longer.</summary>
    public void Heal()
    {
        _memory.Write(_record + _layout.InjuryRecord["days"], (ushort)Math.Min(Days, HealedDays));
        _memory.Write(_record + _layout.InjuryRecord["secondDays"], (ushort)Math.Min(SecondDays, HealedSecondDays));
    }

    /// <summary>
    /// The current injuries of the player at <paramref name="player"/>. Writes are refused once the player has been
    /// replaced or the record has left their list.
    /// </summary>
    /// <param name="isInjuryType">How to recognise an injury type object; by default its C++ class name.</param>
    public static List<InjuryView> ReadAll(IMemory memory, GameLayout layout, ObjectGuard owner, nint player,
        Func<nint, bool>? isInjuryType = null)
    {
        isInjuryType ??= type => Rtti.GetClassName(memory, type) == layout.Injury.ClassName;
        nint listField = player + layout.Player["injuries"];
        nint typeOffset = layout.InjuryRecord["type"];

        var result = new List<InjuryView>();
        foreach (var record in Records(memory, listField))
        {
            nint type = FmText.Pointer(memory, record + typeOffset);
            if (type == 0 || !isInjuryType(type)) continue;
            var guard = new ObjectGuard(memory, () => owner.IsCurrent
                && Records(memory, listField).Contains(record)
                && FmText.Pointer(memory, record + typeOffset) == type);
            result.Add(new InjuryView(guard, layout, record, type));
        }
        return result;
    }

    /// <summary>The list is a pointer to { begin, end, ... } around an array of record pointers.</summary>
    private static List<nint> Records(IMemory memory, nint listField)
    {
        var records = new List<nint>();
        nint list = FmText.Pointer(memory, listField);
        if (list == 0) return records;
        nint begin = FmText.Pointer(memory, list), end = FmText.Pointer(memory, list + 8);
        long bytes = end - begin;
        if (begin == 0 || bytes <= 0 || bytes % 8 != 0 || bytes / 8 > MaxInjuries) return records;
        for (nint at = begin; at < end; at += 8)
        {
            nint record = FmText.Pointer(memory, at);
            if (record != 0) records.Add(record);
        }
        return records;
    }
}
