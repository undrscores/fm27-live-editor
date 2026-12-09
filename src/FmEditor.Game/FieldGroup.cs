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

    public nint AddressOf(string name) =>
        Layout.Fields.TryGetValue(name, out int offset)
            ? _address + offset
            : throw new KeyNotFoundException($"Unknown field '{name}'.");
}
