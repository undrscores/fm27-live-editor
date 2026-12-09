using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>
/// A live view over a block of one-byte fields (e.g. a player's 54 attributes). Nothing is cached:
/// every read goes to game memory, so it always shows what the game currently has.
/// </summary>
public sealed class FieldGroup
{
    private readonly IMemory _memory;
    private readonly nint _address;

    public FieldGroupLayout Layout { get; }
    public IEnumerable<string> Names => Layout.Fields.Keys;

    public FieldGroup(IMemory memory, nint address, FieldGroupLayout layout)
    {
        _memory = memory;
        _address = address;
        Layout = layout;
    }

    public byte GetRaw(string name) => _memory.Read<byte>(AddressOf(name));

    public void SetRaw(string name, byte value) => _memory.Write(AddressOf(name), value);

    /// <summary>The value as the game shows it (1–20).</summary>
    public int Get(string name) => ToDisplay(GetRaw(name));

    /// <summary>Sets the value the game should show (clamped to 1–20).</summary>
    public void Set(string name, int display) => SetRaw(name, ToRaw(display));

    public int ToDisplay(byte raw) =>
        Layout.Scale <= 1 ? raw : Math.Clamp((raw + Layout.Scale / 2) / Layout.Scale, 1, 20);

    public byte ToRaw(int display)
    {
        display = Math.Clamp(display, 1, 20);
        return (byte)(display * Math.Max(1, Layout.Scale));
    }

    /// <summary>Number of bytes the group spans (highest field offset + 1).</summary>
    public int Size => Layout.Fields.Values.Max() + 1;

    /// <summary>Copies the whole block, e.g. to restore it later with <see cref="WriteAll"/>.</summary>
    public byte[] ReadAll() => _memory.ReadBytes(_address, Size);

    public void WriteAll(byte[] bytes)
    {
        if (bytes.Length != Size) throw new ArgumentException($"Expected {Size} bytes, got {bytes.Length}.", nameof(bytes));
        if (!_memory.TryWriteBytes(_address, bytes))
            throw new MemoryAccessException($"Write of {Size} bytes at 0x{_address:X} failed.");
    }

    public nint AddressOf(string name) =>
        Layout.Fields.TryGetValue(name, out int offset)
            ? _address + offset
            : throw new KeyNotFoundException($"Unknown field '{name}'.");
}
