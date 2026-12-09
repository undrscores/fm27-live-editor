using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>A live view over one 16-bit number (CA, PA, reputation...). Writes are clamped to [Min, Max].</summary>
public sealed class NumberField
{
    private readonly IMemory _memory;

    public string Name { get; }
    public nint Address { get; }
    public int Min { get; }
    public int Max { get; }

    public NumberField(IMemory memory, string name, nint address, int min, int max)
    {
        _memory = memory;
        Name = name;
        Address = address;
        Min = min;
        Max = max;
    }

    public int Get() => _memory.Read<short>(Address);

    /// <summary>Writes the value exactly as given, without clamping (used to restore a snapshot, e.g. an "unset" -1).</summary>
    public void SetRaw(int value) => _memory.Write(Address, (short)value);

    public void Set(int value) => _memory.Write(Address, (short)Math.Clamp(value, Min, Max));
}
