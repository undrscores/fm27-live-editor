using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>A live view over one number: 16-bit (CA, PA, reputation...) or a single byte. Writes are clamped to [Min, Max].</summary>
public sealed class NumberField
{
    private readonly IMemory _memory;
    private readonly bool _oneByte;

    public string Name { get; }
    public nint Address { get; }
    public int Min { get; }
    public int Max { get; }

    public NumberField(IMemory memory, string name, nint address, int min, int max, bool oneByte = false)
    {
        _memory = memory;
        _oneByte = oneByte;
        Name = name;
        Address = address;
        Min = min;
        Max = max;
    }

    public int Get() => _oneByte ? _memory.Read<byte>(Address) : _memory.Read<short>(Address);

    /// <summary>Writes the value exactly as given, without clamping (used to restore a snapshot, e.g. an "unset" -1).</summary>
    public void SetRaw(int value)
    {
        if (_oneByte) _memory.Write(Address, (byte)value);
        else _memory.Write(Address, (short)value);
    }

    public void Set(int value) => SetRaw(Math.Clamp(value, Min, Max));
}
