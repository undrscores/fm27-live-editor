using System.Text;
using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>A live view over one db::ACTUAL_PLAYER object in game memory.</summary>
public sealed class Player
{
    private readonly IMemory _memory;
    private readonly GameLayout _layout;

    public nint Address { get; }

    public FieldGroup Attributes { get; }
    public FieldGroup Positions { get; }
    public FieldGroup Personality { get; }

    public Player(IMemory memory, GameLayout layout, nint address)
    {
        _memory = memory;
        _layout = layout;
        Address = address;

        nint playingData = address + layout.Player.PlayingData;
        Attributes = new FieldGroup(memory, playingData + layout.AttributesOffset, layout.Attributes);
        Positions = new FieldGroup(memory, playingData + layout.PositionsOffset, layout.Positions);
        Personality = new FieldGroup(memory, address + layout.Player.Personality, layout.Personality);
    }

    public int PersonId => _memory.Read<int>(Address + _layout.Player.PersonId);

    public string FirstName => ReadName(_layout.Player.FirstName);
    public string LastName => ReadName(_layout.Player.LastName);
    public string FullName => $"{FirstName} {LastName}".Trim();

    public DateOnly? DateOfBirth => ReadDate(Address + _layout.Player.DateOfBirth);

    public int? AgeOn(DateOnly date)
    {
        if (DateOfBirth is not { } dob) return null;
        int age = date.Year - dob.Year;
        if (date < dob.AddYears(age)) age--;
        return age;
    }

    /// <summary>name field -> name-table entry -> { int32 length; UTF-8 text }.</summary>
    private string ReadName(int fieldOffset)
    {
        try
        {
            nint entry = _memory.ReadPointer(Address + fieldOffset);
            if (entry == 0) return "";
            nint text = _memory.ReadPointer(entry);
            if (text == 0) return "";
            int length = _memory.Read<int>(text);
            if (length is <= 0 or > 128) return "";
            return Encoding.UTF8.GetString(_memory.ReadBytes(text + 4, length));
        }
        catch (MemoryAccessException)
        {
            return "";
        }
    }

    /// <summary>FM dates: uint16 day-of-year (1-based) + uint16 year. Year 1900 means "no date".</summary>
    internal DateOnly? ReadDate(nint address)
    {
        ushort day = _memory.Read<ushort>(address);
        ushort year = _memory.Read<ushort>(address + 2);
        if (year is <= 1900 or > 2200 || day is < 1 or > 366) return null;
        return new DateOnly(year, 1, 1).AddDays(day - 1);
    }

    public override string ToString() => $"{FullName} (#{PersonId})";
}
