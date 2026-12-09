using System.Text;

namespace FmEditor.Memory;

/// <summary>
/// Reads MSVC run-time type information (RTTI) so we can ask "what C++ class is the object at this address?".
/// Layout (x64): object[0] = vtable; vtable[-1] = CompleteObjectLocator (COL):
///   +0x00 int signature (1 on x64), +0x0C int typeDescriptor RVA, +0x14 int self RVA.
/// TypeDescriptor +0x10 holds the decorated name, e.g. ".?AVPLAYING_DATA@db@@".
/// </summary>
public static class Rtti
{
    /// <summary>Returns the decorated class name of the object at <paramref name="objectAddress"/>, or null.</summary>
    public static string? GetClassName(IMemory memory, nint objectAddress)
    {
        Span<byte> q = stackalloc byte[8];
        if (!memory.TryReadBytes(objectAddress, q)) return null;
        nint vtable = (nint)BitConverter.ToInt64(q);
        return GetClassNameFromVtable(memory, vtable);
    }

    public static string? GetClassNameFromVtable(IMemory memory, nint vtable)
    {
        // User-mode code addresses on x64 Windows are below 0x7FFF'FFFFFFFF and vtables are 8-aligned.
        if (vtable <= 0x10000 || vtable > 0x7FFF_FFFF_FFFF || (vtable & 7) != 0) return null;

        Span<byte> buf = stackalloc byte[24];
        if (!memory.TryReadBytes(vtable - 8, buf[..8])) return null;
        nint col = (nint)BitConverter.ToInt64(buf[..8]);
        if (col <= 0x10000 || (col & 3) != 0) return null;

        if (!memory.TryReadBytes(col, buf)) return null;
        int signature = BitConverter.ToInt32(buf[0..4]);
        int typeRva = BitConverter.ToInt32(buf[12..16]);
        int selfRva = BitConverter.ToInt32(buf[20..24]);
        if (signature != 1 || typeRva <= 0 || selfRva <= 0) return null;

        nint moduleBase = col - selfRva;
        var name = new byte[128];
        if (!memory.TryReadBytes(moduleBase + typeRva + 0x10, name)) return null;
        int end = Array.IndexOf(name, (byte)0);
        if (end < 4 || name[0] != '.' || name[1] != '?') return null;
        return Encoding.ASCII.GetString(name, 0, end);
    }

    /// <summary>".?AVPLAYING_DATA@db@@" -> "db::PLAYING_DATA".</summary>
    public static string Demangle(string decorated)
    {
        if (!decorated.StartsWith(".?A")) return decorated;
        var parts = decorated[4..].TrimEnd('@').Split('@', StringSplitOptions.RemoveEmptyEntries);
        Array.Reverse(parts);
        return string.Join("::", parts);
    }
}
