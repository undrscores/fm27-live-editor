using System.Text;
using FmEditor.Memory;

namespace FmEditor.Game;

/// <summary>Reads FM's strings: { int32 length; UTF-8 bytes } (not zero-terminated).</summary>
public static class FmText
{
    /// <summary>Reads the string at <paramref name="address"/>, or "" if it doesn't look like one.</summary>
    public static string Read(IMemory memory, nint address)
    {
        if (address == 0) return "";
        Span<byte> header = stackalloc byte[4];
        if (!memory.TryReadBytes(address, header)) return "";
        int length = BitConverter.ToInt32(header);
        if (length is <= 0 or > 256) return "";
        var bytes = new byte[length];
        return memory.TryReadBytes(address + 4, bytes) ? Encoding.UTF8.GetString(bytes) : "";
    }

    /// <summary>Follows <paramref name="hops"/> pointers starting at <paramref name="field"/>, then reads the string.</summary>
    public static string ReadVia(IMemory memory, nint field, int hops = 1)
    {
        nint address = field;
        for (int i = 0; i < hops; i++)
        {
            Span<byte> q = stackalloc byte[8];
            if (!memory.TryReadBytes(address, q)) return "";
            address = (nint)BitConverter.ToInt64(q);
            if (address == 0) return "";
        }
        return Read(memory, address);
    }

    /// <summary>Reads a pointer field, or 0 if unreadable.</summary>
    public static nint Pointer(IMemory memory, nint field)
    {
        Span<byte> q = stackalloc byte[8];
        return memory.TryReadBytes(field, q) ? (nint)BitConverter.ToInt64(q) : 0;
    }
}
